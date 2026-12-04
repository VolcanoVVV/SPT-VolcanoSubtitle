using System;
using System.Text;
using System.Text.RegularExpressions;
using Subtitle.Utils;

namespace Subtitle
{
    internal enum NativeSpeakerGroup { Story, Narrator, Merchant, Player, Laboratory }

#if GAME_4_1 && !GAME_IL2CPP
    internal readonly struct NativeCaptionText
    {
        internal readonly string Text;
        internal readonly NativeSpeakerGroup Group;
        internal readonly NativeSpeakerGroup[] LineGroups;

        internal NativeCaptionText(string text, NativeSpeakerGroup group, NativeSpeakerGroup[] lineGroups = null)
        {
            Text = text;
            Group = group;
            LineGroups = lineGroups;
        }
    }
#else
    internal readonly record struct NativeCaptionText(string Text, NativeSpeakerGroup Group, NativeSpeakerGroup[] LineGroups = null);
#endif

    internal static class NativeNarrationText
    {
        private const string MarkedName =
            @"^[ \t]*(?:<(?:b|i|color\s*=\s*[^>\r\n]+|#[0-9a-f]{3,8})>[ \t]*)+(?<name>[^<>:：\r\n]{1,40}?)[ \t]*";
        private const string ClosingTags = @"(?:</(?:b|i|color)>)+";
        private static readonly Regex Colors = new Regex(
            @"<(?:(?:/color|color\s*=\s*[^>]+)|#[0-9a-f]{3,8})>", RegexOptions.IgnoreCase);
        private static readonly Regex TaggedSpeaker = new Regex(
            MarkedName + @"(?:(?<colon>[:：])" + ClosingTags + "|" + ClosingTags + @"[ \t]*(?<colon>[:：]))",
            RegexOptions.IgnoreCase);
        private static readonly Regex MarkedWithoutSeparator = new Regex(MarkedName + ClosingTags, RegexOptions.IgnoreCase);

        internal static string Format(string content, bool showLabel, string labelHex, string bodyHex) =>
            Format(new NativeCaptionText(content, NativeSpeakerGroup.Story), showLabel, _ => labelHex, bodyHex);

        internal static string Format(NativeCaptionText caption, bool showLabel, Func<NativeSpeakerGroup, string> labelColor, string bodyHex)
        {
            string content = caption.Text;
            if (string.IsNullOrWhiteSpace(content)) return content ?? "";
            var text = new StringBuilder(content.Length + 64);
            text.Append("<color=#").Append(bodyHex).Append('>');
            bool hasLine = false;
            var lines = content.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd('\r');
                bool hasSpeaker = TryReadSpeaker(line, out string speaker, out int prefixLength);
                if (hasSpeaker)
                {
                    line = line.Substring(prefixLength);
                    if (!showLabel)
                    {
                        line = line.TrimStart();
                        if (string.IsNullOrWhiteSpace(line)) continue;
                    }
                }

                if (hasLine) text.Append('\n');
                if (showLabel && hasSpeaker)
                {
                    var group = caption.LineGroups != null ? caption.LineGroups[i] : caption.Group;
                    if (group == NativeSpeakerGroup.Story && IsLaboratorySpeaker(speaker)) group = NativeSpeakerGroup.Laboratory;
                    text.Append("<color=#").Append(labelColor(group)).Append('>').Append(speaker).Append("</color>");
                }
                text.Append(StreamerFilter.ApplyToRichText(Colors.Replace(line, "")));
                hasLine = true;
            }
            return text.Append("</color>").ToString();
        }

        internal static string AddOriginal(string formatted, string original)
        {
            if (string.IsNullOrWhiteSpace(formatted) || string.IsNullOrWhiteSpace(original)) return formatted;
            // Format emits a body color around the caption and a nested color around each speaker label.
            string prefix = null;
            int label = formatted.IndexOf('>') + 1;
            if (label > 0 && formatted.IndexOf("<color=#", label, StringComparison.Ordinal) == label)
            {
                int end = formatted.IndexOf("</color>", label, StringComparison.Ordinal);
                int newline = formatted.IndexOf('\n', label);
                if (end >= 0 && (newline < 0 || end < newline))
                {
                    end += "</color>".Length;
                    while (end < formatted.Length && (formatted[end] == ' ' || formatted[end] == '\t')) end++;
                    prefix = formatted.Substring(0, end);
                }
            }
            return BilingualSubtitles.Append(formatted, original, prefix);
        }

        internal static bool IsLaboratorySpeaker(string speaker)
        {
            switch (speaker.TrimEnd(':', '：'))
            {
                case "广播系统":
                case "Announcement System":
                case "Система оповещения":
                    return true;
                default:
                    return false;
            }
        }

        internal static NativeCaptionText Describe(string content, string speaker, string separator, NativeSpeakerGroup group)
        {
            string marked = AddSpeaker(content, speaker, separator);
            if (group == NativeSpeakerGroup.Narrator && ReferenceEquals(marked, content))
                group = NativeSpeakerGroup.Story;
            return new NativeCaptionText(marked, group);
        }

        internal static string AddSpeaker(string content, string speaker, string separator)
        {
            if (string.IsNullOrWhiteSpace(content) || string.IsNullOrWhiteSpace(speaker)) return content;
            foreach (string line in content.Split('\n'))
                if (TryReadSpeaker(line, out _, out _)) return content;
            return MarkSpeaker(speaker + separator.TrimEnd(), separator.EndsWith(" ", StringComparison.Ordinal) ? " " + content : content);
        }

        internal static bool TryReadSpeaker(string line, out string speaker, out int prefixLength)
        {
            var tag = TaggedSpeaker.Match(line);
            if (TryReadName(tag, out string name))
            {
                speaker = name + tag.Groups["colon"].Value;
                prefixLength = tag.Length;
                return true;
            }

            speaker = null;
            prefixLength = 0;
            return false;
        }

        internal static string CompleteMarkedSpeaker(string line)
        {
            var tag = MarkedWithoutSeparator.Match(line);
            if (!TryReadName(tag, out string name)) return null;
            string body = line.Substring(tag.Length).TrimStart();
            if (body.Length == 0) return null;
            return MarkSpeaker(name + ":", " " + body);
        }

        internal static string MarkSpeaker(string label, string body) => "<b>" + label + "</b>" + body;

        private static bool TryReadName(Match tag, out string name)
        {
            name = tag.Groups["name"].Value.Trim();
            if (name.Length == 0 || !char.IsLetter(name[0])) return false;
            foreach (char c in name)
                if (!char.IsLetterOrDigit(c) && " -·.'’()".IndexOf(c) < 0) return false;
            return true;
        }
    }
}
