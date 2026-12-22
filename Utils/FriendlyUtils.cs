using Comfort.Common;
using EFT;

namespace Subtitle.Utils
{
    public static class FriendlyUtils
    {
        // 取本地玩家
        public static IPlayer GetMainPlayer()
        {
            var gw = Singleton<GameWorld>.Instance;
            return gw != null ? gw.MainPlayer as IPlayer : null;
        }

        // 兼容性获取 GroupId（避免部分版本/观察者对象取不到）
        public static string GetGroupIdSafe(IPlayer p)
        {
            if (p == null) return null;
            try
            {
                // 直取 IPlayer.GroupId
                var direct = p.GroupId;
                if (!string.IsNullOrEmpty(direct)) return direct;
            }
            catch { }

            // Retain the Profile fallback without rebuilding Traverse paths
            // for every solo player whose live group is empty.
            try
            {
                var group = p.Profile?.Info?.GroupId;
                if (!string.IsNullOrEmpty(group)) return group;
            }
            catch { }

            return null;
        }

        // —— 本地玩家 GroupId 缓存：每条语音都会判定多次友军，避免反复 Singleton+反射 ——
        private static IPlayer s_CachedMainPlayer;
        private static string s_CachedMainGroupId;

        // 对局结束（本地玩家注销）时调用，清空缓存
        public static void InvalidateMainPlayerCache()
        {
            s_CachedMainPlayer = null;
            s_CachedMainGroupId = null;
        }

        // ★ 友军判定：与本地玩家 GroupId 一致，且不是本地玩家本人
        public static bool IsFriendlyToMain(this IPlayer player)
        {
            try
            {
                var main = GetMainPlayer();
                if (player == null || main == null) return false;

                // 本地玩家引用不变时直接复用缓存的 GroupId
                if (!UnityCompat.SameObject(main, s_CachedMainPlayer))
                {
                    s_CachedMainPlayer = main;
                    s_CachedMainGroupId = GetGroupIdSafe(main);
                }

                var mg = s_CachedMainGroupId;
                return !string.IsNullOrEmpty(mg) && mg == GetGroupIdSafe(player) && !player.IsYourPlayer;
            }
            catch { return false; }
        }
    }
}
