using EFT.InputSystem;
using EFT.UI;
using HarmonyLib;
using System.Reflection;
using SPTushonka.Reflection.Patching;
using Subtitle.Utils;
using CommandList = Il2CppSystem.Collections.Generic.List<EFT.InputSystem.ECommand>;
using Axes = Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<float>;

namespace Subtitle.Patch
{
    internal sealed class VoiceDebugInputPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(InputNodeAbstract), nameof(InputNodeAbstract.TranslateInput));

        [PatchPrefix]
        public static void Prefix(InputNodeAbstract __instance, CommandList __0,
            ref Axes __1,
            out bool __state)
        {
            __state = false;
            try { FilterInput(__instance, __0, __1, ref __state); }
            catch (System.Exception error) { NativeSubtitlePatchLog.Warn(error); }
        }

        private static void FilterInput(InputNodeAbstract __instance, CommandList __0, Axes __1, ref bool __state)
        {
            if (!SubtitleInterfaceCursor.IsActive) return;
            if (__instance.TryCast<InputTree>() == null) return;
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

        [PatchPostfix]
        public static void Postfix(ref ECursorResult __2, bool __state)
        {
            if (__state) __2 = ECursorResult.ShowCursor;
        }

        internal static void RefreshSubtitleEventSystem(bool claimed)
        {
            var ui = UIEventSystem.Instance;
            if (ui == null) return;
            // 5.0 tracks temporary owners as flags. Notes and Console own the first two bits.
            const UIEventSystem.EInputEnabler subtitleUi = (UIEventSystem.EInputEnabler)(1 << 2);
            ui.SetTemporaryStatus(subtitleUi, claimed);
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
}
