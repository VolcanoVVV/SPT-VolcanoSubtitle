using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Subtitle.Utils
{
    internal static class PresetFiles
    {
        internal const string DialogueFormat = "volcano.subtitle.dialogue";
        internal const string FilterFormat = "volcano.subtitle.filters";
        internal static string Root => Path.Combine(BepInEx.Paths.PluginPath, "subtitle", "presets");
        internal static string Styles => Path.Combine(Root, "styles");
        internal static string Dialogue => Path.Combine(Root, "dialogue");
        internal static string Filters => Path.Combine(Root, "filters");

        internal static string[] List(string folder) =>
            !Directory.Exists(folder) ? Array.Empty<string>() : Directory.EnumerateFiles(folder)
                .Where(path => string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(Path.GetExtension(path), ".jsonc", StringComparison.OrdinalIgnoreCase))
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();

        internal static JToken Read(string path) => JToken.Parse(JsoncUtils.StripJsonComments(File.ReadAllText(path)));

        internal static JObject Document(string format, string title, string language)
        {
            var result = new JObject { ["format"] = format, ["version"] = 1 };
            if (!string.IsNullOrWhiteSpace(title))
                result["name"] = new JObject { [language ?? I18n.DefaultLanguage] = title.Trim() };
            return result;
        }

        internal static void RequireVersion(JObject doc, string format)
        {
            if (doc == null || doc["format"]?.Type != JTokenType.String || (string)doc["format"] != format ||
                doc["version"]?.Type != JTokenType.Integer || (int)doc["version"] != 1)
                throw new InvalidDataException("Unsupported preset format or version.");
        }

        internal static string Title(JObject doc, string language, string fallback)
        {
            if (doc?.GetValue("name", StringComparison.OrdinalIgnoreCase) is JObject names)
            {
                string Find(string code)
                {
                    var value = names.GetValue(code, StringComparison.OrdinalIgnoreCase);
                    return value?.Type == JTokenType.String ? ((string)value).Trim() : null;
                }
                string title = Find(language ?? I18n.DefaultLanguage);
                if (string.IsNullOrEmpty(title)) title = Find("en");
                if (!string.IsNullOrEmpty(title)) return title;
                foreach (var item in names.Properties())
                    if (item.Value.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)item.Value))
                        return ((string)item.Value).Trim();
            }
            return fallback;
        }

        internal static string FileStem(string title)
        {
            var blocked = Path.GetInvalidFileNameChars();
            string stem = new string((title ?? "").Trim().Take(80).Select(c => blocked.Contains(c) ? '_' : c).ToArray())
                .Trim().TrimEnd('.');
            if (string.IsNullOrWhiteSpace(stem)) return "preset";
            string first = stem.Split('.')[0].ToUpperInvariant();
            if (first == "CON" || first == "PRN" || first == "AUX" || first == "NUL" ||
                (first.Length == 4 && (first.StartsWith("COM", StringComparison.Ordinal) ||
                 first.StartsWith("LPT", StringComparison.Ordinal)) && char.IsDigit(first[3])))
                return "_" + stem;
            return stem;
        }

        internal static string SaveNew(string folder, string title, JObject doc)
        {
            string stem = FileStem(title);
            for (int i = 1; i <= 10000; i++)
            {
                string path = Path.Combine(folder, stem + (i > 1 ? "-" + i : "") + ".json");
                if (File.Exists(path)) continue;
                Write(path, doc, replace: false);
                return path;
            }
            throw new IOException("Could not choose an unused preset filename.");
        }

        internal static void Write(string path, JObject doc, bool replace = true, string backup = null)
        {
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            try
            {
                File.WriteAllText(temporary, doc.ToString());
                if (replace && File.Exists(path)) File.Replace(temporary, path, backup);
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
