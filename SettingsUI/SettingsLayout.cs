using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace Subtitle.SettingsUI
{
    [JsonConverter(typeof(StringEnumConverter))]
    internal enum LayoutTier { Basic, Advanced, Developer }

    internal sealed class LayoutRow
    {
        public string Id;
        public string Name;
        public LayoutTier? Tier;
        public List<LayoutRow> Children;

        [JsonIgnore] internal bool IsGroup => Id.StartsWith("group:", StringComparison.Ordinal);
        internal List<LayoutRow> GetChildren() => Children ?? (Children = new List<LayoutRow>());
    }

    internal sealed class LayoutSection
    {
        public string Id;
        public string Name;
        public List<LayoutRow> Rows = new List<LayoutRow>();
        public List<LayoutSection> Children;

        [JsonIgnore] internal bool IsGroup => Id.StartsWith("section-group:", StringComparison.Ordinal);
        internal List<LayoutSection> GetChildren() => Children ?? (Children = new List<LayoutSection>());
    }

    internal sealed class SettingsLayout
    {
        internal const int MaxDepth = 8;
        public int Version = 2;
        public List<LayoutSection> Sections = new List<LayoutSection>();

        private static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
        {
            ContractResolver = new Newtonsoft.Json.Serialization.CamelCasePropertyNamesContractResolver(),
            NullValueHandling = NullValueHandling.Ignore,
            MaxDepth = 32
        };

        internal IEnumerable<LayoutSection> AllSections()
        {
            foreach (var section in Sections)
            {
                if (!section.IsGroup) yield return section;
                else if (section.Children != null)
                    foreach (var child in section.Children) yield return child;
            }
        }

        internal IEnumerable<LayoutRow> AllRows() => AllSections().SelectMany(section => Walk(section.Rows));

        private static IEnumerable<LayoutRow> Walk(List<LayoutRow> rows)
        {
            if (rows == null) yield break;
            foreach (var row in rows)
            {
                yield return row;
                foreach (var child in Walk(row.Children)) yield return child;
            }
        }

        internal string ToJson() => JsonConvert.SerializeObject(this, Formatting.Indented, JsonSettings);

        internal static SettingsLayout Parse(string json)
        {
            var layout = JsonConvert.DeserializeObject<SettingsLayout>(json, JsonSettings);
            if (layout == null || (layout.Version != 1 && layout.Version != 2) || layout.Sections == null)
                throw new InvalidDataException("Unsupported settings layout.");
            var sections = new HashSet<string>(StringComparer.Ordinal);
            var rows = new HashSet<string>(StringComparer.Ordinal);
            foreach (var section in layout.Sections)
                ValidateSection(section, sections, rows, allowGroup: layout.Version == 2);
            return layout;
        }

        private static void ValidateSection(LayoutSection section, HashSet<string> sections, HashSet<string> rows, bool allowGroup)
        {
            if (section == null || !ValidId(section.Id) || section.Name?.Length > 96 ||
                !sections.Add(section.Id) || section.Rows == null)
                throw new InvalidDataException("Duplicate or invalid settings section.");
            if (section.IsGroup)
            {
                if (!allowGroup || section.Rows.Count != 0)
                    throw new InvalidDataException("Invalid section group.");
                foreach (var child in section.GetChildren()) ValidateSection(child, sections, rows, allowGroup: false);
            }
            else if (section.Children?.Count > 0)
                throw new InvalidDataException("Only groups can contain other sections.");
            ValidateRows(section.Rows, rows, 1);
        }

        private static bool ValidId(string id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 512;

        private static void ValidateRows(List<LayoutRow> rows, HashSet<string> seen, int depth)
        {
            if (rows == null || rows.Count == 0) return;
            if (depth > MaxDepth) throw new InvalidDataException("Settings groups are nested too deeply.");
            foreach (var row in rows)
            {
                if (row == null || !ValidId(row.Id) || row.Name?.Length > 96 || !seen.Add(row.Id) ||
                    (row.Tier.HasValue && !Enum.IsDefined(typeof(LayoutTier), row.Tier.Value)))
                    throw new InvalidDataException("Duplicate or invalid settings option.");
                ValidateRows(row.Children, seen, depth + 1);
            }
        }

        // A template from another build retains unknown IDs and receives newly available options.
        internal void AddMissingOptions(SettingsLayout defaults)
        {
            var known = AllRows().ToDictionary(row => row.Id, StringComparer.Ordinal);
            var sections = AllSections().ToDictionary(section => section.Id, StringComparer.Ordinal);
            foreach (var source in defaults.AllSections())
            {
                if (!sections.TryGetValue(source.Id, out var destination))
                {
                    destination = new LayoutSection { Id = source.Id };
                    AppendMissing(source.Rows, destination.Rows, known, 1);
                    if (destination.Rows.Count == 0) continue;
                    var group = defaults.GroupOf(source);
                    var existingGroup = group == null ? null : Sections.Find(section => section.Id == group.Id);
                    (existingGroup?.GetChildren() ?? Sections).Add(destination);
                }
                else
                {
                    AppendMissing(source.Rows, destination.Rows, known, 1);
                }
            }
        }

        private void AppendMissing(List<LayoutRow> source, List<LayoutRow> destination, Dictionary<string, LayoutRow> known, int depth)
        {
            foreach (var row in source)
            {
                if (!known.TryGetValue(row.Id, out var existing))
                {
                    if (row.IsGroup && !Walk(row.Children).Any(child => !child.IsGroup && !known.ContainsKey(child.Id)))
                        continue;
                    existing = new LayoutRow { Id = row.Id, Name = row.Name, Tier = row.Tier };
                    destination.Add(existing);
                    known.Add(row.Id, existing);
                }
                if (row.Children == null || row.Children.Count == 0) continue;
                int childDepth = DepthOf(existing) + 1;
                if (childDepth <= 1) childDepth = depth + 1;
                AppendMissing(row.Children, childDepth > MaxDepth ? destination : existing.GetChildren(), known,
                    childDepth > MaxDepth ? depth : childDepth);
            }
        }

        internal int DepthOf(LayoutRow row)
        {
            foreach (var section in AllSections())
                if (FindParent(section.Rows, row, 1, out int depth) != null) return depth;
            return 0;
        }

        internal List<LayoutRow> ParentOf(LayoutRow row)
        {
            foreach (var section in AllSections())
            {
                var list = FindParent(section.Rows, row, 1, out _);
                if (list != null) return list;
            }
            return null;
        }

        private static List<LayoutRow> FindParent(List<LayoutRow> rows, LayoutRow row, int depth, out int foundDepth)
        {
            foundDepth = 0;
            if (rows == null) return null;
            if (rows.Contains(row))
            {
                foundDepth = depth;
                return rows;
            }
            foreach (var child in rows)
            {
                var parent = FindParent(child.Children, row, depth + 1, out foundDepth);
                if (parent != null) return parent;
            }
            return null;
        }

        private static int Height(LayoutRow row) => row.Children == null || row.Children.Count == 0
            ? 1 : 1 + row.Children.Max(Height);

        internal bool Move(LayoutRow row, LayoutSection section, LayoutRow target, bool after, bool inside)
        {
            var from = ParentOf(row);
            if (from == null || section?.IsGroup == true || row == target ||
                (target != null && Walk(row.Children).Contains(target))) return false;
            var destination = target == null ? section?.Rows : inside ? target.GetChildren() : ParentOf(target);
            int level = target == null ? 1 : DepthOf(target) + (inside ? 1 : 0);
            if (destination == null || level + Height(row) - 1 > MaxDepth) return false;
            int index = target == null || inside ? destination.Count : destination.IndexOf(target) + (after ? 1 : 0);
            if (ReferenceEquals(from, destination) && from.IndexOf(row) < index) index--;
            from.Remove(row);
            destination.Insert(index, row);
            return true;
        }

        internal LayoutSection GroupOf(LayoutSection section) =>
            Sections.Find(group => group.Children?.Contains(section) == true);

        internal List<LayoutSection> ParentOf(LayoutSection section) =>
            Sections.Contains(section) ? Sections : GroupOf(section)?.Children;

        internal bool Move(LayoutSection section, LayoutSection target, bool after, bool inside = false)
        {
            if (section == null || target == null || section == target || (inside && !target.IsGroup)) return false;
            var from = ParentOf(section);
            var targetParent = ParentOf(target);
            if (from == null || targetParent == null || (section.IsGroup && (inside || targetParent != Sections))) return false;
            var destination = inside ? target.GetChildren() : targetParent;
            int index = inside ? destination.Count : destination.IndexOf(target) + (after ? 1 : 0);
            if (from == destination && from.IndexOf(section) < index) index--;
            from.Remove(section);
            destination.Insert(index, section);
            return true;
        }

        internal void Ungroup(LayoutSection group)
        {
            int index = Sections.IndexOf(group);
            if (index < 0 || !group.IsGroup) return;
            Sections.RemoveAt(index);
            if (group.Children != null) Sections.InsertRange(index, group.Children);
        }

        internal void Ungroup(LayoutRow group)
        {
            var rows = ParentOf(group);
            if (rows == null || !group.IsGroup) return;
            int index = rows.IndexOf(group);
            rows.RemoveAt(index);
            if (group.Children != null) rows.InsertRange(index, group.Children);
        }
    }

    internal static class SettingsLayoutStore
    {
        internal const string DefaultFileName = "SettingsLayout.default.json";
        internal static string DefaultPath => Path.Combine(BepInEx.Paths.PluginPath, "subtitle", DefaultFileName);
        internal static string ActivePath => Path.Combine(Subtitle.Utils.SubtitleUserFiles.DirectoryPath, Subtitle.Utils.SubtitleUserFiles.LayoutName);
        internal static string TemplateDirectory => Path.Combine(Subtitle.Utils.SubtitleUserFiles.DirectoryPath, Subtitle.Utils.SubtitleUserFiles.LayoutsName);

        internal static string TemplatePath(string name)
        {
            name = name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 96 || name.EndsWith(".", StringComparison.Ordinal) ||
                name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.IndexOfAny(new[] { '/', '\\', ':' }) >= 0)
                throw new ArgumentException("Invalid template name.", nameof(name));
            string stem = name.Split('.')[0].ToUpperInvariant();
            if (stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL" ||
                (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
                    stem.StartsWith("LPT", StringComparison.Ordinal)) && char.IsDigit(stem[3])))
                throw new ArgumentException("Invalid template name.", nameof(name));
            return Path.Combine(TemplateDirectory, name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? name : name + ".json");
        }

        internal static SettingsLayout Read(string path) => SettingsLayout.Parse(File.ReadAllText(path));

        internal static void Write(string path, SettingsLayout layout)
        {
            string json = layout.ToJson();
            SettingsLayout.Parse(json);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, json);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
    }
}
