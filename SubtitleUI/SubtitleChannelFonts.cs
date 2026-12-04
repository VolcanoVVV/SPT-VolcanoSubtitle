using System;
using System.Collections.Generic;
using System.Text;
using Subtitle.Config;
using Subtitle.Utils;
using TMPro;
using UnityEngine;

namespace SubtitleSystem
{
    internal static class SubtitleChannelFonts
    {
        private const string ManagedTag = "<font=\"VOLSUBFONT";
        private const string EndFont = "</font>";
        private static readonly Dictionary<int, (TMP_FontAsset Font, string Tag)> Aliases =
            new Dictionary<int, (TMP_FontAsset, string)>();
        private static uint s_NextAlias;

        internal static void Apply(TextMeshProUGUI text, Settings.Channel channel,
            string chineseFile, string westernFile, FontSpec legacySpec, string content = null)
        {
            if (!text) return;
            var western = SubtitleFontLoader.ResolveChannelFontFile(westernFile) ?? TMP_Settings.defaultFontAsset;
            var chinese = SubtitleFontLoader.ResolveChannelFontFile(chineseFile) ??
                SubtitleFontLoader.ResolveTMPFont(legacySpec);
            if (chinese == null || !chinese.HasCharacter('中', true, true))
                chinese = SubtitleFontLoader.FindChineseGameFont() ?? chinese;
            if (western == null)
                western = chinese;
            if (western != null && text.font != western)
            {
                text.font = western;
                // Bind the new material instance before outline setters can reuse the old one.
                _ = text.fontMaterial;
            }

            string source = StripFontMarkup(content ?? text.text);
            text.text = MixText(source, GetFontTag(chinese, western));
        }

        internal static void SetText(TextMeshProUGUI text, string content, Settings.Channel channel,
            float maxWidth = float.PositiveInfinity)
        {
            var chinese = Settings.GetChannelChineseFont(channel);
            var defaultSpec = Settings.GetLegacyChannelFontSpec(channel);
            var font = SubtitleFontLoader.ResolveChannelFontFile(chinese) ?? SubtitleFontLoader.ResolveTMPFont(defaultSpec);
            if (font == null || !font.HasCharacter('中', true, true))
                font = SubtitleFontLoader.FindChineseGameFont() ?? font;
            text.text = AlignBilingual(text, MixText(StripFontMarkup(content), GetFontTag(font, text.font)), maxWidth);
        }

        internal static string AlignBilingual(TextMeshProUGUI text, string content, float maxWidth)
        {
            if (!BilingualSubtitles.HasSecondary(content) || text.font == null)
                return content;
            return BilingualSubtitles.AlignForTmp(content, prefix => text.GetPreferredValues(prefix).x,
                Mathf.Max(0f, maxWidth - text.fontSize * 2f));
        }

        private static string GetFontTag(TMP_FontAsset font, TMP_FontAsset western)
        {
            if (font == null || font == western || font.material == null) return null;
            int id = font.GetInstanceID();
            if (Aliases.TryGetValue(id, out var alias) && alias.Font == font)
                return alias.Tag;

            string name;
            int key;
            do
            {
                name = "VOLSUBFONT" + ++s_NextAlias;
                key = TMP_TextUtilities.GetSimpleHashCode(name);
            }
            while (MaterialReferenceManager.TryGetFontAsset(key, out _) ||
                MaterialReferenceManager.TryGetMaterial(key, out _));

            // TMP indexes the asset by the current hashes. Use the same dynamic font so
            // inline text and other callers share one set of glyphs and atlas packing state.
            int fontHash = font.hashCode;
            int materialHash = font.materialHashCode;
            try
            {
                font.hashCode = key;
                font.materialHashCode = key;
                MaterialReferenceManager.AddFontAsset(font);
            }
            finally
            {
                font.hashCode = fontHash;
                font.materialHashCode = materialHash;
            }

            string tag = "<font=\"" + name + "\">";
            Aliases[id] = (font, tag);
            return tag;
        }

        internal static string StripFontMarkup(string input)
        {
            if (string.IsNullOrEmpty(input) || input.IndexOf(ManagedTag, StringComparison.Ordinal) < 0)
                return input ?? "";
            var output = new StringBuilder(input.Length);
            for (int i = 0; i < input.Length;)
            {
                int start = input.IndexOf(ManagedTag, i, StringComparison.Ordinal);
                if (start < 0)
                {
                    output.Append(input, i, input.Length - i);
                    break;
                }
                int open = input.IndexOf('>', start + ManagedTag.Length);
                int end = open < 0 ? -1 : input.IndexOf(EndFont, open + 1, StringComparison.Ordinal);
                if (end < 0)
                {
                    output.Append(input, i, input.Length - i);
                    break;
                }
                output.Append(input, i, start - i);
                output.Append(input, open + 1, end - open - 1);
                i = end + EndFont.Length;
            }
            return output.ToString();
        }

        private static string MixText(string content, string fontTag)
        {
            if (string.IsNullOrEmpty(content) || fontTag == null) return content;
            var result = new StringBuilder(content.Length + 48);
            bool alternate = false;
            for (int i = 0; i < content.Length;)
            {
                int count = char.IsSurrogatePair(content, i) ? 2 : 1;
                bool useChinese = IsCjk(count == 2 ? char.ConvertToUtf32(content, i) : content[i]);
                if (content[i] == '<')
                {
                    int tagEnd = content.IndexOf('>', i + 1);
                    if (tagEnd >= 0) count = tagEnd - i + 1;
                }
                if (useChinese != alternate)
                {
                    result.Append(useChinese ? fontTag : EndFont);
                    alternate = useChinese;
                }
                result.Append(content, i, count);
                i += count;
            }
            if (alternate) result.Append(EndFont);
            return result.ToString();
        }

        private static bool IsCjk(int codePoint) =>
            (codePoint >= 0x2e80 && codePoint <= 0x30ff) ||
            (codePoint >= 0x3100 && codePoint <= 0x312f) ||
            (codePoint >= 0x31a0 && codePoint <= 0x31bf) ||
            (codePoint >= 0x3400 && codePoint <= 0x9fff) ||
            (codePoint >= 0xf900 && codePoint <= 0xfaff) ||
            (codePoint >= 0xff01 && codePoint <= 0xff60) ||
            (codePoint >= 0x20000 && codePoint <= 0x323af);
    }
}
