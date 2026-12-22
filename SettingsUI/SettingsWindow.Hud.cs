using System;
using Subtitle.Config;
using Subtitle.Utils;
using SubtitleSystem;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if GAME_IL2CPP
using Il2CppInterop.Runtime.InteropTypes;
#endif

namespace Subtitle.SettingsUI
{
    public partial class SettingsWindow
    {
        private const int HudSubtitle = 0, HudDanmaku = 1, HudBubble = 2;
        private const float HudInset = .025f;
        private static readonly string[] HudIcons = { "font", "format", "bubble-" };
        private static readonly Color HudSurface = new Color(.07f, .10f, .11f, .96f);
        private static readonly Color HudGrid = new Color(.8f, .85f, .86f, .13f);

        private RectTransform _hudRoot, _hudBand, _hudLeader;
        private SettingsPreviewPanel _hudPreview;
        private Text _hudSource, _hudSelection, _hudPosition;
        private HudAdjustment[][] _hudAdjustments;
        private RectTransform[] _hudAdjustmentRows;
        private Text[] _hudAdjustmentLabels;
        private Slider[] _hudSliders;
        private Button[] _hudTestButtons;
        private RectTransform[] _hudFrames;
        private Image[][] _hudCorners;
        private CanvasGroup[] _hudSampleOpacity;
        private float[] _hudStarted;
        private Camera _hudCamera;
        private float _hudNextViewCheck, _hudDanmakuTravel;
        private int _hudChannel;
        private Vector2 _hudDragOffset, _hudCustomPosition;
        private Settings.TextAnchorOption _hudAnchor;
        private float _hudDanmakuTop, _hudDanmakuArea, _hudBubbleOffset, _hudDistance;
        private int _hudSubtitleFontSize, _hudBubbleFontSize;
        private float _hudSubtitleBackgroundOpacity, _hudDanmakuOpacity, _hudDanmakuSpeed;

        private sealed class HudAdjustment
        {
            internal readonly string Label;
            internal readonly float Minimum, Maximum, Step;
            internal readonly Func<float> Read;
            internal readonly Action<float> Write;

            internal HudAdjustment(string label, float minimum, float maximum, float step, Func<float> read, Action<float> write)
            {
                Label = label;
                Minimum = minimum;
                Maximum = maximum;
                Step = step;
                Read = read;
                Write = write;
            }

            internal void SetNormalizedValue(float progress)
            {
                float value = Mathf.Lerp(Minimum, Maximum, progress);
                Write(Mathf.Clamp(Mathf.Round(value / Step) * Step, Minimum, Maximum));
            }
        }

        private static string HudText(string key, string fallback) => I18n.Text("Hud." + key, fallback);

        private static string HudChannelName(int channel)
        {
            switch (channel)
            {
                case HudSubtitle: return HudText("Subtitle", "普通字幕");
                case HudDanmaku: return HudText("Danmaku", "弹幕");
                default: return HudText("Bubble", "3D 气泡");
            }
        }

        private void OpenHud()
        {
            if (_hudRoot != null) return;
            try { BuildHud(); }
            catch (Exception error)
            {
                Utils.OverlaySafety.Recover("panoramic failed");
                Utils.OverlaySafety.Failure("panoramic", error);
            }
        }

