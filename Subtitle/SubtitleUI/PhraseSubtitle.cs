using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using VoiceTable = System.Collections.Generic.Dictionary<string, System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<string>>>;
using System.IO;
using System.Linq;
using UnityEngine;
using Subtitle.Utils;

namespace SubtitleSystem
{
    public static partial class PhraseSubtitle
    {
        private const string DefaultVoice = "Default_Voice";
        private const string UnidentifiedVoice = "_default";
        private static readonly Dictionary<string, CustomDialogueStore> DialogueStores =
            new Dictionary<string, CustomDialogueStore>(StringComparer.OrdinalIgnoreCase);

        // The main thread owns the language map, negative lookups and editor indexes.
        // The worker publishes tables and one negative lookup for the unidentified speaker.
        private sealed class LanguageLibrary
        {
            internal readonly ConcurrentDictionary<string, VoiceTable> Tables =
                new ConcurrentDictionary<string, VoiceTable>(StringComparer.OrdinalIgnoreCase);
            internal volatile bool MissingUnidentifiedVoice;
            internal readonly HashSet<string> EditorMissing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            internal readonly HashSet<string> Missing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            internal readonly Dictionary<string, KeyValuePair<string, string[]>[]> Sorted =
                new Dictionary<string, KeyValuePair<string, string[]>[]>(StringComparer.OrdinalIgnoreCase);
        }

        private static volatile Dictionary<string, LanguageLibrary> _libraries =
            new Dictionary<string, LanguageLibrary>(StringComparer.OrdinalIgnoreCase);
        private static readonly VoiceTable Empty = new VoiceTable(StringComparer.OrdinalIgnoreCase);

        private static LanguageLibrary Library(string language)
        {
            if (!_libraries.TryGetValue(language, out var library))
                _libraries.Add(language, library = new LanguageLibrary());
            return library;
        }

        internal static void InvalidateEditorIndexes()
        {
            foreach (var library in _libraries.Values) library.Sorted.Clear();
        }

        private static Task _warmup = Task.CompletedTask;
        private static Task<string> _glyphs;
        internal static string FrequentGlyphs
        {
            get
            {
                var job = _glyphs;
                return job != null && job.Status == TaskStatus.RanToCompletion ? job.Result : null;
            }
        }

