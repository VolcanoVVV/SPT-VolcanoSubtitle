using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using VoiceTable = System.Collections.Generic.Dictionary<string, System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<string>>>;
using System.IO;
using UnityEngine;
using Subtitle.Utils;

namespace SubtitleSystem
{
    public static class PhraseSubtitle
    {
        private const string DefaultVoice = "Default_Voice";
        private static readonly Dictionary<string, CustomDialogueStore> DialogueStores =
            new Dictionary<string, CustomDialogueStore>(StringComparer.OrdinalIgnoreCase);

        // 缓存：voiceKey -> phrase(trigger) -> (netId | General) -> List<string>
        private static volatile ConcurrentDictionary<string, VoiceTable> _cache =
            new ConcurrentDictionary<string, VoiceTable>(StringComparer.OrdinalIgnoreCase);
        // 缺失或损坏的声线也缓存，切换语言/手动重载时允许重新读取。
        private static readonly HashSet<string> _failedLoads = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Dictionary<string, Dictionary<string, List<string>>>> EditorTables =
            new Dictionary<string, Dictionary<string, Dictionary<string, List<string>>>>(StringComparer.OrdinalIgnoreCase);

        // Capture paths on the game thread. A worker only parses files and publishes
        // complete, read-only tables. A line arriving early still has the normal sync path.
        internal static Task WarmCurrentLocaleAsync()
        {
            var cache = _cache;
            var directory = GetEditorLocaleDirectory(I18n.CurrentLanguage ?? I18n.DefaultLanguage);
            if (directory == null) return Task.CompletedTask;
            return Task.Run(() =>
            {
                void Warm(string key, string path)
                {
                    if (cache.ContainsKey(key)) return;
                    try
                    {
                        if (File.Exists(path)) cache.TryAdd(key, ReadVoiceTable(path));
                    }
                    catch (Exception) { /* Keep normal error reporting on first use. */ }
                }

                Warm(DefaultVoice, Path.Combine(directory, DefaultVoice + ".jsonc"));
                string[] paths;
                try { paths = EnumerateEditorVoiceFiles(directory); }
                catch (Exception) { return; }
                foreach (var path in paths)
                {
                    if (!ReferenceEquals(cache, _cache)) return;
                    string key = Path.GetFileNameWithoutExtension(path);
                    if (!string.Equals(key, DefaultVoice, StringComparison.OrdinalIgnoreCase))
                        Warm(key, path);
                }
            });
        }

        public static void InvalidateCache()
        {
            // An in-flight parse from the previous language cannot publish into the new cache.
            _cache = new ConcurrentDictionary<string, VoiceTable>(StringComparer.OrdinalIgnoreCase);
            _failedLoads.Clear();
            foreach (var store in DialogueStores.Values) store.Invalidate();
            EditorTables.Clear();
            CharacterDialogue.Invalidate();
        }

        private enum LineSource { CharacterExact, CharacterGeneral, VoiceExact, VoiceGeneral, DefaultExact, DefaultGeneral, Missing, Filtered, DefaultFiltered }

        public static string GetSubtitleForChannel(string channel, string voiceKey, string phrase, string netId)
        {
            if (string.IsNullOrWhiteSpace(phrase)) return I18n.Text("Phrase.UnknownVoice", "(未知语音)");
            var voice = NormalizeVoice(voiceKey);
            var source = Resolve(channel, voice, phrase.Trim(), netId?.Trim(), out var lines);
            return RenderLine(source, lines, voice, phrase, netId);
        }

        internal static (string Subtitle, string Danmaku, string World3D) GetEventSubtitles(
            string voiceKey, string phrase, string netId, bool subtitleEnabled, bool danmakuEnabled, bool bubbleEnabled,
            CharacterDialogue character = null)
        {
            return ResolveEvent(voiceKey, phrase, netId, subtitleEnabled, danmakuEnabled, bubbleEnabled, character, out _);
        }

        internal struct RecentLine
        {
            internal string Language, Voice, Trigger, Id, Text, Speaker;
        }

        private static readonly List<RecentLine> Recent = new List<RecentLine>();
        internal static RecentLine[] RecentLines() => Recent.ToArray();

        internal static void Remember(RecentLine line)
        {
            if (string.IsNullOrEmpty(line.Text) || string.IsNullOrEmpty(line.Id)) return;
            for (int i = 0; i < Recent.Count; i++)
            {
                var other = Recent[i];
                if (line.Language != other.Language || line.Voice != other.Voice || line.Trigger != other.Trigger ||
                    line.Id != other.Id || line.Text != other.Text) continue;
                Recent.RemoveAt(i);
                break;
            }
            Recent.Insert(0, line);
            if (Recent.Count > 120) Recent.RemoveAt(120);
        }

