using System;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using Subtitle.Utils;
using TMPro;
using UnityEngine;

namespace Subtitle.MonoCompatibility
{
    // Storyline Backport and other VisitAPI content packs share the framework's client-side display.
    internal static class VisitApiSubtitles
    {
        internal const string PluginGuid = "com.sora.visitapi";
        private static FieldInfo s_View;
        private static FieldInfo s_Text;

        internal static void Install(Harmony harmony)
        {
            if (!Chainloader.PluginInfos.TryGetValue(PluginGuid, out var plugin) || plugin.Instance == null) return;

            try
            {
                var raid = plugin.Instance.GetType().Assembly.GetType("VisitAPI.Native.RaidSubtitles");
                var build = raid == null ? null : AccessTools.DeclaredMethod(raid, "Build", Type.EmptyTypes);
                if (build == null || !build.IsStatic || build.ReturnType != typeof(bool))
                    throw new MissingMethodException("VisitAPI.Native.RaidSubtitles", "Build");

                s_View = AccessTools.DeclaredField(raid, "_view");
                s_Text = AccessTools.DeclaredField(raid, "_text");
                if (s_View == null || !s_View.IsStatic || s_View.FieldType != typeof(GameObject) ||
                    s_Text == null || !s_Text.IsStatic || !typeof(TMP_Text).IsAssignableFrom(s_Text.FieldType))
                    throw new MissingMemberException("VisitAPI raid subtitle view or text");

                harmony.Patch(build, postfix: new HarmonyMethod(typeof(VisitApiSubtitles), nameof(ObserveRaidView)));
                Plugin.Log?.LogInfo("[Native subtitles] VisitAPI raid subtitle compatibility enabled.");
            }
            catch (Exception error)
            {
                Plugin.Log?.LogWarning("[Native subtitles] VisitAPI raid subtitle hook unavailable: " + error.Message);
            }
        }

        private static void ObserveRaidView(bool __result)
        {
            if (!__result) return;
            try
            {
                var view = s_View.GetValue(null) as GameObject;
                if (view != null) NativeSubtitleCompatibility.ObserveRaid(s_Text.GetValue(null) as TMP_Text, view.transform);
            }
            catch (Exception error)
            {
                if (LogThrottle.Allow("mono.visitapi.subtitle", 30))
                    Plugin.Log?.LogWarning("[Native subtitles] Could not observe VisitAPI raid subtitle: " + error.Message);
            }
        }
    }
}