        // Capture configuration on the game thread. Serialize changes from a preset
        // so two channels enabling the same language never parse its banks twice.
        internal static Task WarmCurrentLocaleAsync(bool originalsOnly = false)
        {
            var primary = BilingualSubtitles.PrimaryLanguage;
            bool Wanted(string lang) =>
                BilingualSubtitles.ShouldShow(BilingualSubtitles.Mode(Subtitle.Config.Settings.Channel.Subtitle), primary, lang) ||
                BilingualSubtitles.ShouldShow(BilingualSubtitles.Mode(Subtitle.Config.Settings.Channel.Danmaku), primary, lang) ||
                BilingualSubtitles.ShouldShow(BilingualSubtitles.Mode(Subtitle.Config.Settings.Channel.World3D), primary, lang);
            var directory = originalsOnly ? null : GetEditorLocaleDirectory(primary);
            var en = Wanted("en") ? GetEditorLocaleDirectory("en") : null;
            var ru = Wanted("ru") ? GetEditorLocaleDirectory("ru") : null;
            if (directory == null && en == null && ru == null) return _warmup;
            var resolve = en != null || ru != null ? VoiceLanguages.CaptureResolver() : null;
            var generation = _libraries;
            var primaryLibrary = Library(primary);
            var cache = primaryLibrary.Tables;
            var english = en == null ? null : Library("en").Tables;
            var russian = ru == null ? null : Library("ru").Tables;
            var previous = _warmup;
            var job = Task.Run(async () =>
            {
                await previous.ConfigureAwait(false);
                void Warm(ConcurrentDictionary<string, VoiceTable> target, string key, string path)
                {
                    if (target.ContainsKey(key)) return;
                    try
                    {
                        if (File.Exists(path)) target.TryAdd(key, ReadVoiceTable(path));
                    }
                    catch (Exception) { /* Keep normal error reporting on first use. */ }
                }

                void WarmDirectory(string dir, string language)
                {
                    if (dir == null || !ReferenceEquals(generation, _libraries)) return;
                    if (language == null) Warm(cache, DefaultVoice, Path.Combine(dir, DefaultVoice + ".jsonc"));
                    string[] paths;
                    try { paths = EnumerateEditorVoiceFiles(dir); }
                    catch (Exception) { return; }
                    bool unidentifiedFound = false;
                    foreach (var path in paths)
                    {
                        if (!ReferenceEquals(generation, _libraries)) return;
                        string key = Path.GetFileNameWithoutExtension(path);
                        if (string.Equals(key, DefaultVoice, StringComparison.OrdinalIgnoreCase)) continue;
                        if (language == null)
                        {
                            if (string.Equals(key, UnidentifiedVoice, StringComparison.OrdinalIgnoreCase))
                                unidentifiedFound = true;
                            Warm(cache, key, path);
                        }
                        else if (resolve(key) == language) Warm(language == "en" ? english : russian, key, path);
                    }
                    // An unknown player uses "_default" before Default_Voice.
                    // Only a successful directory listing can prove the former
                    // absent. A present but malformed bank still gets a retry.
                    if (language == null && paths.Length != 0)
                        primaryLibrary.MissingUnidentifiedVoice = !unidentifiedFound;
                }
                WarmDirectory(directory, null);
                WarmDirectory(en, "en");
                WarmDirectory(ru, "ru");
                if (directory == null || !ReferenceEquals(generation, _libraries)) return null;
                return RankGlyphs(cache.Values);
            });
            if (directory != null) _glyphs = job;
            return _warmup = job;
        }

        // No Unity calls here. Use the tables already parsed on the locale worker.
        // General usually duplicates the numbered variants of the same phrase.
        internal static string RankGlyphs(IEnumerable<VoiceTable> tables)
        {
            var counts = new Dictionary<char, int>();
            foreach (var table in tables)
            foreach (var ids in table.Values)
            foreach (var pair in ids)
            {
                if (ids.Count > 1 && string.Equals(pair.Key, "General", StringComparison.OrdinalIgnoreCase))
                    continue;
                foreach (string line in pair.Value)
                {
                    bool tag = false;
                    foreach (char ch in line)
                    {
                        if (ch == '<') tag = true;
                        else if (ch == '>') tag = false;
                        else if (!tag && !char.IsControl(ch) && !char.IsWhiteSpace(ch) && !char.IsSurrogate(ch))
                        {
                            counts.TryGetValue(ch, out int count);
                            counts[ch] = count + 1;
                        }
                    }
                }
            }
            var chars = new List<char>(counts.Keys);
            chars.Sort((a, b) =>
            {
                int order = counts[b].CompareTo(counts[a]);
                return order != 0 ? order : a.CompareTo(b);
            });
            return new string(chars.ToArray(), 0, Math.Min(320, chars.Count));
        }

        internal static int Generation { get; private set; }

        public static void InvalidateCache()
        {
            // An in-flight parse from the previous language cannot publish into the new cache.
            Generation++;
            _libraries = new Dictionary<string, LanguageLibrary>(StringComparer.OrdinalIgnoreCase);
            foreach (var store in DialogueStores.Values) store.Invalidate();
            _warmup = Task.CompletedTask;
            _glyphs = null;
            CharacterDialogue.Invalidate();
        }

        internal enum LineSource { CharacterExact, CharacterGeneral, VoiceExact, VoiceGeneral, DefaultExact, DefaultGeneral, Missing, Filtered, DefaultFiltered }

