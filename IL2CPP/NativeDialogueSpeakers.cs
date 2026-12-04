using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;

namespace Subtitle
{
    // The stock text-adventure presenter is a virtual NPC with no merchant name.
    internal sealed class NativeDialogueSpeakers
    {
        private const string StoryPresenter = "6864e812f9fe664cb8b8e152";
        private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private readonly Dictionary<string, Dictionary<string, string>> _names = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        private readonly HashSet<string> _ambiguous = new HashSet<string>(StringComparer.Ordinal);

        private sealed class Entry
        {
            internal string Speaker;
            internal readonly Dictionary<string, string> Localized = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        internal static NativeDialogueSpeakers Load(string globalDirectory)
        {
            var result = new NativeDialogueSpeakers();
            string path = Path.Combine(globalDirectory, "..", "..", "templates", "dialogue.json");
            var nodes = NativeNarrationReferences.ReadLocale(path)?["elements"] as JArray;
            if (nodes == null) return result;
            var traders = new HashSet<string>(StringComparer.Ordinal);
            foreach (JObject node in nodes.Children<JObject>())
            {
                var localization = node["localization"] as JObject;
                if (node["Lines"] is not JArray lines) continue;
                foreach (JObject line in lines.Children<JObject>())
                {
                    string trader = (string)line["TraderId"] ?? (string)node["Trader"];
                    string speaker = (string)line["DialogSide"] == "Player" ? "player" : trader;
                    if (speaker == StoryPresenter) speaker = "narrator";
                    if (string.IsNullOrWhiteSpace(speaker)) continue;
                    if (speaker != "player" && speaker != "narrator") traders.Add(speaker);
                    if ((line["AnimationData"] as JObject)?["subtitles"] is not JArray cues) continue;
                    foreach (JObject cue in cues.Children<JObject>())
                    {
                        string key = (string)cue["id"];
                        if (string.IsNullOrEmpty(key)) continue;
                        if (!result._entries.TryGetValue(key, out var entry))
                        {
                            entry = new Entry { Speaker = speaker };
                            result._entries[key] = entry;
                        }
                        else if (entry.Speaker != speaker)
                        {
                            result._ambiguous.Add(key);
                        }
                        if (localization == null) continue;
                        foreach (var locale in localization.Properties())
                        {
                            if (locale.Value is not JObject table) continue;
                            string text = (string)table[key];
                            if (!string.IsNullOrWhiteSpace(text)) entry.Localized.TryAdd(locale.Name, text.Trim());
                        }
                    }
                }
            }

            foreach (string locale in NativeNarrationReferences.Locales)
            {
                var table = NativeNarrationReferences.ReadLocale(Path.Combine(globalDirectory, locale + ".json"));
                if (table == null) continue;
                var names = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (string trader in traders)
                {
                    string name = (string)table[trader + " Nickname"];
                    if (!string.IsNullOrWhiteSpace(name)) names[trader] = name.Trim();
                }
                result._names[locale] = names;
            }
            return result;
        }

        internal string NameFor(string key, string language, string player, string narrator)
        {
            if (!_entries.TryGetValue(key, out var entry) || _ambiguous.Contains(key)) return null;
            if (entry.Speaker == "player") return player;
            if (entry.Speaker == "narrator") return narrator;
            if (_names.TryGetValue(language, out var names) && names.TryGetValue(entry.Speaker, out var name)) return name;
            return _names.TryGetValue("en", out var en) && en.TryGetValue(entry.Speaker, out var fallback) ? fallback : null;
        }

        internal bool Contains(string key) => _entries.ContainsKey(key);

        internal string TraderIdFor(string key)
        {
            if (!_entries.TryGetValue(key, out var entry) || _ambiguous.Contains(key)) return null;
            if (entry.Speaker.Length != 24) return null;
            foreach (char digit in entry.Speaker)
                if (!Uri.IsHexDigit(digit)) return null;
            return entry.Speaker;
        }

        internal NativeSpeakerGroup GroupFor(string key)
        {
            if (!_entries.TryGetValue(key, out var entry) || _ambiguous.Contains(key)) return NativeSpeakerGroup.Story;
            return entry.Speaker switch
            {
                "player" => NativeSpeakerGroup.Player,
                "narrator" => NativeSpeakerGroup.Narrator,
                _ => NativeSpeakerGroup.Merchant
            };
        }

        internal string LocalizedText(string key, string language) =>
            _entries.TryGetValue(key, out var entry) && entry.Localized.TryGetValue(language, out var text) ? text : null;

        internal string MatchKey(string text, string[] keys)
        {
            string match = null;
            foreach (string key in keys)
            {
                if (!_entries.TryGetValue(key, out var entry) || !entry.Localized.ContainsValue(text)) continue;
                if (match != null) return null;
                match = key;
            }
            return match;
        }
    }
}
