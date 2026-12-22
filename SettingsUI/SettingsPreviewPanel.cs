using SubtitleSystem;
using Subtitle.Api;
using TMPro;
using System;
using BepInEx.Configuration;
using Subtitle.Config;
using Subtitle.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace Subtitle.SettingsUI
{
    /// <summary>
    /// 设置窗口右栏的实时预览使用与字幕、弹幕和 3D 气泡相同的 TextMesh Pro 样式。
    /// 样式全部走 Settings 里与真实渲染相同的公开入口（Apply*TextOverrides / GetRoleColor / GetTextColor /
    /// WrapRoleTag / BuildSubtitleLayoutSpec / BuildSubtitleBackgroundSpec），预览因此天然与局内一致；
    /// 只有少量测量/强制换行/背景盒计算在 SubtitleComponent、SubtitleWorld3D 里是 private，
    /// 这里按原逻辑等价复制（不改动原文件可见性）。不经过 SubtitleManager，不生成真实字幕。
    /// 实时刷新：OnEnable 订阅 Settings.Config.SettingChanged，任何设置写入都会重排样例；OnDisable/OnDestroy 退订。
    /// 共用场景里的锚点和偏移按比例示意。弹幕、长句滚动和状态特效不播放动画。
    /// 底部可选角色或输入自定义台词。
    /// 「随机」按钮复用 Settings.TryPickRandomPreviewLine 挑一条真实语音行并联动角色类别。
    /// 面板根部带 RectMask2D（由 SettingsWindow 添加），所有样例都被裁剪在面板内。
    /// </summary>
    internal sealed class SettingsPreviewPanel : MonoBehaviour
    {
#if GAME_IL2CPP
        public SettingsPreviewPanel(System.IntPtr pointer) : base(pointer) { }
#endif
        private RectTransform _pane;

        // —— 预览状态：选中的角色类别 / 自定义台词 / 最近一次随机台词（RefreshAll 统一读取） ——
        private Settings.RoleKind _kind = Settings.RoleKind.PmcUsec;
        private string _customText = "";
        private string _lastRandomLine, _randomVoice, _randomTrigger, _randomId;
        private DialogueEffectKind? _demo;
        private readonly SubtitleEffectRenderer[] _renderers = new SubtitleEffectRenderer[3];

        internal void SetDemo(DialogueEffectKind? kind)
        {
            if (_demo == kind) return;
            _demo = kind;
            RequestRefresh();
        }

        private void ClearEffects()
        {
            foreach (var renderer in _renderers) renderer?.Clear();
        }

        private RectTransform _scene;
        private Texture2D _backdrop;
        private RawImage _picture;
        private Vector2 _lastSize;
        private CanvasGroup _danmakuOpacity;
        private int _refreshAttempts;
        private bool _panoramic;
        private bool _sceneLoadFailed;
        private float _previewDistance = 42f;
        private int _hudSubtitleFontSize, _hudBubbleFontSize;
        private float _hudSubtitleBackgroundOpacity, _hudDanmakuOpacity;
        private RectTransform _controls;
        private Action _afterHudRefresh;
        private readonly SubtitleEffectPlan[] _hudPlans = new SubtitleEffectPlan[3];

        internal RectTransform HudStage => _scene;
        internal RectTransform HudBox(int channel) =>
            channel == 0 ? _subRowRt : channel == 1 ? _dmText.rectTransform : _w3dBubbleRt;

        internal void EnablePanoramic(SettingsPreviewPanel source, Action afterRefresh)
        {
            _panoramic = true;
            _afterHudRefresh = afterRefresh;
            _demo = source._demo;
            _kind = source._kind;
#if GAME_IL2CPP
            if (_kind == Settings.RoleKind.Narrator) _kind = Settings.RoleKind.PmcUsec;
#endif
            _customText = source._customText;
            _lastRandomLine = source._lastRandomLine;
            _randomVoice = source._randomVoice;
            _randomTrigger = source._randomTrigger;
            _randomId = source._randomId;
            _scene.offsetMin = Vector2.zero;
            _controls.gameObject.SetActive(false);
            _noteText.gameObject.SetActive(false);
            _previewDistance = HudLayout.ReferenceDistance;
            RequestRefresh();
        }

        internal void SetHudBackground(bool live)
        {
            if (_picture.enabled == !live) return;
            _picture.enabled = !live;
            RequestRefresh();
        }

        internal Vector2 WarehouseHeadInViewport()
        {
            Rect uv = _picture.uvRect;
            Vector2 head = HudLayout.WarehouseHead;
            return new Vector2((head.x - uv.x) / uv.width, (head.y - uv.y) / uv.height);
        }

        internal void SetHudStyle(int subtitleSize, float subtitleBackgroundOpacity, float danmakuOpacity, int bubbleSize)
        {
            _hudSubtitleFontSize = subtitleSize;
            _hudSubtitleBackgroundOpacity = subtitleBackgroundOpacity;
            _hudDanmakuOpacity = danmakuOpacity;
            _hudBubbleFontSize = bubbleSize;
            RequestRefresh();
        }

        internal void SetHudDistance(float distance)
        {
            if (_previewDistance == distance) return;
            _previewDistance = distance;
            RequestRefresh();
        }

        internal void ReplayHudEffect(int channel, float start)
        {
            var renderer = _renderers[channel];
            renderer.Clear();
            if (_hudPlans[channel] != null)
                renderer.SetPlan(_hudPlans[channel], start, 23);
        }


        // —— 底部控制行 ——
        private Dropdown _kindPicker;
        private Text _roleLabel;
        private Text _lineLabel;
        private Text _linePlaceholder;
        private Text _randomButtonLabel;
        private Text _noteText;

        // —— 字幕样例 ——
        private RectTransform _subStage;
        private RectTransform _subRowRt;
        private TextMeshProUGUI _subText;
        private Image _subBg; // 懒创建（对应真实实现里的 "BG" 子节点）

        // —— 弹幕样例 ——
        private RectTransform _dmStage;
        private TextMeshProUGUI _dmText;

        // —— 3D气泡样例 ——
        private RectTransform _w3dStage;
        private RectTransform _w3dBubbleRt;
        private Image _w3dBg;
        private RectTransform _w3dTextRt;
        private TextMeshProUGUI _w3dText;

        private bool _subscribed;

        private static readonly Color CaptionColor = new Color(0.75f, 0.75f, 0.75f, 1f);

        // 与 SubtitleComponent.ApplyRowLayoutAndBackground 保持一致的默认盒宽比
        private const float DefaultMaxWidthPercent = 0.9f;
        // 与 SubtitleWorld3D 的私有常量一致（气泡最大宽 / 内边距）
        private const float World3DMaxWidth = 420f;
        private const float World3DPaddingX = 14f;
        private const float World3DPaddingY = 8f;

        // ---------- 生命周期 ----------

        private void Awake() => EnsureBuilt();

        internal void EnsureBuilt()
        {
            if (_pane != null) return;
            _pane = (RectTransform)transform;
            _scene = UiWidgets.CreateRect(_pane, "Scene", Vector2.zero, Vector2.one, new Vector2(0,88), Vector2.zero);
            _scene.gameObject.AddComponent<RectMask2D>();
            _picture = _scene.gameObject.AddComponent<RawImage>();
            _picture.raycastTarget = false;
            _picture.color = new Color(.14f,.18f,.2f,1);
            BuildSamples();
            BuildNote();
            BuildControlRow();
        }

        private void LateUpdate()
        {
            if (_pane == null) return;
            if ((_scene.rect.size - _lastSize).sqrMagnitude > 1f) RequestRefresh();
            if (_refreshAttempts > 0)
            {
                if (_backdrop == null && _picture.enabled && !_sceneLoadFailed) LoadScene();
                _refreshAttempts--;
                ClearEffects();
                if (RefreshAll()) _refreshAttempts = 0;
            }
            _afterHudRefresh?.Invoke();
            float now = Time.unscaledTime;
            foreach (var renderer in _renderers)
                renderer?.Update(now, default, _demo.HasValue || Settings.SubtitleEffectsEnabled?.Value == true);
        }

        private void OnEnable()
        {
            Subscribe();
            RefreshLocalization();
        }

        private void OnDisable()
        {
            ClearEffects();
            Unsubscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            if (_backdrop != null) Destroy(_backdrop);
        }

        // Decode once, on first open. Keep the preview usable even if an engine lacks the image decoder.
        internal Texture2D GetSceneTexture()
        {
            if (_backdrop == null && _picture.enabled && !_sceneLoadFailed) LoadScene();
            return _backdrop;
        }

        private void LoadScene()
        {
            string asset = _panoramic ? "HudWarehouse.jpg" : "PreviewYard.png";
            try
            {
                using (var stream = typeof(SettingsPreviewPanel).Assembly.GetManifestResourceStream("Volcano.Subtitle." + asset))
                using (var reader = new System.IO.BinaryReader(stream))
                {
                    var bytes = reader.ReadBytes(checked((int)stream.Length));
                    _backdrop = new Texture2D(2,2,TextureFormat.RGBA32,false);
                    if (!ImageConversion.LoadImage(_backdrop,bytes,true)) throw new InvalidOperationException(asset);
                    _picture.texture = _backdrop;
                    _picture.color = _panoramic ? Color.white : new Color(.82f,.84f,.86f,1);
                }
            }
            catch (Exception ex)
            {
                if (_backdrop != null) Destroy(_backdrop);
                _backdrop = null;
                _sceneLoadFailed = true;
                Plugin.Log?.LogWarning("[SettingsPreview] " + ex.Message);
            }
        }

        // ---------- 实时刷新订阅 ----------

        private void Subscribe()
        {
            if (_subscribed) return;
            var cfg = Settings.Config; // Settings.Init(Config) 里保存的插件 ConfigFile
            if (cfg == null) return;
            cfg.SettingChanged += OnSettingChanged;
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed) return;
            var cfg = Settings.Config;
            if (cfg != null) cfg.SettingChanged -= OnSettingChanged;
            _subscribed = false;
        }

        private void OnSettingChanged(object sender, SettingChangedEventArgs e)
        {
            RequestRefresh();
        }

        internal void RefreshLocalization()
        {
            if (_roleLabel != null) _roleLabel.text = I18n.Text("Preview.Role", "角色");
            if (_lineLabel != null) _lineLabel.text = I18n.Text("Preview.Line", "台词");
            if (_linePlaceholder != null)
                _linePlaceholder.text = I18n.Text("Preview.LinePlaceholder", "留空使用默认样例");
            if (_randomButtonLabel != null) _randomButtonLabel.text = I18n.Text("Preview.Random", "随机");
            _kindPicker.ClearOptions();
            foreach (var kind in kCycleKinds) _kindPicker.options.Add(new Dropdown.OptionData(KindDisplayName(kind)));
            UpdateKindButtonLabel();
            RequestRefresh();
        }

        private void RequestRefresh() => _refreshAttempts = 2;

        // ---------- 一次性构建（之后只改文本/样式/尺寸，不重建 GameObject） ----------

        private void BuildSamples()
        {
            // 字幕：舞台 → 行（居中）→ BG(懒) + Text
            _subStage = CreateStage(_scene, "SubStage");
            _subRowRt = CreateCenteredChild(_subStage, "SubRow");
            _subText = CreateSampleText(_subRowRt, "Text");
            _subText.richText = true;
            _subText.overflowMode = TextOverflowModes.Overflow; // 与真实渲染一致：不硬截断台词

            // 弹幕：舞台 → 单条静态文本（真实弹幕从右往左滚动，预览只做静态样式样例）
            _dmStage = CreateStage(_scene, "DmStage");
            _danmakuOpacity = _dmStage.gameObject.AddComponent<CanvasGroup>();
            _dmText = CreateSampleText(_dmStage, "DmText");
            _dmText.richText = true;
            _dmText.alignment = TextAlignmentOptions.Left; // 与 SubtitleDanmaku 一致
            _dmText.enableWordWrapping = false;
            _dmText.overflowMode = TextOverflowModes.Overflow;

            // 3D气泡：舞台 → 气泡(背景 Image) → Text（World3D 的 2D 近似）
            _w3dStage = CreateStage(_scene, "W3dStage");
            _w3dBubbleRt = CreateCenteredChild(_w3dStage, "Bubble");
            _w3dBg = _w3dBubbleRt.gameObject.AddComponent<Image>();
            _w3dBg.raycastTarget = false;
            _w3dTextRt = CreateCenteredChild(_w3dBubbleRt, "Text");
            _w3dText = _w3dTextRt.gameObject.AddComponent<TextMeshProUGUI>();
            _renderers[0] = new SubtitleEffectRenderer(_subText, preview: true);
            _renderers[1] = new SubtitleEffectRenderer(_dmText, SubtitleEffectChannel.Danmaku, preview: true);
            _renderers[2] = new SubtitleEffectRenderer(_w3dText, SubtitleEffectChannel.World3D, preview: true);
            _w3dText.richText = true;
            _w3dText.overflowMode = TextOverflowModes.Overflow; // 与 SubtitleWorld3D 一致
        }

        private void BuildNote()
        {
            _noteText = UiWidgets.CreateText(_pane, "Note", "",
                13, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
            _noteText.color = new Color(.69f,.73f,.72f,1);
            _noteText.resizeTextForBestFit = true;
            _noteText.resizeTextMinSize = 11;
            _noteText.resizeTextMaxSize = 13;
            _noteText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _noteText.verticalOverflow = VerticalWrapMode.Truncate;
            var rt = _noteText.rectTransform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(-28f, 32f);
            rt.anchoredPosition = Vector2.zero;
        }

        // ---------- 底部控制行：角色下拉框 + 自定义台词输入框 + 随机按钮 ----------

        // 角色类别循环顺序：与颜色查找表的键集合一致（不含 Unknown）
        private static readonly Settings.RoleKind[] kCycleKinds =
        {
#if GAME_IL2CPP
            Settings.RoleKind.Narrator,
#endif
            Settings.RoleKind.Player, Settings.RoleKind.Teammate,
            Settings.RoleKind.PmcBear, Settings.RoleKind.PmcUsec,
            Settings.RoleKind.Scav, Settings.RoleKind.Raider, Settings.RoleKind.Rogue, Settings.RoleKind.Cultist,
            Settings.RoleKind.BossFollower, Settings.RoleKind.Zombie, Settings.RoleKind.Goons, Settings.RoleKind.Bosses
        };

        private void BuildControlRow()
        {
            var row = _controls = UiWidgets.CreateRect(_pane, "ControlRow", Vector2.zero, Vector2.right,
                new Vector2(17,36), new Vector2(-17,74));
            _roleLabel = UiWidgets.CreateText(row, "RoleLabel", "", 16, TextAnchor.MiddleLeft, Vector2.zero, Vector2.zero);
            _roleLabel.color = CaptionColor;
            PlaceFixed(_roleLabel.rectTransform, 0, 54);
            var kinds = UiWidgets.CreateRect(row, "Roles", Vector2.zero, Vector2.up, new Vector2(55,0), new Vector2(230,0));
            _kindPicker = SettingControlFactory.CreatePicker(kinds);
            _kindPicker.onValueChanged.AddManagedListener<int>(index =>
            {
                if (index < 0 || index >= kCycleKinds.Length) return;
                _kind = kCycleKinds[index];
                RequestRefresh();
            });
            _lineLabel = UiWidgets.CreateText(row, "LineLabel", "", 16, TextAnchor.MiddleLeft, Vector2.zero, Vector2.zero);
            _lineLabel.color = CaptionColor;
            PlaceFixed(_lineLabel.rectTransform, 250, 75);

            // 自定义台词输入框：留空 = 回退默认样例（默认样例含“操”，用于演示主播模式打码）
            var inputGo = UnityCompat.CreateGameObject("LineInput", typeof(RectTransform), typeof(Image), typeof(InputField));
            inputGo.transform.SetParent(row, false);
            var inputRt = (RectTransform)inputGo.transform;
            inputRt.anchorMin = new Vector2(0f, 0.5f);
            inputRt.anchorMax = new Vector2(1f, 0.5f);
            inputRt.pivot = new Vector2(0.5f, 0.5f);
            inputRt.offsetMin = new Vector2(325f, -19f);
            inputRt.offsetMax = new Vector2(-124f, 19f);
            inputGo.GetComponent<Image>().color = new Color(.17f,.20f,.21f,1);
            var input = inputGo.GetComponent<InputField>();

            _linePlaceholder = UiWidgets.CreateText(inputRt, "Placeholder", I18n.Text("Preview.LinePlaceholder", "留空使用默认样例"), 16, TextAnchor.MiddleLeft,
                new Vector2(6f, 0f), new Vector2(-6f, 0f));
            _linePlaceholder.color = new Color(0.5f, 0.5f, 0.5f, 1f);
            _linePlaceholder.fontStyle = FontStyle.Italic;

            var inputText = UiWidgets.CreateText(inputRt, "Text", "", 16, TextAnchor.MiddleLeft,
                new Vector2(6f, 0f), new Vector2(-6f, 0f));
            inputText.color = Color.white;
            inputText.supportRichText = false; // 输入框里原文显示，不解析富文本标签

            input.textComponent = inputText;
            input.placeholder = _linePlaceholder;
            input.onValueChanged.AddManagedListener(delegate (string v)
            {
                _lastRandomLine = null;
                _customText = v;
                RequestRefresh();
            });

            // 随机按钮：挑一条真实语音行（走台词过滤），并联动角色类别
            var randBtn = UiWidgets.CreateButton(row, "RandomBtn", I18n.Text("Preview.Random", "随机"),
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), UiWidgets.DialogueButton, 16, true);
            var randBtnRt = randBtn.GetComponent<RectTransform>();
            UiWidgets.SetDialogueRowColor(randBtn,UiWidgets.DialogueButton);
            randBtnRt.pivot = new Vector2(1f, 0.5f);
            randBtnRt.sizeDelta = new Vector2(108f, 38f);
            randBtnRt.anchoredPosition = new Vector2(-2f, 0f);
            _randomButtonLabel = randBtn.GetComponentInChildren<Text>(true);
            randBtn.onClick.AddManagedListener(delegate
            {
                string line;
                Settings.RoleKind picked;
                string channel = Settings.EnableSubtitle?.Value != false ? "Subtitle" :
                    Settings.EnableDanmaku?.Value == true ? "Danmaku" : "World3D";
                if (Settings.TryPickRandomPreviewLine(channel, out var voice, out var trigger, out var id, out picked, out line))
                {
                    input.SetTextWithoutNotify("");
                    _customText = "";
                    _lastRandomLine = line;
                    _randomVoice = voice;
                    _randomTrigger = trigger;
                    _randomId = id;
                    _kind = picked; // voiceKey → aiType → RoleKind，与 F12 测试按钮同一归类链路
                    UpdateKindButtonLabel();
                    RequestRefresh();
                }
                else
                {
                    Subtitle.Plugin.Log?.LogWarning("[SettingsUI] Random preview could not find any dialogue tables.");
                }
            });
        }

        // 在控制行里放一个左对齐的定宽小控件（锚点都在左中）
        private static void PlaceFixed(RectTransform rt, float x, float width)
        {
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.sizeDelta = new Vector2(width, 20f);
            rt.anchoredPosition = new Vector2(x, 0f);
        }

        private void UpdateKindButtonLabel()
        {
            _kindPicker.SetValueWithoutNotify(Math.Max(0, Array.IndexOf(kCycleKinds, _kind)));
            _kindPicker.RefreshShownValue();
        }

        private static string KindDisplayName(Settings.RoleKind kind)
        {
            string fallback;
            switch (kind)
            {
                case Settings.RoleKind.Player: fallback = "玩家"; break;
#if GAME_IL2CPP
                case Settings.RoleKind.Narrator: return I18n.Text("NativeNarration.Label", "旁白");
#endif
                case Settings.RoleKind.Teammate: fallback = "队友"; break;
                case Settings.RoleKind.PmcBear: fallback = "PMC·BEAR"; break;
                case Settings.RoleKind.PmcUsec: fallback = "PMC·USEC"; break;
                case Settings.RoleKind.Scav: fallback = "Scav"; break;
                case Settings.RoleKind.Raider: fallback = "Raider"; break;
                case Settings.RoleKind.Rogue: fallback = "Rogue"; break;
                case Settings.RoleKind.Cultist: fallback = "邪教徒"; break;
                case Settings.RoleKind.BossFollower: fallback = "Boss小弟"; break;
                case Settings.RoleKind.Zombie: fallback = "丧尸"; break;
                case Settings.RoleKind.Goons: fallback = "Goons"; break;
                case Settings.RoleKind.Bosses: fallback = "Boss"; break;
                default: return kind.ToString();
            }
            // 角色类别名走 I18n（Preview.Kind.<枚举名>），语言表缺失时回落上面的中文
            return I18n.Text("Preview.Kind." + kind, fallback);
        }

        // 样例正文：自定义输入 > 最近随机 > 该通道默认样例（StreamerFilter 打码在 ComposePreviewLine 里统一做）
        private string GetSampleLine(string defaultLine)
        {
            if (!string.IsNullOrEmpty(_customText)) return _customText;
            if (!string.IsNullOrEmpty(_lastRandomLine)) return _lastRandomLine;
            return defaultLine;
        }

        // 角色类别 → 预览用的 aiType 键 / 兜底标签 / “显示名字”样例名。
        // Player/Teammate 没有真实 aiType 键，直接以中文标签作键（未命中映射时 GetRoleLabel 原样透传）。
        private static void GetKindSampleInfo(Settings.RoleKind kind, out string aiType, out string fallbackLabel, out string nameForShow)
        {
            switch (kind)
            {
                case Settings.RoleKind.PmcUsec: aiType = "pmcUSEC"; fallbackLabel = "USEC"; nameForShow = "Michael"; return;
                case Settings.RoleKind.PmcBear: aiType = "pmcBEAR"; fallbackLabel = "BEAR"; nameForShow = "Ivan"; return;
                case Settings.RoleKind.Scav: aiType = "assault"; fallbackLabel = "Scav"; nameForShow = "Kisliy_77"; return;
                case Settings.RoleKind.Raider: aiType = "pmcBot"; fallbackLabel = "Raider"; nameForShow = null; return;
                case Settings.RoleKind.Rogue: aiType = "exUsec"; fallbackLabel = "Rogue"; nameForShow = null; return;
                case Settings.RoleKind.Cultist: aiType = "sectantPriest"; fallbackLabel = KindDisplayName(Settings.RoleKind.Cultist); nameForShow = null; return;
                case Settings.RoleKind.BossFollower: aiType = "followerGluharAssault"; fallbackLabel = KindDisplayName(Settings.RoleKind.BossFollower); nameForShow = null; return;
                case Settings.RoleKind.Zombie: aiType = "infectedpmc"; fallbackLabel = KindDisplayName(Settings.RoleKind.Zombie); nameForShow = null; return;
                case Settings.RoleKind.Goons: aiType = "bossKnight"; fallbackLabel = "Knight"; nameForShow = null; return;
                case Settings.RoleKind.Bosses: aiType = "bossKilla"; fallbackLabel = "Killa"; nameForShow = null; return;
                case Settings.RoleKind.Player: aiType = "player"; fallbackLabel = KindDisplayName(Settings.RoleKind.Player); nameForShow = null; return;
                case Settings.RoleKind.Teammate: aiType = "teammate"; fallbackLabel = KindDisplayName(Settings.RoleKind.Teammate); nameForShow = null; return;
                default: aiType = ""; fallbackLabel = "AI"; nameForShow = null; return;
            }
        }

        private static RectTransform CreateStage(RectTransform parent, string name) =>
            UiWidgets.CreateRect(parent, name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        // 在父节点中央放置一个子节点（尺寸由 Refresh 按内容计算）
        private static RectTransform CreateCenteredChild(RectTransform parent, string name)
        {
            var rt = UiWidgets.CreateRect(parent, name,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            return rt;
        }

        private static TextMeshProUGUI CreateSampleText(RectTransform parent, string name)
        {
            var rt = CreateCenteredChild(parent, name);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            return t;
        }

        // ---------- 刷新入口 ----------

        private bool RefreshAll()
        {
            _lastSize = _scene.rect.size;
            if (_lastSize.x < 50 || _lastSize.y < 50) return false;
            if (_backdrop != null && _picture.enabled)
            {
                var (w,h) = PreviewGeometry.Crop(_lastSize.x,_lastSize.y,_backdrop.width,_backdrop.height);
                _picture.uvRect = new Rect((1-w)/2,(1-h)/2,w,h);
            }
            bool voices = true;
#if GAME_IL2CPP
            voices = _kind != Settings.RoleKind.Narrator;
#endif
            bool sub = _panoramic || _demo.HasValue || Settings.EnableSubtitle?.Value != false;
            bool dm = _panoramic || voices && (_demo.HasValue || Settings.EnableDanmaku?.Value == true);
            bool bubble = _panoramic || voices && (_demo.HasValue || Settings.EnableWorld3D?.Value == true);
            _noteText.text = _demo.HasValue ? I18n.Text("Player.DemoNote","") : sub || dm || bubble ? I18n.Text("Preview.Note","") : I18n.Text("Player.NoChannel","");
            _danmakuOpacity.alpha = _panoramic ? _hudDanmakuOpacity : Settings.DanmakuOpacity?.Value ?? 1f;
            int anchor = (int)(Settings.SubtitleLayoutAnchor?.Value ?? Settings.TextAnchorOption.LowerCenter);
            bool custom = anchor == (int)Settings.TextAnchorOption.Custom;
            if (anchor < 0 || anchor > 8) anchor = 7;
            var offset = new Vector2((Settings.SubtitleLayoutOffsetX?.Value ?? 0)*_lastSize.x/1920,
                (Settings.SubtitleLayoutOffsetY?.Value ?? 0)*_lastSize.y/1080);
            bool ready = PlaceSample(sub,_subStage,_subRowRt,_subText,RefreshSubtitle,
                custom ? HudLayout.CustomSubtitlePosition() : new Vector2((anchor%3)*.5f,.89f-(anchor/3)*.39f),
                custom ? Vector2.zero : offset);
            ready &= PlaceSample(dm,_dmStage,_dmText.rectTransform,_dmText,RefreshDanmaku,
                new Vector2(.26f,1-(Settings.DanmakuTopOffsetPercent?.Value ?? .1f)-.1f),Vector2.zero);
            ready &= PlaceSample(bubble,_w3dStage,_w3dBubbleRt,_w3dText,RefreshWorld3D,
                new Vector2(.59f,.63f),Vector2.zero);
            return ready;
        }

        private bool PlaceSample(bool visible, RectTransform stage, RectTransform box, TextMeshProUGUI text,
            Action<float> refresh, Vector2 location, Vector2 offset)
        {
            stage.gameObject.SetActive(visible);
            if (!visible) return true;
            try
            {
                text.enabled = true;
                refresh(_lastSize.x);
                box.anchoredPosition = new Vector2(
                    PreviewGeometry.Position(_lastSize.x,box.sizeDelta.x,14,location.x,offset.x),
                    PreviewGeometry.Position(_lastSize.y,box.sizeDelta.y,10,location.y,offset.y));
                return true;
            }
            catch (Exception e)
            {
                text.enabled = false;
                if (LogThrottle.Allow("preview." + stage.name, 10))
                    Plugin.Log?.LogWarning("[SettingsPreview] " + stage.name + ": " + e.Message);
                return false;
            }
        }

        // ---------- 字幕样例 ----------

        private void RefreshSubtitle(float paneW)
        {
            // 1) 组句：角色标签（可被“显示PMC名字”替换）+ 主播模式打码 + 距离后缀，与 SpeakPatch.EmitPhrase 一致
            string aiType, fallbackLabel, nameForShow;
            GetKindSampleInfo(_kind, out aiType, out fallbackLabel, out nameForShow);
            string line = ComposePreviewLine(
                _kind, Settings.Channel.Subtitle,
                aiType, fallbackLabel, nameForShow,
                GetSampleLine(I18n.Text("Preview.SampleSubtitle", "操，接敌！两点钟方向，找掩护！")),
                Settings.SubtitleShowRoleTag, Settings.SubtitleShowDistance);

            // 2) 样式：与 CreateSubtitleLine 同一入口
            Settings.ApplySubtitleTextOverrides(_subText);
            if (_panoramic) _subText.fontSize = _hudSubtitleFontSize;
            _subText.color = Settings.GetTextColor(_kind, Settings.Channel.Subtitle);
#if GAME_IL2CPP
            if (_kind == Settings.RoleKind.Narrator)
            {
                line = NativeNarration.FormatNarratorPreview(GetSampleLine(I18n.Text("NativeNarration.Sample", "这里已经很久没有人来过了。")),
                    Settings.SubtitleShowRoleTag?.Value != false);
                _subText.color = Color.white;
                _renderers[0].SetPlan(_demo.HasValue ? SubtitleEffectPlan.Demo(_demo.Value, line, null) : null,
                    Time.unscaledTime, 23);
            }
#endif

            bool wrap = Settings.SubtitleWrap != null && Settings.SubtitleWrap.Value;
            int limit = Settings.SubtitleWrapLength != null ? Settings.SubtitleWrapLength.Value : 0;
            // 与 SubtitleComponent.GetSubtitleMaxLineChars 一致
            int cap = Settings.SubtitleMaxLineChars != null ? Mathf.Clamp(Settings.SubtitleMaxLineChars.Value, 0, 200) : 0;
            if (wrap)
            {
                // 与真实渲染一致：换行模式下长度上限充当换行宽度（与原阈值取较小值）
                int eff = limit > 0 ? (cap > 0 ? Mathf.Min(limit, cap) : limit) : cap;
                SubtitleChannelFonts.SetText(_subText, ApplyWrapBySetting(line, true, eff), Settings.Channel.Subtitle);
            }
            else if (cap > 0)
            {
                // 预览不演示滚动：不换行且超限时统一按“截断+省略号”静态样例（盒宽与真实渲染一致）
                SubtitleChannelFonts.SetText(_subText, TruncateVisibleChars(line, cap), Settings.Channel.Subtitle);
            }
            else
            {
                SubtitleChannelFonts.SetText(_subText, line, Settings.Channel.Subtitle);
            }

            // 3) 行盒/背景：ApplyRowLayoutAndBackground 的等价简化
            var layout = Settings.BuildSubtitleLayoutSpec() ?? new SubtitleSystem.TextStyle.LayoutSpec();
            var bgSpec = Settings.BuildSubtitleBackgroundSpec() ?? new SubtitleSystem.TextStyle.BackgroundSpec();

            float maxPct = Mathf.Clamp01((float)layout.maxWidthPercent);
            if (maxPct <= 0f) maxPct = DefaultMaxWidthPercent;
            float maxWidth = Mathf.Max(60f, (paneW - 16f) * maxPct);

            // 与真实渲染一致的两遍测量 + 抗低估余量：
            // 第一遍按换行宽度测宽，第二遍按最终文本宽复测高度（渲染按最终宽度重新换行，行数可能变多）
            float measureCap = maxWidth;
            if (wrap && cap > 0) measureCap = Mathf.Min(maxWidth, cap * _subText.fontSize);
            Vector2 pref = MeasurePreferredSize(_subText, measureCap);
            float textW = pref.x + Mathf.Max(2f, Mathf.Ceil(pref.x * 0.05f));
            float textH = Mathf.Max(pref.y, MeasurePreferredSize(_subText, Mathf.Max(1f, textW)).y) + 2f;

            float padX = 0f, padY = 0f;
            if (bgSpec.padding != null && bgSpec.padding.Length >= 2)
            {
                padX = (float)bgSpec.padding[0];
                padY = (float)bgSpec.padding[1];
            }

            // 描边/投影位移计入盒子（对称加入，保持视觉居中；投影另做半值反向平移）
            float extraX = 0f, extraY = 0f, shadowDx = 0f, shadowDy = 0f;
            if (Settings.SubtitleOutlineEnabled != null && Settings.SubtitleOutlineEnabled.Value)
            {
                float dx = Settings.SubtitleOutlineDistX != null ? Settings.SubtitleOutlineDistX.Value : 0f;
                float dy = Settings.SubtitleOutlineDistY != null ? Settings.SubtitleOutlineDistY.Value : 0f;
                extraX = Mathf.Max(extraX, Mathf.Abs(dx));
                extraY = Mathf.Max(extraY, Mathf.Abs(dy));
            }
            if (Settings.SubtitleShadowEnabled != null && Settings.SubtitleShadowEnabled.Value)
            {
                shadowDx = Settings.SubtitleShadowDistX != null ? Settings.SubtitleShadowDistX.Value : 0f;
                shadowDy = Settings.SubtitleShadowDistY != null ? Settings.SubtitleShadowDistY.Value : 0f;
                extraX = Mathf.Max(extraX, Mathf.Abs(shadowDx));
                extraY = Mathf.Max(extraY, Mathf.Abs(shadowDy));
            }

            float boxW, boxH;
            if (string.Equals(bgSpec.fit, "fullRow", StringComparison.OrdinalIgnoreCase))
            {
                boxW = maxWidth;
                boxH = textH + padY * 2f + extraY * 2f;
            }
            else
            {
                boxW = textW + padX * 2f + extraX * 2f;
                boxH = textH + padY * 2f + extraY * 2f;
            }

            // 防溢出：关闭自动换行时首选宽度可能远超面板，把行盒/文本钳制在面板内（视觉余量由 RectMask2D 兜底裁剪）
            float paneLimit = Mathf.Max(60f, paneW - 16f);
            if (boxW > paneLimit) boxW = paneLimit;

            _subRowRt.sizeDelta = new Vector2(boxW, boxH);
            _subRowRt.anchoredPosition = Vector2.zero;

            var txtRt = _subText.rectTransform;
            float txtW = Mathf.Min(textW + extraX * 2f, paneLimit);
            txtRt.sizeDelta = new Vector2(txtW, textH + extraY * 2f);
            float glyphOffset = bgSpec.enabled ? SubtitleSystem.SubtitleGlyphCentering.GetVerticalOffset(_subText) : 0f;
            txtRt.anchoredPosition = new Vector2(-shadowDx * 0.5f, glyphOffset - shadowDy * 0.5f);

            ApplySubtitleBackground(bgSpec, boxW, boxH);
        }

        // 背景盒：与 ApplyRowLayoutAndBackground 第 8 步一致（懒建 "BG"、颜色/九宫格/背景投影）
        private void ApplySubtitleBackground(SubtitleSystem.TextStyle.BackgroundSpec bgSpec, float boxW, float boxH)
        {
            if (bgSpec != null && bgSpec.enabled)
            {
                if (_subBg == null)
                {
                    var bgGo = UnityCompat.CreateGameObject("BG", typeof(RectTransform), typeof(Image));
                    bgGo.transform.SetParent(_subRowRt, false);
                    bgGo.transform.SetAsFirstSibling(); // 放在 Text 之下
                    _subBg = bgGo.GetComponent<Image>();
                    _subBg.raycastTarget = false;
                    var bgRt = (RectTransform)bgGo.transform;
                    bgRt.anchorMin = bgRt.anchorMax = new Vector2(0.5f, 0.5f);
                    bgRt.pivot = new Vector2(0.5f, 0.5f);
                    bgRt.anchoredPosition = Vector2.zero;
                }

                var rt = (RectTransform)_subBg.transform;
                rt.sizeDelta = new Vector2(boxW, boxH);

                Color bcol;
                if (!SubtitleSystem.ColorUtil.TryParseColor(bgSpec.color, out bcol))
                    bcol = new Color(0f, 0f, 0f, 0.35f);
                if (_panoramic) bcol.a = _hudSubtitleBackgroundOpacity;
                _subBg.color = bcol;

                if (!string.IsNullOrEmpty(bgSpec.sprite))
                {
                    var sp = Resources.Load<Sprite>(bgSpec.sprite);
                    if (sp != null)
                    {
                        _subBg.sprite = sp;
                        _subBg.type = Image.Type.Sliced;
                    }
                }
                else
                {
                    _subBg.sprite = null;
                    _subBg.type = Image.Type.Simple;
                }

                if (bgSpec.shadow != null && bgSpec.shadow.enabled)
                {
                    var s = _subBg.GetComponent<Shadow>();
                    if (s == null) s = _subBg.gameObject.AddComponent<Shadow>();
                    s.useGraphicAlpha = bgSpec.shadow.useGraphicAlpha;
                    Color sc;
                    if (SubtitleSystem.ColorUtil.TryParseColor(bgSpec.shadow.color, out sc))
                        s.effectColor = sc;
                    if (bgSpec.shadow.distance != null && bgSpec.shadow.distance.Length >= 2)
                        s.effectDistance = new Vector2((float)bgSpec.shadow.distance[0], (float)bgSpec.shadow.distance[1]);
                }
                else
                {
                    var s = _subBg.GetComponent<Shadow>();
                    if (s != null) Destroy(s);
                }
            }
            else if (_subBg != null)
            {
                Destroy(_subBg.gameObject);
                _subBg = null;
            }
        }

        // ---------- 弹幕样例 ----------

        private void RefreshDanmaku(float paneW)
        {
            string aiType, fallbackLabel, nameForShow;
            GetKindSampleInfo(_kind, out aiType, out fallbackLabel, out nameForShow);
            string line = ComposePreviewLine(
                _kind, Settings.Channel.Danmaku,
                aiType, fallbackLabel, nameForShow,
                GetSampleLine(I18n.Text("Preview.SampleDanmaku", "有人吗？操，脚步声就在隔壁！")),
                Settings.DanmakuShowRoleTag, Settings.DanmakuShowDistance);

            // 与 SubtitleDanmaku.Spawn 同一入口（对齐/溢出在构建时已按真实实现固定）
            Settings.ApplyDanmakuTextOverrides(_dmText);
            _dmText.color = Settings.GetTextColor(_kind, Settings.Channel.Danmaku);
            SubtitleChannelFonts.SetText(_dmText, line, Settings.Channel.Danmaku);

            // Overflow 模式下 extents 不影响测量，给一个足够大的宽度即可；
            // 宽度钳制在面板内（长行超出部分由 RectMask2D 裁剪，与真实弹幕滚出屏幕的观感一致）
            Vector2 pref = MeasurePreferredSize(_dmText, Mathf.Max(200f, paneW));
            float dmMaxW = Mathf.Max(60f, paneW - 16f);
            var rt = _dmText.rectTransform;
            rt.sizeDelta = new Vector2(Mathf.Min(pref.x + 4f, dmMaxW), pref.y + 4f);
            rt.anchoredPosition = Vector2.zero;
        }

        // ---------- 3D气泡样例 ----------

        private void RefreshWorld3D(float paneW)
        {
            string aiType, fallbackLabel, nameForShow;
            GetKindSampleInfo(_kind, out aiType, out fallbackLabel, out nameForShow);
            string line = ComposePreviewLine(
                _kind, Settings.Channel.World3D,
                aiType, fallbackLabel, nameForShow,
                GetSampleLine(I18n.Text("Preview.SampleWorld3D", "这片区域是我的地盘，滚！")),
                Settings.World3DShowRoleTag, Settings.World3DShowDistance);

            // 与 SubtitleWorld3D 同一入口（字体/对齐/换行/描边/投影）
            Settings.ApplyWorld3DTMPOverrides(_w3dText);
            if (_panoramic) _w3dText.fontSize = _hudBubbleFontSize;
            _w3dText.color = Settings.GetTextColor(_kind, Settings.Channel.World3D);

            bool wrap = Settings.World3DWrap != null && Settings.World3DWrap.Value;
            int limit = Settings.World3DWrapLength != null ? Settings.World3DWrapLength.Value : 0;
            SubtitleChannelFonts.SetText(_w3dText, ApplyWrapBySetting(line, wrap, limit), Settings.Channel.World3D);

            // 气泡盒：text + 2×padding（与 World3DBubble.UpdateLayout 一致）
            float maxWidth = Mathf.Max(60f, Mathf.Min(World3DMaxWidth, paneW - World3DPaddingX * 2f - 16f));
            Vector2 pref = MeasurePreferredSize(_w3dText, maxWidth);
            float textW = Mathf.Max(10f, pref.x);
            float textH = Mathf.Max(10f, pref.y);

            _w3dTextRt.sizeDelta = new Vector2(textW, textH);
            _w3dTextRt.anchoredPosition = Vector2.zero;

            float bubbleW = textW + World3DPaddingX * 2f;
            float bubbleH = textH + World3DPaddingY * 2f;
            // 防溢出：关闭换行时首选宽度可能超过 maxWidth，气泡钳制在面板内（余量由 RectMask2D 裁剪）
            float w3dLimit = Mathf.Max(60f, paneW - 16f);
            if (bubbleW > w3dLimit) bubbleW = w3dLimit;
            _w3dBubbleRt.sizeDelta = new Vector2(bubbleW, bubbleH);
            _w3dBubbleRt.anchoredPosition = Vector2.zero;

            // 背景开关/颜色：与 World3DBubble.ApplyBackground 一致
            bool bgEnabled = Settings.World3DBGEnabled == null || Settings.World3DBGEnabled.Value;
            _w3dBg.enabled = bgEnabled;
            if (bgEnabled && Settings.World3DBGColor != null)
                _w3dBg.color = Settings.World3DBGColor.Value;
        }

        // ---------- 组句（SpeakPatch.EmitPhrase 的等价简化：角色标签可被名字替换、距离后缀、主播模式打码） ----------

        private string ComposePreviewLine(Settings.RoleKind kind, Settings.Channel ch,
            string aiType, string fallbackLabel, string nameForShow, string sampleText,
            ConfigEntry<bool> showRole, ConfigEntry<bool> showDist)
        {
            string body = Subtitle.Utils.StreamerFilter.Apply(sampleText);
            string result = body;
            string prefix = null;

            if (showRole == null || showRole.Value)
            {
                string role = Settings.GetRoleLabel(aiType, fallbackLabel);
                string tag = Settings.ChooseSpeakerLabel(ch, kind == Settings.RoleKind.PmcBear || kind == Settings.RoleKind.PmcUsec,
                    kind == Settings.RoleKind.Scav, role, nameForShow);
                prefix = Settings.WrapRoleTag(tag + I18n.SpeakerSeparator, kind, ch);
                result = prefix + result;
            }

            bool random = !string.IsNullOrEmpty(_lastRandomLine) && string.IsNullOrEmpty(_customText);
            var plan = _demo.HasValue ? SubtitleEffectPlan.Demo(_demo.Value, body, prefix) :
                SubtitleEffectRules.Build(prefix, body, aiType, random ? _randomVoice : null,
                    random ? _randomTrigger : null, random ? _randomId : null,
                    sourceVoice: random ? _randomVoice : null, sourceId: random ? _randomId : null);
            if (_panoramic) _hudPlans[(int)ch] = plan;
            if (plan != null) _renderers[(int)ch].SetPlan(plan, Time.unscaledTime, 23);
            if (showDist != null && showDist.Value)
                result += $" <b>·</b>{_previewDistance:0}m";

            return result;
        }

        // ---------- 以下为 SubtitleComponent 私有实现的等价复制（避免改动原文件可见性） ----------

        // 对应 ApplyWrapBySetting：开启换行且设了强制长度时按可见字符数断行
        private static string ApplyWrapBySetting(string src, bool wrapEnabled, int limit)
        {
            if (string.IsNullOrEmpty(src) || !wrapEnabled) return src;
            return (limit > 0) ? ForceWrapByLength(src, limit) : src;
        }

        // 对应 ForceWrapByLength：跳过富文本标签，只数可见字符
        private static string ForceWrapByLength(string src, int limit)
        {
            if (string.IsNullOrEmpty(src) || limit <= 0) return src;

            var sb = new System.Text.StringBuilder(src.Length + 16);
            bool inTag = false;
            int count = 0;

            for (int i = 0; i < src.Length; i++)
            {
                char c = src[i];

                if (c == '<')
                {
                    inTag = true;
                    sb.Append(c);
                    continue;
                }
                if (inTag)
                {
                    sb.Append(c);
                    if (c == '>') inTag = false;
                    continue;
                }

                sb.Append(c);
                if (c != '\n' && c != '\r')
                {
                    count++;
                    if (count >= limit)
                    {
                        sb.Append('\n');
                        count = 0;
                    }
                }
            }
            return sb.ToString();
        }

        // 对应 SubtitleComponent.TruncateVisibleChars：按可见字符数截断，超限追加“…”（预览滚动模式的静态样例）
        private static string TruncateVisibleChars(string src, int cap)
        {
            if (string.IsNullOrEmpty(src) || cap <= 0) return src;

            bool inTag = false;
            int count = 0;
            for (int i = 0; i < src.Length; i++)
            {
                char c = src[i];
                if (c == '<') { inTag = true; continue; }
                if (inTag) { if (c == '>') inTag = false; continue; }
                if (c == '\n' || c == '\r') continue;
                count++;
                if (count > cap) break;
            }
            if (count <= cap) return src;

            int keep = Mathf.Max(1, cap - 1);
            var sb = new System.Text.StringBuilder(src.Length + 1);
            inTag = false;
            count = 0;
            for (int i = 0; i < src.Length; i++)
            {
                char c = src[i];
                if (c == '<') { inTag = true; sb.Append(c); continue; }
                if (inTag)
                {
                    sb.Append(c);
                    if (c == '>') inTag = false;
                    continue;
                }
                if (count >= keep) break;
                sb.Append(c);
                if (c != '\n' && c != '\r') count++;
            }
            sb.Append('…');
            return sb.ToString();
        }

        private static Vector2 MeasurePreferredSize(TextMeshProUGUI text, float maxWidth)
        {
            if (text == null) return Vector2.zero;
            var preferred = text.GetPreferredValues(text.text, maxWidth, float.PositiveInfinity);
            float lineHeight = PositiveSize(text.fontSize, 24f);
            return new Vector2(Mathf.Ceil(PositiveSize(preferred.x, Mathf.Min(maxWidth, lineHeight))),
                Mathf.Ceil(PositiveSize(preferred.y, lineHeight)));
        }

        private static float PositiveSize(float value, float fallback) =>
            value > 0f && !float.IsInfinity(value) ? value : fallback;
    }
}
