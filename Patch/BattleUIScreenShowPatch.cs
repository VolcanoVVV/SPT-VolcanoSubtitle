#if !GAME_IL2CPP
using System;
using System.Reflection;
using EFT;
using EFT.UI;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace Subtitle.Patch
{
    internal class BattleUIScreenShowPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(EftBattleUIScreen), nameof(EftBattleUIScreen.Show), new[] { typeof(GamePlayerOwner) });

        [PatchPostfix]
        public static void PatchPostfix(EftBattleUIScreen __instance)
        {
            if (__instance == null)
            {
                Logger.LogDebug("EftBattleUIScreen is null. Cannot attach SubtitleManager.");
                return;
            }

            Plugin.Instance.TryAttachToBattleUIScreen(__instance);
        }
    }
}
#endif