        internal static (string Subtitle, string Danmaku, string World3D) ResolveEvent(
            string voiceKey, string phrase, string netId, bool subtitleEnabled, bool danmakuEnabled, bool bubbleEnabled,
            CharacterDialogue character, out RecentLine recent)
        {
            recent = default;
            if (string.IsNullOrWhiteSpace(phrase))
            {
                string unknown = I18n.Text("Phrase.UnknownVoice", "(未知语音)");
                return (subtitleEnabled ? unknown : null, danmakuEnabled ? unknown : null, bubbleEnabled ? unknown : null);
            }

            string voice = NormalizeVoice(voiceKey);
            phrase = phrase.Trim();
            netId = netId?.Trim();
            List<string> subLines = null, dmLines = null, bubbleLines = null;
            var sub = subtitleEnabled ? Resolve("Subtitle", voice, phrase, netId, out subLines, character) : LineSource.Filtered;
            var dm = danmakuEnabled ? Resolve("Danmaku", voice, phrase, netId, out dmLines, character) : LineSource.Filtered;
            var bubble = bubbleEnabled ? Resolve("World3D", voice, phrase, netId, out bubbleLines, character) : LineSource.Filtered;

            // Use the most specific source allowed by an enabled channel. A channel which
            // rejected that source cannot substitute a different caption for the same clip.
            var best = sub <= dm ? sub : dm;
            if (bubble < best) best = bubble;
            string text = RenderLine(best, best == sub ? subLines : best == dm ? dmLines : bubbleLines, voice, phrase, netId);
            // Only the voice and default stores are writable in the line editor.
            if (best >= LineSource.VoiceExact && best <= LineSource.DefaultGeneral)
                recent = new RecentLine {
                    Language = I18n.CurrentLanguage ?? I18n.DefaultLanguage, Speaker = voiceKey,
                    Voice = best >= LineSource.DefaultExact ? DefaultVoice : voiceKey?.Trim() ?? DefaultVoice,
                    Trigger = phrase, Id = best == LineSource.DefaultGeneral || best == LineSource.VoiceGeneral ? "General" : netId,
                    Text = text
                };
            return (sub == best ? text : null, dm == best ? text : null, bubble == best ? text : null);
        }

        private static string NormalizeVoice(string key) =>
            string.IsNullOrWhiteSpace(key) ? DefaultVoice : key.Trim().ToLowerInvariant();

        private static LineSource Resolve(string channel, string voice, string trigger, string netId, out List<string> lines,
            CharacterDialogue character = null)
        {
            lines = null;
            Subtitle.Config.PhraseFilterManager.GetAllowFlags(channel, voice, trigger, netId, out bool exact, out bool general);
            if (!exact && !general) return LineSource.Filtered;
            if (character != null)
            {
                if (exact && character.TryGetLines(voice, trigger, netId, out lines)) return LineSource.CharacterExact;
                if (general && character.TryGetLines(voice, trigger, "General", out lines)) return LineSource.CharacterGeneral;
            }
            EnsureLoaded(voice);
            if (exact && TryGetLines(voice, trigger, netId, out lines)) return LineSource.VoiceExact;
            if (general && TryGetLines(voice, trigger, "General", out lines)) return LineSource.VoiceGeneral;

            Subtitle.Config.PhraseFilterManager.GetAllowFlags(channel, DefaultVoice, trigger, netId, out exact, out general);
            if (!exact && !general) return LineSource.DefaultFiltered;
            EnsureLoaded(DefaultVoice);
            if (exact && TryGetLines(DefaultVoice, trigger, netId, out lines)) return LineSource.DefaultExact;
            if (general && TryGetLines(DefaultVoice, trigger, "General", out lines)) return LineSource.DefaultGeneral;

            return LineSource.Missing;
        }

        private static bool TryGetLines(string voice, string trigger, string key, out List<string> lines)
        {
            lines = null;
            if (string.IsNullOrEmpty(key)) return false;
            string edited = EditedText(I18n.CurrentLanguage ?? I18n.DefaultLanguage, voice, trigger, key);
            if (edited != null)
            {
                lines = new List<string> { SafeCustomDialogue(edited) };
                return true;
            }
            return _cache.TryGetValue(voice, out var table) && table.TryGetValue(trigger, out var ids) &&
                ids.TryGetValue(key, out lines) && lines.Count > 0;
        }

