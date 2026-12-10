using System;
using System.IO;
using PluginPaths = BepInEx.Paths;
using UnityEngine;

namespace Subtitle.Utils
{
    internal static class SubtitleUserFiles
    {
        internal const string LegacyGuid = "Volcano.Subtitle";
        internal const string LayoutName = "Volcano.Subtitle.Layout.json";
        internal const string LayoutsName = "Volcano.Subtitle.Layouts";
        internal const string EffectsName = "Volcano.Subtitle.Effects.jsonc";
        internal const string EditorEffectsName = "Volcano.Subtitle.Effects.Editor.json";

        private const string DialoguePrefix = "Volcano.Subtitle.Dialogue.";
        internal static string DirectoryPath => Path.Combine(PluginPaths.BepInExRootPath, "subtitle");
        internal static string DialoguePath(string language) => Path.Combine(DirectoryPath, DialoguePrefix + language + ".json");

        // Run before binding the new GUID's configuration entries or loading any user JSON.
        internal static bool Migrate(string configPath)
        {
            bool copiedConfig = TryMigrate(() => CopyLegacyConfig(configPath));
            foreach (string name in new[] { LayoutName, EffectsName, EditorEffectsName })
                TryMigrate(() => MoveJson(name));

            TryMigrate(() =>
            {
                foreach (string file in Directory.GetFiles(PluginPaths.ConfigPath, DialoguePrefix + "*.json"))
                    TryMigrate(() => MoveJson(Path.GetFileName(file)));
                string layouts = Path.Combine(PluginPaths.ConfigPath, LayoutsName);
                if (!Directory.Exists(layouts)) return;
                foreach (string file in Directory.GetFiles(layouts, "*.json"))
                    TryMigrate(() => MoveJson(Path.Combine(LayoutsName, Path.GetFileName(file))));
                if (Directory.GetFileSystemEntries(layouts).Length == 0)
                    Directory.Delete(layouts);
            });
            return copiedConfig;
        }

        private static bool CopyLegacyConfig(string destination)
        {
            string source = Path.Combine(PluginPaths.ConfigPath, LegacyGuid + ".cfg");
            if (File.Exists(destination) || !File.Exists(source)) return false;

            string temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.Copy(source, temp);
                File.Move(temp, destination);
                return true;
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        private static void MoveJson(string relativePath)
        {
            string source = Path.Combine(PluginPaths.ConfigPath, relativePath);
            if (!File.Exists(source)) return;
            string destination = Path.Combine(DirectoryPath, relativePath);
            if (File.Exists(destination))
            {
                destination = Path.Combine(DirectoryPath, "legacy-config", relativePath);
                if (File.Exists(destination))
                    destination += "." + Guid.NewGuid().ToString("N") + ".bak";
            }
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            File.Move(source, destination);
        }

        private static bool TryMigrate(Func<bool> migrate)
        {
            try { return migrate(); }
            catch (Exception error)
            {
                Debug.LogWarning("[Subtitle] Could not migrate user settings: " + error.Message);
                return false;
            }
        }

        private static void TryMigrate(Action migrate) => TryMigrate(() => { migrate(); return true; });
    }
}
