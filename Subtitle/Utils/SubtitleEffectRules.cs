using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SubtitleSystem;
using Newtonsoft.Json.Linq;
using Subtitle.Api;


namespace Subtitle.Utils
{
    internal static class SubtitleEffectRules
    {
        private sealed class Rule
        {
            internal string Role, Voice, Trigger, NetId, Language, ModId, LineId;
            internal DialogueEffect Effect;
            internal bool UseSource, Editor;
            internal int Order;

            internal bool Matches(string role, string voice, string trigger, string netId, string modId, string lineId, string language)
            {
                return MatchesField(Role, role) && MatchesField(Voice, voice) && MatchesField(Trigger, trigger) &&
                       MatchesField(NetId, netId) && MatchesField(Language, language ?? I18n.CurrentLanguage) &&
                       MatchesField(ModId, modId) && MatchesField(LineId, lineId);
            }

            private static bool MatchesField(string selector, string value)
            {
                return string.IsNullOrEmpty(selector) || string.Equals(selector, value, StringComparison.OrdinalIgnoreCase);
            }
        }

        // Keep wildcard and exact rules in file order without copying wildcard
        // lists into every trigger bucket. A cursor is local to one playback.
        private sealed class RuleIndex
        {
            private readonly Dictionary<string, List<Rule>> _byTrigger =
                new Dictionary<string, List<Rule>>(StringComparer.OrdinalIgnoreCase);
            private readonly List<Rule> _all = new List<Rule>();
            private int _order;

            internal void Add(Rule rule)
            {
                rule.Order = _order++;
                if (string.IsNullOrEmpty(rule.Trigger)) { _all.Add(rule); return; }
                if (!_byTrigger.TryGetValue(rule.Trigger, out var bucket))
                    _byTrigger.Add(rule.Trigger, bucket = new List<Rule>());
                bucket.Add(rule);
            }

            internal Cursor Candidates(string trigger)
            {
                _byTrigger.TryGetValue(trigger ?? string.Empty, out var exact);
                return new Cursor(_all, exact);
            }
        }

        private struct Cursor
        {
            private readonly List<Rule> _all, _exact;
            private int _a, _e;

            internal Cursor(List<Rule> all, List<Rule> exact)
            {
                _all = all;
                _exact = exact;
                _a = _e = 0;
            }

            internal Rule Next()
            {
                bool exact = _exact != null && _e < _exact.Count;
                if (_a < _all.Count && (!exact || _all[_a].Order < _exact[_e].Order)) return _all[_a++];
                return exact ? _exact[_e++] : null;
            }
        }

        private static RuleIndex s_Rules;
        private static JObject s_PlaybackDocument;
        private static JObject PlaybackDocument => s_PlaybackDocument ?? (s_PlaybackDocument = ReadEditor());
        private static Dictionary<SharedLineKey, JObject> s_SharedLines;

