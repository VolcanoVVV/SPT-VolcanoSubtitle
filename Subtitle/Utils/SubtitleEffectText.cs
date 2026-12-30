using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Subtitle.Api
{
    public enum DialogueEffectKind
    {
        Shake = 1,
        Garble = 2,
        Blur = 3,
        Style = 4,
        Wave = 5,
        Jitter = 6,
        Pulse = 7,
        Breathe = 8
    }

    public sealed class DialogueEffect
    {
        public DialogueEffectKind Kind { get; }
        public string EffectId { get; }
        public string ParametersJson { get; }
        internal bool IsCustom => EffectId != null;

        public DialogueEffect(string effectId, string parametersJson = "{}", string match = null, int occurrence = 0)
        {
            if (!SubtitleEffects.IsEffectId(effectId)) throw new ArgumentException("Use a namespaced effect ID.", nameof(effectId));
            if (!SubtitleEffects.IsParameterObject(parametersJson)) throw new ArgumentException("Expected a JSON object.", nameof(parametersJson));
            EffectId = effectId;
            ParametersJson = parametersJson;
            Match = match;
            Occurrence = occurrence;
        }

        public string Match { get; internal set; }
        public int Occurrence { get; internal set; }
        internal bool Continuous, Bold, Italic;
        internal int Amount, Rate, Tint;

        // Slow cycles use tenths of a hertz so the editor can offer sub-Hz animation.
        internal bool SlowCycle => Kind == DialogueEffectKind.Wave || Kind == DialogueEffectKind.Pulse || Kind == DialogueEffectKind.Breathe;
        internal float Frequency => SlowCycle ? Rate * .1f : Rate;
        internal int MaxRate => Kind == DialogueEffectKind.Jitter ? 24 : SlowCycle ? 30 : 40;
        internal int MaxAmount => Kind == DialogueEffectKind.Garble ? 100 : Kind == DialogueEffectKind.Pulse ? 35 :
            Kind == DialogueEffectKind.Breathe ? 85 : 10;

        internal DialogueEffect Copy() => (DialogueEffect)MemberwiseClone();

        internal bool SameAs(DialogueEffect other) => other != null && Kind == other.Kind &&
            string.Equals(EffectId, other.EffectId, StringComparison.OrdinalIgnoreCase) &&
            ParametersJson == other.ParametersJson &&
            (Match ?? "") == (other.Match ?? "") && Occurrence == other.Occurrence &&
            Continuous == other.Continuous && Amount == other.Amount && Rate == other.Rate &&
            Bold == other.Bold && Italic == other.Italic && Tint == other.Tint;

        // An empty match targets the whole line. Occurrence is one-based, or zero for all matches.
        public DialogueEffect(DialogueEffectKind kind, string match = null, int occurrence = 0)
        {
            Amount = kind == DialogueEffectKind.Garble ? 100 : kind == DialogueEffectKind.Blur ? 6 : 3;
            Rate = kind == DialogueEffectKind.Garble ? 20 : 15;
            Kind = kind;
            switch (kind)
            {
                case DialogueEffectKind.Wave: Amount = 4; Rate = 8; break;
                case DialogueEffectKind.Jitter: Amount = 2; Rate = 12; break;
                case DialogueEffectKind.Pulse: Amount = 16; Rate = 12; break;
                case DialogueEffectKind.Breathe: Amount = 50; Rate = 6; break;
            }
            Match = match;
            Occurrence = occurrence;
        }
    }
}

namespace Subtitle.Utils
{
    using Api;

    internal sealed class SubtitleEffectPlan
    {
        internal int PrefixLength { get; private set; }

        // Finished plans share the same body masks across channels. Only the speaker label differs.
        internal SubtitleEffectPlan WithPrefix(string prefix)
        {
            int length = SubtitleEffectText.VisibleGlyphCount(prefix);
            if (PrefixLength == length) return this;
            var copy = (SubtitleEffectPlan)MemberwiseClone();
            copy.PrefixLength = length;
            return copy;
        }
        internal DialogueEffectKind[] Glyphs { get; }

