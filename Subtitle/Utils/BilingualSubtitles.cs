using System;
using System.Globalization;
using Subtitle.Config;
using SubtitleSystem;

namespace Subtitle.Utils
{
    public enum BilingualMode { Off, English, Russian, EnglishAndRussian }

    internal static class BilingualSubtitles
    {
        internal const string SecondaryStart = "\n<size=82%>";
        internal const float SecondaryScale = .82f;
        private const string SecondaryEnd = "</size>";
        private const string BodyStart = "<volsub-body>";
        internal static string PrimaryLanguage => I18n.CurrentLanguage ?? I18n.DefaultLanguage;
        internal static bool Enabled => Mode(Settings.Channel.Subtitle) != BilingualMode.Off;

        internal static BilingualMode Mode(Settings.Channel channel)
        {
            switch (channel)
            {
                case Settings.Channel.Danmaku: return Settings.BilingualDanmakuMode?.Value ?? BilingualMode.Off;
                case Settings.Channel.World3D: return Settings.BilingualWorld3DMode?.Value ?? BilingualMode.Off;
                default: return Settings.BilingualSubtitleMode?.Value ?? BilingualMode.Off;
            }
        }

        internal static BilingualMode[] Options(string primary)
        {
            if (Is(primary, "en")) return new[] { BilingualMode.Off, BilingualMode.Russian };
            if (Is(primary, "ru")) return new[] { BilingualMode.Off, BilingualMode.English };
            return new[] { BilingualMode.Off, BilingualMode.English, BilingualMode.Russian, BilingualMode.EnglishAndRussian };
        }

        internal static bool ShouldShow(BilingualMode mode, string primary, string original) =>
            !Is(primary, original) &&
            (Is(original, "en") && (mode == BilingualMode.English || mode == BilingualMode.EnglishAndRussian) ||
             Is(original, "ru") && (mode == BilingualMode.Russian || mode == BilingualMode.EnglishAndRussian));

        internal static bool Allows(string original) =>
            ShouldShow(Mode(Settings.Channel.Subtitle), PrimaryLanguage, original);

        internal static string VoiceOriginal(string voice, string trigger, string netId,
            Settings.Channel channel = Settings.Channel.Subtitle) =>
            new OriginalLookup().Read(voice, trigger, netId, channel);

        // Per event only. Channel permissions are checked even after another
        // channel has obtained the original recording's text.
        internal struct OriginalLookup
        {
            private bool _identified, _read;
            private string _language, _voice, _text;

            internal string Read(string voice, string trigger, string netId, Settings.Channel channel)
            {
                var mode = Mode(channel);
                if (mode == BilingualMode.Off || string.IsNullOrWhiteSpace(netId) || Is(netId, "General")) return null;
                if (!_identified)
                {
                    _voice = VoiceLanguages.NormalizeVoiceKey(voice);
                    if (_voice != null) _language = VoiceLanguages.ForVoice(_voice);
                    _identified = true;
                }
                if (_voice == null || !ShouldShow(mode, PrimaryLanguage, _language)) return null;
                string name = channel == Settings.Channel.Danmaku ? "Danmaku" :
                    channel == Settings.Channel.World3D ? "World3D" : "Subtitle";
                PhraseFilterManager.GetAllowFlags(name, _voice, trigger, netId, out bool exact, out _);
                if (!exact) return null;
                if (!_read)
                {
                    var text = PhraseSubtitle.GetEditorText(_language, _voice, trigger, netId, playback: true);
                    string line = text.Edited ?? (text.Original != null && text.Original.Count > 0 ? text.Original[0] : null);
                    _text = FilterOriginal(line, _language);
                    _read = true;
                }
                return _text;
            }
        }

        internal static string FilterOriginal(string text, string language) => string.IsNullOrWhiteSpace(text) ? null :
            StreamerFilter.Apply(PhraseSubtitle.SafeCustomDialogue(text.Trim()), language);

        internal static string Append(string primary, string original, string speakerPrefix = null)
        {
            if (string.IsNullOrWhiteSpace(primary) || string.IsNullOrWhiteSpace(original) ||
                Is(primary.Trim(), original.Trim())) return primary;
            if (!string.IsNullOrEmpty(speakerPrefix) && primary.StartsWith(speakerPrefix, StringComparison.Ordinal))
                primary = primary.Insert(speakerPrefix.Length, BodyStart);
            return primary + SecondaryStart + original + SecondaryEnd;
        }

        internal static bool HasSecondary(string text) =>
            !string.IsNullOrEmpty(text) && text.IndexOf(SecondaryStart, StringComparison.Ordinal) >= 0;

        internal static bool TrySplit(string text, out string primary, out string original, out string prefix)
        {
            primary = text;
            original = prefix = string.Empty;
            int second = text?.IndexOf(SecondaryStart, StringComparison.Ordinal) ?? -1;
            if (second < 0 || !text.EndsWith(SecondaryEnd, StringComparison.Ordinal)) return false;
            int start = second + SecondaryStart.Length;
            original = text.Substring(start, text.Length - start - SecondaryEnd.Length);
            primary = text.Substring(0, second);
            int body = primary.IndexOf(BodyStart, StringComparison.Ordinal);
            if (body >= 0)
            {
                prefix = primary.Substring(0, body);
                primary = primary.Remove(body, BodyStart.Length);
            }
            return true;
        }

        internal static string AlignForTmp(string text, Func<string, float> measure, float maxIndent)
        {
            if (!TrySplit(text, out string primary, out string original, out string prefix)) return text;
            float indent = prefix.Length == 0 ? 0f : measure(prefix);
            if (indent > maxIndent)
            {
                primary = primary.Insert(prefix.Length, "\n");
                indent = 0f;
            }
            string offset = indent > 0f ? "<indent=" + indent.ToString("0.###", CultureInfo.InvariantCulture) + ">" : "";
            return "<align=left>" + primary + "\n" + offset + "<size=82%>" + original + SecondaryEnd +
                (offset.Length > 0 ? "</indent>" : "") + "</align>";
        }

        private static bool Is(string value, string other) => string.Equals(value, other, StringComparison.OrdinalIgnoreCase);
    }
}