        internal static string SafeCustomDialogue(string text) => text.Replace('<', '＜').Replace('>', '＞');

        private static string RenderLine(LineSource source, List<string> lines, string voice, string trigger, string netId)
        {
            if (source >= LineSource.Filtered) return null;
            if (source == LineSource.Missing)
            {
                if (LogThrottle.Allow("voice.missing", 30))
                    Debug.LogWarning($"[SubtitleSystem] Miss voice='{voice}' phrase='{trigger}' netId='{netId}'.");
                return I18n.Text("Phrase.MissingText", "(嘀咕声)");
            }
            bool general = source == LineSource.CharacterGeneral || source == LineSource.VoiceGeneral ||
                source == LineSource.DefaultGeneral;
            int index = general && lines.Count > 1 ? UnityEngine.Random.Range(0, lines.Count) : 0;
            return StreamerFilter.Apply(lines[index]);
        }

        internal static string DescribeResolution(string channel, string voiceKey, string phrase, string netId,
            CharacterDialogue character = null)
        {
            string voice = NormalizeVoice(voiceKey);
            string p = phrase?.Trim() ?? "";
            string n = netId?.Trim();
            var source = Resolve(channel, voice, p, n, out _, character);
            if (source == LineSource.CharacterExact || source == LineSource.CharacterGeneral)
                return "CHARACTER: " + character.Identity + " / " + voiceKey + " / " + p + " / " +
                    (source == LineSource.CharacterGeneral ? "General" : "#" + n);
            if (source >= LineSource.VoiceExact && source <= LineSource.DefaultGeneral)
            {
                string keyVoice = source <= LineSource.VoiceGeneral ? voice : DefaultVoice;
                string keyId = source == LineSource.VoiceGeneral || source == LineSource.DefaultGeneral ? "General" : n;
                if (EditedText(I18n.CurrentLanguage ?? I18n.DefaultLanguage, keyVoice, p, keyId) != null)
                    return "CUSTOM: " + (I18n.CurrentLanguage ?? I18n.DefaultLanguage) + " / " + keyVoice + " / " + p + " / #" + keyId;
            }
            switch (source)
            {
                case LineSource.VoiceExact: return "VOICE: " + voice + ".jsonc / " + p + " / #" + n;
                case LineSource.VoiceGeneral: return "VOICE GENERAL: " + voice + ".jsonc / " + p;
                case LineSource.DefaultExact: return "DEFAULT: " + (I18n.CurrentLanguage ?? I18n.DefaultLanguage) + "/Default_Voice.jsonc / " + p + " / #" + n;
                case LineSource.DefaultGeneral: return "DEFAULT GENERAL: " + (I18n.CurrentLanguage ?? I18n.DefaultLanguage) + "/Default_Voice.jsonc / " + p;
                case LineSource.Filtered: return "FILTER: PhraseFilter";
                case LineSource.DefaultFiltered: return "FILTER: Default_Voice disabled";
                default: return "MISSING: current locale";
            }
        }

        internal static string DescribeRejectedSource(string channel, string voice, string trigger, string netId,
            CharacterDialogue character = null)
        {
            string result = DescribeResolution(channel, voice, trigger, netId, character);
            return result.StartsWith("FILTER:", StringComparison.Ordinal) ? result : "FILTER: shared dialogue source";
        }

        // ================= 内部实现 =================

        // 确保某个 voiceKey 的文件已加载到缓存
        private static bool EnsureLoaded(string voiceKey)
        {
            if (_cache.ContainsKey(voiceKey)) return true;
            if (_failedLoads.Contains(voiceKey)) return false;

            try
            {
                var path = string.Equals(voiceKey, DefaultVoice, StringComparison.OrdinalIgnoreCase)
                    ? Subtitle.Config.PhraseFilterManager.ResolveCurrentLocaleFile(DefaultVoice + ".jsonc")
                    : Subtitle.Config.PhraseFilterManager.ResolveCurrentLocaleVoiceFile(voiceKey);
                return LoadIntoCache(voiceKey, path);
            }
            catch (Exception ex)
            {
                _failedLoads.Add(voiceKey);
                Debug.LogError("[SubtitleSystem] Load voice '" + voiceKey + "' failed: " + ex);
                return false;
            }
        }

