using EFT;
using System;
using System.Collections.Generic;
using System.Reflection;
#if GAME_IL2CPP
using Il2CppInterop.Runtime.InteropTypes;
#endif

namespace Subtitle.Utils
{
    public static partial class SpeakerIndex
    {
#if GAME_IL2CPP
        // IL2CPP identity keys are boxed native pointers.
        private static readonly IEqualityComparer<object> Keys = EqualityComparer<object>.Default;
#else
        // Unity objects can compare equal by a recycled instance ID. On Mono the
        // original managed object is stable for the lifetime of a speaker.
        private sealed class InstanceKeys : IEqualityComparer<object>
        {
            public new bool Equals(object a, object b) => ReferenceEquals(a, b);
            public int GetHashCode(object value) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
        }

        private static readonly IEqualityComparer<object> Keys = new InstanceKeys();
#endif
        private static readonly Dictionary<object, IPlayer> _bySpeaker = new Dictionary<object, IPlayer>(Keys);
        // Reverse lookup permits O(1) removal on departure.
        private static readonly Dictionary<object, object> _byPlayer = new Dictionary<object, object>(Keys);

        // Non-EFT IPlayer implementations may expose a public speaker property.
        private static readonly Dictionary<Type, PropertyInfo> PublicAudio = new Dictionary<Type, PropertyInfo>();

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

        public static void IndexPlayer(IPlayer p)
        {
            if (p == null) return;
            var player = AsPlayer(p);
            // Player, FikaBot and ObservedPlayer all expose EFT's public Speaker.
            // During spawn it may not be assigned yet. Repair it on the next event.
            object speaker = !ReferenceEquals(player, null)
                ? (player == null ? null : player.Speaker)
                : ReadExternalAudio(p);
            if (speaker == null)
            {
                RemovePlayer(p);
                return;
            }

            var playerKey = UnityCompat.ObjectIdentity(p);
            var speakerKey = UnityCompat.ObjectIdentity(speaker);
            if (_byPlayer.TryGetValue(playerKey, out var old) && !Keys.Equals(old, speakerKey))
                _bySpeaker.Remove(old);
            if (_bySpeaker.TryGetValue(speakerKey, out var previous) && !UnityCompat.SameObject(previous, p))
                _byPlayer.Remove(UnityCompat.ObjectIdentity(previous));
            _bySpeaker[speakerKey] = p;
            _byPlayer[playerKey] = speakerKey;
        }

        private static object ReadExternalAudio(IPlayer player)
        {
            try
            {
                Type type = player.GetType();
                if (!PublicAudio.TryGetValue(type, out var audio))
                {
                    foreach (var prop in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
                    {
                        if (prop.GetMethod?.IsPublic != true || prop.GetIndexParameters().Length != 0 ||
                            prop.PropertyType.Name.IndexOf("Speaker", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        audio = prop;
                        break;
                    }
                    PublicAudio[type] = audio;
                }
                return audio?.GetValue(player, null);
            }
            catch { return null; }
        }

        internal static Player AsPlayer(IPlayer player)
        {
#if GAME_IL2CPP
            return player as Player ?? (player as Il2CppObjectBase)?.TryCast<Player>();
#else
            return player as Player;
#endif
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
            var playerKey = UnityCompat.ObjectIdentity(p);
            object spk;
            if (_byPlayer.TryGetValue(playerKey, out spk))
            {
                _byPlayer.Remove(playerKey);
                _bySpeaker.Remove(spk);
            }
        }

        public static IPlayer TryGetBySpeaker(object speakerObj)
        {
            if (speakerObj == null || !_bySpeaker.TryGetValue(UnityCompat.ObjectIdentity(speakerObj), out var p))
                return null;
            var player = AsPlayer(p);
            if (ReferenceEquals(player, null) || (player != null && UnityCompat.SameObject(player.Speaker, speakerObj)))
                return p;
            // Reconnect can replace the speaker before an unregister event arrives.
            RemovePlayer(p);
            return null;
        }
    }
}
