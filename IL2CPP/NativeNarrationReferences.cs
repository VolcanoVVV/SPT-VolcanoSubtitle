using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Subtitle
{
    // The cue key links localized strings. It does not identify a speaker on its own.
    internal sealed class NativeNarrationReferences
    {
        private sealed class Cue
        {
            internal bool HasSpeaker;
            internal bool IsLaboratory;
            internal readonly Dictionary<string, string> MarkedRepairs = new Dictionary<string, string>(StringComparer.Ordinal);
            internal readonly Dictionary<string, string> PlainRepairs = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        internal static readonly string[] Locales = { "ch", "en", "ru" };
        private NativeDialogueSpeakers _dialogue;
        private readonly Dictionary<string, Cue> _cues = new Dictionary<string, Cue>(StringComparer.Ordinal);

        internal static NativeNarrationReferences Load(string directory)
        {
            var references = new NativeNarrationReferences();
            foreach (var locale in Locales)
            {
                var subtitles = ReadLocale(Path.Combine(directory, locale + ".json"));
                if (subtitles == null) continue;
                foreach (var entry in subtitles)
                {
                    if (entry.Value.Type != JTokenType.String) continue;
                    string line = ((string)entry.Value).Trim();
                    if (line.Length == 0 || line[0] != '<' || line.IndexOfAny(LineBreaks) >= 0) continue;

                    bool hasSpeaker = NativeNarrationText.TryReadSpeaker(line, out string label, out int prefixLength);
                    string repaired = hasSpeaker ? null : NativeNarrationText.CompleteMarkedSpeaker(line);
                    if (!hasSpeaker && repaired == null) continue;

                    if (!references._cues.TryGetValue(entry.Key, out var cue))
                    {
                        cue = new Cue();
                        references._cues.Add(entry.Key, cue);
                    }

                    if (hasSpeaker)
                    {
                        cue.HasSpeaker = true;
                        cue.IsLaboratory |= NativeNarrationText.IsLaboratorySpeaker(label);
                        string body = line.Substring(prefixLength);
                        cue.PlainRepairs[label + body] = NativeNarrationText.MarkSpeaker(label, body);
                    }
                    else
                    {
                        cue.MarkedRepairs[line] = repaired;
                    }
                }
            }
            references._dialogue = NativeDialogueSpeakers.Load(directory);
            return references;
        }

        private static readonly char[] LineBreaks = { '\r', '\n' };

        internal static JObject ReadLocale(string path)
        {
            try
            {
                using var stream = File.OpenText(path);
                using var reader = new JsonTextReader(stream) { DateParseHandling = DateParseHandling.None };
                return JObject.Load(reader);
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (JsonException) { return null; }
        }

        internal string Complete(string text, string[] keys)
        {
            if (keys.Length == 0) return text;
            var lines = text.Split('\n');
            bool changed = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string repaired = CompleteLine(lines[i].Trim(), keys);
                if (repaired == null) continue;
                lines[i] = repaired;
                changed = true;
            }
            return changed ? string.Join("\n", lines) : text;
        }

        internal NativeCaptionText Annotate(string text, string[] keys, string language, string player, string narrator, string separator)
        {
            if (keys.Length == 1)
            {
                string key = keys[0];
                if (_dialogue.Contains(key) && string.Equals(text, key, StringComparison.Ordinal))
                {
                    text = _dialogue.LocalizedText(key, language);
                    if (text == null) return default;
                }

                string completed = Complete(text, keys);
                if (_dialogue.Contains(key)) return DescribeDialogue(completed, key, language, player, narrator, separator);
                if (_cues.TryGetValue(key, out var cue) && cue.IsLaboratory)
                    return new NativeCaptionText(completed, NativeSpeakerGroup.Laboratory);
                return NativeNarrationText.Describe(completed, narrator, separator, NativeSpeakerGroup.Narrator);
            }

            bool includesDialogue = Array.Exists(keys, _dialogue.Contains);
            if (!includesDialogue)
                return NativeNarrationText.Describe(Complete(text, keys), narrator, separator, NativeSpeakerGroup.Narrator);

            if (_dialogue.MatchKey(text, keys) is string fullKey)
                return DescribeDialogue(Complete(text, keys), fullKey, language, player, narrator, separator);

            // Simultaneous cues share one TMP field. Assign each line only when its key is unambiguous.
            string[] lines = Complete(text, keys).Split('\n');
            var groups = new NativeSpeakerGroup[lines.Length];
            for (int i = 0; i < lines.Length; i++)
            {
                string key = _dialogue.MatchKey(lines[i].Trim(), keys);
                if (key == null) continue;
                var line = DescribeDialogue(lines[i].TrimEnd('\r'), key, language, player, narrator, separator);
                lines[i] = line.Text;
                groups[i] = line.Group;
            }
            return new NativeCaptionText(string.Join("\n", lines), NativeSpeakerGroup.Story, groups);
        }

        internal string TraderIdFor(string text, string[] keys)
        {
            if (_dialogue == null || keys == null || keys.Length == 0) return null;
            if (keys.Length == 1) return _dialogue.TraderIdFor(keys[0]);
            if (_dialogue.MatchKey(text, keys) is string key) return _dialogue.TraderIdFor(key);

            string trader = null;
            foreach (string cueId in keys)
            {
                string candidate = _dialogue.TraderIdFor(cueId);
                if (candidate == null || (trader != null && trader != candidate)) return null;
                trader = candidate;
            }
            return trader;
        }

        private NativeCaptionText DescribeDialogue(string text, string key, string language, string player, string narrator, string separator)
        {
            string name = _dialogue.NameFor(key, language, player, narrator);
            return NativeNarrationText.Describe(text, name, separator, _dialogue.GroupFor(key));
        }

        private string CompleteLine(string line, string[] keys)
        {
            string repaired = null;
            bool matched = false;
            foreach (string key in keys)
            {
                if (!_cues.TryGetValue(key, out var cue)) continue;
                if (keys.Length == 1 && cue.PlainRepairs.TryGetValue(line, out string plain)) return plain;
                if (!cue.MarkedRepairs.TryGetValue(line, out string marked)) continue;
                // More than one active cue can produce the same display string.
                if (matched) return null;
                matched = true;
                if (cue.HasSpeaker) repaired = marked;
            }
            return repaired;
        }
    }
}
