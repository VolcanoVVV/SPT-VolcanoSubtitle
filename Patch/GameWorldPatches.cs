using EFT;
using HarmonyLib;
#if GAME_IL2CPP
using SPTushonka.Reflection.Patching;
#else
using SPT.Reflection.Patching;
#endif
using Subtitle.Utils;
using System.Reflection;

namespace Subtitle.Patch
{
    internal class GameWorldRegisterPlayerPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            //截取玩家加载游戏场景事件
            return AccessTools.Method(typeof(GameWorld), nameof(GameWorld.RegisterPlayer));
        }

        [PatchPostfix]
        public static void PatchPostfix(GameWorld __instance, IPlayer iPlayer)
        {
            if (SpeakerIndex.BeginWorld(__instance)) Plugin.ClearRaidBindings();
            SpeakerIndex.IndexPlayer(iPlayer);
        }

    }

    internal class GameWorldUnregisterPlayerPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            //截取玩家退出游戏场景事件
            return AccessTools.Method(typeof(GameWorld), nameof(GameWorld.UnregisterPlayer));
        }

        [PatchPostfix]
        public static void PatchPostfix(GameWorld __instance, IPlayer iPlayer)
        {
            // A delayed callback from the old world cannot remove a new binding.
            if (iPlayer == null || !SpeakerIndex.IsWorld(__instance)) return;
            SpeakerIndex.RemovePlayer(iPlayer);
            if (iPlayer.IsYourPlayer)
            {
                SpeakerIndex.EndWorld(__instance);
                Plugin.ClearRaidBindings();
                Plugin.Instance?.DestroySubtitle();
                Logger.LogDebug("Player unregistered. Subtitle system cleaned up.");
            }
        }
    }

    
}