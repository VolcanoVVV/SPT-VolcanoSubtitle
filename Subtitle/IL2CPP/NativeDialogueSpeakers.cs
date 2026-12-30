using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Subtitle
{
    // The stock text-adventure presenter is a virtual NPC with no merchant name.
    internal sealed class NativeDialogueSpeakers
    {
        private const string StoryPresenter = "6864e812f9fe664cb8b8e152";
        private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private readonly Dictionary<string, Dictionary<string, string>> _names = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        private readonly HashSet<string> _ambiguous = new HashSet<string>(StringComparer.Ordinal);

        private readonly HashSet<string> _traders = new HashSet<string>(StringComparer.Ordinal);

        private static JsonElement Property(JsonElement obj, string name) =>
            obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var value) ? value : default;

        private static string Text(JsonElement obj, string name)
        {
            var value = Property(obj, name);
            return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }

        private sealed class Entry
        {
            internal string Speaker;
            internal readonly Dictionary<string, string> Localized = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        internal static NativeDialogueSpeakers Load(string globalDirectory)
        {
            var result = new NativeDialogueSpeakers();
            string path = Path.Combine(globalDirectory, "..", "..", "templates", "dialogue.json");
            using var document = NativeNarrationReferences.ReadObject(path);
            if (document == null) return result;
            var nodes = Property(document.RootElement, "elements");
            if (nodes.ValueKind != JsonValueKind.Array) return result;
            foreach (var node in nodes.EnumerateArray())
            {
                var localization = Property(node, "localization");
                var lines = Property(node, "Lines");
                if (lines.ValueKind != JsonValueKind.Array) continue;
                foreach (var line in lines.EnumerateArray())
                {
                    string trader = Text(line, "TraderId") ?? Text(node, "Trader");
                    string speaker = Text(line, "DialogSide") == "Player" ? "player" : trader;
                    if (speaker == StoryPresenter) speaker = "narrator";
                    if (string.IsNullOrWhiteSpace(speaker)) continue;
                    if (speaker != "player" && speaker != "narrator") result._traders.Add(speaker);
                    var cues = Property(Property(line, "AnimationData"), "subtitles");
                    if (cues.ValueKind != JsonValueKind.Array) continue;
                    foreach (var cue in cues.EnumerateArray())
                    {
                        string key = Text(cue, "id");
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
                        if (localization.ValueKind != JsonValueKind.Object) continue;
                        foreach (var locale in localization.EnumerateObject())
                        {
                            string text = Text(locale.Value, key);
                            if (!string.IsNullOrWhiteSpace(text)) entry.Localized.TryAdd(locale.Name, text.Trim());
                        }
                    }
                }
            }

            return result;
        }

        internal void AddNames(string locale, JsonElement table)
        {
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string trader in _traders)
            {
                string name = Text(table, trader + " Nickname");
                if (!string.IsNullOrWhiteSpace(name)) names[trader] = name.Trim();
            }
            _names[locale] = names;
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
