using System;
using System.Collections.Generic;
using BepInEx.Configuration;

namespace Subtitle.Config
{
    internal partial class Settings
    {
        public enum Channel { Subtitle, Danmaku, World3D }

        // 角色类别（补丁层会根据 IPlayer 判定归类）
        public enum RoleKind
        {
            Unknown,
            Player,
            Teammate,
            PmcBear, PmcUsec,
            Scav, Raider, Rogue, Cultist,
            BossFollower, Zombie, Goons, Bosses,
            Narrator
        }

        internal const string AiRoleVisibilityKeyPrefix = "AI 角色显示 ";
        // Channel and role are dense enums. Store the entries, never a snapshot
        // of their values, so changing visibility still takes effect immediately.
        private const int RoleSlots = (int)RoleKind.Bosses + 1;
        private static readonly ConfigEntry<bool>[] s_AiRoleVisibility =
            new ConfigEntry<bool>[((int)Channel.World3D + 1) * RoleSlots];
        private static readonly RoleKind[] s_AiDisplayRoles =
        {
            RoleKind.Scav, RoleKind.BossFollower, RoleKind.Bosses, RoleKind.Goons,
            RoleKind.Raider, RoleKind.Rogue, RoleKind.Cultist, RoleKind.Zombie, RoleKind.PmcBear, RoleKind.PmcUsec
        };

        internal static bool IsAiRoleVisible(Channel channel, RoleKind role) =>
            (uint)channel > (uint)Channel.World3D || (uint)role >= RoleSlots ||
            s_AiRoleVisibility[(int)channel * RoleSlots + (int)role]?.Value != false;

        private static Dictionary<string, RoleKind> s_UserRoleKindMapExact;
        private static List<KeyValuePair<string, RoleKind>> s_UserRoleKindMapPrefix;

        // Exact EFT aliases. User mappings are checked first, including prefix overrides.
        private static readonly string[] kRogueAliasesLC = { "exusec", "exusecfree" };
        private static readonly string[] kRaiderAliasesLC = { "pmcbot", "pmcbotblackdiv", "pmcbotblackdivseason" };
        private static readonly string[] kScavAliasesLC = {
            "assault",
            "marksman",
            "test",
            "assaultgroup",
            "cursedassault",
            "crazyassaultevent",
            "skier",
            "peacemaker",
            "gifter",
            "arenafighter",
            "shooterbtr",
            "spiritwinter",
            "spiritspring",
            "arenafighterevent"
        };
        private static readonly string[] kCultistAliasesLC = {
            "sectantpriest",
            "sectantwarrior",
            "sectactpriestevent"
        };
        private static readonly string[] kGoonsAliasesLC = {
            "followerbigpipe",
            "followerbirdeye",
            "bossknight",
            "sectantoni",
            "sectantpredvestnik",
            "sectantprizrak"
        };
        private static readonly string[] kBossFollowerAliasesLC = {
            "followerboarclose1",
            "followertest",
            "followergluharassault",
            "followergluharscout",
            "followergluharsecurity",
            "followergluharsnipe",
            "followerboarclose2",
            "followerboar",
            "bossboarsniper",
            "followerkolontayassault",
            "followerkolontaysecurity",
            "followerbully",
            "followerbullyblackdiv",
            "followerwedgelab",
            "followerscourgeeventlab",
            "followersanitar",
            "followerkojaniy",
            "followerzryachiy",
            "followertagilla",
            "tagillahelperagro",
            "blackdivision"
        };
        private static readonly string[] kZombieAliasesLC = {
            "infectedpmc",
            "infectedlaborant",
            "infectedscreamer",
            "infectedassault",
            "infectedcivil"
        };
        private static readonly string[] kBossAliasesLC = {
            "bosstest",
            "sectantprizrak",
            "bossgluhar",
            "bossboar",
            "bosskilla",
            "bosskolontay",
            "sectantoni",
            "sectantpredvestnik",
            "bosspartisan",
            "bossbully",
            "bossbullyblackdiv",
            "bosswedge",
            "bosswedgelab",
            "bossscourgeeventlab",
            "bosssanitar",
            "bosstagillaagro",
            "bosskojaniy",
            "bosstagilla",
            "bosskillaagro",
            "infectedtagilla",
            "bosszryachiy",
            "peacefullzryachiyevent",
            "ravangezryachiyevent"
        };