        public static string GetSubtitleForChannel(string channel, string voiceKey, string phrase, string netId)
        {
            if (string.IsNullOrWhiteSpace(phrase)) return I18n.Text("Phrase.UnknownVoice", "(未知语音)");
            var voice = NormalizeVoice(voiceKey);
            var source = new EventLookup().Resolve(channel, voice, phrase.Trim(), netId?.Trim(), out var lines);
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
            CharacterDialogue character, out RecentLine recent) =>
            ResolveEvent(voiceKey, phrase, netId, subtitleEnabled, danmakuEnabled, bubbleEnabled, character,
                out recent, out _);

        internal struct EventSources
        {
            internal LineSource Subtitle, Danmaku, Bubble, Best;
        }

        internal static (string Subtitle, string Danmaku, string World3D) ResolveEvent(
            string voiceKey, string phrase, string netId, bool subtitleEnabled, bool danmakuEnabled, bool bubbleEnabled,
            CharacterDialogue character, out RecentLine recent, out EventSources sources)
        {
            recent = default;
            sources = default;
            if (string.IsNullOrWhiteSpace(phrase))
            {
                sources.Best = LineSource.Missing;
                string unknown = I18n.Text("Phrase.UnknownVoice", "(未知语音)");
                return (subtitleEnabled ? unknown : null, danmakuEnabled ? unknown : null, bubbleEnabled ? unknown : null);
            }

            string voice = NormalizeVoice(voiceKey);
            phrase = phrase.Trim();
            netId = netId?.Trim();
            // The three filters stay independent. A line and its user overrides
            // are looked up at most once during this event, even on a miss.
            var lookup = new EventLookup();
            List<string> subLines = null, dmLines = null, bubbleLines = null;
            var sub = subtitleEnabled ? lookup.Resolve("Subtitle", voice, phrase, netId, out subLines, character) : LineSource.Filtered;
            var dm = danmakuEnabled ? lookup.Resolve("Danmaku", voice, phrase, netId, out dmLines, character) : LineSource.Filtered;
            var bubble = bubbleEnabled ? lookup.Resolve("World3D", voice, phrase, netId, out bubbleLines, character) : LineSource.Filtered;

            // Use the most specific source allowed by an enabled channel. A channel which
            // rejected that source cannot substitute a different caption for the same clip.
            var best = sub <= dm ? sub : dm;
            if (bubble < best) best = bubble;
            sources = new EventSources { Subtitle = sub, Danmaku = dm, Bubble = bubble, Best = best };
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

        // Voice.Name in these 5.0 banks differs from the customization key used by the
        // locale files. A directly installed bank or edited line still takes precedence.
        private static readonly Dictionary<string, string> AssetVoices =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Bear_Vitaly"] = "Bear_4", ["Usec_Rob"] = "Usec_7",
                ["BigPipe"] = "BossBigPipe", ["BirdEye"] = "BossBirdEye",
                ["Killa"] = "BossKilla", ["Knight"] = "BossKnight", ["Tagilla"] = "BossTagilla"
            };

