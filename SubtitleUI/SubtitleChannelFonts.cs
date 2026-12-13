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

        internal static void ResolveFonts(string chineseFile, string westernFile, FontSpec legacySpec,
            out TMP_FontAsset western, out TMP_FontAsset chinese)
        {
            western = SubtitleFontLoader.ResolveChannelFontFile(westernFile) ?? TMP_Settings.defaultFontAsset;
            chinese = SubtitleFontLoader.ResolveChannelFontFile(chineseFile) ??
                SubtitleFontLoader.ResolveTMPFont(legacySpec);
            if (chinese == null || !chinese.HasCharacter('中', true, true))
                chinese = SubtitleFontLoader.FindChineseGameFont() ?? chinese;
            if (western == null)
                western = chinese;
        }

        internal static void Apply(TextMeshProUGUI text, Settings.Channel channel,
            string chineseFile, string westernFile, FontSpec legacySpec, string content = null)
        {
            if (!text) return;
            ResolveFonts(chineseFile, westernFile, legacySpec, out var western, out var chinese);
            if (western != null && text.font != western)
            {
                text.font = western;
                // Bind the new material instance before outline setters can reuse the old one.
                _ = text.fontMaterial;
            }

            string source = StripFontMarkup(content ?? text.text);
            string tag = GetFontTag(chinese, western);
            if (content != null) PrepareGlyphs(source, text.font, tag == null ? text.font : chinese);
            text.text = MixText(source, tag);
        }

        internal static void SetText(TextMeshProUGUI text, string content, Settings.Channel channel,
            float maxWidth = float.PositiveInfinity)
        {
            var chinese = Settings.GetChannelChineseFont(channel);
            var font = SubtitleFontLoader.ResolveChannelFontFile(chinese) ??
                SubtitleFontLoader.ResolveTMPFont(Settings.GetLegacyChannelFontSpec(channel));
            if (font == null || !font.HasCharacter('中', true, true))
                font = SubtitleFontLoader.FindChineseGameFont() ?? font;
            string source = StripFontMarkup(content);
            string tag = GetFontTag(font, text.font);
            PrepareGlyphs(source, text.font, tag == null ? text.font : font);
            text.text = AlignBilingual(text, MixText(source, tag), maxWidth);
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

        // TMP otherwise opens the font face and updates its atlas once per cold glyph
        // during layout. Both menu and dialogue batches run on the UI thread.
        private const int MaxBatch = 48;
        private static bool s_BatchUnavailable;

        internal static void PrepareGlyphs(string source, TMP_FontAsset western, TMP_FontAsset cjk, bool preload = false)
        {
            if (s_BatchUnavailable || string.IsNullOrEmpty(source) || source.Length > 1024 ||
                source.IndexOf("<font=", StringComparison.OrdinalIgnoreCase) >= 0) return;
            using (SubtitlePerformance.Measure(PerfPart.PrepareGlyphs))
            {
                try
                {
                    var latinTarget = DynamicFont(western);
                    var cjkTarget = DynamicFont(cjk);
                    // A static Latin subset may delegate CJK to a dynamic fallback.
                    // Only follow a direct fallback already known to contain 中.
                    if (cjkTarget == null && cjk != null && !cjk.HasCharacter('中', false, false))
                    {
                        var fonts = cjk.fallbackFontAssetTable;
                        for (int i = 0; fonts != null && i < fonts.Count; i++)
                        {
                            var candidate = fonts[i];
                            if (candidate == null || !candidate.HasCharacter('中', false, false)) continue;
                            cjkTarget = DynamicFont(candidate);
                            break;
                        }
                    }
                    // A fixed atlas must keep its remaining slots for real dialogue.
                    if (preload)
                    {
                        latinTarget = PreloadTarget(latinTarget);
                        cjkTarget = PreloadTarget(cjkTarget);
                    }
                    if (latinTarget == null && cjkTarget == null) return;

                    StringBuilder latin = null, east = null;
                    bool shared = latinTarget == cjkTarget;
                    for (int i = 0; i < source.Length; i++)
                    {
                        char ch = source[i];
                        if (ch == '<')
                        {
                            int end = source.IndexOf('>', i + 1);
                            if (end < 0) break;
                            i = end;
                            continue;
                        }
                        if (char.IsSurrogate(ch) || char.IsWhiteSpace(ch) || char.IsControl(ch)) continue;
                        if (!shared && IsCjk(ch))
                        {
                            if (cjkTarget != null && cjkTarget != cjk && cjk.HasCharacter(ch, true, false)) continue;
                            Collect(ref east, cjkTarget, ch);
                        }
                        else Collect(ref latin, latinTarget, ch);
                    }
                    AddMissing(latinTarget, latin, preload);
                    AddMissing(cjkTarget, east, preload);
                }
                catch (Exception ex)
                {
                    // A modded TMP implementation may not expose writable atlases.
                    // Leave all subsequent glyph resolution to TMP.
                    s_BatchUnavailable = true;
                    Subtitle.Plugin.Log?.LogWarning("Subtitle glyph batching disabled: " + ex.Message);
                }
            }
        }

        private static TMP_FontAsset DynamicFont(TMP_FontAsset font) =>
            font != null && font.atlasPopulationMode != AtlasPopulationMode.Static ? font : null;

        // Avoid allocating oversized pages or filling a fixed-size atlas speculatively.
        private static TMP_FontAsset PreloadTarget(TMP_FontAsset font) =>
            font != null && font.isMultiAtlasTexturesEnabled && font.atlasWidth <= 2048 && font.atlasHeight <= 2048
                ? font : null;

        private static void Collect(ref StringBuilder chars, TMP_FontAsset font, char ch)
        {
            if (font == null || chars?.Length >= MaxBatch || font.HasCharacter(ch, false, false)) return;
            if (chars == null) chars = new StringBuilder(MaxBatch);
            for (int i = 0; i < chars.Length; i++)
                if (chars[i] == ch) return;
            chars.Append(ch);
        }

        private static void AddMissing(TMP_FontAsset font, StringBuilder chars, bool preload)
        {
            if (chars == null || (!preload && chars.Length < 2)) return;
            using (SubtitlePerformance.Measure(PerfPart.GlyphBatch))
            {
                bool complete = font.TryAddCharacters(chars.ToString(), TMP_Settings.getFontFeaturesAtRuntime);
                if (!preload) return;
                int added = chars.Length;
                if (!complete)
                    for (int i = 0; i < chars.Length; i++)
                        if (!font.HasCharacter(chars[i], false, false)) added--;
                SubtitlePerformance.NoteMenuGlyphs(added);
            }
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