        // 别名 -> 角色类别 的字典（按原 if 链顺序构建，重复别名只保留先命中的角色；
        // 与自定义角色表使用相同的大小写规则，命中常见职业时避免创建小写副本。）
        private static readonly Dictionary<string, RoleKind> s_RoleKindByAlias = BuildRoleKindAliasMap();

        private static Dictionary<string, RoleKind> BuildRoleKindAliasMap()
        {
            var map = new Dictionary<string, RoleKind>(StringComparer.OrdinalIgnoreCase);
            AddRoleAliases(map, kRogueAliasesLC, RoleKind.Rogue);
            AddRoleAliases(map, kRaiderAliasesLC, RoleKind.Raider);
            AddRoleAliases(map, kScavAliasesLC, RoleKind.Scav);
            AddRoleAliases(map, kCultistAliasesLC, RoleKind.Cultist);
            AddRoleAliases(map, kGoonsAliasesLC, RoleKind.Goons);
            AddRoleAliases(map, kBossFollowerAliasesLC, RoleKind.BossFollower);
            AddRoleAliases(map, kZombieAliasesLC, RoleKind.Zombie);
            AddRoleAliases(map, kBossAliasesLC, RoleKind.Bosses);
            return map;
        }

        private static void AddRoleAliases(Dictionary<string, RoleKind> map, string[] aliases, RoleKind kind)
        {
            for (int i = 0; i < aliases.Length; i++)
            {
                if (!map.ContainsKey(aliases[i]))
                    map.Add(aliases[i], kind);
            }
        }

        private static bool TryParseRoleKind(string value, out RoleKind kind)
        {
            kind = RoleKind.Scav;
            if (string.IsNullOrEmpty(value)) return false;
            string normalized = value.Trim();
            if (string.Equals(normalized, "Boss", StringComparison.OrdinalIgnoreCase)) normalized = "Bosses";
            if (string.Equals(normalized, "Follower", StringComparison.OrdinalIgnoreCase)) normalized = "BossFollower";
            return Enum.TryParse(normalized, true, out kind);
        }

        private static bool TryGetUserRoleKind(string aiType, out RoleKind kind)
        {
            kind = RoleKind.Scav;
            if (string.IsNullOrEmpty(aiType)) return false;
            EnsureUserRoleMapLoaded();

            if (s_UserRoleKindMapExact != null && s_UserRoleKindMapExact.TryGetValue(aiType, out kind))
                return true;

            if (s_UserRoleKindMapPrefix != null)
            {
                for (int i = 0; i < s_UserRoleKindMapPrefix.Count; i++)
                {
                    var kv = s_UserRoleKindMapPrefix[i];
                    if (aiType.StartsWith(kv.Key, StringComparison.OrdinalIgnoreCase))
                    {
                        kind = kv.Value;
                        return true;
                    }
                }
            }
            return false;
        }

        public static RoleKind GuessRoleKindFromAiType(string aiType)
        {
            try
            {
                if (string.IsNullOrEmpty(aiType)) return RoleKind.Scav;
                var t = aiType;

                // RoleType.jsonc 的对象写法可覆盖内置颜色类别，供第三方角色无代码扩展。
                RoleKind userKind;
                if (TryGetUserRoleKind(t, out userKind)) return userKind;

                // 先查别名表（字典 O(1)，替代原来的 8 次数组线性扫描）
                RoleKind aliased;
                if (s_RoleKindByAlias.TryGetValue(t, out aliased)) return aliased;

                // 仅对没有别名的自定义/新职业执行兜底规则。
                t = t.ToLowerInvariant();
                if (t.StartsWith("pmcbear") || t == "pmcbear") return RoleKind.PmcBear;
                if (t.StartsWith("pmcusec") || t == "pmcusec") return RoleKind.PmcUsec;
                if (t.StartsWith("assault") || t == "scav") return RoleKind.Scav;
                if (t.Contains("raider")) return RoleKind.Raider;
                if (t.Contains("rogue")) return RoleKind.Rogue;
                if (t.Contains("cultist")) return RoleKind.Cultist;
                if (t.Contains("follower")) return RoleKind.BossFollower;
                if (t.Contains("zombie")) return RoleKind.Zombie;
                if (t.Contains("goons")) return RoleKind.Goons;
                if (t.Contains("boss")) return RoleKind.Bosses;
            }
            catch { }
            // 只有补丁层明确判定为玩家/队友时才覆盖对应类别；未知 AI 按约定归入 Scav。
            return RoleKind.Scav;
        }
    }
}
