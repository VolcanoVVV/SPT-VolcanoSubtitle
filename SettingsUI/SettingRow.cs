using System.Collections.Generic;

namespace Subtitle.SettingsUI
{
    internal enum LayoutTier { Basic, Advanced, Developer }

    // In-memory rows for the built-in settings pages.
    internal sealed class LayoutRow
    {
        public string Id;
        public string Name;
        public LayoutTier? Tier;
        public List<LayoutRow> Children;

        internal bool IsGroup => Id.StartsWith("group:", System.StringComparison.Ordinal);
        internal List<LayoutRow> GetChildren() => Children ?? (Children = new List<LayoutRow>());
    }
}