        private static string EditedText(string language, string voice, string trigger, string id) =>
            GetDialogueStore(language)?.Get(voice, trigger, id) ?? SubtitleEffectRules.SharedText(language, voice, trigger, id);

        private static string NormalizeEditorLanguage(string language)
        {
            if (string.IsNullOrWhiteSpace(language) || language.Length > 32) return null;
            string code = language.ToLowerInvariant();
            if (code[0] < 'a' || code[0] > 'z') return null;
            foreach (char c in code)
                if (!(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '-' && c != '_') return null;
            return code;
        }

        private static CustomDialogueStore GetDialogueStore(string language)
        {
            string code = NormalizeEditorLanguage(language);
            if (code == null) return null;
            if (!DialogueStores.TryGetValue(code, out var store))
            {
                store = new CustomDialogueStore(SubtitleUserFiles.DialoguePath(code));
                DialogueStores.Add(code, store);
            }
            return store;
        }

        internal static List<string> GetEditorLanguages()
        {
            var languages = new List<string>();
            foreach (string language in I18n.ScanLanguages())
            {
                string code = NormalizeEditorLanguage(language);
                if (code != null && !languages.Contains(code)) languages.Add(code);
            }
            return languages;
        }

        internal static List<string> GetEditorVoices()
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { DefaultVoice };
            foreach (string language in GetEditorLanguages())
                keys.UnionWith(GetEditorVoices(language));
            keys.UnionWith(VoiceLanguages.MarkedVoiceKeys());
            return SortEditorVoices(keys);
        }

        internal static List<string> GetEditorVoices(string language)
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { DefaultVoice };
            string dir = GetEditorLocaleDirectory(language);
            if (dir != null)
                foreach (var file in EnumerateEditorVoiceFiles(dir)) keys.Add(Path.GetFileNameWithoutExtension(file));
            var store = GetDialogueStore(language);
            if (store != null) keys.UnionWith(store.VoiceKeys());
            foreach (var line in SubtitleEffectRules.SharedLines(language)) keys.Add((string)line["voiceKey"]);
            return SortEditorVoices(keys);
        }

        private static List<string> SortEditorVoices(HashSet<string> keys)
        {
            keys.Remove(DefaultVoice);
            var sorted = new List<string>(keys);
            sorted.Sort(StringComparer.OrdinalIgnoreCase);
            sorted.Insert(0, DefaultVoice);
            return sorted;
        }

