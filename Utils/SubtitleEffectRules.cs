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

        private static List<Rule> s_Rules;
        private static Dictionary<string, JObject> s_SharedLines;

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

        private static IEnumerable<JObject> SharedLines()
        {
            if (s_SharedLines == null)
            {
                var lines = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    foreach (var item in ((JArray)ReadEditor()["lines"]).OfType<JObject>())
                        lines[Key(item)] = item;
                }
                catch (Exception error) { Plugin.Log?.LogWarning("[Subtitle] Could not load shared dialogue: " + error.Message); }
                s_SharedLines = lines;
            }
            return s_SharedLines.Values;
        }

        internal static string SharedText(string language, string voice, string trigger, string id)
        {
            if (s_SharedLines == null) SharedLines();
            return s_SharedLines.TryGetValue(Key(language, voice, trigger, id), out var line) ? (string)line["text"] : null;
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
                PhraseSubtitle.InvalidateCache();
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
            s_SharedLines = null;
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
            if (!shake && !garble && s_Rules.Count == 0 && (explicitEffects == null || explicitEffects.Length == 0))
                return null;

            string plain = SubtitleEffectText.VisibleText(body);
            var starts = SubtitleEffectText.VisibleGlyphs(plain);
            if (starts.Count == 0) return null;
            var glyphs = new DialogueEffectKind[starts.Count];
            int prefixLength = SubtitleEffectText.VisibleGlyphs(SubtitleEffectText.VisibleText(prefix)).Count;
            var plan = new SubtitleEffectPlan(prefixLength, glyphs);
            bool painted = false;
            if (shake)
            {
                for (int i = 0; i < glyphs.Length; i++) glyphs[i] = DialogueEffectKind.Shake;
                painted = true;
            }
            if (garble)
            {
                int length = starts.Count <= 4 ? starts.Count : EffectRandom.Next(1, 4);
                int first = EffectRandom.Next(0, starts.Count - length + 1);
                for (int i = first; i < first + length; i++) glyphs[i] = DialogueEffectKind.Garble;
                painted = true;
            }

            // Shared editor rules follow the resolved text, never every recording of the event.
            // Keep manual rules and existing recording-specific overrides keyed by the actual clip.
            foreach (var rule in s_Rules)
            {
                string key = rule.UseSource ? sourceVoice : voice;
                string id = rule.UseSource ? sourceId : netId;
                if (rule.Matches(role, key, trigger, id, modId, lineId, language))
                    painted |= rule.Editor || rule.Effect.IsCustom || rule.Effect.Kind >= DialogueEffectKind.Style ? plan.Add(plain, starts, rule.Effect)
                        : SubtitleEffectText.Apply(glyphs, plain, starts, rule.Effect);
            }
            if (explicitEffects != null)
                foreach (var effect in explicitEffects)
                    painted |= effect != null && (effect.IsCustom || effect.Kind >= DialogueEffectKind.Style)
                        ? plan.Add(plain, starts, effect) : SubtitleEffectText.Apply(glyphs, plain, starts, effect);

            return painted ? plan : null;
        }

        private static List<Rule> Load()
        {
            var result = new List<Rule>();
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

        private static void ReadRules(string path, List<Rule> result, bool editor = false)
        {
            try
            {
                var entries = editor ? (JArray)ReadEditor()["effects"] : ReadFile(path);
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