        internal const DialogueEffectKind MovingBlur = (DialogueEffectKind)(-1);
        internal static SubtitleEffectPlan Demo(DialogueEffectKind kind, string body, string prefix)
        {
            var plain = SubtitleEffectText.VisibleText(body);
            var starts = SubtitleEffectText.VisibleGlyphs(plain);
            if (starts.Count == 0) return null;
            var plan = new SubtitleEffectPlan(0, new DialogueEffectKind[starts.Count]);
            var effect = new DialogueEffect(kind) { Continuous = true };
            if (kind == DialogueEffectKind.Style) { effect.Bold = true; effect.Tint = 1; }
            return plan.Add(plain, starts, effect) ? plan.WithPrefix(prefix) : null;
        }

        internal DialogueEffectKind TestKind { get; private set; }
        private SubtitleEffectPlan _extraMotion;

        internal static SubtitleEffectPlan TestLayer(SubtitleEffectPlan source, int length, int prefix, DialogueEffectKind kind)
        {
            var glyphs = source == null ? new DialogueEffectKind[length] : (DialogueEffectKind[])source.Glyphs.Clone();
            var plan = new SubtitleEffectPlan(prefix, glyphs) { TestKind = kind };
            if (source != null)
            {
                Array.Copy(source.Layers, plan.Layers, source.Layers.Length);
                Array.Copy(source._masks, plan._masks, source._masks.Length);
                plan._custom = source._custom;
                plan.PlainText = source.PlainText;
                plan.Overlap = source.Overlap;
                if (source.Layers[(int)kind] != null)
                {
                    // Keep the original target mask and parameters, even for the same kind.
                    plan.HasVertexEffects = true;
                    plan._extraMotion = TestLayer(null, length, 0, kind);
                    return plan;
                }
            }
            var mask = source == null ? glyphs : new DialogueEffectKind[length];
            for (int i = 0; i < mask.Length; i++) mask[i] = kind;
            plan.Layers[(int)kind] = new DialogueEffect(kind) { Continuous = true };
            plan._masks[(int)kind] = mask;
            plan.HasVertexEffects = kind >= DialogueEffectKind.Wave || source?.HasVertexEffects == true;
            return plan;
        }

        internal const int LayerCount = (int)DialogueEffectKind.Breathe;
        internal bool HasVertexEffects { get; private set; }
        internal string PlainText { get; private set; }
        private List<(DialogueEffect Effect, DialogueEffectKind[] Mask)> _custom;
        internal IReadOnlyList<(DialogueEffect Effect, DialogueEffectKind[] Mask)> Custom => _custom;
        internal readonly DialogueEffect[] Layers = new DialogueEffect[LayerCount + 1];
        private readonly DialogueEffectKind[][] _masks = new DialogueEffectKind[LayerCount + 1][];
        internal DialogueEffect Shake => Layers[(int)DialogueEffectKind.Shake];
        internal DialogueEffect Noise => Layers[(int)DialogueEffectKind.Garble];
        internal DialogueEffect Blur => Layers[(int)DialogueEffectKind.Blur];
        internal DialogueEffect Style => Layers[(int)DialogueEffectKind.Style];
        internal bool Overlap { get; private set; }
        internal bool NeedsLayer(DialogueEffectKind kind, bool moving = false)
        {
            for (int i = 0; i < Glyphs.Length; i++)
            {
                if (Glyphs[i] != kind && !Has(i, kind)) continue;
                if (kind == DialogueEffectKind.Garble && Has(i, kind)) continue;
                if (kind == DialogueEffectKind.Blur && moving && Has(i, DialogueEffectKind.Shake)) continue;
                return true;
            }
            return false;
        }
        internal bool Has(int i, DialogueEffectKind kind) => _masks[(int)kind]?[i] == kind;

