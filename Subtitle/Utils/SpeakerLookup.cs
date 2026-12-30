using System;
using EFT;

namespace Subtitle.Utils
{
    public static partial class SpeakerIndex
    {
        internal static IPlayer ResolveSpeaker(BaseSpeaker instance, GameWorld gw)
        {
            if (instance == null || gw == null) return null;
            if (BeginWorld(gw)) Plugin.ClearRaidBindings();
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
            return null;
        }
    }
}
