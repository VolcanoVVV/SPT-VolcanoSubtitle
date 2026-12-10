#if !GAME_IL2CPP
using System;
using System.IO;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;

namespace SubtitleSystem
{
    internal static class CustomUiFontsCompatibility
    {
        internal const string PluginGuid = "com.hj.customuifonts";
        private static Func<string, TMP_FontAsset> s_LoadFont;
        private static Action s_Rescan;
        internal static string FontsDirectory { get; private set; }

        internal static void Install(Harmony harmony, ManualLogSource log)
        {
            if (!Chainloader.PluginInfos.TryGetValue(PluginGuid, out var plugin) || plugin.Instance == null) return;

            try
            {
                var assembly = plugin.Instance.GetType().Assembly;
                FontsDirectory = Path.Combine(Path.GetDirectoryName(assembly.Location), "Fonts");
                var library = assembly.GetType("CustomUIFonts.FontLibrary");
                var loadFont = AccessTools.Method(library, "LoadFont", new[] { typeof(string) });
                if (loadFont != null && loadFont.IsStatic && loadFont.ReturnType == typeof(TMP_FontAsset))
                    s_LoadFont = (Func<string, TMP_FontAsset>)Delegate.CreateDelegate(typeof(Func<string, TMP_FontAsset>), loadFont);
                var rescan = AccessTools.Method(library, "DiscoverFontNames", Type.EmptyTypes);
                if (rescan != null && rescan.IsStatic)
                    s_Rescan = () => rescan.Invoke(null, null);

                var applier = assembly.GetType("CustomUIFonts.FontApplier");
                var applyFont = AccessTools.Method(applier, "ApplyFont", new[] { typeof(TextMeshProUGUI), typeof(string) });
                var applyFontSize = AccessTools.Method(applier, "ApplyFontSize", new[] { typeof(TextMeshProUGUI), typeof(float) });
                var prefix = new HarmonyMethod(typeof(CustomUiFontsCompatibility), nameof(ApplyToGameUi));
                if (applyFont != null) harmony.Patch(applyFont, prefix: prefix);
                if (applyFontSize != null) harmony.Patch(applyFontSize, prefix: prefix);
            }
            catch (Exception error)
            {
                log.LogWarning("[SubtitleFonts] Custom UI Fonts integration: " + error.Message);
            }
        }

        internal static TMP_FontAsset LoadFont(string path)
        {
            if (s_LoadFont == null) return null;
            string name = Path.GetFileNameWithoutExtension(path);
            var font = s_LoadFont(name);
            if (font != null || s_Rescan == null) return font;
            s_Rescan();
            return s_LoadFont(name);
        }

        // The upstream global TMP pass should leave the subtitle renderers and preview alone.
        private static bool ApplyToGameUi(TextMeshProUGUI __0)
        {
            if (__0 == null) return true;
            for (var node = __0.transform; node != null; node = node.parent)
            {
                switch (node.name)
                {
                    case "SubtitleRoot":
                    case "SubtitleStackPanel":
                    case "DanmakuLayer":
                    case "SubtitlePreviewPane":
                    case "SubtitleSettingsWindow":
                    case "World3DBubble":
                    case "VolcanoNativeCaption":
                        return false;
                }
            }
            return true;
        }
    }
}
#endif
