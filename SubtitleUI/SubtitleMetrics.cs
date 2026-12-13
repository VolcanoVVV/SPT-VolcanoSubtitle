using System;
using System.Collections.Generic;
using Subtitle.Utils;
using TMPro;
using UnityEngine;

namespace SubtitleSystem
{
    // Each channel owns its cache for the life of the manager. Cache exact rich
    // text, including font aliases and the actual line breaks. Never store TMP objects.
    internal sealed class SubtitleMetrics
    {
        private const int Capacity = 128;
        // Keep the most recent layout per line. Validate all layout inputs on a
        // match without constructing or hashing an eight-field tuple on first use.
        private struct Entry
        {
            internal int Font;
            internal FontStyles Style;
            internal bool Wrap;
            internal float Size, Width, LineSpacing, CharacterSpacing;
            internal Vector2 Bounds;

            internal bool Matches(TextMeshProUGUI text, int font, float width) =>
                Font == font && Width == width && Size == text.fontSize && Style == text.fontStyle &&
                Wrap == text.enableWordWrapping && LineSpacing == text.lineSpacing &&
                CharacterSpacing == text.characterSpacing;
        }

        private readonly Dictionary<string, Entry> _sizes = new Dictionary<string, Entry>(Capacity, StringComparer.Ordinal);

        internal void Clear() => _sizes.Clear();

        internal Vector2 Measure(TextMeshProUGUI text, float width)
        {
            using (SubtitlePerformance.Measure(PerfPart.MeasureText))
            {
                string content = text.text;
                var font = text.font;
                if (font == null || string.IsNullOrEmpty(content) || content.Length > 1024)
                    return text.GetPreferredValues(content, width, float.PositiveInfinity);

                int fontId = font.GetInstanceID();
                bool known = _sizes.TryGetValue(content, out var cached);
                bool hit = known && cached.Matches(text, fontId, width);
                if (SubtitlePerformance.Enabled) SubtitlePerformance.Measurement(hit);
                if (hit) return cached.Bounds;

                var size = text.GetPreferredValues(content, width, float.PositiveInfinity);
                if (size.x > 0 && size.y > 0 && !float.IsInfinity(size.x) && !float.IsInfinity(size.y))
                {
                    if (!known && _sizes.Count >= Capacity) _sizes.Clear();
                    _sizes[content] = new Entry {
                        Font = fontId, Width = width, Size = text.fontSize, Style = text.fontStyle,
                        Wrap = text.enableWordWrapping, LineSpacing = text.lineSpacing,
                        CharacterSpacing = text.characterSpacing, Bounds = size
                    };
                }
                return size;
            }
        }
    }

    // Standalone previews can request synchronous centering. Live rows instead
    // consume TMP's normal pre-render pass after the final wrapping width is known.
    internal sealed class SubtitleRowCenter
    {
        private readonly TextMeshProUGUI _text;
        private readonly Action<float> _setScrollY;
        private float _baseline;
        private bool _pending;

        internal SubtitleRowCenter(TextMeshProUGUI text, Action<float> setScrollY)
        {
            _text = text;
            _setScrollY = setScrollY;
            Action<TMP_TextInfo> callback = OnGeometry;
            text.OnPreRenderText += callback;
        }

        internal void Schedule(bool center, float baseline)
        {
            _pending = center;
            _baseline = baseline;
            if (!center) return;
            // Pooled rows can receive the very same line again with a different shadow.
            _text.havePropertiesChanged = true;
            _text.SetVerticesDirty();
        }

        private void OnGeometry(TMP_TextInfo info)
        {
            if (!_pending || info == null || info.characterCount == 0) return;
            _pending = false;
            var rt = _text.rectTransform;
            float y = _baseline + SubtitleGlyphCentering.ReadOffset(_text);
            _setScrollY(y);
            rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, y);
        }
    }
}
