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
        Blur = 3
    }

    public sealed class DialogueEffect
    {
        public DialogueEffectKind Kind { get; }
        public string Match { get; }
        public int Occurrence { get; }

        // An empty match targets the whole line. Occurrence is one-based, or zero for all matches.
        public DialogueEffect(DialogueEffectKind kind, string match = null, int occurrence = 0)
        {
            Kind = kind;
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
        internal int PrefixLength { get; }
        internal DialogueEffectKind[] Glyphs { get; }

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
            var plain = new StringBuilder(rich?.Length ?? 0);
            if (rich == null) return string.Empty;
            for (int i = 0; i < rich.Length; i++)
            {
                int end = RichTagEnd(rich, i);
                if (end >= 0) i = end;
                else plain.Append(rich[i]);
            }
            return plain.ToString();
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

        internal static bool Apply(DialogueEffectKind[] glyphs, string plain, List<int> starts, DialogueEffect effect)
        {
            if (effect == null || effect.Kind < DialogueEffectKind.Shake || effect.Kind > DialogueEffectKind.Blur ||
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
                int at = plain.IndexOf(effect.Match, search, StringComparison.OrdinalIgnoreCase);
                if (at < 0) break;
                search = at + effect.Match.Length;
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

        // Keep the original rich tags and invisible glyph advances so all effect layers wrap together.
        internal static string Paint(string source, SubtitleEffectPlan plan, DialogueEffectKind layer,
            bool shake, bool garble, int seed, bool mergeVisibleLayers = false)
        {
            var output = new StringBuilder(source.Length + 32);
            bool hidden = false;
            int glyph = 0;
            int sourceGlyphCount = VisibleGlyphs(VisibleText(source)).Count;
            for (int i = 0; i < source.Length;)
            {
                int endTag = RichTagEnd(source, i);
                if (endTag >= 0)
                {
                    SetHidden(output, ref hidden, false);
                    output.Append(source, i, endTag - i + 1);
                    i = endTag + 1;
                    continue;
                }

                string element = StringInfo.GetNextTextElement(source, i);
                i += element.Length;
                if (char.IsWhiteSpace(element, 0))
                {
                    output.Append(element);
                    continue;
                }

                int bodyIndex = glyph++ - plan.PrefixLength;
                bool body = bodyIndex >= 0 && bodyIndex < plan.Glyphs.Length &&
                    !(element == "…" && i == source.Length && sourceGlyphCount < plan.PrefixLength + plan.Glyphs.Length);
                DialogueEffectKind effect = body ? plan.Glyphs[bodyIndex] : 0;
                if (effect == DialogueEffectKind.Shake && !shake || effect == DialogueEffectKind.Garble && !garble)
                    effect = 0;
                bool show = effect == layer || (mergeVisibleLayers && effect != DialogueEffectKind.Blur);
                SetHidden(output, ref hidden, !show);
                if (show && effect == DialogueEffectKind.Garble)
                {
                    int ch = element[0];
                    var characters = ch >= 0x2e80 && !char.IsSurrogate(element[0]) ? GarbleCjk : GarbleLatin;
                    int index = (int)((uint)unchecked(seed + glyph * 17) % (uint)characters.Length);
                    output.Append(characters[index]);
                }
                else
                {
                    output.Append(element);
                }
            }
            SetHidden(output, ref hidden, false);
            return output.ToString();
        }

        private static void SetHidden(StringBuilder output, ref bool current, bool hidden)
        {
            if (hidden == current) return;
            output.Append(hidden ? Hidden : EndColor);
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
