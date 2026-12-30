using System;
using System.Collections.Generic;
using System.IO;

namespace SubtitleSystem
{
    internal static class SubtitleFontFiles
    {
        private const string CustomPrefix = "CustomUIFonts/";

        private static IEnumerable<(string Directory, bool Custom)> Sources(string plugins, string customDirectory)
        {
            yield return (Path.Combine(plugins, "subtitle", "Fonts"), false);
            yield return (Path.Combine(plugins, "FontReplace", "Font"), false);
            yield return (customDirectory ?? Path.Combine(plugins, "CustomUIFonts", "Fonts"), true);
        }

        internal static IEnumerable<string> List(string plugins, string customDirectory, bool allowRaw)
        {
            foreach (var source in Sources(plugins, customDirectory))
            {
                if (!Directory.Exists(source.Directory)) continue;
                foreach (var path in Directory.EnumerateFiles(source.Directory))
                    if (IsSupported(path, source.Custom, allowRaw))
                        yield return (source.Custom ? CustomPrefix : "") + Path.GetFileName(path);
            }
        }

        internal static string Find(string plugins, string customDirectory, string selection, bool allowRaw, out bool custom)
        {
            custom = false;
            bool customOnly = selection.StartsWith(CustomPrefix, StringComparison.OrdinalIgnoreCase);
            var name = customOnly ? selection.Substring(CustomPrefix.Length) : selection;
            if (name.Length == 0 || name == "." || name == ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0)
                return null;

            foreach (var source in Sources(plugins, customDirectory))
            {
                if ((customOnly && !source.Custom) || !Directory.Exists(source.Directory)) continue;
                var exact = Path.Combine(source.Directory, name);
                if (File.Exists(exact) && IsSupported(exact, source.Custom, allowRaw))
                {
                    custom = source.Custom;
                    return exact;
                }
                foreach (var path in Directory.EnumerateFiles(source.Directory, name + ".*"))
                {
                    if (!string.Equals(Path.GetFileNameWithoutExtension(path), name, StringComparison.OrdinalIgnoreCase) ||
                        !IsSupported(path, source.Custom, allowRaw)) continue;
                    custom = source.Custom;
                    return path;
                }
            }
            return null;
        }

        internal static bool IsRaw(string path)
        {
            string ext = Path.GetExtension(path);
            return string.Equals(ext, ".ttf", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".otf", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSupported(string path, bool custom, bool allowRaw)
        {
            var ext = Path.GetExtension(path);
            if (custom) return string.Equals(ext, ".bundle", StringComparison.OrdinalIgnoreCase);
            return !string.Equals(ext, ".manifest", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(ext, ".meta", StringComparison.OrdinalIgnoreCase) &&
                (allowRaw || !IsRaw(path));
        }
    }
}