        internal bool Add(string plain, List<int> starts, DialogueEffect effect)
        {
            var mask = new DialogueEffectKind[Glyphs.Length];
            if (effect.IsCustom)
            {
                // Keep target masks independent of the built-in paint layers.
                if (!SubtitleEffectText.Apply(mask, plain, starts, new DialogueEffect(DialogueEffectKind.Shake, effect.Match, effect.Occurrence)))
                    return false;
                PlainText = plain;
                if (_custom == null) _custom = new List<(DialogueEffect, DialogueEffectKind[])>();
                int previous = _custom.FindIndex(item => string.Equals(item.Effect.EffectId, effect.EffectId, StringComparison.OrdinalIgnoreCase));
                if (previous >= 0) _custom[previous] = (effect, mask);
                else _custom.Add((effect, mask));
                return true;
            }
            if (!SubtitleEffectText.Apply(mask, plain, starts, effect)) return false;
            int slot = (int)effect.Kind;
            Layers[slot] = effect;
            HasVertexEffects |= effect.Kind >= DialogueEffectKind.Wave;
            _masks[slot] = mask;
            for (int i = 0; i < mask.Length; i++)
            {
                if (mask[i] == 0) continue;
                // A style or a signal edit must not replace an existing motion layer.
                if (Glyphs[i] == 0 || effect.Kind == DialogueEffectKind.Shake || effect.Kind == DialogueEffectKind.Blur)
                    Glyphs[i] = effect.Kind;
                if (Has(i, DialogueEffectKind.Shake) && Has(i, DialogueEffectKind.Blur)) Overlap = true;
            }
            return true;
        }

        // Compute once per visible character, then transform its four vertices around their center.
        internal void Animate(int at, float seconds, out float dx, out float dy, out float scale, out float opacity)
        {
            dx = dy = 0f;
            scale = opacity = 1f;
            if (at < 0 || at >= Glyphs.Length || !HasVertexEffects) return;
            const double turn = Math.PI * 2;
            if (Has(at, DialogueEffectKind.Wave))
            {
                var wave = Layers[(int)DialogueEffectKind.Wave];
                dy = wave.Amount * (float)Math.Sin(seconds * wave.Frequency * turn - at * .78);
            }
            if (Has(at, DialogueEffectKind.Jitter))
            {
                var jitter = Layers[(int)DialogueEffectKind.Jitter];
                double phase = seconds * jitter.Frequency;
                uint seed = unchecked((uint)(at * 7919 + 97));
                dx = jitter.Amount * SubtitleStatusAnimation.GhostNoise(phase, seed);
                dy += jitter.Amount * SubtitleStatusAnimation.GhostNoise(phase, seed + 23);
            }
            if (Has(at, DialogueEffectKind.Pulse))
            {
                var pulse = Layers[(int)DialogueEffectKind.Pulse];
                scale += pulse.Amount * .005f * (1f - (float)Math.Cos(seconds * pulse.Frequency * turn));
            }
            if (Has(at, DialogueEffectKind.Breathe))
            {
                var breath = Layers[(int)DialogueEffectKind.Breathe];
                opacity -= breath.Amount * .005f * (1f - (float)Math.Cos(seconds * breath.Frequency * turn));
            }
            if (_extraMotion != null)
            {
                _extraMotion.Animate(at, seconds, out float x, out float y, out float zoom, out float alpha);
                dx += x;
                dy += y;
                scale *= zoom;
                opacity *= alpha;
            }
        }

        internal SubtitleEffectPlan(int prefixLength, DialogueEffectKind[] glyphs)
        {
            PrefixLength = prefixLength;
            Glyphs = glyphs;
        }
    }

    internal static class SubtitleEffectText
    {
        private const string Hidden = "<color=#00000000>";
        private const string EndColor = "</color>";
        private static readonly char[] GarbleLatin = { '#', '%', '&', '?', '*' };
        private static readonly char[] GarbleCjk = { '乂', '卌', '彡', '丂', '丩' };