        private void BuildHud()
        {
            HideFloatingHintInstance();
            ReadHudSettings();
            _hudChannel = HudSubtitle;
            _hudDistance = HudLayout.ReferenceDistance;
            _hudStarted = new[] { -1f, -1f, -1f };
            _hudRoot = Panel(_windowRoot.transform, "PanoramicHud", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, new Color(0, 0, 0, .002f));
            _hudRoot.GetComponent<Image>().raycastTarget = true;
            _hudRoot.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups = true;
            var preview = UiWidgets.CreateRect(_hudRoot, "SubtitlePreviewPane", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _hudPreview = preview.gameObject.AddComponent<SettingsPreviewPanel>();
            _hudPreview.EnablePanoramic(_previewPanel, TickHudSamples);
            UpdateHudPreviewStyle();
            BuildHudAdjustments();

            DrawHudGrid();
            _hudBand = Panel(_hudRoot, "DanmakuBand", new Vector2(HudInset, .55f), new Vector2(1f - HudInset, .9f),
                Vector2.zero, Vector2.zero, new Color(.9f, .75f, .45f, .075f));
            DrawHudBorder(_hudBand, new Color(.9f, .75f, .45f, .40f), 1);
            _hudLeader = Panel(_hudRoot, "BubbleLeader", new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                Vector2.zero, Vector2.one, Gold);
            BuildHudFrames();
            BuildHudChrome();
            SelectHudChannel(HudSubtitle);
            _windowRt.gameObject.SetActive(false);
            _windowRoot.GetComponent<Image>().enabled = false;
            _hudNextViewCheck = 0;
            UpdateHudBackground();
        }

        private void CloseHud()
        {
            if (_hudRoot == null) return;
            _hudRoot.gameObject.SetActive(false);
            Destroy(_hudRoot.gameObject);
            _hudRoot = null;
            _hudPreview = null;
            _hudCamera = null;
            _windowRoot.GetComponent<Image>().enabled = true;
            _windowRt.gameObject.SetActive(true);
            HideFloatingHintInstance();
        }

        private void ReadHudSettings()
        {
            _hudAnchor = Settings.SubtitleLayoutAnchor.Value;
            _hudCustomPosition = new Vector2(Settings.SubtitleCustomPositionX.Value, Settings.SubtitleCustomPositionY.Value);
            _hudDanmakuTop = Mathf.Clamp01(Settings.DanmakuTopOffsetPercent.Value);
            _hudDanmakuArea = Mathf.Clamp01(Settings.DanmakuAreaMaxPercent.Value);
            _hudBubbleOffset = Settings.World3DVerticalOffsetY.Value;
            _hudSubtitleFontSize = Settings.SubtitleFontSize.Value;
            _hudSubtitleBackgroundOpacity = Settings.SubtitleBgColor.Value.a;
            _hudDanmakuOpacity = Settings.DanmakuOpacity.Value;
            _hudDanmakuSpeed = Settings.DanmakuSpeed.Value;
            _hudBubbleFontSize = Settings.World3DFontSize.Value;
        }

        private void UpdateHudPreviewStyle() =>
            _hudPreview.SetHudStyle(_hudSubtitleFontSize, _hudSubtitleBackgroundOpacity, _hudDanmakuOpacity, _hudBubbleFontSize);

        private void BuildHudAdjustments()
        {
            const float percentStep = .01f;
            string fontSize = HudText("FontSize", "字号 {0:0} px");
            _hudAdjustments = new[]
            {
                new[]
                {
                    new HudAdjustment(fontSize, 12, 64, 1, () => _hudSubtitleFontSize, value =>
                        { _hudSubtitleFontSize = Mathf.RoundToInt(value); UpdateHudPreviewStyle(); }),
                    new HudAdjustment(HudText("BackgroundOpacity", "背景不透明度 {0:P0}"), 0, 1, percentStep,
                        () => _hudSubtitleBackgroundOpacity, value => { _hudSubtitleBackgroundOpacity = value; UpdateHudPreviewStyle(); })
                },
                new[]
                {
                    new HudAdjustment(HudText("Band", "区域高度 {0:P0}"), 0, 1, percentStep,
                        () => _hudDanmakuArea, value => _hudDanmakuArea = value),
                    new HudAdjustment(HudText("Speed", "弹幕速度 {0:0} px/s"), 30, Mathf.Max(600, _hudDanmakuSpeed), 1,
                        () => _hudDanmakuSpeed, value => _hudDanmakuSpeed = value),
                    new HudAdjustment(HudText("Opacity", "弹幕不透明度 {0:P0}"), .1f, 1, percentStep,
                        () => _hudDanmakuOpacity, value => { _hudDanmakuOpacity = value; UpdateHudPreviewStyle(); })
                },
                new[]
                {
                    new HudAdjustment(fontSize, 12, 64, 1, () => _hudBubbleFontSize, value =>
                        { _hudBubbleFontSize = Mathf.RoundToInt(value); UpdateHudPreviewStyle(); }),
                    new HudAdjustment(HudText("Offset", "头顶垂直偏移 {0:+0.00;-0.00;0.00} m"), -1, 1, percentStep,
                        () => _hudBubbleOffset, value => _hudBubbleOffset = value),
                    new HudAdjustment(HudText("Distance", "模拟距离 {0:0} m"), 5, 80, 1,
                        () => _hudDistance, value => { _hudDistance = value; _hudPreview.SetHudDistance(value); })
                }
            };
        }

        private void SaveHud()
        {
            var config = Settings.Config;
            bool autoSave = config.SaveOnConfigSet;
            config.SaveOnConfigSet = false;
            try
            {
                Settings.SubtitleCustomPositionX.Value = _hudCustomPosition.x;
                Settings.SubtitleCustomPositionY.Value = _hudCustomPosition.y;
                Settings.SubtitleLayoutAnchor.Value = _hudAnchor;
                Settings.DanmakuTopOffsetPercent.Value = _hudDanmakuTop;
                Settings.DanmakuAreaMaxPercent.Value = _hudDanmakuArea;
                Settings.World3DVerticalOffsetY.Value = _hudBubbleOffset;
                Settings.SubtitleFontSize.Value = _hudSubtitleFontSize;
                Color subtitleBackground = Settings.SubtitleBgColor.Value;
                subtitleBackground.a = _hudSubtitleBackgroundOpacity;
                Settings.SubtitleBgColor.Value = subtitleBackground;
                Settings.DanmakuOpacity.Value = _hudDanmakuOpacity;
                Settings.DanmakuSpeed.Value = _hudDanmakuSpeed;
                Settings.World3DFontSize.Value = _hudBubbleFontSize;
                config.Save();
            }
            catch (Exception error)
            {
                Plugin.Log?.LogError("[PanoramicHud] " + error);
                _hudPosition.text = HudText("SaveError", "保存失败，请查看日志并重试。");
                return;
            }
            finally { config.SaveOnConfigSet = autoSave; }
            CloseHud();
            RefreshCurrentCategory();
        }

        private void UpdateHudBackground()
        {
            if (Time.unscaledTime < _hudNextViewCheck) return;
            _hudNextViewCheck = Time.unscaledTime + .35f;
            _hudCamera = SubtitleManager.GetHudViewCamera();
            bool live = _hudCamera != null;
            _hudPreview.SetHudBackground(live);
            _hudSource.text = live ? HudText("Live", "实时游戏画面") : HudText("Warehouse", "仓库截图 · 角色参考距离 15 m");
        }

        private void DrawHudGrid()
        {
            for (int i = 1; i < 16; i++)
            {
                float position = i / 16f;
                Panel(_hudRoot, "Vertical", new Vector2(position, HudInset), new Vector2(position, 1f - HudInset),
                    Vector2.zero, Vector2.right, HudGrid);
            }
            for (int i = 1; i < 9; i++)
            {
                float position = i / 9f;
                Panel(_hudRoot, "Horizontal", new Vector2(HudInset, position), new Vector2(1f - HudInset, position),
                    Vector2.zero, Vector2.up, HudGrid);
            }
            var safe = Panel(_hudRoot, "SafeArea", Vector2.one * HudInset, Vector2.one * (1f - HudInset),
                Vector2.zero, Vector2.zero, Color.clear);
            DrawHudBorder(safe, new Color(.85f, .72f, .48f, .57f), 2);
        }

        private static Image[] DrawHudBorder(RectTransform target, Color color, float width)
        {
            return new[]
            {
                Panel(target, "Top", Vector2.up, Vector2.one, new Vector2(0, -width), Vector2.zero, color).GetComponent<Image>(),
                Panel(target, "Bottom", Vector2.zero, Vector2.right, Vector2.zero, new Vector2(0, width), color).GetComponent<Image>(),
                Panel(target, "Left", Vector2.zero, Vector2.up, Vector2.zero, new Vector2(width, 0), color).GetComponent<Image>(),
                Panel(target, "Right", Vector2.right, Vector2.one, new Vector2(-width, 0), Vector2.zero, color).GetComponent<Image>()
            };
        }

        private void BuildHudFrames()
        {
            _hudFrames = new RectTransform[3];
            _hudCorners = new Image[3][];
            _hudSampleOpacity = new CanvasGroup[3];
            for (int i = 0; i < _hudFrames.Length; ++i)
            {
                int channel = i;
                var center = Vector2.one * .5f;
                var frame = _hudFrames[i] = Panel(_hudRoot, "Channel" + i, center, center,
                    Vector2.zero, Vector2.zero, new Color(0, 0, 0, .005f));
                frame.GetComponent<Image>().raycastTarget = true;
                _hudCorners[i] = DrawHudBorder(frame, Gold, 2f);
                var label = Panel(frame, "Label", Vector2.up, Vector2.up, new Vector2(0, 1), new Vector2(167, 28),
                    new Color(.63f, .52f, .32f, .95f));
                DrawIcon(label, HudIcons[i], 16, 18, Color.white);
                Fit(DialogueLabel(label, "Name", HudChannelName(i), 15, new Vector2(32, 0), new Vector2(-5, 0)), 15);
                var trigger = frame.gameObject.AddComponent<EventTrigger>();
                AddHudEvent(trigger, EventTriggerType.PointerDown, data => DragHud(channel, data, true));
                AddHudEvent(trigger, EventTriggerType.Drag, data => DragHud(channel, data, false));
                _hudSampleOpacity[i] = _hudPreview.HudBox(i).gameObject.AddComponent<CanvasGroup>();
            }
        }

        private static void AddHudEvent(EventTrigger trigger, EventTriggerType type, Action<BaseEventData> action)
        {
            var entry = new EventTrigger.Entry { eventID = type };
            entry.callback.AddManagedListener((BaseEventData data) => action(data));
            trigger.triggers.Add(entry);
        }

        private static void HudTooltip(GameObject target, Func<string> text)
        {
            var trigger = target.AddComponent<EventTrigger>();
            AddHudEvent(trigger, EventTriggerType.PointerEnter, _ => ShowFloatingHint(text()));
            AddHudEvent(trigger, EventTriggerType.PointerExit, _ => HideFloatingHint());
        }

        private void BuildHudChrome()
        {
            var head = Panel(_hudRoot, "Header", Vector2.up, Vector2.one, new Vector2(0, -76), Vector2.zero, HudSurface);
            Panel(head, "Rule", Vector2.zero, Vector2.right, Vector2.zero, new Vector2(0, 2), Gold);
            DrawIcon(head, "locate", 32, 27, Gold);
            var title = DialogueLabel(head, "Title", HudText("Title", "全景 HUD 编辑器"), 25, new Vector2(56, 25), new Vector2(-595, 0));
            title.color = Gold;
            title.fontStyle = FontStyle.Bold;
            Fit(title, 25);
            _hudSource = DialogueLabel(head, "BackgroundSource", "", 15, new Vector2(56, 3), new Vector2(-595, -39));
            _hudSource.color = Muted;
            Fit(_hudSource, 15);
            var reset = ActionButton(head, "Reset", HudText("Reset", "重置布局"), -435, -282, out _, 17);
            reset.onClick.AddManagedListener(ResetHudLayout);
            var save = ActionButton(head, "Apply", HudText("Save", "保存并返回"), -272, -70, out _, 17);
            save.onClick.AddManagedListener(SaveHud);
            var cancel = ActionButton(head, "Close", "", -60, -16, out _, 17);
            cancel.onClick.AddManagedListener(CloseHud);
            HudTooltip(cancel.gameObject, () => HudText("Cancel", "取消并返回（Esc）"));

            var foot = Panel(_hudRoot, "Footer", Vector2.zero, Vector2.right, Vector2.zero, new Vector2(0, 48), HudSurface);
            DrawIcon(foot, "alert", 29, 19, Muted);
            var hint = DialogueLabel(foot, "Hint", HudText("Help", "拖动样例调整位置 · Esc 取消 · 外框为 95% 安全区参考"),
                16, new Vector2(53, 0), new Vector2(-22, 0));
            hint.color = Muted;
            Fit(hint, 16);

            var inspector = Panel(_hudRoot, "Inspector", Vector2.right, Vector2.right,
                new Vector2(-397, 72), new Vector2(-24, 396), HudSurface);
            DrawHudBorder(inspector, Rule, 1);
            var inspectorHead = Panel(inspector, "Title", Vector2.up, Vector2.one, new Vector2(0, -42), Vector2.zero, ShellHeader);
            var inspectorTitle = DialogueLabel(inspectorHead, "Name", HudText("Inspector", "属性检查器"), 18,
                new Vector2(16, 0), new Vector2(-15, 0));
            inspectorTitle.color = Gold;
            Fit(inspectorTitle, 18);

            _hudTestButtons = new Button[3];
            for (int i = 0; i < _hudTestButtons.Length; ++i)
            {
                int channel = i;
                float left = 15 + i * 118;
                var test = _hudTestButtons[i] = DialogueButton(inspector, "Replay" + i, "", Vector2.up, Vector2.up,
                    new Vector2(left, -99), new Vector2(left + 105, -52));
                UseButtonIcon(test, HudIcons[i], true, size: 21);
                HudTooltip(test.gameObject, () => string.Format(HudText("Replay", "试播：{0}"), HudChannelName(i)));
                test.onClick.AddManagedListener(() =>
                {
                    SelectHudChannel(channel);
                    float now = Time.unscaledTime;
                    _hudStarted[channel] = now;
                    if (channel == HudDanmaku) _hudDanmakuTravel = 0f;
                    _hudPreview.ReplayHudEffect(channel, now);
                });
            }

            var readout = Panel(inspector, "Readout", Vector2.up, Vector2.one, new Vector2(15, -154), new Vector2(-15, -110), Color.clear);
            _hudSelection = DialogueLabel(readout, "Selection", "", 17, new Vector2(0, 21), Vector2.zero);
            _hudSelection.color = Gold;
            _hudPosition = DialogueLabel(readout, "Position", "", 15, Vector2.zero, new Vector2(0, -23));
            Fit(_hudPosition, 15);

            _hudAdjustmentRows = new RectTransform[3];
            _hudAdjustmentLabels = new Text[3];
            _hudSliders = new Slider[3];
            for (int i = 0; i < _hudSliders.Length; ++i)
            {
                int index = i;
                float top = -160 - i * 50;
                var row = _hudAdjustmentRows[i] = Panel(inspector, "Adjustment" + i, Vector2.up, Vector2.one,
                    new Vector2(15, top - 48), new Vector2(-15, top), Color.clear);
                _hudAdjustmentLabels[i] = DialogueLabel(row, "Label", "", 15, new Vector2(0, 21), Vector2.zero);
                Fit(_hudAdjustmentLabels[i], 15);
                _hudSliders[i] = BuildHudSlider(row);
                _hudSliders[i].onValueChanged.AddManagedListener<float>(value =>
                {
                    var adjustment = _hudAdjustments[_hudChannel][index];
                    adjustment.SetNormalizedValue(value);
                    UpdateHudReadout();
                });
            }
        }

        private static Slider BuildHudSlider(RectTransform parent)
        {
            var root = Panel(parent, "Slider", Vector2.zero, Vector2.right, Vector2.zero, new Vector2(0, 21), Color.clear);
            var track = Panel(root, "Track", Vector2.zero, Vector2.one, new Vector2(7, 8), new Vector2(-7, -8), Rule);
            var fill = Panel(track, "Fill", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Gold);
            var handles = UiWidgets.CreateRect(root, "HandleRange", Vector2.zero, Vector2.one, new Vector2(7, 0), new Vector2(-7, 0));
            var handle = Panel(handles, "Handle", Vector2.zero, Vector2.up, new Vector2(-6, 1), new Vector2(6, -1), Gold);
            var slider = root.gameObject.AddComponent<Slider>();
            root.GetComponent<Image>().raycastTarget = true;
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.fillRect = fill;
            slider.handleRect = handle;
            return slider;
        }

        private void ResetHudLayout()
        {
            _hudAnchor = (Settings.TextAnchorOption)Settings.SubtitleLayoutAnchor.DefaultValue;
            _hudCustomPosition = new Vector2((float)Settings.SubtitleCustomPositionX.DefaultValue,
                (float)Settings.SubtitleCustomPositionY.DefaultValue);
            _hudDanmakuTop = (float)Settings.DanmakuTopOffsetPercent.DefaultValue;
            _hudDanmakuArea = (float)Settings.DanmakuAreaMaxPercent.DefaultValue;
            _hudBubbleOffset = (float)Settings.World3DVerticalOffsetY.DefaultValue;
            _hudDistance = HudLayout.ReferenceDistance;
            _hudPreview.SetHudDistance(_hudDistance);
            for (int i = 0; i < _hudStarted.Length; ++i) _hudStarted[i] = -1f;
            SelectHudChannel(_hudChannel);
        }

        private void SelectHudChannel(int channel)
        {
            _hudChannel = channel;
            _hudSelection.text = HudChannelName(channel);
            for (int i = 0; i < _hudFrames.Length; ++i)
            {
                Color edge = i == channel ? Gold : new Color(.83f, .72f, .52f, .48f);
                foreach (var segment in _hudCorners[i]) segment.color = edge;
                _hudTestButtons[i].image.color = i == channel ? new Color(.36f, .30f, .20f) : ShellHeader;
            }
            _hudBand.gameObject.SetActive(channel == HudDanmaku);
            UpdateHudReadout();
        }

        private void UpdateHudReadout()
        {
            switch (_hudChannel)
            {
                case HudSubtitle:
                    _hudPosition.text = _hudAnchor == Settings.TextAnchorOption.Custom
                        ? string.Format(HudText("Position", "自定义 · X {0:P0} / Y {1:P0}"), _hudCustomPosition.x, _hudCustomPosition.y)
                        : I18n.Text("Enum.TextAnchorOption." + _hudAnchor, _hudAnchor.ToString());
                    break;
                case HudDanmaku:
                    _hudPosition.text = string.Format(HudText("Top", "距屏幕顶部 {0:P0}"), _hudDanmakuTop);
                    break;
                default:
                    _hudPosition.text = HudText("BubbleReference", "以说话者头顶为定位基准");
                    break;
            }

            var adjustments = _hudAdjustments[_hudChannel];
            for (int i = 0; i < _hudSliders.Length; ++i)
            {
                _hudAdjustmentRows[i].gameObject.SetActive(i < adjustments.Length);
                if (i >= adjustments.Length) continue;
                var adjustment = adjustments[i];
                float value = adjustment.Read();
                _hudAdjustmentLabels[i].text = string.Format(adjustment.Label, value);
                _hudSliders[i].SetValueWithoutNotify(Mathf.InverseLerp(adjustment.Minimum, adjustment.Maximum, value));
            }
        }

        private void DragHud(int channel, BaseEventData data, bool start)
        {
#if GAME_IL2CPP
            var pointer = data?.TryCast<PointerEventData>();
#else
            var pointer = data as PointerEventData;
#endif
            if (pointer == null || pointer.button != PointerEventData.InputButton.Left ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(_hudRoot, pointer.position,
                    pointer.pressEventCamera, out var local)) return;
            if (start)
            {
                _hudDragOffset = _hudFrames[channel].anchoredPosition - local;
                SelectHudChannel(channel);
                return;
            }
            var size = _hudRoot.rect.size;
            var sample = _hudPreview.HudBox(channel);
            var box = sample.sizeDelta * sample.localScale.x;
            Vector2 point = local + _hudDragOffset;
            if (channel == HudSubtitle)
            {
                _hudAnchor = Settings.TextAnchorOption.Custom;
                _hudCustomPosition = HudLayout.ToSafeArea(new Vector2(
                    .5f + PreviewGeometry.Position(size.x, box.x, size.x * HudInset, .5f, point.x) / size.x,
                    .5f + PreviewGeometry.Position(size.y, box.y, size.y * HudInset, .5f, point.y) / size.y));
            }
            else if (channel == HudDanmaku)
                _hudDanmakuTop = Mathf.Clamp(.5f - (point.y + DanmakuLaneHeight(box) * .5f) / size.y, 0f, .5f);
            else
            {
                GetHudBubbleReference(out var head, out float meters);
                _hudBubbleOffset = Mathf.Clamp((point.y - head.y - box.y * .5f) / meters - SubtitleManager.World3DHeadOffset, -1f, 1f);
            }
            UpdateHudReadout();
        }

        private void GetHudBubbleReference(out Vector2 head, out float canvasUnitsPerMeter)
        {
            Vector2 size = _hudRoot.rect.size;
            var location = _hudPreview.WarehouseHeadInViewport();
            canvasUnitsPerMeter = size.y * .045f * HudLayout.ReferenceDistance / _hudDistance;
            if (_hudCamera != null)
            {
                location = HudLayout.WarehouseHead;
                Vector3 source = _hudCamera.ViewportToWorldPoint(new Vector3(location.x, location.y, _hudDistance));
                Vector3 raised = _hudCamera.WorldToViewportPoint(source + _hudCamera.transform.up);
                canvasUnitsPerMeter = Mathf.Max(1f, (raised.y - location.y) * size.y);
            }
            head = Vector2.Scale(location - Vector2.one * .5f, size);
        }

        private static float DanmakuLaneHeight(Vector2 box) =>
            Mathf.Max(box.y + 2, (Settings.DanmakuFontSize?.Value ?? 22) * 1.25f +
                (Settings.DanmakuLaneVerticalSpacingPx?.Value ?? 0f));

        private void TickHudSamples()
        {
            if (_hudRoot == null) return;
            Vector2 size = _hudRoot.rect.size;
            if (size.x < 50f || size.y < 50f) return;
            var subBox = _hudPreview.HudBox(HudSubtitle).sizeDelta;
            bool custom = _hudAnchor == Settings.TextAnchorOption.Custom;
            var sub = custom ? HudLayout.FromSafeArea(_hudCustomPosition) : HudLayout.AtPresetAnchor(_hudAnchor, size, subBox,
                Settings.SubtitleLayoutStackOffsetPercent.Value,
                new Vector2(Settings.SubtitleLayoutOffsetX.Value, Settings.SubtitleLayoutOffsetY.Value));
            MoveHudSample(HudSubtitle, Vector2.Scale(sub - Vector2.one * .5f, size), size);

            var dmBox = _hudPreview.HudBox(HudDanmaku).sizeDelta;
            MoveHudSample(HudDanmaku, new Vector2(size.x * .26f, size.y * (.5f - _hudDanmakuTop) - DanmakuLaneHeight(dmBox) * .5f), size);
            _hudBand.anchorMin = new Vector2(HudInset, Mathf.Max(HudInset, 1f - _hudDanmakuTop - _hudDanmakuArea));
            _hudBand.anchorMax = new Vector2(1f - HudInset, 1f - _hudDanmakuTop);

            GetHudBubbleReference(out var head, out float meters);
            var bubbleBox = _hudPreview.HudBox(HudBubble);
            float bubbleScale = SubtitleManager.GetHudBubbleScale(_hudDistance, meters * 1080f / size.y);
            bubbleBox.localScale = new Vector3(bubbleScale, bubbleScale, 1f);
            Vector2 bubble = bubbleBox.sizeDelta * bubbleScale;
            float lift = meters * (SubtitleManager.World3DHeadOffset + _hudBubbleOffset);
            MoveHudSample(HudBubble, head + new Vector2(0, lift + bubble.y * .5f), size);
            _hudLeader.gameObject.SetActive(_hudStarted[HudBubble] < 0f && lift > 0f);
            _hudLeader.sizeDelta = new Vector2(1.5f, Mathf.Abs(lift));
            _hudLeader.anchoredPosition = head + Vector2.up * (lift * .5f);
        }

        private void MoveHudSample(int channel, Vector2 spot, Vector2 size)
        {
            var box = _hudPreview.HudBox(channel);
            var frame = _hudFrames[channel];
            frame.sizeDelta = box.sizeDelta * box.localScale.x + new Vector2(14, 12);
            frame.anchoredPosition = spot;
            float t = Time.unscaledTime - _hudStarted[channel];
            float alpha = 1;
            if (_hudStarted[channel] >= 0f)
            {
                if (channel == HudDanmaku)
                {
                    float distance = size.x + box.sizeDelta.x;
                    _hudDanmakuTravel += Time.unscaledDeltaTime * Mathf.Max(30f, _hudDanmakuSpeed);
                    if (_hudDanmakuTravel >= distance) _hudStarted[channel] = -1f;
                    else spot.x = distance * .5f - _hudDanmakuTravel;
                }
                else
                {
                    bool sub = channel == HudSubtitle;
                    bool fadeSubtitle = Settings.SubtitleAnimationEnabled.Value;
                    float fadeIn = sub ? (fadeSubtitle ? Settings.SubtitleFadeInSec.Value : 0f) : Settings.World3DFadeInSec.Value;
                    float fadeOut = sub ? (fadeSubtitle ? Settings.SubtitleFadeOutSec.Value : 0f) : Settings.World3DFadeOutSec.Value;
                    const float hold = 2.3f;
                    if (t >= hold + fadeOut + .35f) _hudStarted[channel] = -1f;
                    else if (t < fadeIn) alpha = t / fadeIn;
                    else if (t >= hold) alpha = fadeOut > 0 ? 1f - Mathf.Clamp01((t - hold) / fadeOut) : 0;
                }
            }
            box.anchoredPosition = spot;
            _hudSampleOpacity[channel].alpha = alpha;
            frame.gameObject.SetActive(_hudStarted[channel] < 0f);
        }
    }
}
