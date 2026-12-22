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
        // Store both measurements made while wrapping a row, with a bounded
        // FIFO of distinct strings. Never evict every other line on overflow.
        private struct Entry
        {
            internal int Font;
            internal FontStyles Style;
            internal bool Wrap, Rich, Fragment;
            internal float Size, Width, LineSpacing, CharacterSpacing, WordSpacing;
            internal Vector2 Bounds;
            internal float OtherWidth;
            internal Vector2 OtherBounds;

            internal bool Matches(TextMeshProUGUI text, int font) =>
                Font == font && Size == text.fontSize && Style == text.fontStyle &&
                Wrap == text.enableWordWrapping && Rich == text.richText &&
                LineSpacing == text.lineSpacing && CharacterSpacing == text.characterSpacing &&
                WordSpacing == text.wordSpacing;
        }

        private readonly Dictionary<string, Entry> _sizes;
        private readonly string[] _keys;
        private int _next;

        internal SubtitleMetrics(int capacity = 128)
        {
            _sizes = new Dictionary<string, Entry>(capacity, StringComparer.Ordinal);
            _keys = new string[capacity];
        }

        internal void Clear()
        {
            _sizes.Clear();
            Array.Clear(_keys, 0, _keys.Length);
            _next = 0;
        }

        internal Vector2 Measure(TextMeshProUGUI text, float width) => Measure(text, text.text, width, false);

        // TMP's string-only overload has its own sizing semantics. Fragments have
        // a separate cache and are never substituted for a whole wrapped line.
        internal Vector2 Fragment(TextMeshProUGUI text, string content) => Measure(text, content, 0f, true);

        private static Vector2 Preferred(TextMeshProUGUI text, string content, float width, bool fragment) =>
            fragment ? text.GetPreferredValues(content) : text.GetPreferredValues(content, width, float.PositiveInfinity);

        // Exercise TMP's color tag parser and the cache's first insert on a
        // hidden row. Never evict real lines or count the sample as playback.
        internal Vector2 PrepareRow(TextMeshProUGUI text)
        {
            if (_sizes.Count != 0 || text == null || text.font == null || !text.richText || text.enableAutoSizing)
                return default;
            try
            {
                return Measure(text, "<color=#FFFFFF>0</color> 1m", 1024f, false, warmup: true);
            }
            finally { Clear(); }
        }

        private Vector2 Measure(TextMeshProUGUI text, string content, float width, bool fragment, bool warmup = false)
        {
            using (warmup ? default : SubtitlePerformance.Measure(PerfPart.MeasureText))
            {
                var font = text.font;
                if (font == null || string.IsNullOrEmpty(content) || content.Length > 1024 || text.enableAutoSizing)
                    return Preferred(text, content, width, fragment);

                int fontId = font.GetInstanceID();
                bool known = _sizes.TryGetValue(content, out var cached);
                bool sameStyle = known && cached.Fragment == fragment && cached.Matches(text, fontId);
                bool hit = sameStyle && (cached.Width == width || cached.OtherWidth == width);
                if (!warmup && SubtitlePerformance.Enabled) SubtitlePerformance.Measurement(hit);
                if (hit) return cached.Width == width ? cached.Bounds : cached.OtherBounds;

                var size = Preferred(text, content, width, fragment);
                if (size.x > 0 && size.y > 0 && !float.IsInfinity(size.x) && !float.IsInfinity(size.y))
                {
                    if (!known)
                    {
                        if (_keys[_next] != null) _sizes.Remove(_keys[_next]);
                        _keys[_next] = content;
                        _next = (_next + 1) % _keys.Length;
                    }
                    _sizes[content] = new Entry {
                        Font = fontId, Width = width, Size = text.fontSize, Style = text.fontStyle,
                        Wrap = text.enableWordWrapping, Rich = text.richText, Fragment = fragment,
                        LineSpacing = text.lineSpacing,
                        CharacterSpacing = text.characterSpacing, WordSpacing = text.wordSpacing, Bounds = size,
                        OtherWidth = sameStyle ? cached.Width : float.NaN, OtherBounds = cached.Bounds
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
