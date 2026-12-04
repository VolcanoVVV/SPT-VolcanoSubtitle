using Subtitle.Config;
using Subtitle.Utils;
using SubtitleSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Subtitle
{
    // The caption sits inside the original label's hierarchy and inherits the game's canvas and visibility.
    internal sealed class NativeCaptionView
    {
        private readonly System.Action _onBoundsChanged;
        private RectTransform _root;
        private TextMeshProUGUI _text;
        private Image _backdrop;
        private CanvasGroup _group;
        private Rect _bounds;
        private float _width;
        private string _content;
        private bool _hasGlyphs;
        private bool _backgroundEnabled;
        private bool _backdropDirty;
        private Vector2 _padding;
#if GAME_IL2CPP
        private Il2CppSystem.Action<TMP_TextInfo> _captureMesh;
#else
        private System.Action<TMP_TextInfo> _captureMesh;

        internal bool HasGlyphs => _hasGlyphs;

        internal void SetVisibleCharacters(int count)
        {
            int limit = count < _text.textInfo.characterCount ? count : int.MaxValue;
            if (_text.maxVisibleCharacters != limit) _text.maxVisibleCharacters = limit;
        }

        internal void Dispose()
        {
            if (_captureMesh != null) Canvas.willRenderCanvases -= FlushBeforeRender;
            if (_text != null) _text.OnPreRenderText -= _captureMesh;
            if (_root != null)
            {
                Hide();
                Object.Destroy(_root.gameObject);
            }
        }
#endif

        internal NativeCaptionView(System.Action onBoundsChanged)
        {
            _onBoundsChanged = onBoundsChanged;
        }

        internal bool Contains(Transform node) => _root != null && node.IsChildOf(_root);

        internal void Invalidate() => _content = null;

        internal void Hide()
        {
            if (_root == null || !_root.gameObject.activeSelf) return;
            _backdropDirty = false;
            _hasGlyphs = false;
            _backdrop.enabled = false;
            _root.gameObject.SetActive(false);
        }

        internal bool Present(TextMeshProUGUI native, RectTransform frame, string content)
        {
            var anchor = native.rectTransform;
            if (_root == null || _root.parent != anchor)
                Create(anchor);

            var canvas = native.canvas.rootCanvas;
#if GAME_IL2CPP
            float canvasWidth = canvas.transform.TryCast<RectTransform>().rect.width;
#else
            float canvasWidth = ((RectTransform)canvas.transform).rect.width;
#endif
            float width = frame != null
                ? Mathf.Abs(anchor.InverseTransformVector(frame.TransformVector(new Vector3(frame.rect.width, 0f, 0f))).x)
                : anchor.rect.width;
            float screenWidth = Mathf.Abs(anchor.InverseTransformVector(canvas.transform.TransformVector(new Vector3(canvasWidth, 0f, 0f))).x);
            width = Mathf.Clamp(width, screenWidth * .35f, screenWidth * .9f);
            if (width <= 0f) return false;

            _root.anchoredPosition = frame != null
                ? (Vector2)anchor.InverseTransformPoint(frame.TransformPoint(frame.rect.center)) - anchor.rect.center
                : Vector2.zero;
            _group.alpha = native.color.a * (SubtitleManager.Instance?.CombatStackOpacity ?? 1f);
#if !GAME_IL2CPP
            if (_text.font == null) _text.font = native.font;
            var screenOffset = new Vector2(Settings.IntegrationOffsetX?.Value ?? 0, Settings.IntegrationOffsetY?.Value ?? 0);
            ApplyScreenOffset(anchor, canvas, screenOffset);
#endif
            bool wasActive = _root.gameObject.activeSelf;
            _root.gameObject.SetActive(true);

            if (!wasActive || content != _content || !Mathf.Approximately(width, _width))
                return Layout(content, width);
            return true;
        }

#if !GAME_IL2CPP
        private void ApplyScreenOffset(RectTransform anchor, Canvas canvas, Vector2 screenOffset)
        {
            bool offset = screenOffset != Vector2.zero;
            _text.maskable = !offset;
            _backdrop.maskable = !offset;
            if (!offset) return;

            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Vector2 center = _root.anchoredPosition + anchor.rect.center;
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(camera, anchor.TransformPoint(center));
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(anchor, screen + screenOffset, camera, out var position))
                _root.anchoredPosition += position - center;
        }
#endif

        private void Create(RectTransform anchor)
        {
#if GAME_IL2CPP
            if (_text != null) _text.remove_OnPreRenderText(_captureMesh);
#else
            if (_text != null) _text.OnPreRenderText -= _captureMesh;
#endif
            if (_root != null)
            {
                Hide();
                Object.Destroy(_root.gameObject);
            }
            _root = MakeChild("VolcanoNativeCaption", anchor, typeof(CanvasGroup), typeof(LayoutElement));
            _root.GetComponent<LayoutElement>().ignoreLayout = true;
            _group = _root.GetComponent<CanvasGroup>();
            _group.blocksRaycasts = false;
            _group.interactable = false;
            _backdrop = MakeChild("Backdrop", _root, typeof(Image)).GetComponent<Image>();
            _backdrop.raycastTarget = false;
            _backdrop.enabled = false;
            _text = MakeChild("Caption", _root, typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            _text.raycastTarget = false;
            if (_captureMesh == null)
            {
                _captureMesh = (System.Action<TMP_TextInfo>)CaptureGlyphBounds;
                // Register after uGUI so its text rebuild can finish before the sibling Image is updated.
                _ = CanvasUpdateRegistry.instance;
                Canvas.willRenderCanvases += FlushBeforeRender;
            }
#if GAME_IL2CPP
            _text.add_OnPreRenderText(_captureMesh);
#else
            _text.OnPreRenderText += _captureMesh;
#endif
            Invalidate();
        }

        private static RectTransform MakeChild(string name, RectTransform parent, params System.Type[] components)
        {
            var types = new System.Type[components.Length + 1];
            types[0] = typeof(RectTransform);
            System.Array.Copy(components, 0, types, 1, components.Length);
            var rect = UnityCompat.CreateGameObject(name, types).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = Vector2.zero;
            return rect;
        }

        private bool Layout(string content, float width)
        {
#if GAME_IL2CPP
            Settings.ApplySubtitleTextOverrides(_text);
#else
            _text.maxVisibleCharacters = int.MaxValue;
            Settings.ApplyIntegrationSubtitleTextOverrides(_text, content);
#endif
            _text.color = Color.white;
            _text.richText = true;
            _text.enableWordWrapping = true;
            _text.alignment = TextAlignmentOptions.Center;
            if (_text.font == null) return false;

#if GAME_IL2CPP
            var spec = Settings.BuildSubtitleBackgroundSpec();
            var padding = spec?.padding;
            float paddingX = padding?.Length >= 2 ? Mathf.Max(5f, (float)padding[0]) : 12f;
            float paddingY = padding?.Length >= 2 ? Mathf.Max(3f, (float)padding[1]) : 6f;
            _backgroundEnabled = spec?.enabled == true;
            _backdrop.color = Settings.SubtitleBgColor?.Value ?? new Color(0f, 0f, 0f, .35f);
#else
            float paddingX = Settings.IntegrationPaddingX?.Value ?? 12f;
            float paddingY = Settings.IntegrationPaddingY?.Value ?? 6f;
            _backgroundEnabled = Settings.IntegrationBackground?.Value == true;
            _backdrop.color = Settings.IntegrationBackgroundColor?.Value ?? new Color(0f, 0f, 0f, .35f);
#endif
            float outlineX = Settings.SubtitleOutlineEnabled?.Value == true ? Mathf.Abs(Settings.SubtitleOutlineDistX?.Value ?? 0f) : 0f;
            float outlineY = Settings.SubtitleOutlineEnabled?.Value == true ? Mathf.Abs(Settings.SubtitleOutlineDistY?.Value ?? 0f) : 0f;
            float shadowX = Settings.SubtitleShadowEnabled?.Value == true ? Mathf.Abs(Settings.SubtitleShadowDistX?.Value ?? 0f) : 0f;
            float shadowY = Settings.SubtitleShadowEnabled?.Value == true ? Mathf.Abs(Settings.SubtitleShadowDistY?.Value ?? 0f) : 0f;
            float edge = Mathf.Max(2f, _text.fontSize * .05f);
            _padding = new Vector2(
                paddingX + edge + Mathf.Max(outlineX, shadowX),
                paddingY + edge + Mathf.Max(outlineY, shadowY));
            float maxWidth = Mathf.Max(60f, width - _padding.x * 2f);
#if GAME_IL2CPP
            SubtitleChannelFonts.SetText(_text, content, Settings.Channel.Subtitle, maxWidth);
#else
            _text.text = SubtitleChannelFonts.AlignBilingual(_text, _text.text, maxWidth);
#endif
            float wrap = Mathf.Clamp(_text.GetPreferredValues(_text.text).x + 6f, 1f, maxWidth);
            float height = _text.GetPreferredValues(_text.text, wrap, float.PositiveInfinity).y;
            _text.rectTransform.sizeDelta = new Vector2(wrap, Mathf.Max(1f, height));
            _content = content;
            _width = width;
            _hasGlyphs = false;
            _bounds = default;
            _backdropDirty = true;
            _text.ForceMeshUpdate(true, true);
            ApplyBackdrop();
            return true;
        }

        private void CaptureGlyphBounds(TMP_TextInfo info)
        {
            if (_root == null || !_root.gameObject.activeInHierarchy) return;
#if !GAME_IL2CPP
            // Keep the full line's background and wrapping while TMP reveals its characters.
            if (_text.maxVisibleCharacters < info.characterCount) return;
#endif
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (int i = 0; i < info.characterCount; i++)
            {
                var glyph = info.characterInfo[i];
                if (!glyph.isVisible) continue;
                min = Vector2.Min(min, Vector2.Min(Vector2.Min(glyph.bottomLeft, glyph.bottomRight), Vector2.Min(glyph.topLeft, glyph.topRight)));
                max = Vector2.Max(max, Vector2.Max(Vector2.Max(glyph.bottomLeft, glyph.bottomRight), Vector2.Max(glyph.topLeft, glyph.topRight)));
            }

            bool hasGlyphs = !float.IsInfinity(min.x);
            Rect bounds = hasGlyphs
                ? Rect.MinMaxRect(min.x - _padding.x, min.y - _padding.y, max.x + _padding.x, max.y + _padding.y)
                : default;
            if (_hasGlyphs == hasGlyphs && _bounds == bounds) return;
            _hasGlyphs = hasGlyphs;
            _bounds = bounds;
            _backdropDirty = true;
        }

        private void ApplyBackdrop()
        {
            _backdropDirty = false;
            _backdrop.enabled = _hasGlyphs && _backgroundEnabled;
            if (!_backdrop.enabled) return;

            var rect = _backdrop.rectTransform;
            rect.anchoredPosition = _bounds.center;
            rect.sizeDelta = _bounds.size;
            // The Image may already have run its pre-render rebuild this frame.
            _backdrop.Rebuild(CanvasUpdate.PreRender);
        }

        private void FlushBeforeRender()
        {
            if (!_backdropDirty || _root == null || !_root.gameObject.activeInHierarchy) return;
            ApplyBackdrop();
            _onBoundsChanged();
        }

        internal bool TryGetScreenBounds(out float bottom, out float top)
        {
            bottom = top = 0f;
            if (!_hasGlyphs || _root == null || !_root.gameObject.activeInHierarchy) return false;
            var canvas = _text.canvas.rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            bottom = RectTransformUtility.WorldToScreenPoint(camera, _root.TransformPoint(_bounds.min)).y;
            top = RectTransformUtility.WorldToScreenPoint(camera, _root.TransformPoint(_bounds.max)).y;
            return top > bottom;
        }
    }
}