        internal static string VisibleText(string rich)
        {
            if (string.IsNullOrEmpty(rich)) return string.Empty;
            if (rich.IndexOf('<') < 0) return rich;
            var plain = new StringBuilder(rich.Length);
            for (int i = 0; i < rich.Length; i++)
            {
                int end = RichTagEnd(rich, i);
                if (end >= 0) i = end;
                else plain.Append(rich[i]);
            }
            return plain.ToString();
        }

        // Count speaker prefixes without allocating an index list. Non-ASCII
        // text follows exactly the same grapheme rules as the effect masks.
        internal static int VisibleGlyphCount(string rich)
        {
            if (string.IsNullOrEmpty(rich)) return 0;
            string plain = VisibleText(rich);
            int count = 0;
            for (int i = 0; i < plain.Length; i++)
            {
                if (plain[i] > 127)
                {
                    count = 0;
                    var elements = StringInfo.GetTextElementEnumerator(plain);
                    while (elements.MoveNext())
                        if (!char.IsWhiteSpace(plain, elements.ElementIndex)) count++;
                    return count;
                }
                if (!char.IsWhiteSpace(plain[i])) count++;
            }
            return count;
        }

        internal static List<int> VisibleGlyphs(string plain)
        {
            var indices = new List<int>();
            var elements = StringInfo.GetTextElementEnumerator(plain);
            while (elements.MoveNext())
            {
                if (!char.IsWhiteSpace(plain, elements.ElementIndex))
                    indices.Add(elements.ElementIndex);
            }
            return indices;
        }

        // Use the same non-overlapping, case-insensitive matches in the editor and the renderer.
        private static int NextMatch(string plain, string match, ref int search)
        {
            int at = plain.IndexOf(match, search, StringComparison.OrdinalIgnoreCase);
            if (at >= 0) search = at + match.Length;
            return at;
        }

        internal static int CountMatches(string plain, string match, int selectionStart, out int selected)
        {
            selected = 0;
            if (string.IsNullOrWhiteSpace(match)) return 0;
            int count = 0, search = 0;
            while (search < plain.Length)
            {
                int at = NextMatch(plain, match, ref search);
                if (at < 0) break;
                count++;
                if (at == selectionStart) selected = count;
            }
            return count;
        }

        internal static bool Apply(DialogueEffectKind[] glyphs, string plain, List<int> starts, DialogueEffect effect)
        {
            if (effect == null || effect.Kind < DialogueEffectKind.Shake || effect.Kind > DialogueEffectKind.Breathe ||
                effect.Occurrence < 0)
                return false;
            if (string.IsNullOrEmpty(effect.Match))
            {
                for (int i = 0; i < glyphs.Length; i++) glyphs[i] = effect.Kind;
                return glyphs.Length > 0;
            }

            int search = 0;
            int occurrence = 0;
            bool painted = false;
            while (search < plain.Length)
            {
                int at = NextMatch(plain, effect.Match, ref search);
                if (at < 0) break;
                occurrence++;
                if (effect.Occurrence > 0 && occurrence != effect.Occurrence) continue;

                for (int i = 0; i < starts.Count; i++)
                {
                    if (starts[i] < at || starts[i] >= search) continue;
                    glyphs[i] = effect.Kind;
                    painted = true;
                }
                if (effect.Occurrence > 0) break;
            }
            return painted;
        }

        internal static string RewriteGlyphs(string source, SubtitleEffectPlan plan, Func<int, string, string> rewrite)
        {
            var output = new StringBuilder(source.Length);
            int index = -plan.PrefixLength;
            for (int i = 0; i < source.Length;)
            {
                int end = RichTagEnd(source, i);
                if (end >= 0)
                {
                    output.Append(source, i, end - i + 1);
                    i = end + 1;
                    continue;
                }
                string element = StringInfo.GetNextTextElement(source, i);
                i += element.Length;
                if (char.IsWhiteSpace(element, 0))
                {
                    output.Append(element);
                    continue;
                }

                int at = index++;
                if (at >= 0 && at < plan.Glyphs.Length &&
                    !(element == "…" && i == source.Length && at + 1 < plan.Glyphs.Length))
                {
                    string replacement = rewrite(at, element);
                    if (!string.IsNullOrEmpty(replacement) && replacement.Length <= 16 &&
                        replacement.IndexOfAny(GlyphMarkupCharacters) < 0 &&
                        StringInfo.ParseCombiningCharacters(replacement).Length == 1 &&
                        !char.IsWhiteSpace(replacement, 0))
                        element = replacement;
                }
                output.Append(element);
            }
            return output.ToString();
        }

