using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Subtitle.Utils;
using UnityEngine;

namespace SubtitleSystem
{
    internal sealed class CharacterDialogue
    {
        private static readonly Dictionary<string, string> Bindings = new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, CharacterDialogue> Packs =
            new Dictionary<string, CharacterDialogue>(StringComparer.OrdinalIgnoreCase);
        private static string s_CharacterDirectory;

        private string _role;
        private int? _roleId;
        private string _nickname;
        private readonly Dictionary<string, Dictionary<string, Dictionary<string, List<string>>>> _voices =
            new Dictionary<string, Dictionary<string, Dictionary<string, List<string>>>>(StringComparer.OrdinalIgnoreCase);

        internal string Identity { get; private set; }

        internal static bool Bind(string profileId, string modId, string characterId)
        {
            if (string.IsNullOrWhiteSpace(profileId) || !IsIdentifier(modId) || !IsIdentifier(characterId)) return false;
            string identity = modId + "/" + characterId;
            if (Bindings.TryGetValue(profileId, out var bound)) return Same(bound, identity);
            Bindings.Add(profileId, identity);
            return true;
        }

        internal static bool Unbind(string profileId, string modId, string characterId)
        {
            return profileId != null && Bindings.TryGetValue(profileId, out var bound) &&
                   Same(bound, modId + "/" + characterId) && Bindings.Remove(profileId);
        }

        internal static void ClearBindings() => Bindings.Clear();

        internal static void Invalidate()
        {
            s_CharacterDirectory = null;
            Packs.Clear();
        }

        internal static bool HasPacks
        {
            get { EnsureLoaded(); return Packs.Count != 0; }
        }

        internal static CharacterDialogue Resolve(string profileId, string role, int? roleId, string nickname)
        {
            EnsureLoaded();
            if (Packs.Count == 0) return null;
            if (profileId != null && Bindings.TryGetValue(profileId, out var identity))
                return Packs.TryGetValue(identity, out var bound) ? bound : null;

            CharacterDialogue match = null;
            foreach (var pack in Packs.Values)
            {
                if (pack._role == null && !pack._roleId.HasValue && pack._nickname == null) continue;
                if (pack._role != null && !Same(pack._role, role)) continue;
                if (pack._roleId.HasValue && pack._roleId != roleId) continue;
                if (pack._nickname != null && !Same(pack._nickname, nickname)) continue;
                if (match != null)
                {
                    if (LogThrottle.Allow("characters.ambiguous", 15))
                        Debug.LogWarning("[Subtitle] Ambiguous character dialogue match: " + match.Identity + " / " + pack.Identity);
                    return null;
                }
                match = pack;
            }
            return match;
        }

        internal bool TryGetLines(string voice, string trigger, string key, out List<string> lines)
        {
            lines = null;
            return key != null && _voices.TryGetValue(voice, out var phrases) &&
                   phrases.TryGetValue(trigger, out var ids) && ids.TryGetValue(key, out lines);
        }

        internal static void EnsureLoaded()
        {
            string locale = I18n.CurrentLanguage ?? I18n.DefaultLanguage;
            string root = I18n.LocaleRootDir;
            string directory = !IsIdentifier(locale) || string.IsNullOrEmpty(root) ? "" : Path.Combine(root, locale, "characters");
            if (s_CharacterDirectory == directory) return;
            Packs.Clear();
            s_CharacterDirectory = directory;
            if (!Directory.Exists(directory)) return;
            try
            {
                foreach (var modDirectory in Directory.GetDirectories(directory))
                {
                    string modId = Path.GetFileName(modDirectory);
                    if (!IsIdentifier(modId)) continue;
                    foreach (var file in Directory.GetFiles(modDirectory, "*.jsonc"))
                        LoadPack(file, modId);
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Subtitle] Cannot scan character dialogue packs: " + error.Message);
            }
        }

        private static void LoadPack(string file, string modId)
        {
            try
            {
                var root = JObject.Parse(JsoncUtils.StripJsonComments(File.ReadAllText(file)));
                string characterId = Path.GetFileNameWithoutExtension(file);
                if (!IsIdentifier(characterId) || !Same(modId, ReadString(root["modId"])) ||
                    !Same(characterId, ReadString(root["characterId"])) || !(root["voices"] is JObject voices))
                    throw new InvalidDataException("modId and characterId must match the path, and voices must be an object.");

                var pack = new CharacterDialogue { Identity = modId + "/" + characterId };
                if (root.TryGetValue("match", out var selector))
                {
                    if (!(selector is JObject match)) throw new InvalidDataException("match must be an object.");
                    foreach (var field in match.Properties())
                    {
                        switch (field.Name)
                        {
                            case "role": pack._role = ReadString(field.Value) ?? throw new InvalidDataException("Invalid match.role."); break;
                            case "nickname": pack._nickname = ReadString(field.Value) ?? throw new InvalidDataException("Invalid match.nickname."); break;
                            case "roleId" when field.Value.Type == JTokenType.Integer: pack._roleId = (int)field.Value; break;
                            default: throw new InvalidDataException("Invalid character match field " + field.Name);
                        }
                    }
                    if (pack._role == null && !pack._roleId.HasValue)
                        throw new InvalidDataException("match requires role or roleId.");
                }

                foreach (var voice in voices.Properties())
                    if (voice.Value is JObject phrases)
                        pack._voices[voice.Name.Trim()] = PhraseSubtitle.ParseVoiceTable(phrases, strictText: true);
                Packs.Add(pack.Identity, pack);
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Subtitle] Cannot load character dialogue " + file + ": " + error.Message);
            }
        }

        private static string ReadString(JToken value)
        {
            var text = value?.Type == JTokenType.String ? ((string)value)?.Trim() : null;
            return string.IsNullOrEmpty(text) ? null : text;
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static bool IsIdentifier(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 100 || value[0] == '.' || value[value.Length - 1] == '.') return false;
            foreach (char ch in value)
                if (!(ch >= 'a' && ch <= 'z') && !(ch >= 'A' && ch <= 'Z') && !(ch >= '0' && ch <= '9') &&
                    ch != '-' && ch != '_' && ch != '.') return false;
            return true;
        }
    }
}
