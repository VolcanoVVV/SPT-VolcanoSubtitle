using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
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

        // 跨语言最终兜底的缓存键（带 @ 避免与真实声线名冲突）
        private const string FallbackChCacheKey = "default_voice@fallback_ch";

        // 缓存：voiceKey -> phrase(trigger) -> (netId | General) -> List<string>
        private static Dictionary<string, Dictionary<string, Dictionary<string, List<string>>>> _cache =
            new Dictionary<string, Dictionary<string, Dictionary<string, List<string>>>>(StringComparer.OrdinalIgnoreCase);
        // 缺失或损坏的声线也缓存，切换语言/手动重载时允许重新读取。
        private static readonly HashSet<string> _failedLoads = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Dictionary<string, Dictionary<string, List<string>>>> EditorTables =
            new Dictionary<string, Dictionary<string, Dictionary<string, List<string>>>>(StringComparer.OrdinalIgnoreCase);

        static PhraseSubtitle()
        {
            // 预加载 default（可选）
            EnsureLoaded(DefaultVoice);
        }

        internal static string GetExactLineForEditor(string voiceKey, string trigger, string netId)
        {
            string voice = NormalizeVoice(voiceKey);
            EnsureLoaded(voice);
            return TryGetLines(voice, trigger, netId, out var lines) ? lines[0] : null;
        }

        public static void InvalidateCache()
        {
            _cache.Clear();
            _failedLoads.Clear();
            foreach (var store in DialogueStores.Values) store.Invalidate();
            EditorTables.Clear();
            CharacterDialogue.Invalidate();
        }

        private enum LineSource { CharacterExact, CharacterGeneral, VoiceExact, VoiceGeneral, DefaultExact, DefaultGeneral, ChineseExact, ChineseGeneral, Missing, Filtered, DefaultFiltered }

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

            if (IsNonDefaultLanguage() && EnsureFallbackChLoaded())
            {
                if (exact && TryGetLines(FallbackChCacheKey, trigger, netId, out lines)) return LineSource.ChineseExact;
                if (general && TryGetLines(FallbackChCacheKey, trigger, "General", out lines)) return LineSource.ChineseGeneral;
            }
            return LineSource.Missing;
        }

        private static bool TryGetLines(string voice, string trigger, string key, out List<string> lines)
        {
            lines = null;
            if (string.IsNullOrEmpty(key)) return false;
            string edited = voice == FallbackChCacheKey ? null : CurrentDialogueStore?.Get(voice, trigger, key);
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
                source == LineSource.DefaultGeneral || source == LineSource.ChineseGeneral;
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
                if (CurrentDialogueStore?.Get(keyVoice, p, keyId) != null)
                    return "CUSTOM: " + (I18n.CurrentLanguage ?? I18n.DefaultLanguage) + " / " + keyVoice + " / " + p + " / #" + keyId;
            }
            switch (source)
            {
                case LineSource.VoiceExact: return "VOICE: " + voice + ".jsonc / " + p + " / #" + n;
                case LineSource.VoiceGeneral: return "VOICE GENERAL: " + voice + ".jsonc / " + p;
                case LineSource.DefaultExact: return "DEFAULT: Default_Voice.jsonc / " + p + " / #" + n;
                case LineSource.DefaultGeneral: return "DEFAULT GENERAL: Default_Voice.jsonc / " + p;
                case LineSource.ChineseExact: return "DEFAULT CH: ch/Default_Voice.jsonc / " + p + " / #" + n;
                case LineSource.ChineseGeneral: return "DEFAULT CH GENERAL: ch/Default_Voice.jsonc / " + p;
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

        // 跨语言最终兜底：加载 ch 目录的 Default_Voice.jsonc，目录或文件缺失时静默失败
        private static bool EnsureFallbackChLoaded()
        {
            if (_cache.ContainsKey(FallbackChCacheKey)) return true;
            if (_failedLoads.Contains(FallbackChCacheKey)) return false;

            string dir = Subtitle.Config.PhraseFilterManager.DefaultLocalesDir;
            if (string.IsNullOrEmpty(dir))
            {
                _failedLoads.Add(FallbackChCacheKey);
                return false;
            }
            return LoadIntoCache(FallbackChCacheKey, Path.Combine(dir, DefaultVoice + ".jsonc"));
        }

        // 当前语言为空视为默认语言，此时不启用跨语言兜底
        private static bool IsNonDefaultLanguage()
        {
            string lang = I18n.CurrentLanguage;
            return !string.IsNullOrEmpty(lang)
                && !string.Equals(lang, I18n.DefaultLanguage, StringComparison.OrdinalIgnoreCase);
        }

        private static CustomDialogueStore CurrentDialogueStore =>
            GetDialogueStore(I18n.CurrentLanguage ?? I18n.DefaultLanguage);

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
                store = new CustomDialogueStore(Path.Combine(BepInEx.Paths.ConfigPath, "Volcano.Subtitle.Dialogue." + code + ".json"));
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
            return index;
        }

        internal static (List<string> Original, string Edited) GetEditorText(string language, string voice, string trigger, string netId)
        {
            List<string> lines = null;
            if (GetEditorTable(language, voice).TryGetValue(trigger, out var ids))
                ids.TryGetValue(netId, out lines);
            return (lines, GetDialogueStore(language)?.Get(voice, trigger, netId));
        }

        internal static bool SaveEditorText(string language, string voice, string trigger, string netId, string text) =>
            GetDialogueStore(language)?.TrySave(voice, trigger, netId, text) == true;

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