        // Playback probes the same selectors for each eligible channel. Keep the four
        // strings separate so a lookup needs neither a params array nor a joined key.
        private readonly struct SharedLineKey : IEquatable<SharedLineKey>
        {
            private static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;
            private readonly string _language, _voice, _trigger, _id;

            internal SharedLineKey(string language, string voice, string trigger, string id)
            {
                _language = language;
                _voice = voice;
                _trigger = trigger;
                _id = id;
            }

            public bool Equals(SharedLineKey other) =>
                Comparer.Equals(_language, other._language) && Comparer.Equals(_voice, other._voice) &&
                Comparer.Equals(_trigger, other._trigger) && Comparer.Equals(_id, other._id);

            public override bool Equals(object obj) => obj is SharedLineKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = Comparer.GetHashCode(_language ?? string.Empty);
                    hash = hash * 31 + Comparer.GetHashCode(_voice ?? string.Empty);
                    hash = hash * 31 + Comparer.GetHashCode(_trigger ?? string.Empty);
                    return hash * 31 + Comparer.GetHashCode(_id ?? string.Empty);
                }
            }
        }

        private static JObject ReadEditor()
        {
            if (!File.Exists(EditorPath)) return NewEditor(new JArray(), new JArray());
            var token = PresetFiles.Read(EditorPath);
            if (token is JArray legacy) return NewEditor(legacy, new JArray());
            var document = token as JObject;
            ValidateShare(document);
            return document;
        }

        private static JObject NewEditor(JArray effects, JArray lines)
        {
            var doc = PresetFiles.Document(PresetFiles.DialogueFormat, null, null);
            doc["effects"] = effects;
            doc["lines"] = lines;
            return doc;
        }

        private static string Key(JObject item) => Key((string)item["language"], (string)item["voiceKey"],
            (string)item["trigger"], (string)item["netId"]);

        private static string Key(string language, string voice, string trigger, string id) =>
            string.Join("\u001f", language, voice, trigger, id);

        internal static JObject Line(string language, string voice, string trigger, string id, string text) =>
            new JObject { ["language"] = language, ["voiceKey"] = voice, ["trigger"] = trigger, ["netId"] = id, ["text"] = text };

        private static void ValidateShare(JObject document)
        {
            PresetFiles.RequireVersion(document, PresetFiles.DialogueFormat);
            if (!(document["effects"] is JArray effects) || !(document["lines"] is JArray lines))
                throw new InvalidDataException("Missing dialogue preset lists.");
            void ValidateKey(JObject entry)
            {
                if (entry == null) throw new InvalidDataException("Invalid dialogue preset item.");
                foreach (string field in new[] { "language", "voiceKey", "trigger", "netId" })
                {
                    var value = entry[field];
                    if (value?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)value) ||
                        ((string)value).Length > 256 || ((string)value).Any(char.IsControl))
                        throw new InvalidDataException("Invalid dialogue selector: " + field);
                }
            }
            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in effects)
            {
                var entry = item as JObject;
                ValidateKey(entry);
                var rule = ParseRule(entry);
                if (rule == null || rule.Effect.Occurrence < 0 || !unique.Add(Key(entry) + "\u001f" + (rule.Effect.EffectId ?? rule.Effect.Kind.ToString())) ||
                    entry["role"] != null || entry["sourceModId"] != null || entry["lineId"] != null)
                    throw new InvalidDataException("Invalid or duplicate effect on a dialogue line.");
            }
            unique.Clear();
            foreach (var item in lines)
            {
                var entry = item as JObject;
                ValidateKey(entry);
                if (entry["text"]?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)entry["text"]) ||
                    ((string)entry["text"]).Length > CustomDialogueStore.MaxLength || !unique.Add(Key(entry)))
                    throw new InvalidDataException("Invalid or duplicate text on a dialogue line.");
            }
        }

        internal static void WarmSharedLines() => SharedLines();
        internal static void WarmRules()
        {
            if (Config.Settings.SubtitleEffectsEnabled?.Value == true && s_Rules == null) s_Rules = Load();
        }

        private static IEnumerable<JObject> SharedLines()
        {
            if (s_SharedLines == null)
            {
                var lines = new Dictionary<SharedLineKey, JObject>();
                try
                {
                    foreach (var item in ((JArray)PlaybackDocument["lines"]).OfType<JObject>())
                    {
                        var key = new SharedLineKey((string)item["language"], (string)item["voiceKey"],
                            (string)item["trigger"], (string)item["netId"]);
                        lines[key] = item;
                    }
                }
                catch (Exception error) { Plugin.Log?.LogWarning("[Subtitle] Could not load shared dialogue: " + error.Message); }
                s_SharedLines = lines;
            }
            return s_SharedLines.Values;
        }

        internal static string SharedText(string language, string voice, string trigger, string id)
        {
            if (s_SharedLines == null) SharedLines();
            var lines = s_SharedLines;
            if (lines.Count == 0) return null;
            var key = new SharedLineKey(language, voice, trigger, id);
            return lines.TryGetValue(key, out var line) ? (string)line["text"] : null;
        }

        internal static IEnumerable<JObject> SharedLines(string language) =>
            SharedLines().Where(line => string.Equals((string)line["language"], language, StringComparison.OrdinalIgnoreCase));

        internal static void RemoveSharedText(string language, string voice, string trigger, string id)
        {
            if (SharedText(language, voice, trigger, id) == null) return;
            var document = ReadEditor();
            foreach (var line in FindEditable((JArray)document["lines"], voice, trigger, id, language)) line.Remove();
            PresetFiles.Write(EditorPath, document);
            Invalidate();
        }

        internal static string Export(string title, IEnumerable<JObject> personalLines, string language = null,
            string voice = null, string trigger = null, string id = null)
        {
            var current = ReadEditor();
            string selected = language == null ? null : Key(language, voice, trigger, id);
            bool Selected(JObject item) => selected == null || StringComparer.OrdinalIgnoreCase.Equals(selected, Key(item));
            var effects = new JArray(((JArray)current["effects"]).OfType<JObject>().Where(Selected).Select(item => item.DeepClone()));
            var texts = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in ((JArray)current["lines"]).OfType<JObject>().Concat(personalLines).Where(Selected))
                texts[Key(line)] = line;
            if (effects.Count == 0 && texts.Count == 0) return null;
            var document = PresetFiles.Document(PresetFiles.DialogueFormat, title, I18n.CurrentLanguage);
            document["effects"] = effects;
            document["lines"] = new JArray(texts.Values.Select(item => item.DeepClone()));
            ValidateShare(document);
            return PresetFiles.SaveNew(PresetFiles.Dialogue, title, document);
        }

        internal static (int Added, int Skipped) Import(string path, IEnumerable<JObject> personalLines)
        {
            var incoming = PresetFiles.Read(path) as JObject;
            ValidateShare(incoming);
            var current = ReadEditor();
            var effects = (JArray)current["effects"];
            var lines = (JArray)current["lines"];
            var existingEffects = new HashSet<string>(effects.OfType<JObject>().Select(Key), StringComparer.OrdinalIgnoreCase);
            var existingLines = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in lines.OfType<JObject>().Concat(personalLines))
                existingLines[Key(line)] = line;
            var incomingEffects = ((JArray)incoming["effects"]).OfType<JObject>().ToLookup(Key, StringComparer.OrdinalIgnoreCase);
            var incomingLines = ((JArray)incoming["lines"]).OfType<JObject>().ToDictionary(Key, StringComparer.OrdinalIgnoreCase);
            int added = 0, skipped = 0;
            foreach (string key in incomingEffects.Select(group => group.Key).Union(incomingLines.Keys, StringComparer.OrdinalIgnoreCase))
            {
                incomingLines.TryGetValue(key, out var incomingLine);
                bool hasLocal = existingLines.TryGetValue(key, out var localLine);
                if (existingEffects.Contains(key) || (hasLocal &&
                    (incomingLine == null || !JToken.DeepEquals(localLine["text"], incomingLine["text"]))))
                {
                    skipped++;
                    continue;
                }
                if (incomingLine != null && !hasLocal) lines.Add(incomingLine.DeepClone());
                foreach (var effect in incomingEffects[key]) effects.Add(effect.DeepClone());
                if (incomingLine != null && hasLocal && !incomingEffects.Contains(key)) skipped++;
                else added++;
            }
            if (added > 0)
            {
                PresetFiles.Write(EditorPath, current);
                Invalidate();
            }
            return (added, skipped);
        }
        private static readonly Random EffectRandom = new Random();

        private static string EditorPath => Path.Combine(SubtitleUserFiles.EffectsDirectory, SubtitleUserFiles.EditorEffectsName);

        internal static HashSet<string> EditedKeys(string language)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var token in (JArray)ReadEditor()["effects"])
                    if (token is JObject item && string.Equals((string)item["language"], language, StringComparison.OrdinalIgnoreCase))
                        result.Add((string)item["voiceKey"] + "|" + (string)item["trigger"] + "|" + (string)item["netId"]);
            }
            catch (Exception error) { Plugin.Log?.LogWarning("[Subtitle] Could not list effects: " + error.Message); }
            return result;
        }

        internal static DialogueEffect GetEditable(string voice, string trigger, string netId, string language)
        {
            var layers = GetLayers(voice, trigger, netId, language);
            return layers.Count == 0 ? null : layers[0];
        }

        internal static List<DialogueEffect> GetLayers(string voice, string trigger, string netId, string language)
        {
            var layers = new List<DialogueEffect>();
            try
            {
                foreach (var entry in FindEditable((JArray)ReadEditor()["effects"], voice, trigger, netId, language))
                {
                    var rule = ParseRule(entry);
                    if (rule != null) layers.Add(rule.Effect);
                }
            }
            catch (Exception error)
            {
                Plugin.Log?.LogWarning("[Subtitle] Could not read effect editor rules: " + error.Message);
            }
            return layers;
        }

        internal static bool SaveEditable(string voice, string trigger, string netId, string language, DialogueEffect effect) =>
            SaveLayers(voice, trigger, netId, language, effect == null ? new DialogueEffect[0] : new[] { effect });

        internal static bool SaveLayers(string voice, string trigger, string netId, string language, IEnumerable<DialogueEffect> layers)
        {
            try
            {
                var document = ReadEditor();
                var rules = (JArray)document["effects"];
                foreach (var old in FindEditable(rules, voice, trigger, netId, language)) old.Remove();
                foreach (var effect in layers)
                {
                    rules.Add(new JObject
                    {
                        ["voiceKey"] = voice,
                        ["trigger"] = trigger,
                        ["netId"] = netId,
                        ["language"] = language,
                        ["effect"] = effect.EffectId ?? effect.Kind.ToString(),
                        ["parameters"] = effect.IsCustom ? JObject.Parse(effect.ParametersJson) : null,
                        ["match"] = effect.Match,
                        ["occurrence"] = effect.Occurrence,
                        ["continuous"] = effect.Continuous,
                        ["amount"] = effect.Amount,
                        ["rate"] = effect.Rate,
                        ["bold"] = effect.Bold,
                        ["italic"] = effect.Italic,
                        ["tint"] = effect.Tint
                    });
                }
                ValidateShare(document);
                PresetFiles.Write(EditorPath, document);
                Invalidate();
                return true;
            }
            catch (Exception error)
            {
                Plugin.Log?.LogWarning("[Subtitle] Could not save effect editor rules: " + error.Message);
                return false;
            }
        }

        private static List<JObject> FindEditable(JArray entries, string voice, string trigger, string netId, string language)
        {
            var matches = new List<JObject>();
            foreach (var entry in entries)
            {
                if (!(entry is JObject rule)) continue;
                if (string.Equals((string)rule["voiceKey"], voice, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals((string)rule["trigger"], trigger, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals((string)rule["netId"], netId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals((string)rule["language"], language, StringComparison.OrdinalIgnoreCase))
                    matches.Add(rule);
            }
            return matches;
        }

        internal static void Invalidate()
        {
            s_Rules = null;
            s_PlaybackDocument = null;
            s_SharedLines = null;
            PhraseSubtitle.InvalidateEditorIndexes();
        }

        internal static SubtitleEffectPlan Build(string prefix, string body, string role = null, string voice = null,
            string trigger = null, string netId = null, bool cultist = false, string modId = null,
            string lineId = null, DialogueEffect[] explicitEffects = null, string sourceVoice = null, string sourceId = null, string language = null)
        {
            if (Config.Settings.SubtitleEffectsEnabled?.Value != true || string.IsNullOrEmpty(body))
                return null;
            if (s_Rules == null) s_Rules = Load();

            bool shake = string.Equals(role, "bossTagilla", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(role, "bossTagillaAgro", StringComparison.OrdinalIgnoreCase) ||
                         role?.StartsWith("infected", StringComparison.OrdinalIgnoreCase) == true;
            bool garble = cultist && EffectRandom.NextDouble() < 0.18f;
            var cursor = s_Rules.Candidates(trigger);
            Rule NextMatch()
            {
                Rule candidate;
                while ((candidate = cursor.Next()) != null)
                {
                    if (candidate.Matches(role, candidate.UseSource ? sourceVoice : voice, trigger,
                        candidate.UseSource ? sourceId : netId, modId, lineId, language)) return candidate;
                }
                return null;
            }

            var firstRule = NextMatch();
            bool targeted = firstRule != null || explicitEffects?.Length > 0;
            if (!targeted && !shake && !garble) return null;

            // Whole-line role effects need a count, never a list of glyph offsets.
            string plain = targeted ? SubtitleEffectText.VisibleText(body) : null;
            var starts = targeted ? SubtitleEffectText.VisibleGlyphs(plain) : null;
            int count = starts?.Count ?? SubtitleEffectText.VisibleGlyphCount(body);
            if (count == 0) return null;
            var glyphs = new DialogueEffectKind[count];
            int prefixLength = SubtitleEffectText.VisibleGlyphCount(prefix);
            var plan = new SubtitleEffectPlan(prefixLength, glyphs);
            bool painted = false;
            if (shake)
            {
                for (int i = 0; i < glyphs.Length; i++) glyphs[i] = DialogueEffectKind.Shake;
                painted = true;
            }
            if (garble)
            {
                int length = count <= 4 ? count : EffectRandom.Next(1, 4);
                int first = EffectRandom.Next(0, count - length + 1);
                for (int i = first; i < first + length; i++) glyphs[i] = DialogueEffectKind.Garble;
                painted = true;
            }

            // Shared editor rules follow the resolved text, never every recording of the event.
            // Keep manual rules and existing recording-specific overrides keyed by the actual clip.
            for (var rule = firstRule; rule != null; rule = NextMatch())
                painted |= rule.Editor || rule.Effect.IsCustom || rule.Effect.Kind >= DialogueEffectKind.Style
                    ? plan.Add(plain, starts, rule.Effect) : SubtitleEffectText.Apply(glyphs, plain, starts, rule.Effect);
            if (explicitEffects != null)
                foreach (var effect in explicitEffects)
                    painted |= effect != null && (effect.IsCustom || effect.Kind >= DialogueEffectKind.Style)
                        ? plan.Add(plain, starts, effect) : SubtitleEffectText.Apply(glyphs, plain, starts, effect);

            return painted ? plan : null;
        }

        private static RuleIndex Load()
        {
            var result = new RuleIndex();
            ReadRules(Path.Combine(SubtitleUserFiles.EffectsDirectory, SubtitleUserFiles.EffectsName), result);
            ReadRules(EditorPath, result, editor: true);
            return result;
        }

        private static JArray ReadFile(string path)
        {
            return File.Exists(path)
                ? JArray.Parse(JsoncUtils.StripJsonComments(File.ReadAllText(path)))
                : new JArray();
        }

        private static void ReadRules(string path, RuleIndex result, bool editor = false)
        {
            try
            {
                var entries = editor ? (JArray)PlaybackDocument["effects"] : ReadFile(path);
                foreach (var node in entries)
                {
                    var rule = ParseRule(node as JObject);
                    if (rule == null) continue;
                    rule.Editor = editor;
                    rule.UseSource = editor && (string.Equals(rule.NetId, "General", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(rule.Voice, "Default_Voice", StringComparison.OrdinalIgnoreCase));
                    result.Add(rule);
                }
            }
            catch (Exception error)
            {
                Plugin.Log?.LogWarning("[Subtitle] Could not load subtitle effect rules: " + error.Message);
            }
        }

        private static Rule ParseRule(JObject rule)
        {
            string id = (string)rule?["effect"];
            if (string.IsNullOrEmpty(id)) return null;
            string match = (string)rule["match"];
            int occurrence = (int?)rule["occurrence"] ?? 0;
            DialogueEffect effect;
            if (SubtitleEffects.IsEffectId(id))
            {
                var parameters = rule["parameters"];
                if (parameters != null && !(parameters is JObject)) return null;
                string json = parameters?.ToString(Newtonsoft.Json.Formatting.None) ?? "{}";
                if (!SubtitleEffects.IsParameterObject(json)) return null;
                effect = new DialogueEffect(id, json, match, occurrence);
            }
            else
            {
                if (!Enum.TryParse(id, true, out DialogueEffectKind kind) ||
                    kind < DialogueEffectKind.Shake || kind > DialogueEffectKind.Breathe) return null;
                effect = new DialogueEffect(kind, match, occurrence);
                effect.Continuous = (bool?)rule["continuous"] ?? false;
                effect.Amount = Math.Max(1, Math.Min(effect.MaxAmount, (int?)rule["amount"] ?? effect.Amount));
                effect.Rate = Math.Max(1, Math.Min(effect.MaxRate, (int?)rule["rate"] ?? effect.Rate));
                effect.Bold = (bool?)rule["bold"] ?? false;
                effect.Italic = (bool?)rule["italic"] ?? false;
                effect.Tint = Math.Max(0, Math.Min(SubtitleEffectText.Tints.Length - 1, (int?)rule["tint"] ?? 0));
            }
            return new Rule
            {
                Role = (string)rule["role"],
                Voice = (string)rule["voiceKey"],
                Trigger = (string)rule["trigger"],
                NetId = (string)rule["netId"],
                Language = (string)rule["language"],
                ModId = (string)rule["sourceModId"],
                LineId = (string)rule["lineId"],
                Effect = effect
            };
        }
    }
}
