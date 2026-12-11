using System;
using System.IO;
using PluginPaths = BepInEx.Paths;
using UnityEngine;

namespace Subtitle.Utils
{
    internal static class SubtitleUserFiles
    {
        internal const string LegacyGuid = "Volcano.Subtitle";
        internal const string EffectsName = "Volcano.Subtitle.Effects.jsonc";
        internal const string EditorEffectsName = "Volcano.Subtitle.Effects.Editor.json";

        private const string DialoguePrefix = "Volcano.Subtitle.Dialogue.";
        internal static string DirectoryPath => Path.Combine(PluginPaths.PluginPath, "subtitle", "user");
        internal static string EffectsDirectory => Path.Combine(DirectoryPath, "effects");
        internal static string DialogueDirectory => Path.Combine(DirectoryPath, "dialogue");
        internal static string DialoguePath(string language) => Path.Combine(DialogueDirectory, DialoguePrefix + language + ".json");

        // Existing plugin data wins, followed by the previous data directory and finally the old config.
        internal static bool Migrate(string configPath)
        {
            bool copiedConfig = TryMigrate(() => CopyLegacyConfig(configPath));
            var previous = Path.Combine(PluginPaths.BepInExRootPath, "subtitle");
            MigrateFiles(previous, "subtitle");
            MigrateFiles(PluginPaths.ConfigPath, "config");
            MigrateFiles(Path.Combine(previous, "legacy-config"), "legacy-config", true);
            return copiedConfig;
        }

        private static void MigrateFiles(string root, string origin, bool archived = false)
        {
            if (!Directory.Exists(root)) return;
            void Transfer(string file, string folder)
            {
                TryMigrate(() =>
                {
                    if (!File.Exists(file)) return;
                    string name = Path.GetFileName(file);
                    string destination = Path.Combine(folder, name);
                    if (archived || File.Exists(destination))
                    {
                        string relative = folder.Substring(DirectoryPath.Length + 1);
                        folder = Path.Combine(DirectoryPath, "archive", origin, relative);
                        destination = Path.Combine(folder, name);
                        if (File.Exists(destination))
                            destination = Path.Combine(folder, Path.GetFileNameWithoutExtension(name) + "." +
                                Guid.NewGuid().ToString("N") + Path.GetExtension(name));
                    }
                    Directory.CreateDirectory(folder);
                    File.Move(file, destination);
                });
            }
            Transfer(Path.Combine(root, EffectsName), EffectsDirectory);
            Transfer(Path.Combine(root, EditorEffectsName), EffectsDirectory);
            TryMigrate(() =>
            {
                foreach (string file in Directory.GetFiles(root, DialoguePrefix + "*.json"))
                    Transfer(file, DialogueDirectory);
            });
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
