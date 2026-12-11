using System;
using System.Collections.Generic;

namespace Subtitle.Config
{
    internal sealed class TriggerFilter
    {
        public bool Enabled = true;
        public bool? DefaultAllow;
        public bool GeneralOnly = false;
        public Dictionary<string, bool> NetIds = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, bool> NetIdsBackup;
        // GeneralOnly is a mode. Keep explicit per-recording choices intact while it is active.
        internal bool Allows(string id, bool inherited)
        {
            if (GeneralOnly) return string.Equals(id, "General", StringComparison.OrdinalIgnoreCase);
            return NetIds != null && NetIds.TryGetValue(id, out bool value) ? value : inherited;
        }

        internal void SetGeneralOnly(bool value, IList<string> ids)
        {
            if (GeneralOnly && !value) RestoreLegacyChoices(ids);
            GeneralOnly = value;
        }

        internal void SetLine(string id, bool value, IList<string> ids)
        {
            if (GeneralOnly) return;
            if (string.Equals(id, "General", StringComparison.OrdinalIgnoreCase) && !value)
                RestoreLegacyChoices(ids);
            NetIds[id] = value;
        }

        // Earlier editors wrote false for every recording and kept the previous values separately.
        private void RestoreLegacyChoices(IList<string> ids)
        {
            if (NetIdsBackup == null) return;
            foreach (var id in ids)
            {
                if (string.Equals(id, "General", StringComparison.OrdinalIgnoreCase)) continue;
                if (NetIdsBackup.TryGetValue(id, out bool saved)) NetIds[id] = saved;
                else NetIds.Remove(id);
            }
            NetIdsBackup = null;
        }
    }
}
