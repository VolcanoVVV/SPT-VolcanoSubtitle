using System;
using System.Collections.Generic;
using EFT;
using EFT.GameTriggers;
using EFT.UI;
using HarmonyLib;
using System.Reflection;
using SPTushonka.Reflection.Patching;
using Subtitle.Config;
using Subtitle.Utils;
using UnityEngine;

namespace Subtitle.Patch
{
    // Correlate the exact clip with a native timed track. Keep the legacy bulletin as a fallback.
    internal static class NativeBroadcastDedup
    {
        private const float CorrelationWindow = .2f;
        private static readonly Dictionary<int, float> NativeClips = new Dictionary<int, float>();
        private static readonly List<(int clip, float due, Action show)> Pending = new List<(int, float, Action)>();
        private static readonly List<int> Expired = new List<int>();

        internal static void Submit(AudioClip clip, Action show)
        {
            if (Settings.ReplaceNativeSubtitles?.Value != true || clip == null)
            {
                show();
                return;
            }
            Pending.Add((clip.GetInstanceID(), Time.unscaledTime + CorrelationWindow, show));
        }

        internal static void Confirm(AudioClip clip, string track)
        {
            if (Settings.ReplaceNativeSubtitles?.Value != true || clip == null || string.IsNullOrEmpty(track)) return;
            try
            {
                var controller = ItemUiContext.Instance?.SubtitlesController;
                if (controller == null || !controller._isVisible || controller.CurrentAuthority != ESubtitlesSource.Common) return;
                var storage = SubtitlesStorage.Instance;
                if (storage == null || !storage.TryGetSubtitleData(new MongoID(track), out var cues) || cues == null || cues.Length == 0)
                    return;
                NativeClips[clip.GetInstanceID()] = Time.unscaledTime + CorrelationWindow;
            }
            catch (Exception error) { NativeSubtitlePatchLog.Warn(error); }
        }

        internal static void Update()
        {
            if (Pending.Count != 0 || NativeClips.Count != 0) Flush(Time.unscaledTime);
        }

        private static void Flush(float now)
        {
            if (Pending.Count == 0 && NativeClips.Count == 0) return;
            bool enabled = Settings.ReplaceNativeSubtitles?.Value == true;
            for (int index = 0; index < Pending.Count;)
            {
                var entry = Pending[index];
                if (enabled && now < entry.due)
                {
                    index++;
                    continue;
                }
                Pending.RemoveAt(index);
                if (!enabled || !NativeClips.TryGetValue(entry.clip, out float nativeUntil) ||
                    nativeUntil < entry.due - CorrelationWindow) entry.show();
            }
            Expired.Clear();
            foreach (var entry in NativeClips)
                if (!enabled || entry.Value + CorrelationWindow < now) Expired.Add(entry.Key);
            foreach (int id in Expired) NativeClips.Remove(id);
        }
    }

    internal sealed class LabQueuePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(QueuePlayer), nameof(QueuePlayer.OnItemAdded), new[] { typeof(AudioClip) });

        [PatchPostfix]
        public static void Postfix(QueuePlayer __instance, AudioClip __0) =>
            LabRadioPatch.QueuePlayer_Play_Postfix(__instance, __0);
    }

    internal sealed class NativeQueueBroadcastPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(HandlerPlayQueueSound), nameof(HandlerPlayQueueSound.PlaySubtitles));

        [PatchPostfix]
        public static void Postfix(HandlerPlayQueueSound.QueuedSoundConfig __0)
        {
            try { if (__0 != null && __0.NeedSubtitles) NativeBroadcastDedup.Confirm(__0.Clip, __0.SubtitlesId); }
            catch (Exception error) { NativeSubtitlePatchLog.Warn(error); }
        }
    }

    internal sealed class NativeAdvancedBroadcastPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(HandlerPlaySoundAdvanced), nameof(HandlerPlaySoundAdvanced.PlaySubtitles));

        [PatchPostfix]
        public static void Postfix(HandlerPlaySoundAdvanced.PlaySoundConfig __0)
        {
            try { if (__0 != null && __0.NeedSubtitles) NativeBroadcastDedup.Confirm(__0.AudioClip, __0.SubtitlesId); }
            catch (Exception error) { NativeSubtitlePatchLog.Warn(error); }
        }
    }
}
