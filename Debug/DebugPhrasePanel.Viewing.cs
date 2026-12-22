using Subtitle.Config;
using Subtitle.Utils;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Subtitle.DebugTools
{
    public partial class DebugPhrasePanel
    {
        private Image _debugBackdrop;
        private CanvasGroup _debugPanelGroup;
        private Button _botObserveButton;
        private Button _botOpacityButton;
        private bool _observingRaid;
        private bool _observingAltHeld;
        private string _previousBotHint;

        private bool _observationShortcutEnabled;
        private Rect _botWindowBounds = Rect.MinMaxRect(.015f, .10f, .475f, .90f);
        private Rect _previewWindowBounds = Rect.MinMaxRect(.10f, .10f, .90f, .90f);

        internal bool IsReady => s_Instance == this && _canvas != null && _panelBg != null;
        internal bool IsDebugVisible => _panelBg != null && _panelBg.activeInHierarchy;

        internal static void CloseForSettings()
        {
            if (s_Instance != null && s_Instance.IsDebugVisible)
                s_Instance.Hide();
        }

        internal static bool UpdateInterfacePointer(bool shortcutEnabled, bool altHeld)
        {
            var panel = s_Instance;
            if (panel == null || !panel.IsDebugVisible) return false;
            if (!panel._observingRaid) return true;

            panel.SetObservationPointer(shortcutEnabled, altHeld);
            return altHeld;
        }

        private void BuildBotViewingControls(RectTransform top)
        {
            var color = new Color(.25f, .25f, .25f, 1f);
            _botObserveButton = UiWidgets.CreateButton(top, "ObserveRaid", "",
                new Vector2(.46f, .1f), new Vector2(.60f, .9f), color, 13, false);
            _botObserveButton.onClick.AddManagedListener(BeginRaidObservation);
            _botOpacityButton = UiWidgets.CreateButton(top, "BotOpacity", "",
                new Vector2(.61f, .1f), new Vector2(.72f, .9f), color, 13, false);
            _botOpacityButton.onClick.AddManagedListener(CycleBotOpacity);
            ApplyBotViewingLayout();
        }

        private void ApplyBotViewingLayout()
        {
            if (_debugBackdrop != null) _debugBackdrop.enabled = !_botMode;
            ApplyWindowBounds();
            if (_debugPanelGroup != null)
            {
                _debugPanelGroup.alpha = _botMode ? GetBotOpacityPercent() / 100f : 1f;
                bool clickable = !_observingRaid || _observingAltHeld;
                _debugPanelGroup.interactable = clickable;
                _debugPanelGroup.blocksRaycasts = clickable;
            }
            if (_botObserveButton != null)
            {
                _botObserveButton.gameObject.SetActive(_botMode);
                SetButtonText(_botObserveButton, _observingRaid
                    ? I18n.Text("Debug.Bot.Observing", "观察中")
                    : I18n.Text("Debug.Bot.Observe", "观察战局"));
            }
            if (_botOpacityButton != null)
            {
                _botOpacityButton.gameObject.SetActive(_botMode);
                SetButtonText(_botOpacityButton, I18n.Format("Debug.Bot.Opacity", "不透明度 {0}%", GetBotOpacityPercent()));
            }
        }

        private void ApplyWindowBounds()
        {
            var bounds = _botMode ? _botWindowBounds : _previewWindowBounds;
            _root.anchorMin = bounds.min;
            _root.anchorMax = bounds.max;
            _root.offsetMin = Vector2.zero;
            _root.offsetMax = Vector2.zero;
        }

        private void BuildWindowDragControls()
        {
            _title.raycastTarget = true;
            _title.horizontalOverflow = HorizontalWrapMode.Wrap;
            _title.verticalOverflow = VerticalWrapMode.Truncate;
            AddWindowDrag(_title.gameObject, resize: false);

            var grip = UiWidgets.CreateRect(_root, "ResizeGrip", new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-24f, 2f), new Vector2(-2f, 24f));
            var image = grip.gameObject.AddComponent<Image>();
            image.color = new Color(.24f, .24f, .24f, 1f);
            var label = UiWidgets.CreateText(grip, "Hint", "◢", 14, TextAnchor.LowerRight,
                Vector2.zero, new Vector2(-3f, 1f));
            label.color = new Color(.75f, .75f, .75f, 1f);
            label.raycastTarget = false;
            AddWindowDrag(grip.gameObject, resize: true);
        }

        private void AddWindowDrag(GameObject target, bool resize)
        {
            var trigger = target.AddComponent<EventTrigger>();
            var drag = new EventTrigger.Entry { eventID = EventTriggerType.Drag };
            drag.callback.AddManagedListener((BaseEventData data) =>
            {
#if GAME_IL2CPP
                var pointer = data?.TryCast<PointerEventData>();
#else
                var pointer = data as PointerEventData;
#endif
                if (pointer == null || pointer.button != PointerEventData.InputButton.Left || !SubtitleInterfaceCursor.IsActive)
                    return;

                Vector2 viewport = ((RectTransform)_root.parent).rect.size;
                if (viewport.x <= 0f || viewport.y <= 0f || _canvas.scaleFactor <= 0f) return;
                Vector2 delta = pointer.delta / _canvas.scaleFactor;
                delta = new Vector2(delta.x / viewport.x, delta.y / viewport.y);
                var bounds = _botMode ? _botWindowBounds : _previewWindowBounds;
                if (resize)
                {
                    float minWidth = Mathf.Min(520f / viewport.x, Mathf.Min(.46f, 1f - bounds.xMin));
                    float minHeight = Mathf.Min(320f / viewport.y, Mathf.Min(.80f, bounds.yMax));
                    bounds.xMax = Mathf.Clamp(bounds.xMax + delta.x, bounds.xMin + minWidth, 1f);
                    bounds.yMin = Mathf.Clamp(bounds.yMin + delta.y, 0f, bounds.yMax - minHeight);
                }
                else
                {
                    bounds.position = new Vector2(
                        Mathf.Clamp(bounds.xMin + delta.x, 0f, Mathf.Max(0f, 1f - bounds.width)),
                        Mathf.Clamp(bounds.yMin + delta.y, 0f, Mathf.Max(0f, 1f - bounds.height)));
                }

                if (_botMode) _botWindowBounds = bounds;
                else _previewWindowBounds = bounds;
                ApplyWindowBounds();
            });
            trigger.triggers.Add(drag);
        }

        internal static void ApplyBotOpacity()
        {
            if (s_Instance != null) s_Instance.ApplyBotViewingLayout();
        }

        private static int GetBotOpacityPercent()
        {
            return Mathf.Clamp(Settings.BotPlaybackOpacityPercent?.Value ?? 75, 30, 100);
        }

        private void CycleBotOpacity()
        {
            if (Settings.BotPlaybackOpacityPercent == null) return;
            int current = GetBotOpacityPercent();
            Settings.BotPlaybackOpacityPercent.Value = current <= 55 ? 75 : current <= 75 ? 95 : 55;
        }

        private void BeginRaidObservation()
        {
            if (!_botMode || _observingRaid || !IsDebugVisible) return;
            _observingRaid = true;
            _previousBotHint = _hint.text;
            _observationShortcutEnabled = SubtitleInterfaceCursor.AltShortcutEnabled;
            ShowObservationHint();
            ApplyBotViewingLayout();
        }

        private void ShowObservationHint()
        {
            string hotkey = Settings.DebugPanelHotkey?.Value.ToString() ?? "F8";
            _hint.text = _observationShortcutEnabled
                ? I18n.Format("Debug.Bot.ObservationHint", "按住 Alt 临时使用鼠标。按 {0} 返回点击模式。", hotkey)
                : I18n.Format("Debug.Bot.ObservationHintWithoutAlt", "按 {0} 返回点击模式。", hotkey);
        }

        private void SetObservationPointer(bool shortcutEnabled, bool held)
        {
            bool shortcutChanged = _observationShortcutEnabled != shortcutEnabled;
            _observationShortcutEnabled = shortcutEnabled;
            if (_observingAltHeld == held)
            {
                if (shortcutChanged && !held) ShowObservationHint();
                return;
            }
            _observingAltHeld = held;
            if (held)
            {
                _hint.text = _previousBotHint;
            }
            else
            {
                _previousBotHint = _hint.text;
                ShowObservationHint();
            }
            ApplyBotViewingLayout();
        }

        private void EndRaidObservation()
        {
            _observingRaid = false;
            if (!_observingAltHeld) _hint.text = _previousBotHint;
            _observingAltHeld = false;
            _previousBotHint = null;
            ApplyBotViewingLayout();
        }

        private void OnDisable()
        {
            if (_panelBg != null && _panelBg.activeSelf)
                Hide();
        }
    }
}
