using System;
using EFT;
#if GAME_4_1
using SpeakerClass = EFT.BaseSpeaker;
#else
using SpeakerClass = PhraseSpeakerClass;
#endif

namespace Subtitle.Utils
{
    public static partial class SpeakerIndex
    {
        internal static IPlayer ResolveSpeaker(SpeakerClass instance, GameWorld gw)
        {
            if (instance == null || gw == null) return null;
            if (BeginWorld(gw)) Plugin.ClearRaidBindings();
            var local = gw.MainPlayer;
            if (local != null && UnityCompat.SameObject(local.Speaker, instance))
            {
                if (!UnityCompat.SameObject(TryGetBySpeaker(instance), local)) IndexPlayer(local);
                return local;
            }
            var cached = TryGetBySpeaker(instance);
            if (cached != null) return cached;

            // A replica may have been registered before it received its speaker.
            // Never accept a numeric player ID as proof of ownership.
            try
            {
                var candidate = SpeakerIdentity.Coop?.FindSpeaker(instance);
                if (candidate != null && UnityCompat.SameObject(candidate.Speaker, instance))
                {
                    IndexPlayer(candidate);
                    return candidate;
                }
            }
            catch (Exception e)
            {
                if (LogThrottle.Allow("voice.coop", 15)) Plugin.Log?.LogWarning("[Subtitle] Speaker lookup: " + e.Message);
            }

            var list = gw.AllAlivePlayersList;
            if (list != null)
            {
                for (int i = 0, count = list.Count; i < count; ++i)
                {
                    var player = AsPlayer(list[i]);
                    if (player == null || !UnityCompat.SameObject(player.Speaker, instance)) continue;
                    IndexPlayer(player);
                    return player;
                }
            }
            // Some late or spectator replicas register outside the alive list.
            var registered = gw.RegisteredPlayers;
            if (registered != null)
            {
                for (int i = 0, count = registered.Count; i < count; ++i)
                {
                    var player = AsPlayer(registered[i]);
                    if (player == null || !UnityCompat.SameObject(player.Speaker, instance)) continue;
                    IndexPlayer(player);
                    return player;
                }
            }
            return null;
        }
    }
}