        internal static string PlaybackVoice(string voice, string role, string trigger, string id)
        {
            // The Scourge and Wedge assets both identify themselves as Boss_Wedge.
            // Never guess from the bank name alone or remap Scourge's guards.
            if (string.Equals(voice, "Boss_Wedge", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(role, "bossScourgeEventLab", StringComparison.OrdinalIgnoreCase))
                return "BossScourge";
            if (voice == null || !AssetVoices.TryGetValue(voice, out var canonical)) return voice;
            string language = BilingualSubtitles.PrimaryLanguage;
            EnsureLoaded(voice);
            return Library(language).Tables.ContainsKey(voice) ||
                EditedText(language, voice, trigger, id) != null || EditedText(language, voice, trigger, "General") != null
                ? voice : canonical;
        }

        private static string NormalizeVoice(string key) =>
            string.IsNullOrWhiteSpace(key) ? DefaultVoice : key.Trim().ToLowerInvariant();

        private struct EventLookup
        {
            private Bank _voice, _fallback;

            internal LineSource Resolve(string channel, string voice, string trigger, string netId,
                out List<string> lines, CharacterDialogue character = null)
            {
                lines = null;
                Subtitle.Config.PhraseFilterManager.GetAllowFlags(channel, voice, trigger, netId, out bool exact, out bool general);
                if (!exact && !general) return LineSource.Filtered;
                if (character != null)
                {
                    if (exact && character.TryGetLines(voice, trigger, netId, out lines)) return LineSource.CharacterExact;
                    if (general && character.TryGetLines(voice, trigger, "General", out lines)) return LineSource.CharacterGeneral;
                }
                if (exact && _voice.Read(voice, trigger, netId, false, out lines)) return LineSource.VoiceExact;
                if (general && _voice.Read(voice, trigger, "General", true, out lines)) return LineSource.VoiceGeneral;

                Subtitle.Config.PhraseFilterManager.GetAllowFlags(channel, DefaultVoice, trigger, netId, out exact, out general);
                if (!exact && !general) return LineSource.DefaultFiltered;
                if (exact && _fallback.Read(DefaultVoice, trigger, netId, false, out lines)) return LineSource.DefaultExact;
                if (general && _fallback.Read(DefaultVoice, trigger, "General", true, out lines)) return LineSource.DefaultGeneral;
                // Stock defaults contain General, not every possible clip number. An
                // existing line vetoed by a channel is not an untranslated recording.
                if ((!general && _fallback.Read(DefaultVoice, trigger, "General", true, out _)) ||
                    (!exact && _fallback.Read(DefaultVoice, trigger, netId, false, out _)))
                    return LineSource.DefaultFiltered;
                return LineSource.Missing;
            }

            private struct Bank
            {
                private bool _readExact, _readGeneral;
                private List<string> _exact, _general;

                internal bool Read(string voice, string trigger, string key, bool general, out List<string> lines)
                {
                    if (!_readExact && !_readGeneral) EnsureLoaded(voice);
                    if (general)
                    {
                        if (!_readGeneral) _general = FindLines(voice, trigger, key);
                        _readGeneral = true;
                        lines = _general;
                    }
                    else
                    {
                        if (!_readExact) _exact = FindLines(voice, trigger, key);
                        _readExact = true;
                        lines = _exact;
                    }
                    return lines != null && lines.Count != 0;
                }
            }
        }

        private static List<string> FindLines(string voice, string trigger, string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            string language = BilingualSubtitles.PrimaryLanguage;
            string edited = EditedText(language, voice, trigger, key);
            if (edited != null) return new List<string> { SafeCustomDialogue(edited) };
            return Library(language).Tables.TryGetValue(voice, out var table) && table.TryGetValue(trigger, out var ids) &&
                ids.TryGetValue(key, out var lines) ? lines : null;
        }

        internal static string SafeCustomDialogue(string text) => text.Replace('<', '＜').Replace('>', '＞');

        private static string RenderLine(LineSource source, List<string> lines, string voice, string trigger, string netId)
        {
            if (source >= LineSource.Filtered) return null;
            if (source == LineSource.Missing)
            {
                if (LogThrottle.Allow("voice.missing", 30))
                    Debug.LogWarning($"[SubtitleSystem] Miss voice='{voice}' phrase='{trigger}' netId='{netId}' locale='{BilingualSubtitles.PrimaryLanguage}'.");
                // If the locale itself is incomplete, retain Missing in diagnostics.
                // UI descriptions with configuration advice are unsuitable as captions.
                var label = I18n.Text("PhraseFilter.Trigger." + trigger, null);
                if (!string.IsNullOrWhiteSpace(label) && trigger != "OnAgony" && trigger != "OnBeingHurt" &&
                    trigger != "OnBreath" && trigger != "None" && trigger != "PhraseNone")
                    return "[" + SafeCustomDialogue(label) + "]";
                return I18n.Text("Phrase.MissingText", "(indistinct speech)");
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
            var source = new EventLookup().Resolve(channel, voice, p, n, out _, character);
            return DescribeSource(source, voiceKey, p, n, character);
        }

        internal static string DescribeSource(LineSource source, string voiceKey, string phrase, string netId,
            CharacterDialogue character)
        {
            string voice = NormalizeVoice(voiceKey);
            string p = phrase?.Trim() ?? "";
            string n = netId?.Trim();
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

        internal static string DescribeRejectedSource(LineSource source)
        {
            if (source == LineSource.Filtered) return "FILTER: PhraseFilter";
            if (source == LineSource.DefaultFiltered) return "FILTER: Default_Voice disabled";
            return "FILTER: shared dialogue source";
        }

        // ================= 内部实现 =================

        // 确保某个 voiceKey 的文件已加载到缓存
        private static void EnsureLoaded(string voiceKey)
        {
            var library = Library(BilingualSubtitles.PrimaryLanguage);
            if (library.MissingUnidentifiedVoice &&
                string.Equals(voiceKey, UnidentifiedVoice, StringComparison.OrdinalIgnoreCase)) return;
            bool hit = library.Tables.ContainsKey(voiceKey);
            if (SubtitlePerformance.Enabled) SubtitlePerformance.Cache(hit);
            if (hit || library.Missing.Contains(voiceKey)) return;

            using (SubtitlePerformance.Measure(PerfPart.ReadTable))
            {
                try
                {
                    string path = string.Equals(voiceKey, DefaultVoice, StringComparison.OrdinalIgnoreCase)
                        ? Subtitle.Config.PhraseFilterManager.ResolveCurrentLocaleFile(DefaultVoice + ".jsonc")
                        : Subtitle.Config.PhraseFilterManager.ResolveCurrentLocaleVoiceFile(voiceKey);
                    if (File.Exists(path))
                    {
                        library.Tables.TryAdd(voiceKey, ReadVoiceTable(path));
                        return;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogError("[SubtitleSystem] Load voice '" + voiceKey + "' failed: " + ex);
                }
                library.Missing.Add(voiceKey);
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

        internal static void WarmCustomDialogue(string language) => GetDialogueStore(language)?.TryLoad();

        private static CustomDialogueStore GetDialogueStore(string language)
        {
            if (language != null && DialogueStores.TryGetValue(language, out var existing)) return existing;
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

        internal static void SortNetIdList(List<string> ids)
        {
            if (ids == null || ids.Count <= 1) return;
            bool hasGeneral = ids.Any(s => string.Equals(s, "General", StringComparison.OrdinalIgnoreCase));
            var rest = new List<string>();
            for (int i = 0; i < ids.Count; i++)
            {
                string id = ids[i];
                if (string.Equals(id, "General", StringComparison.OrdinalIgnoreCase)) continue;
                rest.Add(id);
            }
            rest.Sort(CompareNetId);

            ids.Clear();
            if (hasGeneral) ids.Add("General");
            ids.AddRange(rest);
        }

        private static int CompareNetId(string a, string b)
        {
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return 0;
            int ai, bi;
            bool aNum = int.TryParse(a, out ai);
            bool bNum = int.TryParse(b, out bi);
            if (aNum && bNum) return ai.CompareTo(bi);
            if (aNum != bNum) return aNum ? -1 : 1;
            return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        }

        // F9 can rerun a query for every edit. Build the display order once,
        // independently from the writable per-user text and per-channel filter state.
        internal static KeyValuePair<string, string[]>[] SortedEditorIndex(string language, string voice)
        {
            var library = Library(language);
            if (library.Sorted.TryGetValue(voice, out var sorted)) return sorted;
            if (library.EditorMissing.Contains(voice) && library.Tables.ContainsKey(voice))
                library.EditorMissing.Remove(voice);
            var index = GetEditorIndex(language, voice);
            sorted = new KeyValuePair<string, string[]>[index.Count];
            int position = 0;
            foreach (var group in index.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
            {
                SortNetIdList(group.Value);
                sorted[position++] = new KeyValuePair<string, string[]>(group.Key, group.Value.ToArray());
            }
            // A background load may have filled a bank that the editor missed.
            if (library.EditorMissing.Contains(voice)) return sorted;
            return library.Sorted[voice] = sorted;
        }

        internal static (List<string> Original, string Edited) GetEditorText(string language, string voice, string trigger, string netId, bool playback = false)
        {
            List<string> lines = null;
            if (GetEditorTable(language, voice, playback).TryGetValue(trigger, out var ids))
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
                Library(language).Sorted.Remove(voice);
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

        private static VoiceTable GetEditorTable(string language, string voice, bool playback = false)
        {
            if (string.IsNullOrEmpty(language) || string.IsNullOrEmpty(voice)) return Empty;
            var library = Library(language);
            bool hit = library.Tables.TryGetValue(voice, out var cached);
            if (playback && SubtitlePerformance.Enabled) SubtitlePerformance.Cache(hit);
            if (hit) return cached;
            if (library.EditorMissing.Contains(voice)) return Empty;
            using (playback ? SubtitlePerformance.Measure(PerfPart.ReadTable) : default)
            {
                try
                {
                    string dir = GetEditorLocaleDirectory(language);
                    if (dir == null) return Empty;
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
                    if (File.Exists(path))
                        return library.Tables.GetOrAdd(voice, ReadVoiceTable(path));
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[SubtitleSystem] Cannot read subtitle editor source '" + language + "/" + voice + "': " + ex.Message);
                }
                library.EditorMissing.Add(voice);
                return Empty;
            }
        }

        // Filter previews may explicitly request an English fallback or a legacy
        // array-based file. Never publish those under the current playback language.
        internal static VoiceTable TableForFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            var folder = Path.GetDirectoryName(path);
            var voice = Path.GetFileNameWithoutExtension(path);
            string ext = Path.GetExtension(path);
            bool jsonc = string.Equals(ext, ".jsonc", StringComparison.OrdinalIgnoreCase);
            if (!jsonc && !string.Equals(ext, ".json", StringComparison.OrdinalIgnoreCase)) return null;
            bool isDefault = string.Equals(voice, DefaultVoice, StringComparison.OrdinalIgnoreCase);
            bool inVoices = string.Equals(Path.GetFileName(folder), "voices", StringComparison.OrdinalIgnoreCase);
            if (isDefault == inVoices || (isDefault && !jsonc)) return null;
            if (inVoices) folder = Path.GetDirectoryName(folder);
            var language = Path.GetFileName(folder);
            var expected = GetEditorLocaleDirectory(language);
            if (expected == null || !string.Equals(Path.GetFullPath(folder), Path.GetFullPath(expected),
                StringComparison.OrdinalIgnoreCase)) return null;
            var tables = Library(language).Tables;
            if (!tables.TryGetValue(voice, out var table))
            {
                try { table = tables.GetOrAdd(voice, ReadVoiceTable(path)); }
                catch (Exception) { return null; } // Filter has a legacy encoding fallback.
            }
            return table is LegacyVoiceTable ? null : table;
        }

        // Legacy triggers and empty recordings need the filter reader to retain all IDs.
        private sealed class LegacyVoiceTable : VoiceTable
        {
            internal LegacyVoiceTable() : base(StringComparer.OrdinalIgnoreCase) { }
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
            VoiceTable table = new VoiceTable(StringComparer.OrdinalIgnoreCase);
            foreach (var property in root.Properties())
                if (!(property.Value is JObject)) { table = new LegacyVoiceTable(); break; }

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

                if (idsObj != null && idMap.Count != idsObj.Count && !(table is LegacyVoiceTable))
                {
                    var legacy = new LegacyVoiceTable();
                    foreach (var pair in table) legacy.Add(pair.Key, pair.Value);
                    table = legacy;
                }
                table[phKey] = idMap;
            }

            return table;
        }
    }
}
