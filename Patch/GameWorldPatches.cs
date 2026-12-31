using Comfort.Common;
using EFT;
using HarmonyLib;
#if GAME_IL2CPP
using SPTushonka.Reflection.Patching;
#else
using SPT.Reflection.Patching;
#endif
using Subtitle.Utils;
using System;
using System.Reflection;

namespace Subtitle.Patch
{
    internal class GameWorldRegisterPlayerPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            //截取玩家加载游戏场景事件
            return AccessTools.DeclaredMethod(typeof(GameWorld), nameof(GameWorld.RegisterPlayer));
        }

        [PatchPostfix]
        public static void PatchPostfix(GameWorld __instance, IPlayer iPlayer)
        {
            try
            {
                var current = Singleton<GameWorld>.Instance;
                if (SpeakerIdentity.InCoopRaid(current) && !UnityCompat.SameObject(current, __instance)) return;
                if (SpeakerIndex.BeginWorld(__instance)) Plugin.ClearRaidBindings();
                SpeakerIndex.IndexPlayer(iPlayer);
            }
            catch (Exception e)
            {
                if (LogThrottle.Allow("voice.register", 15)) Logger.LogWarning(e.Message);
            }
        }

    }

    internal class GameWorldUnregisterPlayerPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            //截取玩家退出游戏场景事件
            return AccessTools.DeclaredMethod(typeof(GameWorld), nameof(GameWorld.UnregisterPlayer));
        }

        [PatchPostfix]
        public static void PatchPostfix(GameWorld __instance, IPlayer iPlayer)
        {
            try
            {
                if (iPlayer == null || !SpeakerIndex.IsWorld(__instance)) return;
                SpeakerIndex.RemovePlayer(iPlayer);
                // Extraction/death can leave a Fika spectator in the same world.
                // The companion owns the end-of-raid signal in that case.
                if (iPlayer.IsYourPlayer && !SpeakerIdentity.InCoopRaid(__instance))
                {
                    SpeakerIndex.EndWorld(__instance);
                    Plugin.ClearRaidBindings();
                    Plugin.Instance?.DestroySubtitle();
                }
            }
            catch (Exception e)
            {
                if (LogThrottle.Allow("voice.unregister", 15)) Logger.LogWarning(e.Message);
            }
        }
    }
}
