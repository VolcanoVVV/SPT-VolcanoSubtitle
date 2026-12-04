using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace Subtitle.Utils
{
    internal static class MerchantOriginals
    {
        private sealed class Line
        {
            internal string Trader;
            internal string English;
            internal string Russian;
        }

        private static Task<Dictionary<string, Line>> s_Lines;

        internal static void WarmUp()
        {
            if (BilingualSubtitles.Enabled && s_Lines == null)
            {
                string runtime = Path.Combine(BepInEx.Paths.GameRootPath, "SPT_Runtime");
                s_Lines = Task.Run(() => Load(runtime));
            }
        }

        internal static string Find(IEnumerable<string> keys, string shownLanguage, string mainText = null)
        {
            if (!BilingualSubtitles.Enabled || keys == null) return null;
            WarmUp();
            if (s_Lines?.Status != TaskStatus.RanToCompletion) return null;

            List<string> originals = null;
            foreach (string key in keys)
            {
                if (string.IsNullOrEmpty(key) || !s_Lines.Result.TryGetValue(key, out var line)) continue;
                string original = VoiceLanguages.ForTrader(line.Trader);
                if (!BilingualSubtitles.Allows(original) || string.Equals(shownLanguage, original, StringComparison.OrdinalIgnoreCase)) continue;
                string text = BilingualSubtitles.FilterOriginal(
                    StreamerFilter.StripRichText(
                        string.Equals(original, "en", StringComparison.OrdinalIgnoreCase) ? line.English : line.Russian), original);
                if (string.IsNullOrWhiteSpace(text) || originals?.Contains(text) == true ||
                    string.Equals(mainText?.Trim(), text, StringComparison.OrdinalIgnoreCase)) continue;
                if (originals == null) originals = new List<string>();
                originals.Add(text);
            }
            return originals == null ? null : string.Join("\n", originals);
        }

        private static Dictionary<string, Line> Load(string runtime)
        {
            var lines = new Dictionary<string, Line>(StringComparer.Ordinal);
            string database = Path.Combine(runtime, "SPT_Data", "database");
            LoadFile(Path.Combine(database, "templates", "dialogue.json"), lines);
            string packs = Path.Combine(runtime, "user", "mods", "VisitAPI-Server", "packs");
            try
            {
                if (!Directory.Exists(packs)) return lines;
                var folders = Directory.GetDirectories(packs);
                Array.Sort(folders, StringComparer.OrdinalIgnoreCase);
                foreach (string folder in folders)
                {
                    string dialogue = Path.Combine(folder, "dialogues");
                    if (!Directory.Exists(dialogue)) continue;
                    var files = Directory.GetFiles(dialogue, "*.json");
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                    foreach (string file in files) LoadFile(file, lines);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return lines;
        }

        private static void LoadFile(string path, Dictionary<string, Line> lines)
        {
            try
            {
                if (!File.Exists(path)) return;
                var root = JToken.Parse(File.ReadAllText(path));
                var nodes = root as JArray ?? (root as JObject)?["elements"] as JArray;
                if (nodes == null) return;
                foreach (var node in nodes.Children<JObject>())
                {
                    var locales = node["localization"] as JObject;
                    var templates = node["Lines"] as JArray;
                    if (locales == null || templates == null) continue;
                    var english = locales["en"] as JObject;
                    var russian = locales["ru"] as JObject;
                    foreach (var template in templates.Children<JObject>())
                    {
                        if ((string)template["DialogSide"] != "Npc") continue;
                        string trader = (string)template["TraderId"] ?? (string)node["Trader"];
                        if (string.IsNullOrWhiteSpace(trader)) continue;
                        Add((string)template["Id"], trader, english, russian, lines);
                        var cues = (template["AnimationData"] as JObject)?["subtitles"] as JArray;
                        if (cues == null) continue;
                        foreach (var cue in cues.Children<JObject>())
                            Add((string)cue["id"], trader, english, russian, lines);
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (Newtonsoft.Json.JsonException) { }
        }

        private static void Add(string key, string trader, JObject english, JObject russian, Dictionary<string, Line> lines)
        {
            if (string.IsNullOrWhiteSpace(key)) return;
            string en = (string)english?[key];
            string ru = (string)russian?[key];
            if (string.IsNullOrWhiteSpace(en) && string.IsNullOrWhiteSpace(ru)) return;
            if (lines.TryGetValue(key, out var existing) && existing.Trader == trader)
            {
                existing.English = en ?? existing.English;
                existing.Russian = ru ?? existing.Russian;
            }
            else lines[key] = new Line { Trader = trader, English = en, Russian = ru };
        }
    }
}
