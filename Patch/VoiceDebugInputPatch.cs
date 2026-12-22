using EFT.InputSystem;
using EFT.UI;
using HarmonyLib;
using Subtitle.Utils;
#if !GAME_IL2CPP
using UnityEngine.EventSystems;
#endif
#if GAME_IL2CPP
using CommandList = Il2CppSystem.Collections.Generic.List<EFT.InputSystem.ECommand>;
using Axes = Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<float>;
#else
using CommandList = System.Collections.Generic.List<EFT.InputSystem.ECommand>;
#endif

namespace Subtitle.Patch
{
    [HarmonyPatch(typeof(InputNodeAbstract), nameof(InputNodeAbstract.TranslateInput))]
    internal static class VoiceDebugInputPatch
    {
        [HarmonyPrefix]
        private static void Prefix(InputNodeAbstract __instance, CommandList __0,
#if GAME_IL2CPP
            ref Axes __1,
#else
            ref float[] __1,
#endif
            out bool __state)
        {
            __state = false;
            if (!SubtitleInterfaceCursor.IsActive) return;
#if GAME_IL2CPP
            if (__instance.TryCast<InputTree>() == null) return;
#else
            if (!(__instance is InputTree)) return;
#endif
            __state = true;
            if (!SubtitleInterfaceCursor.BlocksGameplay) return;

            // Let held gameplay actions finish while pointer input goes to the Unity UI.
            if (__0 != null)
                for (int i = __0.Count - 1; i >= 0; i--)
                    if (!IsRelease(__0[i])) __0.RemoveAt(i);
            if (__1 != null)
                for (int i = 0; i < __1.Length; i++)
                    __1[i] = 0f;
        }

        [HarmonyPostfix]
        private static void Postfix(ref ECursorResult __2, bool __state)
        {
            if (__state) __2 = ECursorResult.ShowCursor;
        }

        internal static void RefreshSubtitleEventSystem(bool claimed)
        {
            var ui = UIEventSystem.Instance;
            if (ui == null) return;
#if GAME_IL2CPP
            // 5.0 tracks temporary owners as flags. Notes and Console own the first two bits.
            const UIEventSystem.EInputEnabler subtitleUi = (UIEventSystem.EInputEnabler)(1 << 2);
            ui.SetTemporaryStatus(subtitleUi, claimed);
#elif GAME_4_1
            ui.UpdateActiveness();
#else
            ui.method_0();
#endif
        }

        private static bool IsRelease(ECommand command)
        {
            switch (command)
            {
                case ECommand.EndShooting:
                case ECommand.EndAlternativeShooting:
                case ECommand.EndSprinting:
                case ECommand.EndWalk:
                case ECommand.EndInteracting:
                case ECommand.EndBreathing:
                case ECommand.StopTalk:
                    return true;
                default:
                    return false;
            }
        }
    }
#if !GAME_IL2CPP
    // These versions share one temporary bit with the native console. Keep the game's
    // own flags intact so native screens can still open and close while a subtitle UI uses the cursor.
#if GAME_4_1
    [HarmonyPatch(typeof(UIEventSystem), nameof(UIEventSystem.UpdateActiveness))]
#else
    [HarmonyPatch(typeof(UIEventSystem), nameof(UIEventSystem.method_0))]
#endif
    internal static class VoiceDebugEventSystemPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(UIEventSystem __instance)
        {
            if (!SubtitleInterfaceCursor.IsActive) return true;
            __instance.GetComponent<EventSystem>().enabled = true;
            __instance.GetComponent<StandaloneInputModule>().enabled = true;
            return false;
        }
    }
#endif
}
