using System;
using System.Reflection;
using EFT.UI.Screens;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Subtitle.Patch
{
    internal sealed class RaidBattleScreenPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(EftBattleUIScreen.RaidBattleUIScreenController),
            nameof(EftBattleUIScreen.RaidBattleUIScreenController.ShowAction));

        [PatchPostfix]
        public static void Postfix(BattleUIScreen<EftBattleUIScreen.EftBattleUIScreenController, EEftScreenType> __0)
        {
            try { Plugin.Instance?.TryAttachToBattleUIScreen(__0?.TryCast<EftBattleUIScreen>()); }
            catch (Exception error) { NativeSubtitlePatchLog.Warn(error); }
        }
    }

    // Hideout ShowAction shares its native body with an unrelated method in this client.
    internal sealed class HideoutBattleScreenPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(EftBattleUIScreen.HideoutBattleUIScreenController),
            nameof(EftBattleUIScreen.HideoutBattleUIScreenController.Subscribe));

        [PatchPostfix]
        public static void Postfix(EftBattleUIScreen.HideoutBattleUIScreenController __instance)
        {
            try { Plugin.Instance?.TryAttachToBattleUIScreen(__instance.Screen?.TryCast<EftBattleUIScreen>()); }
            catch (Exception error) { NativeSubtitlePatchLog.Warn(error); }
        }
    }
}
