using EFT;
using System;
using System.Collections.Generic;
using System.Reflection;
#if GAME_IL2CPP
using Il2CppInterop.Runtime.InteropTypes;
#endif

namespace Subtitle.Utils
{
   public static class SpeakerIndex
   {
        private static readonly Dictionary<object, IPlayer> _bySpeaker = new Dictionary<object, IPlayer>();
        // 反向索引：玩家 → 其 Speaker，用于 O(1) 移除
        private static readonly Dictionary<object, object> _byPlayer = new Dictionary<object, object>();

        // 全成员扫描兜底命中后缓存成员信息，避免每次注册都全量反射
        private static readonly Dictionary<Type, MemberInfo> s_SpeakerMemberCache = new Dictionary<Type, MemberInfo>();

        private static GameWorld _world;
        private static bool _observed;
        internal static bool HasWorld => !ReferenceEquals(_world, null);

        // Hideout and aborted loads can register players without ever creating
        // the battle HUD. Registration can also precede singleton publication.
        internal static bool EndIfDetached(GameWorld current)
        {
            if (!HasWorld) return false;
            if (IsWorld(current) && _world != null) { _observed = true; return false; }
            if (!_observed && _world != null) return false;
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

            const BindingFlags BF = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var t = p.GetType();
            object spk = null;

            // 0) 强类型快路径：Player.Speaker 是公开字段（4.1.x）
            var pl = AsPlayer(p);
            if (pl != null)
            {
                try { spk = pl.Speaker; } catch { }
                // Standard players may register before the game assigns a speaker.
                // Never evaluate hundreds of unrelated getters on each AI spawn.
                if (spk == null && t == typeof(Player))
                {
                    RemovePlayer(p);
                    return;
                }
            }

            // 1) 先试常见命名
            if (spk == null) { try { var pi = t.GetProperty("PhraseSpeaker", BF); if (pi != null && pi.CanRead) spk = pi.GetValue(p, null); } catch { } }
            if (spk == null) { try { var pi = t.GetProperty("Speaker", BF); if (pi != null && pi.CanRead) spk = pi.GetValue(p, null); } catch { } }
            if (spk == null) { try { var fi = t.GetField("_phraseSpeaker", BF); if (fi != null) spk = fi.GetValue(p); } catch { } }
            if (spk == null) { try { var fi = t.GetField("_speaker", BF); if (fi != null) spk = fi.GetValue(p); } catch { } }

            // 1.5) 上次全成员扫描命中的成员，同类型直接复用
            if (spk == null)
            {
                MemberInfo cached;
                if (s_SpeakerMemberCache.TryGetValue(t, out cached) && cached != null)
                {
                    spk = ReadMemberValue(cached, p);
                }
            }

            // 2) 兜底：按“类型名”扫描成员，找含 PhraseSpeaker 的对象，或含 Speaker 且带 Play() 方法的对象
            if (spk == null)
            {
                try
                {
                    var members = t.GetMembers(BF);
                    for (int i = 0; i < members.Length; i++)
                    {
                        // Avoid invoking unrelated getters on bots and replicated
                        // players that are registered before their speaker exists.
                        MemberInfo member = members[i];
                        Type valueType;
                        if (member is FieldInfo field) valueType = field.FieldType;
                        else if (member is PropertyInfo property && property.CanRead &&
                            property.GetIndexParameters().Length == 0) valueType = property.PropertyType;
                        else continue;
                        if (valueType.IsValueType || valueType == typeof(string)) continue;
                        if (valueType != typeof(object) && !valueType.IsInterface &&
                            valueType.Name.IndexOf("Speaker", StringComparison.OrdinalIgnoreCase) < 0 &&
                            member.Name.IndexOf("Speaker", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        object v = ReadMemberValue(member, p);
                        if (v == null) continue;

                        var n = v.GetType().Name;
                        bool looksLikePhraseSpeaker =
                            (n.IndexOf("PhraseSpeaker", StringComparison.OrdinalIgnoreCase) >= 0) ||
                            (n.IndexOf("Speaker", StringComparison.OrdinalIgnoreCase) >= 0 &&
                             HasPlayMethod(v));

                        if (looksLikePhraseSpeaker)
                        {
                            spk = v;
                            s_SpeakerMemberCache[t] = members[i]; // 缓存命中成员
                            break;
                        }
                    }
                }
                catch { }
            }

            if (spk == null) RemovePlayer(p);
            else
            {
                // 同一玩家重复注册时，先摘掉旧的正向映射
                var playerKey = UnityCompat.ObjectIdentity(p);
                var speakerKey = UnityCompat.ObjectIdentity(spk);
                object oldSpk;
                if (_byPlayer.TryGetValue(playerKey, out oldSpk) && !Equals(oldSpk, speakerKey))
                    _bySpeaker.Remove(oldSpk);

                if (_bySpeaker.TryGetValue(speakerKey, out var previous) && !UnityCompat.SameObject(previous, p))
                    _byPlayer.Remove(UnityCompat.ObjectIdentity(previous));
                _bySpeaker[speakerKey] = p; // 建立 “PhraseSpeaker实例 → IPlayer” 的映射
                _byPlayer[playerKey] = speakerKey;
            }
        }

        // 辅助：读取属性/字段成员的值
        private static object ReadMemberValue(MemberInfo m, object instance)
        {
            try
            {
                var pi = m as PropertyInfo;
                if (pi != null && pi.CanRead) return pi.GetValue(instance, null);
                var fi = m as FieldInfo;
                if (fi != null) return fi.GetValue(instance);
            }
            catch { }
            return null;
        }

        // 辅助：判断该对象是否有 Play() 实例方法
        private static bool HasPlayMethod(object o)
        {
            try
            {
                return o.GetType().GetMethod("Play",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) != null;
            }
            catch { return false; }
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
            if (speakerObj != null && _bySpeaker.TryGetValue(UnityCompat.ObjectIdentity(speakerObj), out var p)) return p;
            return null;
        }
   }
}
