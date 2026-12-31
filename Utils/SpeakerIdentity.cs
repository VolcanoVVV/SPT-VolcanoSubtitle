using System;
using System.Runtime.CompilerServices;
using EFT;
using Subtitle.Config;
#if GAME_4_1
using SpeakerClass = EFT.BaseSpeaker;
#else
using SpeakerClass = PhraseSpeakerClass;
#endif

[assembly: InternalsVisibleTo("Volcano.Subtitle.Fika")]

namespace Subtitle.Utils
{
    // Only the companion references Fika.Core. The regular client can load without it.
    internal interface ICoopClient
    {
        bool Headless { get; }
        bool Spectating { get; }
        GameWorld RaidWorld { get; }
        SpeakerSource Identify(IPlayer player, out IPlayer actor);
        Player FindSpeaker(SpeakerClass speaker);
    }

    internal enum SpeakerSource { Native, HostBot, ObservedBot, ObservedHuman, ObservedTeammate }

    // A snapshot for one utterance. Never cache a missing role, a group or a nickname
    // across callbacks: a remote player can finish initialization between two clips.
    internal readonly struct SpeakerIdentity
    {
        internal static ICoopClient Coop { get; set; }

        internal static bool InCoopRaid(GameWorld world) =>
            world != null && UnityCompat.SameObject(Coop?.RaidWorld, world);

        internal readonly SpeakerSource Source;
        internal readonly bool IsAi;
        internal readonly bool Friendly;
        internal readonly string Role;
        internal readonly int? RoleId;
        internal readonly Settings.RoleKind Kind;

        private SpeakerIdentity(SpeakerSource source, bool ai, bool friendly, string role,
            int? roleId, Settings.RoleKind kind)
        {
            Source = source;
            IsAi = ai;
            Friendly = friendly;
            Role = role;
            RoleId = roleId;
            Kind = kind;
        }

        internal bool Visible(Settings.Channel channel) => !IsAi || Settings.IsAiRoleVisible(channel, Kind);

        internal string AiLabel => RoleId.HasValue ? Settings.GetRoleLabel(Role, Role) : "AI";

        internal static SpeakerIdentity Read(IPlayer player, bool local)
        {
            if (player == null)
                return new SpeakerIdentity(default, false, false, "unknown", null, Settings.RoleKind.Unknown);
            if (local)
                return new SpeakerIdentity(default, false, false, "player", null, Settings.RoleKind.Player);

            var source = SpeakerSource.Native;
            var coop = Coop;
            if (coop != null)
            {
                try
                {
                    source = coop.Identify(player, out var actor);
                    player = actor ?? player;
                }
                catch (Exception e) { Warn(e); }
            }

            // Fika assigns both human and bot replicas the same ObservedPlayer class.
            // Its replicated flag is authoritative in both directions, including player Scavs.
            bool ai = source == SpeakerSource.HostBot || source == SpeakerSource.ObservedBot ||
                (source == SpeakerSource.Native && player.IsAI);
            if (ai)
            {
                WildSpawnType? role = null;
                try { role = player.Profile?.Info?.Settings?.Role; }
                catch (Exception e) { Warn(e); }
                if (!role.HasValue)
                {
                    try { role = player.AIData?.BotOwner?.Profile?.Info?.Settings?.Role; }
                    catch (Exception e) { Warn(e); }
                }
                string name = role.HasValue ? Enum.GetName(typeof(WildSpawnType), role.Value) ?? role.Value.ToString() : "ai";
                // Missing metadata is not evidence of an assault Scav.
                var category = role.HasValue ? Settings.GuessRoleKindFromAiType(name) : Settings.RoleKind.Unknown;
                return new SpeakerIdentity(source, true, false, name, (int?)role, category);
            }

            bool friendly = source == SpeakerSource.ObservedTeammate || player.IsFriendlyToMain();
            var kind = Settings.RoleKind.Player;
            if (friendly) kind = Settings.RoleKind.Teammate;
            else
            {
                switch (player.Side)
                {
                    case EPlayerSide.Bear: kind = Settings.RoleKind.PmcBear; break;
                    case EPlayerSide.Usec: kind = Settings.RoleKind.PmcUsec; break;
                    case EPlayerSide.Savage: kind = Settings.RoleKind.Scav; break;
                }
            }
            return new SpeakerIdentity(source, false, friendly, "player", null, kind);
        }

        private static void Warn(Exception e)
        {
            if (LogThrottle.Allow("speaker.identity", 15))
                Plugin.Log?.LogWarning("[Subtitle] Speaker information unavailable: " + e.Message);
        }
    }
}
