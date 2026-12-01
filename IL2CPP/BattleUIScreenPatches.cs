using EFT.UI.Screens;
using EFT.UI;
using HarmonyLib;

namespace Subtitle.Patch
{
    [HarmonyPatch]
    internal static class BattleUIScreenPatches
    {
        [HarmonyPatch(typeof(EftBattleUIScreen.RaidBattleUIScreenController),
            nameof(EftBattleUIScreen.RaidBattleUIScreenController.ShowAction))]
        [HarmonyPostfix]
        private static void OnRaidScreenShown(BattleUIScreen<EftBattleUIScreen.EftBattleUIScreenController, EEftScreenType> __0)
            => Attach(__0?.TryCast<EftBattleUIScreen>());

        // Hideout ShowAction shares its native body with an unrelated method in this client.
        [HarmonyPatch(typeof(EftBattleUIScreen.HideoutBattleUIScreenController),
            nameof(EftBattleUIScreen.HideoutBattleUIScreenController.Subscribe))]
        [HarmonyPostfix]
        private static void OnHideoutScreenSubscribed(EftBattleUIScreen.HideoutBattleUIScreenController __instance)
            => Attach(__instance.Screen?.TryCast<EftBattleUIScreen>());

        private static void Attach(EftBattleUIScreen screen)
        {
            if (screen == null) return;

            Plugin.Instance.TryAttachToBattleUIScreen(screen);
            if (screen.GetComponent<UIStateListener>() == null)
                screen.gameObject.AddComponent<UIStateListener>();
        }
    }
}