        private static readonly char[] GlyphMarkupCharacters = { '<', '>', '\r', '\n', '\0' };

        internal static readonly string[] Tints = { "", "#E7C47D", "#F38778", "#98D6BD", "#91C4F5", "#C4A5EA" };

        // Decorate the shared source once so that all motion and blur passes have identical advances.
        internal static string Decorate(string source, SubtitleEffectPlan plan, int frame, int seed)
        {
            var style = plan.Style;
            if (style == null && (plan.Noise == null || frame < 0)) return source;
            string open = "", close = "";
            if (style != null)
            {
                if (style.Bold) { open += "<b>"; close = "</b>" + close; }
                if (style.Italic) { open += "<i>"; close = "</i>" + close; }
                if (style.Tint > 0) { open += "<color=" + Tints[style.Tint] + ">"; close = "</color>" + close; }
            }
            var output = new StringBuilder(source.Length + 32);
            int glyph = -plan.PrefixLength;
            bool styled = false;
            for (int i = 0; i < source.Length;)
            {
                int end = RichTagEnd(source, i);
                if (end >= 0)
                {
                    if (styled) { output.Append(close); styled = false; }
                    output.Append(source, i, end - i + 1);
                    i = end + 1;
                    continue;
                }
                string element = StringInfo.GetNextTextElement(source, i);
                i += element.Length;
                if (char.IsWhiteSpace(element, 0)) { output.Append(element); continue; }
                int at = glyph++;
                bool body = at >= 0 && at < plan.Glyphs.Length &&
                    !(element == "…" && i == source.Length && at + 1 < plan.Glyphs.Length);
                bool next = body && plan.Has(at, DialogueEffectKind.Style);
                if (next != styled) { output.Append(next ? open : close); styled = next; }
                if (body && frame >= 0 && plan.Has(at, DialogueEffectKind.Garble))
                {
                    uint hash = unchecked((uint)(seed + at * 73856093 + frame * 19349663));
                    hash = unchecked((hash ^ (hash >> 16)) * 0x7feb352du);
                    hash ^= hash >> 15;
                    if (hash % 100 < plan.Noise.Amount)
                    {
                        var symbols = element[0] >= 0x2e80 && !char.IsSurrogate(element[0]) ? GarbleCjk : GarbleLatin;
                        output.Append(symbols[(hash / 100) % (uint)symbols.Length]);
                        continue;
                    }
                }
                output.Append(element);
            }
            if (styled) output.Append(close);
            return output.ToString();
        }

        // In the idle editor preview, tint the same glyphs the base layer hides during playback.
        internal static string HighlightTargets(string source, SubtitleEffectPlan plan) =>
            Paint(source, plan, 0, true, true, 0, mask: "<color=#E7C47D>");

        private static bool _maskReady;
        internal static void PrepareMask()
        {
            if (_maskReady) return;
            const string digits = "0m";
            // No rule lookup, RNG, extensions or live TMP geometry.
            var plan = new SubtitleEffectPlan(0, new[] { DialogueEffectKind.Shake, DialogueEffectKind.Shake });
            Patch.SubtitleTextWarpPatch.PrepareRegistry();
            _ = VisibleGlyphs(digits);
            _ = Paint(digits, plan, 0, true, false, 0);
            _maskReady = true;
        }

