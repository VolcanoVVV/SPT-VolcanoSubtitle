using System.Threading;
using Subtitle.Config;
using Subtitle.Utils;
using SubtitleSystem;
using UnityEngine;

namespace Subtitle.Api
{
    public static class SubtitleApi
    {
        public const int ApiVersion = 1;
        public const int CharacterDialogueApiVersion = 1;
        private static int s_MainThreadId;

        internal static void Initialize()
        {
            s_MainThreadId = Thread.CurrentThread.ManagedThreadId;
        }

        // Call on the Unity main thread after the AI's profile is known. Bindings are scoped to this raid.
        public static bool TryRegisterCharacter(string profileId, string sourceModId, string characterId)
        {
            if (Thread.CurrentThread.ManagedThreadId != s_MainThreadId) return false;
            // A companion mod may bind a profile before GameWorld.RegisterPlayer.
            var world = Comfort.Common.Singleton<EFT.GameWorld>.Instance;
            if (world != null ? SpeakerIndex.BeginWorld(world) : SpeakerIndex.EndIfDetached(null))
                Plugin.ClearRaidBindings();
            return CharacterDialogue.Bind(profileId, sourceModId, characterId);
        }

        public static bool TryUnregisterCharacter(string profileId, string sourceModId, string characterId) =>
            Thread.CurrentThread.ManagedThreadId == s_MainThreadId &&
            CharacterDialogue.Unbind(profileId, sourceModId, characterId);

        // This is a local presentation event. Call from Unity's main thread when starting the dialogue.
        public static bool TryShowDialogue(string sourceModId, string lineId, string speaker, string text,
            float durationSeconds, params DialogueEffect[] effects)
        {
            if (Thread.CurrentThread.ManagedThreadId != s_MainThreadId || Settings.EnableSubtitle?.Value != true ||
                string.IsNullOrWhiteSpace(sourceModId) || string.IsNullOrWhiteSpace(lineId) ||
                string.IsNullOrWhiteSpace(text) || text.Length > 4096 || float.IsNaN(durationSeconds) ||
                float.IsInfinity(durationSeconds))
                return false;

            var manager = SubtitleManager.Instance;
            if (manager == null || !manager.isActiveAndEnabled) return false;

            string prefix = string.IsNullOrWhiteSpace(speaker) ? "" : SafeText(speaker) + I18n.SpeakerSeparator;
            string body = StreamerFilter.Apply(SafeText(text));
            var plan = SubtitleEffectRules.Build(prefix, body, modId: sourceModId, lineId: lineId, explicitEffects: effects);
            if (DebugDialogueEffects.Enabled) plan = DebugDialogueEffects.Apply(plan, body, prefix);
            return manager.TryAddSubtitle(prefix + body, Settings.GetTextColor(Settings.RoleKind.Unknown, Settings.Channel.Subtitle),
                Mathf.Clamp(durationSeconds, 0.5f, 60f), Settings.RoleKind.Unknown, plan);
        }

        private static string SafeText(string text)
        {
            return text.Replace('<', '＜').Replace('>', '＞');
        }
    }
}
