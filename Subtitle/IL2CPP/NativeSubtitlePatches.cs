using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.AnimationSequencePlayer;
using EFT.UI;
using EFT.UI.Matchmaker;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using Subtitle.Utils;
using UI.Subtitles;

namespace Subtitle.Patch
{
    internal sealed class NativeSubtitlesViewPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(SubtitlesView), nameof(SubtitlesView.CompileText));

        [PatchPostfix]
        public static void Postfix(SubtitlesView __instance)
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

    internal sealed class NativeAuthorityPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(SubtitlesAuthorityController), nameof(SubtitlesAuthorityController.StartSubtitles));

        [PatchPostfix]
        public static void Postfix(SubtitlesAuthorityController __instance)
        {
            try { NativeNarration.ObserveAuthority(__instance); }
            catch (Exception error) { NativeSubtitlePatchLog.Warn(error); }
        }
    }

    internal sealed class NativeAuthorityAsyncPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(SubtitlesAuthorityController), nameof(SubtitlesAuthorityController.StartSubtitlesAsync));

        [PatchPostfix]
        public static void Postfix(SubtitlesAuthorityController __instance)
        {
            try { NativeNarration.ObserveAuthority(__instance); }
            catch (Exception error) { NativeSubtitlePatchLog.Warn(error); }
        }
    }

    internal sealed class NativeIntroActionPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(MatchmakerIntroVideoScreen), nameof(MatchmakerIntroVideoScreen.Show), new[] { typeof(Il2CppSystem.Action) });

        [PatchPostfix]
        public static void Postfix(MatchmakerIntroVideoScreen __instance)
        {
            try { NativeNarration.ObserveIntro(__instance, true); }
            catch (Exception error) { NativeSubtitlePatchLog.Warn(error); }
        }
    }

    internal sealed class NativeIntroControllerPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(MatchmakerIntroVideoScreen), nameof(MatchmakerIntroVideoScreen.Show), new[] { typeof(MatchmakerIntroVideoScreen.MatchmakerIntroVideoScreenController) });

        [PatchPostfix]
        public static void Postfix(MatchmakerIntroVideoScreen __instance)
        {
            try { NativeNarration.ObserveIntro(__instance, true); }
            catch (Exception error) { NativeSubtitlePatchLog.Warn(error); }
        }
    }

    internal sealed class NativeIntroVisiblePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(MatchmakerIntroVideoScreen), nameof(MatchmakerIntroVideoScreen.SetSubtitlesVisible));

        [PatchPostfix]
        public static void Postfix(MatchmakerIntroVideoScreen __instance)
        {
            try { NativeNarration.ObserveIntro(__instance, null); }
            catch (Exception error) { NativeSubtitlePatchLog.Warn(error); }
        }
    }

    // SPT0001 flags VideoCompletedHandler as unreachable in this build. Screen
    // close and the visibility checks in NativeNarration cover completion.
    internal sealed class NativeIntroClosePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(MatchmakerIntroVideoScreen), nameof(MatchmakerIntroVideoScreen.Close));

        [PatchPrefix]
        public static void Prefix(MatchmakerIntroVideoScreen __instance)
        {
            try { NativeNarration.ObserveIntro(__instance, false); }
            catch (Exception error) { NativeSubtitlePatchLog.Warn(error); }
        }
    }

    internal sealed class NativeIntroErrorPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(MatchmakerIntroVideoScreen), nameof(MatchmakerIntroVideoScreen.OnVideoError));

        [PatchPrefix]
        public static void Prefix(MatchmakerIntroVideoScreen __instance)
        {
            try { NativeNarration.ObserveIntro(__instance, false); }
            catch (Exception error) { NativeSubtitlePatchLog.Warn(error); }
        }
    }

    internal sealed class NativeSequenceAwakePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(SubtitleHandler), nameof(SubtitleHandler.Awake));

        [PatchPostfix]
        public static void Postfix(SubtitleHandler __instance)
        {
            try { NativeNarration.ObserveSequence(__instance, false); }
            catch (Exception error) { NativeSubtitlePatchLog.Warn(error); }
        }
    }

    internal sealed class NativeSequenceChangedPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(SubtitleHandler), nameof(SubtitleHandler.SequencePlayerOnOnSubtitleChanged));

        [PatchPostfix]
        public static void Postfix(SubtitleHandler __instance)
        {
            try { NativeNarration.ObserveSequence(__instance, false); }
            catch (Exception error) { NativeSubtitlePatchLog.Warn(error); }
        }
    }

    internal sealed class NativeSequenceDestroyedPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(SubtitleHandler), nameof(SubtitleHandler.OnDestroy));

        [PatchPostfix]
        public static void Postfix(SubtitleHandler __instance)
        {
            try { NativeNarration.ObserveSequence(__instance, true); }
            catch (Exception error) { NativeSubtitlePatchLog.Warn(error); }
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
