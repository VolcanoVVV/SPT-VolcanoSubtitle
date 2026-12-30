using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Subtitle.Utils;
using UnityEngine;

namespace SubtitleSystem
{
    internal sealed class CustomDialogueStore
    {
        internal const int MaxLength = 1024;
        private readonly string _path;
        private JObject _entries;
        private bool _loadFailed;

        internal CustomDialogueStore(string path) { _path = path; }

        internal void Invalidate()
        {
            _entries = null;
            _loadFailed = false;
        }

        internal string Get(string voice, string trigger, string netId)
        {
            if (netId == null || !TryLoad()) return null;
            var line = Find(Find(Find(_entries, voice) as JObject, trigger) as JObject, netId);
            if (line?.Type != JTokenType.String) return null;
            string text = ((string)line).Trim();
            return text.Length > 0 && text.Length <= MaxLength ? text : null;
        }

        internal IEnumerable<JObject> Export(string language)
        {
            if (!TryLoad()) yield break;
            foreach (var voice in _entries.Properties())
                if (voice.Value is JObject triggers)
                    foreach (var trigger in triggers.Properties())
                        if (trigger.Value is JObject lines)
                            foreach (var line in lines.Properties())
                            {
                                string text = Get(voice.Name, trigger.Name, line.Name);
                                if (text != null) yield return SubtitleEffectRules.Line(language, voice.Name, trigger.Name, line.Name, text);
                            }
        }

        internal IEnumerable<string> VoiceKeys()
        {
            if (TryLoad())
                foreach (var voice in _entries.Properties())
                    if (voice.Value is JObject) yield return voice.Name;
        }

        internal void AddKeys(string voice, Dictionary<string, List<string>> index)
        {
            if (!TryLoad() || !(Find(_entries, voice) is JObject triggers)) return;
            foreach (var trigger in triggers.Properties())
            {
                if (!(trigger.Value is JObject lines)) continue;
                foreach (var line in lines.Properties())
                {
                    if (Get(voice, trigger.Name, line.Name) == null) continue;
                    if (!index.TryGetValue(trigger.Name, out var keys))
                        index[trigger.Name] = keys = new List<string>();
                    if (!keys.Exists(key => string.Equals(key, line.Name, StringComparison.OrdinalIgnoreCase)))
                        keys.Add(line.Name);
                }
            }
        }

        // A null text restores the original. Commit the in-memory copy only after the file is safe.
        internal bool TrySave(string voice, string trigger, string netId, string text)
        {
            if (string.IsNullOrWhiteSpace(voice) || string.IsNullOrWhiteSpace(trigger) ||
                string.IsNullOrWhiteSpace(netId) || (text != null &&
                    (string.IsNullOrWhiteSpace(text) || text.Length > MaxLength))) return false;

            Invalidate();
            if (!TryLoad()) return false;
            var next = (JObject)_entries.DeepClone();
            var voices = Find(next, voice) as JObject;
            var lines = Find(voices, trigger) as JObject;
            if (text == null)
            {
                if (!(Find(lines, netId)?.Parent is JProperty line)) return true;
                line.Remove();
                if (!lines.HasValues) lines.Parent.Remove();
                if (!voices.HasValues) voices.Parent.Remove();
            }
            else
            {
                if (voices == null) Put(next, voice, voices = new JObject());
                if (lines == null) Put(voices, trigger, lines = new JObject());
                Put(lines, netId, new JValue(text.Trim()));
            }

            string temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                File.WriteAllText(temp, next.ToString());
                if (File.Exists(_path)) File.Replace(temp, _path, null);
                else File.Move(temp, _path);
                _entries = next;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SubtitleSystem] Cannot save custom dialogue: " + ex.Message);
                return false;
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        internal bool TryLoad()
        {
            if (_entries != null) return true;
            if (_loadFailed) return false;
            try
            {
                _entries = File.Exists(_path)
                    ? JObject.Parse(JsoncUtils.StripJsonComments(File.ReadAllText(_path)))
                    : new JObject();
                return true;
            }
            catch (Exception ex)
            {
                _loadFailed = true;
                if (LogThrottle.Allow("custom.dialogue.load", 30))
                    Debug.LogWarning("[SubtitleSystem] Cannot read custom dialogue: " + ex.Message);
                return false;
            }
        }

        private static JToken Find(JObject parent, string key) =>
            parent?.GetValue(key, StringComparison.OrdinalIgnoreCase);

        private static void Put(JObject parent, string key, JToken value)
        {
            if (Find(parent, key) is JToken old) old.Replace(value);
            else parent.Add(key, value);
        }
    }
}
