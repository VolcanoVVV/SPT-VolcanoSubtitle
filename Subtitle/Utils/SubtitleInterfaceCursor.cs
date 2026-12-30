using Comfort.Common;
using EFT;
using Subtitle.Config;
using Subtitle.DebugTools;
using Subtitle.Patch;
using Subtitle.SettingsUI;
using UnityEngine;

namespace Subtitle.Utils
{
    internal static class SubtitleInterfaceCursor
    {
        private static bool s_Claimed;

        internal static bool IsActive => s_Claimed && Application.isFocused;
        internal static bool BlocksGameplay { get; private set; }

        internal static bool AltShortcutEnabled =>
            Settings.ShowDeveloperOptions?.Value == true && Settings.HoldAltForCursor?.Value == true;

        internal static void Release()
        {
            BlocksGameplay = false;
            if (!s_Claimed) return;
            s_Claimed = false;
            VoiceDebugInputPatch.RefreshSubtitleEventSystem(false);
        }

        internal static void Update()
        {
            bool focused = Application.isFocused;
            bool shortcutEnabled = AltShortcutEnabled;
            bool altHeld = focused && shortcutEnabled &&
                (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt));

            // F9 and F8 click mode already own the cursor. Detached windows can request it with Alt.
            bool voicePointer = DebugPhrasePanel.UpdateInterfacePointer(shortcutEnabled, altHeld);
            bool wantsCursor = focused && (voicePointer || SettingsWindow.IsOpen ||
                (altHeld && (PhraseFilterPanel.IsOpen || DebugDiagnosticsPanel.IsOpen)));

            BlocksGameplay = wantsCursor && Singleton<GameWorld>.Instance?.MainPlayer != null;
            if (s_Claimed == wantsCursor) return;
            s_Claimed = wantsCursor;
            VoiceDebugInputPatch.RefreshSubtitleEventSystem(wantsCursor);
        }
    }
}
