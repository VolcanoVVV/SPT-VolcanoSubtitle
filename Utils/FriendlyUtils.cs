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

        // Keep the public entry point for extensions compiled against 2.4.3.
        // Group membership is now read on demand, so no invalidation is needed.
        public static void InvalidateMainPlayerCache() { }

        // Fika can assign GroupId after registration, even on a reused local
        // player. Only human speakers need this check, so read the current group.
        public static bool IsFriendlyToMain(this IPlayer player)
        {
            try
            {
                if (player == null || player.IsYourPlayer) return false;
                var group = GetGroupIdSafe(GetMainPlayer());
                return !string.IsNullOrEmpty(group) && group == GetGroupIdSafe(player);
            }
            catch { return false; }
        }
    }
}
