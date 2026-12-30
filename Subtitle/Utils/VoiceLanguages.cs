using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Subtitle.Utils
{
    internal static class VoiceLanguages
    {
        private const string FileName = "VoiceLanguages.jsonc";
        private const string LegacyFileName = "Volcano.Subtitle.VoiceLanguages.jsonc";
        private static readonly string[] NewRussianVoices =
            { "Arena_Guard_1", "Arena_Guard_2", "NikitaBear", "SectantWarrior" };
        private static readonly HashSet<string> AdditionalRussianVoices = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Bear_05_Nikita", "Bear_06_Anton", "Bear_07_Den",
            "Civilian_01", "Civilian_02", "Civilian_03", "Civilian_04",
            "VSRF_01", "VSRF_02"
        };
        internal const string Unknown = "unknown";
        private static JObject s_Overrides;
        private static readonly JObject Defaults = JObject.Parse(@"{
            'Voices': {
                'Bear_1': 'ru', 'Bear_2': 'ru', 'Bear_3': 'ru', 'Bear_4': 'ru',
                'Scav_1': 'ru', 'Scav_2': 'ru', 'Scav_3': 'ru', 'Scav_4': 'ru', 'Scav_5': 'ru', 'Scav_6': 'ru',
                'Boss_Sturman': 'ru', 'Boss_Partizan': 'ru', 'Boss_Kollontay': 'ru', 'Boss_Kaban': 'ru',
                'BossZombieTagilla': 'ru', 'BossTagilla': 'ru', 'BossSanitar': 'ru', 'BossKilla': 'ru',
                'BossGluhar': 'ru', 'BossBully': 'ru', 'BossAgroTagilla': 'ru'
            },
            'Traders': {
                '54cb50c76803fa8b248b4571': 'ru', '54cb57776803fa99248b456e': 'ru',
                '579dc571d53a0658a154fbec': 'ru', '58330581ace78e27b8b10cee': 'ru',
                '5935c25fb3acc3127c3d8cd9': 'en', '5a7c2eca46aef81a7ca2145d': 'ru',
                '5ac3b934156ae10c4430e83c': 'ru', '5c0647fdd443bc2504c2d371': 'ru',
                '638f541a29ffd1183d187f57': 'ru', '656f0f98d80a697f855d34b1': 'ru',
                '6617beeaa9cfa777ca915b7c': 'ru', '67f7af56c117b6140af2a607': 'ru',
                '688246518448b05efd61d461': 'ru', '688246958448b05efd61d462': 'ru',
                '68fe15910f29ba3fdbba9d54': 'ru', '68fe15990f29ba3fdbba9d55': 'ru',
                '69e0d6cc77b63940375b9173': 'ru'
            }
        }");

        internal static void Invalidate() => s_Overrides = null;
        internal static void Initialize()
        {
            try
            {
                if (File.Exists(ConfigPath)) return;
                bool migrate = File.Exists(LegacyPath);
                var table = Read();
                if (table == null) return;
                Write(table, replace: false);
                s_Overrides = table;
                if (migrate && !File.Exists(LegacyPath + ".migrated.bak"))
                    File.Move(LegacyPath, LegacyPath + ".migrated.bak");
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Subtitle] Cannot initialize voice languages: " + error.Message);
            }
        }
        internal static bool IsVoice(string key) => !string.IsNullOrWhiteSpace(key) &&
            !string.Equals(key, "Default_Voice", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(key, "_default", StringComparison.OrdinalIgnoreCase);

        internal static string NormalizeVoiceKey(string key)
        {
            key = key?.Trim();
            return IsVoice(key) ? key : null;
        }

        private static string ConfigPath => Path.Combine(BepInEx.Paths.PluginPath, "subtitle", FileName);
        private static string LegacyPath => Path.Combine(BepInEx.Paths.ConfigPath, LegacyFileName);
        private static string ReadLanguage(JToken token) =>
            token?.Type == JTokenType.String ? ((string)token).Trim().ToLowerInvariant() : null;
        private static string Language(JObject root, string section, string key) =>
            ReadLanguage((root?[section] as JObject)?.GetValue(key, StringComparison.OrdinalIgnoreCase));

        internal static string VoiceOverride(string key) => Language(Load(), "Voices", key);
        internal static string DefaultLanguage => ReadLanguage(Load()["Default"]) ?? "en";
        internal static string ForVoice(string key) => ForVoice(Load(), key);
        private static string ForVoice(JObject table, string key) => IsVoice(key)
            ? Language(table, "Voices", key) ?? (AdditionalRussianVoices.Contains(key) ? "ru" : ReadLanguage(table["Default"]) ?? "en")
            : Unknown;

        // SaveVoice replaces the whole table. Workers read only the captured version.
        internal static Func<string, string> CaptureResolver()
        {
            var table = Load();
            return key => ForVoice(table, key);
        }

        internal static string ForTrader(string id) => string.IsNullOrWhiteSpace(id) ||
            id == "6864e812f9fe664cb8b8e152" ? Unknown
            : Language(Load(), "Traders", id) ?? Language(Defaults, "Traders", id) ?? DefaultLanguage;

        internal static IEnumerable<string> MarkedVoiceKeys()
        {
            if (Load()["Voices"] is JObject table)
                foreach (var voice in table.Properties()) yield return voice.Name;
        }

        private static JObject Load() => s_Overrides ?? (s_Overrides = Read() ?? WithNewRussianVoices((JObject)Defaults.DeepClone()));

        private static JObject Read()
        {
            try
            {
                if (File.Exists(ConfigPath)) return ReadFile(ConfigPath);
                return WithNewRussianVoices(File.Exists(LegacyPath) ? ReadFile(LegacyPath) : (JObject)Defaults.DeepClone());
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Subtitle] Cannot read voice languages: " + error.Message);
                return null;
            }
        }

        private static JObject ReadFile(string path) =>
            JObject.Parse(JsoncUtils.StripJsonComments(File.ReadAllText(path)));

        private static JObject WithNewRussianVoices(JObject table)
        {
            if (!(table["Voices"] is JObject voices)) table["Voices"] = voices = new JObject();
            foreach (string voice in NewRussianVoices)
                if (voices.Property(voice, StringComparison.OrdinalIgnoreCase) == null)
                    voices[voice] = "ru";
            if (table["Default"] == null) table.AddFirst(new JProperty("Default", "en"));
            return table;
        }

        internal static bool SaveVoice(string key, string language)
        {
            if (!IsVoice(key) || key.Length > 128 || key.IndexOfAny(new[] { '/', '\\', '\r', '\n' }) >= 0) return false;
            var next = Read();
            if (next == null) return false;
            if (!(next["Voices"] is JObject voices)) next["Voices"] = voices = new JObject();
            voices.Property(key, StringComparison.OrdinalIgnoreCase)?.Remove();
            if (language != null) voices[key] = language;
            if (next["Default"] == null) next["Default"] = "en";

            try
            {
                Write(next, replace: true);
                s_Overrides = next;
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Subtitle] Cannot save voice language: " + error.Message);
                return false;
            }
        }

        private static void Write(JObject table, bool replace)
        {
            string path = ConfigPath;
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(temporary, table.ToString());
                if (replace && File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