        // Keep the original rich tags and invisible glyph advances so all effect layers wrap together.
        internal static string Paint(string source, SubtitleEffectPlan plan, DialogueEffectKind layer,
            bool shake, bool garble, int seed, bool mergeVisibleLayers = false, string mask = Hidden)
        {
            var output = new StringBuilder(source.Length + 32);
            bool hidden = false;
            int glyph = 0;
            for (int i = 0; i < source.Length;)
            {
                int endTag = RichTagEnd(source, i);
                if (endTag >= 0)
                {
                    SetMasked(output, ref hidden, false, mask);
                    output.Append(source, i, endTag - i + 1);
                    i = endTag + 1;
                    continue;
                }

                // ASCII followed by ASCII cannot be part of a combining
                // sequence. Keep StringInfo at every Unicode boundary.
                int start = i;
                char first = source[i];
                bool simple = first >= ' ' && first < 127 && (i + 1 == source.Length || source[i + 1] < 128);
                int length = simple ? 1 : StringInfo.GetNextTextElement(source, i).Length;
                i += length;
                if (char.IsWhiteSpace(first))
                {
                    output.Append(source, start, length);
                    continue;
                }

                int bodyIndex = glyph++ - plan.PrefixLength;
                // Only a final ellipsis can require checking for truncation.
                bool body = bodyIndex >= 0 && bodyIndex < plan.Glyphs.Length &&
                    !(first == '…' && length == 1 && i == source.Length &&
                      VisibleGlyphCount(source) < plan.PrefixLength + plan.Glyphs.Length);
                DialogueEffectKind effect = body ? plan.Glyphs[bodyIndex] : 0;
                if (body && mask == Hidden)
                {
                    if (plan.Has(bodyIndex, DialogueEffectKind.Blur))
                        effect = shake && plan.Has(bodyIndex, DialogueEffectKind.Shake) ? SubtitleEffectPlan.MovingBlur : DialogueEffectKind.Blur;
                    else if (plan.Has(bodyIndex, DialogueEffectKind.Shake)) effect = DialogueEffectKind.Shake;
                    else if (effect >= DialogueEffectKind.Style ||
                        (effect == DialogueEffectKind.Garble && plan.Has(bodyIndex, DialogueEffectKind.Garble))) effect = 0;
                }
                if (effect == DialogueEffectKind.Shake && !shake || effect == DialogueEffectKind.Garble && !garble)
                    effect = 0;
                bool show = effect == layer || (mergeVisibleLayers && effect != DialogueEffectKind.Blur && effect != SubtitleEffectPlan.MovingBlur);
                SetMasked(output, ref hidden, !show, mask);
                if (show && effect == DialogueEffectKind.Garble)
                {
                    var characters = first >= 0x2e80 && !char.IsSurrogate(first) ? GarbleCjk : GarbleLatin;
                    int index = (int)((uint)unchecked(seed + glyph * 17) % (uint)characters.Length);
                    output.Append(characters[index]);
                }
                else
                {
                    output.Append(source, start, length);
                }
            }
            SetMasked(output, ref hidden, false, mask);
            return output.ToString();
        }

        private static void SetMasked(StringBuilder output, ref bool current, bool hidden, string mask)
        {
            if (hidden == current) return;
            output.Append(hidden ? mask : EndColor);
            current = hidden;
        }

        private static int RichTagEnd(string text, int start)
        {
            if (text[start] != '<') return -1;
            int end = text.IndexOf('>', start + 1);
            if (end < 0) return -1;
            int nameStart = start + 1;
            if (nameStart < end && text[nameStart] == '/') nameStart++;
            int nameEnd = nameStart;
            while (nameEnd < end && char.IsLetter(text[nameEnd])) nameEnd++;
            switch (text.Substring(nameStart, nameEnd - nameStart).ToLowerInvariant())
            {
                case "b":
                case "i":
                case "u":
                case "s":
                case "mark":
                case "alpha":
                case "color":
                case "size":
                case "material":
                case "font":
                case "quad":
                    return end;
                default:
                    return -1;
            }
        }
    }
}
