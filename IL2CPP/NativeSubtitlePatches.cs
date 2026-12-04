using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.AnimationSequencePlayer;
using EFT.UI;
using EFT.UI.Matchmaker;
using HarmonyLib;
using Subtitle.Utils;
using UI.Subtitles;

namespace Subtitle.Patch
{
    [HarmonyPatch(typeof(SubtitlesView), nameof(SubtitlesView.CompileText))]
    internal static class NativeSubtitlesViewPatch
    {
        [HarmonyPostfix]
        private static void Postfix(SubtitlesView __instance)
        {
            try
            {
                var keys = new List<string>();
                var lines = __instance._activeLines;
                if (lines != null)
                    foreach (var activeLine in lines)
                    {
                        string key = activeLine?.Line?.Key;
                        if (!string.IsNullOrWhiteSpace(key) && !keys.Contains(key)) keys.Add(key);
                    }
                NativeNarration.Compiled(__instance, keys.ToArray());
            }
            catch (Exception error) { NativeSubtitlePatchLog.Warn(error); }
        }
    }

    [HarmonyPatch]
    internal static class NativeSubtitlesAuthorityPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            var type = typeof(SubtitlesAuthorityController);
            yield return AccessTools.Method(type, nameof(SubtitlesAuthorityController.Init));
            yield return AccessTools.Method(type, nameof(SubtitlesAuthorityController.StartSubtitles));
            yield return AccessTools.Method(type, nameof(SubtitlesAuthorityController.StartSubtitlesAsync));
            yield return AccessTools.Method(type, nameof(SubtitlesAuthorityController.SetVisible));
        }

        [HarmonyPostfix]
        private static void Postfix(SubtitlesAuthorityController __instance)
        {
            try { NativeNarration.ObserveAuthority(__instance); }
            catch (Exception error) { NativeSubtitlePatchLog.Warn(error); }
        }
    }

    [HarmonyPatch]
    internal static class NativeIntroVideoSubtitlePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            var type = typeof(MatchmakerIntroVideoScreen);
            yield return AccessTools.Method(type, nameof(MatchmakerIntroVideoScreen.Show), new[] { typeof(Il2CppSystem.Action) });
            yield return AccessTools.Method(type, nameof(MatchmakerIntroVideoScreen.Show),
                new[] { typeof(MatchmakerIntroVideoScreen.MatchmakerIntroVideoScreenController) });
            yield return AccessTools.Method(type, nameof(MatchmakerIntroVideoScreen.SetSubtitlesVisible));
            yield return AccessTools.Method(type, nameof(MatchmakerIntroVideoScreen.Close));
            yield return AccessTools.Method(type, nameof(MatchmakerIntroVideoScreen.VideoCompletedHandler));
            yield return AccessTools.Method(type, nameof(MatchmakerIntroVideoScreen.OnVideoError));
        }

        [HarmonyPrefix]
        private static void Prefix(MatchmakerIntroVideoScreen __instance, MethodBase __originalMethod)
        {
            switch (__originalMethod.Name)
            {
                case nameof(MatchmakerIntroVideoScreen.Close):
                case nameof(MatchmakerIntroVideoScreen.VideoCompletedHandler):
                case nameof(MatchmakerIntroVideoScreen.OnVideoError):
                    try { NativeNarration.ObserveIntro(__instance, false); }
                    catch (Exception error) { NativeSubtitlePatchLog.Warn(error); }
                    break;
            }
        }

        [HarmonyPostfix]
        private static void Postfix(MatchmakerIntroVideoScreen __instance, MethodBase __originalMethod)
        {
            try
            {
                switch (__originalMethod.Name)
                {
                    case nameof(MatchmakerIntroVideoScreen.Show):
                        NativeNarration.ObserveIntro(__instance, true);
                        break;
                    case nameof(MatchmakerIntroVideoScreen.SetSubtitlesVisible):
                        NativeNarration.ObserveIntro(__instance, null);
                        break;
                }
            }
            catch (Exception error) { NativeSubtitlePatchLog.Warn(error); }
        }
    }

    [HarmonyPatch]
    internal static class NativeSequenceSubtitlePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            var type = typeof(SubtitleHandler);
            yield return AccessTools.Method(type, nameof(SubtitleHandler.Awake));
            yield return AccessTools.Method(type, nameof(SubtitleHandler.SequencePlayerOnOnSubtitleChanged));
            yield return AccessTools.Method(type, nameof(SubtitleHandler.OnDestroy));
        }

        [HarmonyPostfix]
        private static void Postfix(SubtitleHandler __instance, MethodBase __originalMethod)
        {
            try { NativeNarration.ObserveSequence(__instance, __originalMethod.Name == nameof(SubtitleHandler.OnDestroy)); }
            catch (Exception error) { NativeSubtitlePatchLog.Warn(error); }
        }
    }

    [HarmonyPatch(typeof(SubtitlesAuthorityController), nameof(SubtitlesAuthorityController.StopSubtitles))]
    internal static class NativeSubtitlesStopPatch
    {
        [HarmonyPrefix]
        private static void Prefix(SubtitlesAuthorityController __instance, ESubtitlesSource __0, out bool __state)
            => __state = __0 != ESubtitlesSource.None && __instance.CurrentAuthority == __0;

        [HarmonyPostfix]
        private static void Postfix(SubtitlesAuthorityController __instance, bool __state)
        {
            if (__state) NativeNarration.StopAuthority(__instance);
        }
    }

    internal static class NativeSubtitlePatchLog
    {
        internal static void Warn(Exception error)
        {
            if (LogThrottle.Allow("native.subtitle.hook", 30)) Plugin.Log?.LogWarning("[Native narration] " + error);
        }
    }
}
