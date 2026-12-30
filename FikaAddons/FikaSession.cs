using System;
using Comfort.Common;
using EFT;
using Fika.Core.Main.Components;
using Fika.Core.Main.FreeCamera;
using Fika.Core.Main.Players;
using Fika.Core.Main.Utils;
using Fika.Core.Modding;
using Fika.Core.Modding.Events;
using Fika.Core.Networking;
using Il2CppInterop.Runtime.InteropTypes;
using Subtitle.Utils;

namespace Subtitle.Compatibility
{
    // No network traffic, patches to Fika, or per-frame searches for players.
    internal sealed class FikaSession : ICoopClient, IDisposable
    {
        private GameWorld _world;
        private IFikaNetworkManager _manager;
        private bool _subscribed;

        public GameWorld RaidWorld => _world;
        public bool Headless => FikaBackendUtils.IsHeadless;
        public bool Spectating => FikaBackendUtils.IsSpectator ||
            Singleton<FreeCameraController>.Instance?.IsScriptActive == true;

        public SpeakerSource Identify(IPlayer player, out IPlayer canonical)
        {
            // An IPlayer obtained from an interop list can be a different wrapper
            // around the same native object that we received from OnPlayerSpawned.
            var actor = player as FikaPlayer ?? SpeakerIndex.RegisteredPlayer(player) as FikaPlayer
                ?? (player as Il2CppObjectBase)?.TryCast<FikaPlayer>();
            canonical = actor ?? player;
            if (actor is FikaBot) return SpeakerSource.HostBot;
            if (actor == null) return SpeakerSource.Native;
            if (actor.IsObservedAI) return SpeakerSource.ObservedBot;
            if (actor is not ObservedPlayer) return SpeakerSource.Native;
            return FikaGlobals.IsGroupMember(actor) ? SpeakerSource.ObservedTeammate : SpeakerSource.ObservedHuman;
        }

        public Player FindSpeaker(BaseSpeaker speaker)
        {
            // NetId and BaseSpeaker.Id are different domains. A dictionary hit
            // is only a hint, and must identify the exact same native speaker.
            if (_world != null && speaker != null && CoopHandler.TryGetCoopHandler(out var coop) && coop != null &&
                coop.Players?.TryGetValue(speaker.Id, out var actor) == true && actor != null &&
                UnityCompat.SameObject(actor.GameWorld, _world) && UnityCompat.SameObject(actor.Speaker, speaker))
                return actor;
            return null;
        }

        internal void Subscribe()
        {
            if (_subscribed || Headless) return;
            _subscribed = true;
            FikaPlayer.OnPlayerSpawned += Spawned;
            FikaPlayer.OnPlayerDestroyed += Destroyed;
            FikaEventDispatcher.SubscribeEvent<GameWorldStartedEvent>(Started);
            FikaEventDispatcher.SubscribeEvent<FikaGameEndedEvent>(Ended);
            FikaEventDispatcher.SubscribeEvent<FikaNetworkManagerDestroyedEvent>(Disconnected);
        }

        public void Dispose()
        {
            if (!_subscribed) return;
            _subscribed = false;
            // A partial subscription or one broken upstream callback must not
            // prevent the remaining handlers and raid references from being released.
            Detach(() => FikaPlayer.OnPlayerSpawned -= Spawned);
            Detach(() => FikaPlayer.OnPlayerDestroyed -= Destroyed);
            Detach(() => FikaEventDispatcher.UnsubscribeEvent<GameWorldStartedEvent>(Started));
            Detach(() => FikaEventDispatcher.UnsubscribeEvent<FikaGameEndedEvent>(Ended));
            Detach(() => FikaEventDispatcher.UnsubscribeEvent<FikaNetworkManagerDestroyedEvent>(Disconnected));
            CloseWorld();
        }

        private static void Detach(Action remove)
        {
            try { remove(); }
            catch (Exception error) { Warn(error); }
        }

        private void BindWorld(GameWorld world)
        {
            _world = world;
            _manager = FikaGlobals.NetworkManager;
            if (SpeakerIndex.BeginWorld(world)) Plugin.ClearRaidBindings();
        }

        private void Started(GameWorldStartedEvent e)
        {
            try
            {
                var current = Singleton<GameWorld>.Instance;
                if (e.GameWorld != null && (current == null || UnityCompat.SameObject(e.GameWorld, current)))
                    BindWorld(e.GameWorld);
            }
            catch (Exception error) { Warn(error); }
        }

        private void Spawned(FikaPlayer actor)
        {
            try
            {
                if (actor == null) return;
                var current = Singleton<GameWorld>.Instance;
                if (current == null || !UnityCompat.SameObject(actor.GameWorld, current)) return;
                BindWorld(current);
                SpeakerIndex.IndexCoopPlayer(actor);
            }
            catch (Exception error) { Warn(error); }
        }

        private static void Destroyed(FikaPlayer actor)
        {
            try { SpeakerIndex.RemovePlayer(actor); }
            catch (Exception error) { Warn(error); }
        }

        private void Ended(FikaGameEndedEvent _) => CloseWorld();

        private void Disconnected(FikaNetworkManagerDestroyedEvent e)
        {
            if (ReferenceEquals(_manager, e.Manager)) CloseWorld();
        }

        private void CloseWorld()
        {
            var world = _world;
            _world = null;
            _manager = null;
            if (ReferenceEquals(world, null)) return;
            try { Plugin.EndCoopWorld(world); }
            catch (Exception error) { Warn(error); }
        }

        private static void Warn(Exception error)
        {
            if (LogThrottle.Allow("speaker.fika", 15))
                Plugin.Log?.LogWarning("[Subtitle] Fika event unavailable: " + error.Message);
        }
    }
}
