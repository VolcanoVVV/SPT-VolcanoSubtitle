using EFT;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Il2CppInterop.Runtime.InteropTypes;

namespace Subtitle.Utils
{
    public static partial class SpeakerIndex
    {
        // Different IL2CPP wrappers can describe the same player or speaker.
        // A value key avoids boxing an IntPtr for every voice callback.
        private readonly struct BindingKey : IEquatable<BindingKey>
        {
            private readonly nint _pointer;
            private readonly object _managed;

            internal BindingKey(object instance)
            {
                _pointer = instance is IIl2CppObjectBase native ? native.Pointer : 0;
                _managed = _pointer == 0 ? instance : null;
            }

            public bool Equals(BindingKey other) =>
                _pointer == other._pointer && ReferenceEquals(_managed, other._managed);
            public override bool Equals(object obj) => obj is BindingKey other && Equals(other);
            public override int GetHashCode() =>
                _managed == null ? _pointer.GetHashCode() : RuntimeHelpers.GetHashCode(_managed);
        }

        private static readonly Dictionary<BindingKey, IPlayer> _bySpeaker = new();
        private static readonly Dictionary<BindingKey, BindingKey> _byPlayer = new();

        // Only for external IPlayer implementations that do not derive from Player.
        private static readonly Dictionary<Type, PropertyInfo> PublicAudio = new();

        private static GameWorld _world;
        private static bool _observed;
        internal static bool HasWorld => !ReferenceEquals(_world, null);

        // Hideout and aborted loads can register players without ever creating
        // the battle HUD. Registration can also precede singleton publication.
        internal static bool EndIfDetached(GameWorld current)
        {
            if (!HasWorld) return false;
            if (IsWorld(current) && _world != null) { _observed = true; return false; }
            if (!_observed && _world != null && current == null) return false;
            Clear();
            return true;
        }

        internal static bool IsWorld(GameWorld world) => UnityCompat.SameObject(_world, world);

        internal static bool BeginWorld(GameWorld world)
        {
            if (world == null || IsWorld(world)) return false;
            bool replaced = !ReferenceEquals(_world, null);
            Clear();
            _world = world;
            return replaced;
        }

        internal static bool EndWorld(GameWorld world)
        {
            if (!HasWorld || !IsWorld(world)) return false;
            Clear();
            return true;
        }

        public static void IndexPlayer(IPlayer p) => Index(p, false);

        // The spawn event supplies the managed Fika instance, even when EFT
        // returns a plain Player wrapper for the same native actor.
        internal static void IndexCoopPlayer(Player player) => Index(player, true);

        internal static IPlayer RegisteredPlayer(IPlayer player)
        {
            if (player != null && _byPlayer.TryGetValue(new BindingKey(player), out var key) &&
                _bySpeaker.TryGetValue(key, out var owner)) return owner;
            return null;
        }

        private static void Index(IPlayer p, bool fromCoop)
        {
            if (p == null) return;

            // Fika and EFT both expose Player.Speaker. A null speaker during
            // registration is normal and will be repaired on spawn or playback.
            var player = AsPlayer(p);
            object spk = player != null ? player.Speaker : ReadExternalAudio(p);

            if (spk == null)
            {
                // An incomplete secondary wrapper must not erase a live binding.
                if (!fromCoop && RegisteredPlayer(p) is Player owner && !ReferenceEquals(owner, p)
                    && owner != null && owner.Speaker != null) return;
                RemovePlayer(p);
                return;
            }

            var playerKey = new BindingKey(p);
            var speakerKey = new BindingKey(spk);
            if (_byPlayer.TryGetValue(playerKey, out var oldSpk) && !oldSpk.Equals(speakerKey))
                _bySpeaker.Remove(oldSpk);

            if (_bySpeaker.TryGetValue(speakerKey, out var previous))
            {
                if (!UnityCompat.SameObject(previous, p))
                    _byPlayer.Remove(new BindingKey(previous));
                else if (!fromCoop)
                    return;
            }
            _bySpeaker[speakerKey] = p;
            _byPlayer[playerKey] = speakerKey;
        }

        private static object ReadExternalAudio(IPlayer player)
        {
            if (player is Il2CppObjectBase) return null;
            try
            {
                Type type = player.GetType();
                if (!PublicAudio.TryGetValue(type, out var audio))
                {
                    foreach (var prop in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
                    {
                        if (prop.GetMethod?.IsPublic != true || prop.GetIndexParameters().Length != 0 ||
                            !prop.PropertyType.Name.Contains("Speaker", StringComparison.OrdinalIgnoreCase)) continue;
                        audio = prop;
                        break;
                    }
                    PublicAudio[type] = audio;
                }
                return audio?.GetValue(player);
            }
            catch { return null; }
        }

        internal static Player AsPlayer(IPlayer player)
        {
            return player as Player ?? (player as Il2CppObjectBase)?.TryCast<Player>();
        }

        internal static void Clear()
        {
            _byPlayer.Clear();
            _bySpeaker.Clear();
            _world = null;
            _observed = false;
        }

        public static void RemovePlayer(IPlayer p)
        {
            if (p == null) return;
            var playerKey = new BindingKey(p);
            if (_byPlayer.Remove(playerKey, out var speakerKey)) _bySpeaker.Remove(speakerKey);
        }

        public static IPlayer TryGetBySpeaker(object speakerObj)
        {
            if (speakerObj == null || !_bySpeaker.TryGetValue(new BindingKey(speakerObj), out var p))
                return null;
            var player = AsPlayer(p);
            if (ReferenceEquals(player, null) || (player != null && UnityCompat.SameObject(player.Speaker, speakerObj)))
                return p;
            // Reconnect may replace a speaker before we get the unregister event.
            RemovePlayer(p);
            return null;
        }
    }
}
