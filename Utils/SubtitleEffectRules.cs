using System;
using System.Collections.Generic;
using System.IO;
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

            internal bool Matches(string role, string voice, string trigger, string netId, string modId, string lineId)
            {
                return MatchesField(Role, role) && MatchesField(Voice, voice) && MatchesField(Trigger, trigger) &&
                       MatchesField(NetId, netId) && MatchesField(Language, I18n.CurrentLanguage) &&
                       MatchesField(ModId, modId) && MatchesField(LineId, lineId);
            }

            private static bool MatchesField(string selector, string value)
            {
                return string.IsNullOrEmpty(selector) || string.Equals(selector, value, StringComparison.OrdinalIgnoreCase);
            }
        }

        private static List<Rule> s_Rules;
        private static readonly Random EffectRandom = new Random();

        private static string EditorPath => Path.Combine(SubtitleUserFiles.DirectoryPath, SubtitleUserFiles.EditorEffectsName);

        internal static DialogueEffect GetEditable(string voice, string trigger, string netId)
        {
            try
            {
                var entry = FindEditable(ReadFile(EditorPath), voice, trigger, netId);
                return entry == null ? null : ParseRule(entry)?.Effect;
            }
            catch (Exception error)
            {
                Plugin.Log?.LogWarning("[Subtitle] Could not read effect editor rules: " + error.Message);
                return null;
            }
        }

        internal static bool SaveEditable(string voice, string trigger, string netId, DialogueEffect effect)
        {
            string temp = EditorPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var rules = ReadFile(EditorPath);
                FindEditable(rules, voice, trigger, netId)?.Remove();
                if (effect != null)
                {
                    rules.Add(new JObject
                    {
                        ["voiceKey"] = voice,
                        ["trigger"] = trigger,
                        ["netId"] = netId,
                        ["language"] = I18n.CurrentLanguage,
                        ["effect"] = effect.Kind.ToString(),
                        ["match"] = effect.Match,
                        ["occurrence"] = effect.Occurrence
                    });
                }
                Directory.CreateDirectory(SubtitleUserFiles.DirectoryPath);
                File.WriteAllText(temp, rules.ToString());
                if (File.Exists(EditorPath)) File.Replace(temp, EditorPath, null);
                else File.Move(temp, EditorPath);
                Invalidate();
                return true;
            }
            catch (Exception error)
            {
                Plugin.Log?.LogWarning("[Subtitle] Could not save effect editor rules: " + error.Message);
                return false;
            }
            finally
            {
                if (File.Exists(temp))
                    try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        private static JObject FindEditable(JArray entries, string voice, string trigger, string netId)
        {
            foreach (var entry in entries)
            {
                if (!(entry is JObject rule)) continue;
                if (string.Equals((string)rule["voiceKey"], voice, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals((string)rule["trigger"], trigger, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals((string)rule["netId"], netId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals((string)rule["language"], I18n.CurrentLanguage, StringComparison.OrdinalIgnoreCase))
                    return rule;
            }
            return null;
        }

        internal static void Invalidate() => s_Rules = null;

        internal static SubtitleEffectPlan Build(string prefix, string body, string role = null, string voice = null,
            string trigger = null, string netId = null, bool cultist = false, string modId = null,
            string lineId = null, DialogueEffect[] explicitEffects = null)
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

            foreach (var rule in s_Rules)
                if (rule.Matches(role, voice, trigger, netId, modId, lineId))
                    painted |= SubtitleEffectText.Apply(glyphs, plain, starts, rule.Effect);
            if (explicitEffects != null)
                foreach (var effect in explicitEffects)
                    painted |= SubtitleEffectText.Apply(glyphs, plain, starts, effect);

            if (!painted) return null;
            int prefixLength = SubtitleEffectText.VisibleGlyphs(SubtitleEffectText.VisibleText(prefix)).Count;
            return new SubtitleEffectPlan(prefixLength, glyphs);
        }

        private static List<Rule> Load()
        {
            var result = new List<Rule>();
            ReadRules(Path.Combine(SubtitleUserFiles.DirectoryPath, SubtitleUserFiles.EffectsName), result);
            ReadRules(EditorPath, result);
            return result;
        }

        private static JArray ReadFile(string path)
        {
            return File.Exists(path)
                ? JArray.Parse(JsoncUtils.StripJsonComments(File.ReadAllText(path)))
                : new JArray();
        }

        private static void ReadRules(string path, List<Rule> result)
        {
            try
            {
                foreach (var node in ReadFile(path))
                {
                    var rule = ParseRule(node as JObject);
                    if (rule != null) result.Add(rule);
                }
            }
            catch (Exception error)
            {
                Plugin.Log?.LogWarning("[Subtitle] Could not load subtitle effect rules: " + error.Message);
            }
        }

        private static Rule ParseRule(JObject rule)
        {
            if (rule == null ||
                !Enum.TryParse((string)rule["effect"], true, out DialogueEffectKind kind) ||
                kind < DialogueEffectKind.Shake || kind > DialogueEffectKind.Blur)
                return null;

            return new Rule
            {
                Role = (string)rule["role"],
                Voice = (string)rule["voiceKey"],
                Trigger = (string)rule["trigger"],
                NetId = (string)rule["netId"],
                Language = (string)rule["language"],
                ModId = (string)rule["sourceModId"],
                LineId = (string)rule["lineId"],
                Effect = new DialogueEffect(kind, (string)rule["match"], (int?)rule["occurrence"] ?? 0)
            };
        }
    }
}