        internal static Dictionary<string, List<string>> GetEditorIndex(string language, string voice)
        {
            var index = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var trigger in GetEditorTable(language, voice))
                index.Add(trigger.Key, new List<string>(trigger.Value.Keys));
            GetDialogueStore(language)?.AddKeys(voice, index);
            foreach (var line in SubtitleEffectRules.SharedLines(language))
            {
                if (!string.Equals((string)line["voiceKey"], voice, StringComparison.OrdinalIgnoreCase)) continue;
                string trigger = (string)line["trigger"], id = (string)line["netId"];
                if (!index.TryGetValue(trigger, out var ids)) index[trigger] = ids = new List<string>();
                if (!ids.Exists(key => string.Equals(key, id, StringComparison.OrdinalIgnoreCase))) ids.Add(id);
            }
            return index;
        }

        internal static (List<string> Original, string Edited) GetEditorText(string language, string voice, string trigger, string netId)
        {
            List<string> lines = null;
            if (GetEditorTable(language, voice).TryGetValue(trigger, out var ids))
                ids.TryGetValue(netId, out lines);
            return (lines, EditedText(language, voice, trigger, netId));
        }

        internal static IEnumerable<JObject> ExportEditedLines()
        {
            var languages = new HashSet<string>(GetEditorLanguages(), StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(SubtitleUserFiles.DialogueDirectory))
                foreach (var path in Directory.GetFiles(SubtitleUserFiles.DialogueDirectory, "Volcano.Subtitle.Dialogue.*.json"))
                {
                    string name = Path.GetFileNameWithoutExtension(path);
                    string code = NormalizeEditorLanguage(name.Substring("Volcano.Subtitle.Dialogue.".Length));
                    if (code != null) languages.Add(code);
                }
            foreach (var language in languages)
                foreach (var line in GetDialogueStore(language).Export(language)) yield return line;
        }

        internal static bool SaveEditorText(string language, string voice, string trigger, string netId, string text)
        {
            try
            {
                if (GetDialogueStore(language)?.TrySave(voice, trigger, netId, text) != true) return false;
                if (text == null) SubtitleEffectRules.RemoveSharedText(language, voice, trigger, netId);
                return true;
            }
            catch (Exception error)
            {
                Subtitle.Plugin.Log?.LogWarning("[Subtitle] Could not save dialogue: " + error.Message);
                return false;
            }
        }

        private static string GetEditorLocaleDirectory(string language)
        {
            string code = NormalizeEditorLanguage(language);
            return code == null || string.IsNullOrEmpty(I18n.LocaleRootDir) ? null : Path.Combine(I18n.LocaleRootDir, code);
        }

        private static string[] EnumerateEditorVoiceFiles(string localeDir)
        {
            string dir = Path.Combine(localeDir, "voices");
            if (!Directory.Exists(dir)) dir = Path.Combine(localeDir, "Voices");
            if (!Directory.Exists(dir)) return Array.Empty<string>();
            return Array.FindAll(Directory.GetFiles(dir, "*.json*"), path =>
                string.Equals(Path.GetExtension(path), ".jsonc", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase));
        }

        private static Dictionary<string, Dictionary<string, List<string>>> GetEditorTable(string language, string voice)
        {
            string cacheKey = language + "|" + voice;
            if (EditorTables.TryGetValue(cacheKey, out var cached)) return cached;
            var table = new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string dir = GetEditorLocaleDirectory(language);
                if (dir == null) return table;
                string path = null;
                if (string.Equals(voice, DefaultVoice, StringComparison.OrdinalIgnoreCase))
                    path = Path.Combine(dir, DefaultVoice + ".jsonc");
                else
                    foreach (var file in EnumerateEditorVoiceFiles(dir))
                        if (string.Equals(Path.GetFileNameWithoutExtension(file), voice, StringComparison.OrdinalIgnoreCase))
                        {
                            path = file;
                            break;
                        }
                if (File.Exists(path)) table = ReadVoiceTable(path);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SubtitleSystem] Cannot read subtitle editor source '" + language + "/" + voice + "': " + ex.Message);
            }
            return EditorTables[cacheKey] = table;
        }

        // 读路径→解析→填缓存，任何失败静默返回 false
        private static bool LoadIntoCache(string cacheKey, string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    _failedLoads.Add(cacheKey);
                    return false;
                }

                var table = ReadVoiceTable(path);
                _cache[cacheKey] = table;
                Debug.Log("[SubtitleSystem] Loaded: " + cacheKey + "  from " + path);
                return true;
            }
            catch (Exception ex)
            {
                _failedLoads.Add(cacheKey);
                Debug.LogError("[SubtitleSystem] Load voice '" + cacheKey + "' failed: " + ex);
                return false;
            }
        }

        private static Dictionary<string, Dictionary<string, List<string>>> ReadVoiceTable(string path)
        {
            var json = File.ReadAllText(path);
            // 支持 .jsonc：去注释（逐字符扫描，字符串字面量内的 // 不会被误删）
            json = JsoncUtils.StripJsonComments(json);

            return ParseVoiceTable(JObject.Parse(json));
        }

        internal static Dictionary<string, Dictionary<string, List<string>>> ParseVoiceTable(JObject root, bool strictText = false)
        {
            // phrase -> (id | "General") -> List<string>
            var table = new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.OrdinalIgnoreCase);

            foreach (var phProp in root.Properties())
            {
                var phKey = (phProp.Name ?? "").Trim();
                if (phKey.Length == 0) continue;

                var idMap = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

                var idsObj = phProp.Value as JObject;
                if (idsObj != null)
                {
                    foreach (var idProp in idsObj.Properties())
                    {
                        var idKey = (idProp.Name ?? "").Trim();
                        if (idKey.Length == 0) continue;

                        var list = new List<string>();
                        if (idProp.Value is JArray arr)
                        {
                            foreach (var item in arr)
                            {
                                if (strictText && item.Type != JTokenType.String) continue;
                                var s = item.ToString().Trim();
                                if (!string.IsNullOrWhiteSpace(s)) list.Add(strictText ? SafeCustomDialogue(s) : s);
                            }
                        }
                        else if (!strictText || idProp.Value.Type == JTokenType.String)
                        {
                            var s = idProp.Value != null ? idProp.Value.ToString().Trim() : null;
                            if (!string.IsNullOrWhiteSpace(s)) list.Add(strictText ? SafeCustomDialogue(s) : s);
                        }

                        if (list.Count > 0)
                            idMap[idKey] = list;
                    }
                }

                table[phKey] = idMap;
            }

            return table;
        }
    }
}
