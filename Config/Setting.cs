#if GAME_IL2CPP
using KeyboardShortcut = BepInEx.Unity.IL2CPP.Configuration.KeyboardShortcut;
#endif
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Newtonsoft.Json.Linq;
using Subtitle.Utils;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Subtitle.Config
{
    internal partial class Settings
    {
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

        public enum TextAnchorOption
        {
            None = -1,
            UpperLeft = 0,
            UpperCenter = 1,
            UpperRight = 2,
            MiddleLeft = 3,
            MiddleCenter = 4,
            MiddleRight = 5,
            LowerLeft = 6,
            LowerCenter = 7,
            LowerRight = 8,
            Custom = 9
        }

        public static ConfigFile Config;
        public static List<ConfigEntryBase> ConfigEntries = new List<ConfigEntryBase>();
        // 纯动作条目（按钮/折叠开关）：值无意义，分类/全局重置时跳过（Init 末尾统一登记）
        private static readonly HashSet<ConfigEntryBase> s_NonResettable = new HashSet<ConfigEntryBase>();
        private static readonly ManualLogSource s_Log = BepInEx.Logging.Logger.CreateLogSource("Subtitle.Settings");
        private static List<string> s_PresetNames = new List<string>();
        private static int s_SelectedPresetIndex = 0; // 仅用于 UI 的“待应用选择”
        private static bool s_PresetListLoaded = false;
        private static Dictionary<string, string> s_UserRoleMapExact;
        private static List<KeyValuePair<string, string>> s_UserRoleMapPrefix; // 前缀匹配（小写）
        private static Dictionary<string, RoleKind> s_UserRoleKindMapExact;
        private static List<KeyValuePair<string, RoleKind>> s_UserRoleKindMapPrefix;
        private static List<string> s_AllAiTypeKeysCache;
        private static bool s_RoleTypeLoaded;

        public enum SelfPronounOption
        {
            略称,
            玩家名,
            声线名
        }

        // —— Sections —— //
        internal const string GeneralSection = "1. 通用";
        internal const string InterfaceSection = "1.1 界面";
        internal const string CompatibilitySection = "1.2 兼容性";
#if GAME_4_1 && !GAME_IL2CPP
        internal const string ModIntegrationSection = "1.3 Mod 兼容 / 联动";
        internal static ConfigEntry<string> IntegrationChineseFont, IntegrationWesternFont;
        internal static ConfigEntry<int> IntegrationFontSize, IntegrationOffsetX, IntegrationOffsetY;
        internal static ConfigEntry<bool> IntegrationBackground, IntegrationTypewriter;
        internal static ConfigEntry<Color> IntegrationBackgroundColor;
        internal static ConfigEntry<float> IntegrationPaddingX, IntegrationPaddingY, IntegrationCharactersPerSecond;
#endif

        private const string SubtitleGeneralSection = "2 字幕 - 通用";
        private const string SubtitleAdvancedSection = "2.1 字幕 - 进阶";

        private const string SubRoleColorSection = "2.2 字幕 - 角色颜色";
        private const string SubRoleTextColorSection = "2.3 字幕 - 角色文本颜色";

        private const string DanmakuGeneralSection = "3 弹幕 - 通用";
        private const string DanmakuAdvancedSection = "3.1 弹幕 - 进阶";

        private const string DmRoleColorSection = "3.2 弹幕 - 角色颜色";
        private const string DmRoleTextColorSection = "3.3 弹幕 - 角色文本颜色";

        private const string World3DGeneralSection = "4 3D气泡 - 通用";
        private const string World3DAdvancedSection = "4.1 3D气泡 - 进阶";

        private const string W3dRoleColorSection = "4.2 3D气泡 - 角色颜色";
        private const string W3dRoleTextColorSection = "4.3 3D气泡 - 角色文本颜色";

        internal const string DebugSection = "99. 测试";

        // —— General —— //
        public static ConfigEntry<string> TextPresetName;
        public static ConfigEntry<string> SettingsWindowButton;
        public static ConfigEntry<bool> StreamerModeEnabled;
        public static ConfigEntry<StreamerMaskStyle> StreamerMaskStyle;
        public static ConfigEntry<KeyboardShortcut> SettingsWindowHotkey;
        public static ConfigEntry<string> UiLanguage;


        // —— Subtitle General —— //
        public static ConfigEntry<bool> EnableSubtitle;
        internal static ConfigEntry<bool> FollowBattleHud;
        internal static ConfigEntry<BilingualMode> BilingualSubtitleMode, BilingualDanmakuMode, BilingualWorld3DMode;
        internal static ConfigEntry<bool> CombatSubtitleEnabled, CombatSubtitleOnFire;
        internal static ConfigEntry<CombatSubtitleMode> CombatSubtitleStack, CombatSubtitleDanmaku, CombatSubtitleWorld3D;
        internal static ConfigEntry<int> CombatSubtitleOpacity;
        internal static ConfigEntry<float> CombatSubtitleFadeOut, CombatSubtitleFadeIn, CombatSubtitleFireDelay;
        public static ConfigEntry<bool> SubtitleEffectsEnabled;
        public static ConfigEntry<bool> SubtitleTremorEffect;
        public static ConfigEntry<bool> SubtitleStunEffect;
        public static ConfigEntry<bool> SubtitleTinnitusBlur;
        public static ConfigEntry<float> SubtitleTremorMotionScale;
        public static ConfigEntry<float> SubtitleStunGhostJitter;
        public static ConfigEntry<float> SubtitleContusionGhostJitter;
        public static ConfigEntry<float> SubtitleGhostJitterRate;
        public static ConfigEntry<float> SubtitleContusionSwayScale;
        public static ConfigEntry<float> SubtitleContusionWarp;
        public static ConfigEntry<float> SubtitleContusionWarpRate;
        internal static ConfigEntry<DistanceOriginMode> DistanceOrigin;
        public static ConfigEntry<bool> DynamicHearingRangeEnabled;
        public static ConfigEntry<int> DynamicHearingRangeCorrectionMeters;
        public static ConfigEntry<bool> DynamicHearingEffectsEnabled;
        public static ConfigEntry<int> DynamicHearingTinnitusRangePercent;
        public static ConfigEntry<int> DynamicHearingInfectionEffectPercent;
        public static ConfigEntry<bool> SubtitleIgnoreDynamicHearing;
        public static ConfigEntry<bool> DanmakuIgnoreDynamicHearing;
        public static ConfigEntry<bool> World3DIgnoreDynamicHearing;
        public static ConfigEntry<bool> SubtitleShowRoleTag;
        public static ConfigEntry<bool> SubtitleShowPmcName;
        public static ConfigEntry<bool> SubtitleShowScavName;
        public static ConfigEntry<SelfPronounOption> SubtitlePlayerSelfPronoun;
        public static ConfigEntry<SelfPronounOption> SubtitleTeammateSelfPronoun;
        public static ConfigEntry<float> SubtitleMaxDistanceMeters;
        public static ConfigEntry<bool> SubtitleShowDistance;
        public static ConfigEntry<float> SubtitleDisplayDelaySec;
        public static ConfigEntry<bool> SubtitleAnimationEnabled;
        public static ConfigEntry<float> SubtitleFadeInSec;
        public static ConfigEntry<float> SubtitleFadeOutSec;
        public static ConfigEntry<bool> SubtitleReadingTimeEnabled;
        public static ConfigEntry<float> SubtitleMinReadingSec;
        public static ConfigEntry<float> SubtitleReadingLeadSec;
        public static ConfigEntry<float> SubtitleReadingCharsPerSec;
        public static ConfigEntry<float> SubtitleMaxReadingSec;
        public static ConfigEntry<float> SubtitleMarqueeCharsPerSecond;
        public static ConfigEntry<float> SubtitleMarqueeEndHoldSec;
        public static ConfigEntry<int> SubtitleMaxVisibleLines;
        public static ConfigEntry<bool> SubtitleRolePriorityEnabled;
        public static ConfigEntry<int> SubtitlePriorityPlayer;
        public static ConfigEntry<int> SubtitlePriorityTeammate;
        public static ConfigEntry<int> SubtitlePriorityPmc;
        public static ConfigEntry<int> SubtitlePriorityScav;
        public static ConfigEntry<int> SubtitlePriorityRaiderRogue;
        public static ConfigEntry<int> SubtitlePriorityCultist;
        public static ConfigEntry<int> SubtitlePriorityBossFollower;
        public static ConfigEntry<int> SubtitlePriorityZombie;
        public static ConfigEntry<int> SubtitlePriorityGoons;
        public static ConfigEntry<int> SubtitlePriorityBosses;
        public static ConfigEntry<int> SubtitlePriorityOther;
        public static ConfigEntry<bool> EnableMapBroadcastSubtitle;
        public static ConfigEntry<bool> SubtitleZombieEnabled;
        public static ConfigEntry<int> SubtitleZombieCooldownSec;
        // —— Subtitle - Advanced ——//
        // 字体
        public static ConfigEntry<string> SubtitleFontBundleName;
        internal static ConfigEntry<string> SubtitleChineseFont, SubtitleWesternFont;
        public static ConfigEntry<string> SubtitleFontFamilyCsv;   // 逗号分隔：SimHei, Microsoft YaHei, game:MainUIFontCN
        public static ConfigEntry<int> SubtitleFontSize;
        public static ConfigEntry<bool> SubtitleFontBold;
        public static ConfigEntry<bool> SubtitleFontItalic;

        // 文本对齐 & 换行
        public static ConfigEntry<TextAnchorOption> SubtitleAlignment;
        public static ConfigEntry<bool> SubtitleWrap;            // Wrap / Overflow
        public static ConfigEntry<int> SubtitleWrapLength;      // >0 强制断行（按可见字符数）
        public static ConfigEntry<int> SubtitleMaxLineChars;    // 单行可见字符数上限（0 不限制；宽度≈字符数×字号）
        public static ConfigEntry<bool> SubtitleMarqueeEnabled; // 不换行且超出窗口宽度时横向滚动
        public static ConfigEntry<bool> SubtitleLongLineMarqueeEnabled;
        public static ConfigEntry<int> SubtitleLongLineThresholdChars;
        public static ConfigEntry<int> SubtitleLongLineWindowChars;
        public static ConfigEntry<float> SubtitleLongLineCharsPerSecond;
        public static ConfigEntry<float> SubtitleLongLineEndHoldSec;

        // 描边
        public static ConfigEntry<bool> SubtitleOutlineEnabled;
        public static ConfigEntry<Color> SubtitleOutlineColor;
        public static ConfigEntry<float> SubtitleOutlineDistX;
        public static ConfigEntry<float> SubtitleOutlineDistY;

        // 阴影
        public static ConfigEntry<bool> SubtitleShadowEnabled;
        public static ConfigEntry<Color> SubtitleShadowColor;
        public static ConfigEntry<float> SubtitleShadowDistX;
        public static ConfigEntry<float> SubtitleShadowDistY;
        public static ConfigEntry<bool> SubtitleShadowUseGraphicAlpha;

        // 布局（LayoutSpec）
        public static ConfigEntry<TextAnchorOption> SubtitleLayoutAnchor;
        internal static ConfigEntry<float> SubtitleCustomPositionX, SubtitleCustomPositionY;
        public static ConfigEntry<float> SubtitleLayoutOffsetX;
        public static ConfigEntry<float> SubtitleLayoutOffsetY;
        public static ConfigEntry<bool> SubtitleLayoutSafeArea;
        public static ConfigEntry<float> SubtitleLayoutMaxWidthPercent;
        public static ConfigEntry<float> SubtitleLayoutLineSpacing;
        public static ConfigEntry<TextAnchorOption> SubtitleLayoutOverrideAlign;
        public static ConfigEntry<float> SubtitleLayoutStackOffsetPercent;

        // 背景（BackgroundSpec）
        public static ConfigEntry<bool> SubtitleBgEnabled;
        public static ConfigEntry<string> SubtitleBgFit;             // text | fullRow
        public static ConfigEntry<Color> SubtitleBgColor;
        public static ConfigEntry<float> SubtitleBgPaddingX;
        public static ConfigEntry<float> SubtitleBgPaddingY;
        public static ConfigEntry<float> SubtitleBgMarginY;
        public static ConfigEntry<string> SubtitleBgSprite;

        // 背景阴影
        public static ConfigEntry<bool> SubtitleBgShadowEnabled;
        public static ConfigEntry<Color> SubtitleBgShadowColor;
        public static ConfigEntry<float> SubtitleBgShadowDistX;
        public static ConfigEntry<float> SubtitleBgShadowDistY;
        public static ConfigEntry<bool> SubtitleBgShadowUseGraphicAlpha;

        // —— Danmaku —— //
        public static ConfigEntry<bool> EnableDanmaku;
        public static ConfigEntry<int> DanmakuLanes;
        public static ConfigEntry<float> DanmakuSpeed;
        public static ConfigEntry<int> DanmakuMinGapPx;
        public static ConfigEntry<float> DanmakuSpawnDelaySec;
        public static ConfigEntry<float> DanmakuDensityMultiplier;
        public static ConfigEntry<float> DanmakuOpacity;
        public static ConfigEntry<bool> DanmakuLengthSpeedEnabled;
        public static ConfigEntry<float> DanmakuLengthSpeedMultiplier;
        public static ConfigEntry<int> DanmakuLengthSpeedStartChars;
        public static ConfigEntry<int> DanmakuLengthSpeedStepChars;
        public static ConfigEntry<float> DanmakuLengthSpeedMaxMultiplier;
        public static ConfigEntry<float> DanmakuLaneVerticalSpacingPx;
        public static ConfigEntry<int> DanmakuFontSize; // 0 表示不覆盖
        public static ConfigEntry<float> DanmakuTopOffsetPercent;
        public static ConfigEntry<float> DanmakuAreaMaxPercent;
        public static ConfigEntry<bool> DanmakuShowRoleTag;
        public static ConfigEntry<bool> DanmakuShowPmcName;
        public static ConfigEntry<bool> DanmakuShowScavName;
        public static ConfigEntry<SelfPronounOption> DanmakuPlayerSelfPronoun;
        public static ConfigEntry<SelfPronounOption> DanmakuTeammateSelfPronoun;
        public static ConfigEntry<float> DanmakuMaxDistanceMeters;
        public static ConfigEntry<bool> DanmakuShowDistance;
        public static ConfigEntry<bool> EnableMapBroadcastDanmaku;

        public static ConfigEntry<bool> DanmakuZombieEnabled;
        public static ConfigEntry<int> DanmakuZombieCooldownSec;
        // —— Danmaku-Advanced —— //
        public static ConfigEntry<string> DanmakuFontBundleName;
        internal static ConfigEntry<string> DanmakuChineseFont, DanmakuWesternFont;
        public static ConfigEntry<string> DanmakuFontFamilyCsv;
        public static ConfigEntry<bool> DanmakuFontBold;
        public static ConfigEntry<bool> DanmakuFontItalic;

        public static ConfigEntry<bool> DanmakuOutlineEnabled;
        public static ConfigEntry<Color> DanmakuOutlineColor;
        public static ConfigEntry<float> DanmakuOutlineDistX;
        public static ConfigEntry<float> DanmakuOutlineDistY;

        public static ConfigEntry<bool> DanmakuShadowEnabled;
        public static ConfigEntry<Color> DanmakuShadowColor;
        public static ConfigEntry<float> DanmakuShadowDistX;
        public static ConfigEntry<float> DanmakuShadowDistY;
        public static ConfigEntry<bool> DanmakuShadowUseGraphicAlpha;

        // —— World3D —— //
        public static ConfigEntry<bool> EnableWorld3D;
        public static ConfigEntry<bool> World3DShowRoleTag;
        public static ConfigEntry<bool> World3DShowPmcName;
        public static ConfigEntry<bool> World3DShowScavName;
        public static ConfigEntry<SelfPronounOption> World3DPlayerSelfPronoun;
        public static ConfigEntry<SelfPronounOption> World3DTeammateSelfPronoun;
        public static ConfigEntry<float> World3DMinDistanceMeters;
        public static ConfigEntry<float> World3DMaxDistanceMeters;
        public static ConfigEntry<int> World3DMaxVisibleCharacters;
        public static ConfigEntry<bool> World3DShowDistance;
        public static ConfigEntry<float> World3DDisplayDelaySec;
        public static ConfigEntry<float> World3DVerticalOffsetY;
        public static ConfigEntry<bool> World3DOverlayEnabled;
        public static ConfigEntry<bool> World3DFacePlayer;
        public static ConfigEntry<bool> World3DBGEnabled;
        public static ConfigEntry<Color> World3DBGColor;
        public static ConfigEntry<bool> World3DShowSelf;
        public static ConfigEntry<bool> World3DZombieEnabled;
        public static ConfigEntry<int> World3DZombieCooldownSec;
        // —— World3D-Advanced —— //
        public static ConfigEntry<string> World3DFontBundleName;
        internal static ConfigEntry<string> World3DChineseFont, World3DWesternFont;
        public static ConfigEntry<string> World3DFontFamilyCsv;
        public static ConfigEntry<int> World3DFontSize;
        public static ConfigEntry<bool> World3DPreferSdfText;
        public static ConfigEntry<bool> World3DFontBold;
        public static ConfigEntry<bool> World3DFontItalic;
        public static ConfigEntry<TextAnchorOption> World3DAlignment;
        public static ConfigEntry<bool> World3DWrap;
        public static ConfigEntry<int> World3DWrapLength;
        public static ConfigEntry<float> World3DWorldScale;
        public static ConfigEntry<bool> World3DShrinkWithDistance;
        public static ConfigEntry<float> World3DShrinkStartMeters;
        public static ConfigEntry<float> World3DShrinkMinPercent;
        public static ConfigEntry<bool> World3DDistanceScaleEnabled;
        public static ConfigEntry<float> World3DDistanceScaleReferenceMeters;
        public static ConfigEntry<float> World3DDistanceScaleMinMultiplier;
        public static ConfigEntry<float> World3DDistanceScaleMaxMultiplier;
        public static ConfigEntry<float> World3DDynamicPixelsPerUnit;
        public static ConfigEntry<float> World3DFaceUpdateIntervalSec;
        public static ConfigEntry<int> World3DStackMaxLines;
        public static ConfigEntry<float> World3DStackOffsetY;
        public static ConfigEntry<float> World3DFadeInSec;
        public static ConfigEntry<float> World3DFadeOutSec;
        internal static ConfigEntry<bool> World3DShortFadesMigrated;
        public static ConfigEntry<float> World3DMaxWidthPx;
        public static ConfigEntry<float> World3DPaddingX;
        public static ConfigEntry<float> World3DPaddingY;
        public static ConfigEntry<float> World3DMaxDurationSec;
        public static ConfigEntry<bool> World3DSmoothingEnabled;
        public static ConfigEntry<float> World3DPositionSmoothSpeed;
        public static ConfigEntry<float> World3DRotationSmoothSpeed;
        public static ConfigEntry<bool> World3DOutlineEnabled;
        public static ConfigEntry<Color> World3DOutlineColor;
        public static ConfigEntry<float> World3DOutlineDistX;
        public static ConfigEntry<float> World3DOutlineDistY;
        public static ConfigEntry<bool> World3DShadowEnabled;
        public static ConfigEntry<Color> World3DShadowColor;
        public static ConfigEntry<float> World3DShadowDistX;
        public static ConfigEntry<float> World3DShadowDistY;
        public static ConfigEntry<bool> World3DShadowUseGraphicAlpha;

        // ===== 颜色 · 角色名颜色（字幕） =====
#if GAME_IL2CPP || GAME_4_1
        internal static ConfigEntry<bool> ReplaceNativeSubtitles;
        internal static ConfigEntry<Color> SubRole_NativeStory;
        internal static ConfigEntry<Color> SubText_Narrator;
#endif
#if GAME_IL2CPP
        internal static ConfigEntry<Color> SubRole_Narrator;
        internal static ConfigEntry<Color> SubRole_NativeMerchant;
#endif
        public static ConfigEntry<Color> SubRole_Player;
        public static ConfigEntry<Color> SubRole_Teammate;
        public static ConfigEntry<Color> SubRole_PmcBear;
        public static ConfigEntry<Color> SubRole_PmcUsec;
        public static ConfigEntry<Color> SubRole_Scav;
        public static ConfigEntry<Color> SubRole_Raider;
        public static ConfigEntry<Color> SubRole_Rogue;
        public static ConfigEntry<Color> SubRole_Cultist;
        public static ConfigEntry<Color> SubRole_BossFollower;
        public static ConfigEntry<Color> SubRole_Zombie;
        public static ConfigEntry<Color> SubRole_Goons;
        public static ConfigEntry<Color> SubRole_Bosses;
        public static ConfigEntry<Color> SubRole_LabAnnouncer;

        // ===== 颜色 · 正文颜色（字幕） =====
        public static ConfigEntry<Color> SubText_Player;
        public static ConfigEntry<Color> SubText_Teammate;
        public static ConfigEntry<Color> SubText_PmcBear;
        public static ConfigEntry<Color> SubText_PmcUsec;
        public static ConfigEntry<Color> SubText_Scav;
        public static ConfigEntry<Color> SubText_Raider;
        public static ConfigEntry<Color> SubText_Rogue;
        public static ConfigEntry<Color> SubText_Cultist;
        public static ConfigEntry<Color> SubText_BossFollower;
        public static ConfigEntry<Color> SubText_Zombie;
        public static ConfigEntry<Color> SubText_Goons;
        public static ConfigEntry<Color> SubText_Bosses;
        public static ConfigEntry<Color> SubText_LabAnnouncer;

        // ===== 颜色 · 角色名颜色（弹幕） =====
        public static ConfigEntry<Color> DmRole_Player;
        public static ConfigEntry<Color> DmRole_Teammate;
        public static ConfigEntry<Color> DmRole_PmcBear;
        public static ConfigEntry<Color> DmRole_PmcUsec;
        public static ConfigEntry<Color> DmRole_Scav;
        public static ConfigEntry<Color> DmRole_Raider;
        public static ConfigEntry<Color> DmRole_Rogue;
        public static ConfigEntry<Color> DmRole_Cultist;
        public static ConfigEntry<Color> DmRole_BossFollower;
        public static ConfigEntry<Color> DmRole_Zombie;
        public static ConfigEntry<Color> DmRole_Goons;
        public static ConfigEntry<Color> DmRole_Bosses;
        public static ConfigEntry<Color> DmRole_LabAnnouncer;

        // ===== 颜色 · 正文颜色（弹幕） =====
        public static ConfigEntry<Color> DmText_Player;
        public static ConfigEntry<Color> DmText_Teammate;
        public static ConfigEntry<Color> DmText_PmcBear;
        public static ConfigEntry<Color> DmText_PmcUsec;
        public static ConfigEntry<Color> DmText_Scav;
        public static ConfigEntry<Color> DmText_Raider;
        public static ConfigEntry<Color> DmText_Rogue;
        public static ConfigEntry<Color> DmText_Cultist;
        public static ConfigEntry<Color> DmText_BossFollower;
        public static ConfigEntry<Color> DmText_Zombie;
        public static ConfigEntry<Color> DmText_Goons;
        public static ConfigEntry<Color> DmText_Bosses;
        public static ConfigEntry<Color> DmText_LabAnnouncer;

        // ===== 颜色 · 角色名颜色（World3D） =====
        public static ConfigEntry<Color> W3dRole_Player;
        public static ConfigEntry<Color> W3dRole_Teammate;
        public static ConfigEntry<Color> W3dRole_PmcBear;
        public static ConfigEntry<Color> W3dRole_PmcUsec;
        public static ConfigEntry<Color> W3dRole_Scav;
        public static ConfigEntry<Color> W3dRole_Raider;
        public static ConfigEntry<Color> W3dRole_Rogue;
        public static ConfigEntry<Color> W3dRole_Cultist;
        public static ConfigEntry<Color> W3dRole_BossFollower;
        public static ConfigEntry<Color> W3dRole_Zombie;
        public static ConfigEntry<Color> W3dRole_Goons;
        public static ConfigEntry<Color> W3dRole_Bosses;
        public static ConfigEntry<Color> W3dRole_LabAnnouncer;

        // ===== 颜色 · 正文颜色（World3D） =====
        public static ConfigEntry<Color> W3dText_Player;
        public static ConfigEntry<Color> W3dText_Teammate;
        public static ConfigEntry<Color> W3dText_PmcBear;
        public static ConfigEntry<Color> W3dText_PmcUsec;
        public static ConfigEntry<Color> W3dText_Scav;
        public static ConfigEntry<Color> W3dText_Raider;
        public static ConfigEntry<Color> W3dText_Rogue;
        public static ConfigEntry<Color> W3dText_Cultist;
        public static ConfigEntry<Color> W3dText_BossFollower;
        public static ConfigEntry<Color> W3dText_Zombie;
        public static ConfigEntry<Color> W3dText_Goons;
        public static ConfigEntry<Color> W3dText_Bosses;
        public static ConfigEntry<Color> W3dText_LabAnnouncer;

        // —— Debug —— //
        public static ConfigEntry<bool> EnableDebugTools;
        public static ConfigEntry<bool> HoldAltForCursor;
        public static ConfigEntry<int> BotPlaybackOpacityPercent;
        public static ConfigEntry<KeyboardShortcut> DebugPanelHotkey;
        public static ConfigEntry<bool> VoiceEventDebugLog;
        public static ConfigEntry<bool> DanmakuDebugVerbose;
        public static BepInEx.Configuration.ConfigEntry<bool> MapBroadcastDebug;
        public static ConfigEntry<float> VoiceDedupWindowSec;
        // 设置窗口整体不透明度（纯 GUI 偏好，不进预设快照）：调低后可透过窗口看到测试字幕/弹幕
        public static ConfigEntry<float> SettingsWindowOpacity;
        public static ConfigEntry<bool> ShowAdvancedOptions;
        public static ConfigEntry<bool> ShowDeveloperOptions;
        public static ConfigEntry<float> InterfaceScale;

        private static ConfigDescription NewFontChoiceDescription()
        {
            return new ConfigDescription("选择 TTF、OTF 或兼容的 Unity 字体资源包。留空时自动使用可用字体。",
                null, new ConfigurationManagerAttributes());
        }

        public static void Init(ConfigFile config)
        {
            Config = config;

            var entries = new List<ConfigEntryBase>();
            var presetDefaults = SubtitleSystem.SubtitleTextPreset.LoadBuiltInDefault(DefaultTextPresetName)?.Setting;

            // 防御：统一注册表在下方 Bind 时顺带填充，先清空以防重复初始化时累积
            s_SnapshotWriters.Clear();
            s_SnapshotReaders.Clear();
            Array.Clear(s_AiRoleVisibility, 0, s_AiRoleVisibility.Length);

            // —— 运行期刷新动作：作为 Reg 的 refresh 参数传入（原 HookChanged 区块的五个分组） —— //
            Action refreshSubtitleLayout = TryApplySubtitleLayoutRuntime;
            Action refreshSubtitleStyle = TryRefreshSubtitleStyleRuntime;
            Action refreshDanmaku = TryApplyDanmakuRuntime;
            Action refreshDanmakuStyle = TryRefreshDanmakuStyleRuntime;
            Action refreshWorld3DStyle = TryRefreshWorld3DStyleRuntime;

            // 值变更挂接：批量应用预设期间（s_BatchApplying）只记录受影响子系统，批量结束后每个子系统统一刷新一次
            void HookChanged<T>(ConfigEntry<T> entry, Action onChanged)
            {
                if (entry == null || onChanged == null) return;
                entry.SettingChanged += (s, e) =>
                {
                    try
                    {
                        // 批量应用预设期间：只记录受影响的子系统，批量结束后统一各刷新一次
                        if (s_BatchApplying)
                        {
                            if (!s_BatchPendingRefreshes.Contains(onChanged))
                                s_BatchPendingRefreshes.Add(onChanged);
                            return;
                        }
                        onChanged();
                    }
                    catch { }
                };
            }

            // 统一注册：Bind 之后顺带登记预设快照与变更刷新，替代原先的平行注册表
            // presetKey 为 null → 不进预设快照；
            // refresh 为 null → 变更时不触发运行期刷新；csv = true → 字符串按 CSV 数组快照（字体候选列表）
            ConfigEntry<T> Reg<T>(string section, string key, T def, ConfigDescription desc,
                string presetKey = null, Action refresh = null, bool csv = false)
            {
                if (TryReadPresetValue(PickKey(presetDefaults, presetKey), csv, out T presetDefault))
                    def = presetDefault;
                var e = Config.Bind(section, key, def, desc);
                entries.Add(e);
                if (presetKey != null) RegSnapshot(presetKey, e, csv);
                if (refresh != null) HookChanged(e, refresh);
                return e;
            }

            void RegisterAiRoleVisibility(string section, Channel channel)
            {
                foreach (var role in s_AiDisplayRoles)
                    s_AiRoleVisibility[(int)channel * RoleSlots + (int)role] =
                        Reg(section, AiRoleVisibilityKeyPrefix + role, true,
                            new ConfigDescription("在此频道显示该类 AI 的台词。", null, new ConfigurationManagerAttributes()));
            }

            // —— 1) General —— //
            // 让 EnableSubtitle 排在 TextPresetName 上方：先添加它（后续 RecalcOrder 会按添加顺序设置 Order）

            // 仅 Bind：预设选择器自身不进 折叠/预设快照/刷新 注册表
            entries.Add(TextPresetName = Config.Bind(
                GeneralSection,
                "文本样式预设",
                DefaultTextPresetName,
                new ConfigDescription(
                    "从 presets 文件夹读取所有 .jsonc预设文件。点击“应用”后，会将预设中所有包含选项一次性导入本配置。",
                    null,
                    new ConfigurationManagerAttributes
                    {
                        DispName = "文本样式预设",
                        HideDefaultButton = true
                    })));

            // 若玩家手动改了 cfg 里的值，这里仅校验是否存在，不再自动应用
            TextPresetName.SettingChanged += (s, e) =>
            {
                var name = TextPresetName.Value ?? DefaultTextPresetName;
                var path = GetTextPresetPath(name);
                if (!File.Exists(path) && NormalizeTextPresetName(name) != DefaultTextPresetName)
                {
                    s_Log.LogWarning($"[Settings] Preset '{name}' not found, keep selection but apply requires valid file.");
                }
            };

            // 扫描 presets 目录，构建图形化设置界面的可选项
            ScanPresets(true);

            // 界面语言：纯环境项，不进预设快照（预设只管视觉样式）；切换后立即重载文本并整体重建设置窗口。
            // 注意：不再挂 AcceptableValueList —— GUI 用专用语言选择行（实时扫描 locales 目录）渲染，
            // 且 SettingControlFactory.ShouldSkip 会跳过本条，F12 下它只是普通字符串项。
            UiLanguage = Reg(
                GeneralSection,
                "界面 语言",
                I18n.InitialLanguage,
                new ConfigDescription(
                    "界面与字幕资源使用的语言（locales 下的语言目录名，如 en）。\n切换后立即重载界面、台词、角色名、广播与主播词表；角色台词缺失时只使用当前语言的 Default_Voice。",
                    null,
                    new ConfigurationManagerAttributes { }),
                null, delegate
                {
                    ReloadLocalizedResources(UiLanguage.Value);
                });

            EnableSubtitle = Reg(
               GeneralSection,
               "字幕启用",
               true,
               new ConfigDescription(
                   "是否启用字幕功能。",
                   null,
                   new ConfigurationManagerAttributes
                   {
                   }),
               "EnableSubtitle");

            FollowBattleHud = Reg(CompatibilitySection, "跟随战局 HUD 隐藏", false,
                new ConfigDescription("战局 HUD 画布关闭时，同时隐藏普通字幕、弹幕和 3D 气泡。关闭此选项可独立显示。",
                    null, new ConfigurationManagerAttributes()));

            BilingualSubtitleMode = Reg(SubtitleGeneralSection, "字幕 双语字幕", BilingualMode.Off,
                new ConfigDescription("有精确原文时，在主字幕下方显示较小的英文或俄文原声。", null,
                    new ConfigurationManagerAttributes()), "BilingualSubtitleMode", refreshSubtitleStyle);
            BilingualDanmakuMode = Reg(DanmakuGeneralSection, "弹幕 双语字幕", BilingualMode.Off,
                new ConfigDescription("有精确原文时，在主弹幕下方显示较小的英文或俄文原声。", null,
                    new ConfigurationManagerAttributes()), "BilingualDanmakuMode");
            BilingualWorld3DMode = Reg(World3DGeneralSection, "3D气泡 双语字幕", BilingualMode.Off,
                new ConfigDescription("有精确原文时，在气泡台词下方显示较小的英文或俄文原声。", null,
                    new ConfigurationManagerAttributes()), "BilingualWorld3DMode");
            void WarmOriginals(object sender, EventArgs args) =>
                _ = SubtitleSystem.PhraseSubtitle.WarmCurrentLocaleAsync(originalsOnly: true);
            BilingualSubtitleMode.SettingChanged += WarmOriginals;
            BilingualDanmakuMode.SettingChanged += WarmOriginals;
            BilingualWorld3DMode.SettingChanged += WarmOriginals;

            CombatSubtitleEnabled = Reg(SubtitleGeneralSection, "瞄准与连射简化", true,
                new ConfigDescription("本地玩家开镜或持续开火时，按各频道设置隐藏字幕或降低不透明度。", null,
                    new ConfigurationManagerAttributes { DispName = "开火/开镜隐藏字幕" }));
            CombatSubtitleStack = Reg(SubtitleGeneralSection, "瞄准简化 字幕", CombatSubtitleMode.Off,
                new ConfigDescription("为普通字幕选择关闭、淡出隐藏或降低不透明度。", null,
                    new ConfigurationManagerAttributes { Indent = 1 }));
            CombatSubtitleDanmaku = Reg(SubtitleGeneralSection, "瞄准简化 弹幕", CombatSubtitleMode.Hide,
                new ConfigDescription("为弹幕选择关闭简化、淡出隐藏或降低透明度。", null,
                    new ConfigurationManagerAttributes { Indent = 1 }));
            CombatSubtitleWorld3D = Reg(SubtitleGeneralSection, "瞄准简化 3D 气泡", CombatSubtitleMode.Dim,
                new ConfigDescription("为 3D 气泡选择关闭简化、淡出隐藏或降低透明度。", null,
                    new ConfigurationManagerAttributes { Indent = 1 }));
            CombatSubtitleFadeOut = Reg(SubtitleGeneralSection, "瞄准简化 淡出时长（秒）", 0.25f,
                new ConfigDescription("隐藏或降低透明度所需的时间。设为 0 时立即切换。",
                    new AcceptableValueRange<float>(0f, 2f), new ConfigurationManagerAttributes { Indent = 1 }));
            CombatSubtitleOpacity = Reg(SubtitleGeneralSection, "瞄准简化 保留透明度（%）", 30,
                new ConfigDescription("降低透明度模式下保留的原有不透明度比例。0% 为隐藏，100% 为完整显示。",
                    new AcceptableValueRange<int>(0, 100), new ConfigurationManagerAttributes { Indent = 1 }));
            CombatSubtitleFadeIn = Reg(SubtitleGeneralSection, "瞄准简化 恢复时长（秒）", 0.25f,
                new ConfigDescription("退出瞄准且停止连射后恢复显示所需的时间。设为 0 时立即恢复。",
                    new AcceptableValueRange<float>(0f, 2f), new ConfigurationManagerAttributes { Indent = 1 }));
            CombatSubtitleOnFire = Reg(SubtitleGeneralSection, "持续开火也触发简化", true,
                new ConfigDescription("连续实际出弹达到下方时长时，即使腰射也会触发简化。", null,
                    new ConfigurationManagerAttributes { Indent = 1 }));
            CombatSubtitleFireDelay = Reg(SubtitleGeneralSection, "瞄准简化 连射触发时长（秒）", 1.5f,
                new ConfigDescription("从连射的第一发起算。出弹间隔超过 0.35 秒时重新计时。",
                    new AcceptableValueRange<float>(0.1f, 10f), new ConfigurationManagerAttributes { Indent = 1 }));

            EnableDanmaku = Reg(
                GeneralSection,
                "弹幕启动",
                false,
                new ConfigDescription(
                    "启用弹幕显示。",
                    null,
                    new ConfigurationManagerAttributes
                    {

                    }),
                "EnableDanmaku");

            EnableWorld3D = Reg(
                GeneralSection,
                "3D气泡启用",
                true,
                new ConfigDescription(
                    "启用 3D 气泡显示。",
                    null,
                    new ConfigurationManagerAttributes { }),
                "EnableWorld3D");

            DistanceOrigin = Reg(GeneralSection, "距离计算基准", DistanceOriginMode.Auto,
                new ConfigDescription("自动识别在自由视角或观战时使用摄像机，平时使用玩家角色。使用摄像机时按各频道的固定距离过滤，暂停动态听力。摄像机不可用时回退到玩家角色。",
                    null, new ConfigurationManagerAttributes()));

            DynamicHearingRangeEnabled = Reg(
                GeneralSection,
                "开启动态听力范围",
                true,
                new ConfigDescription(
                    "根据台词基础距离、玩家听力、当前耳机和状态效果计算字幕、弹幕及 3D 气泡的接收范围。各频道默认跟随动态听力，可在「最大语音接收距离」中单独改用固定距离。以摄像机为基准时沿用各频道的固定距离。",
                    null,
                    new ConfigurationManagerAttributes { }));

            DynamicHearingRangeCorrectionMeters = Reg(
                GeneralSection,
                "动态听力范围修正",
                0,
                new ConfigDescription(
                    "在应用状态效果前额外加减距离，范围为 −30 到 +100 米。默认 0 米。",
                    new AcceptableValueRange<int>(DynamicHearingRange.MinCorrectionMeters, DynamicHearingRange.MaxCorrectionMeters),
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }));

            DynamicHearingEffectsEnabled = Reg(
                GeneralSection,
                "动态听力 应用状态效果",
                true,
                new ConfigDescription(
                    "让实际触发的耳鸣和丧尸感染缩短动态范围。耳机和游戏提供的听力加成始终参与动态计算。",
                    null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }));

            DynamicHearingTinnitusRangePercent = Reg(
                GeneralSection,
                "动态听力 耳鸣最低范围（%）",
                DynamicHearingRange.DefaultTinnitusRangePercent,
                new ConfigDescription(
                    "耳鸣最强时保留的动态距离百分比，随后随耳鸣逐渐恢复。默认 35%，设为 100% 可关闭这项削弱。",
                    new AcceptableValueRange<int>(0, DynamicHearingRange.NormalRangePercent),
                    new ConfigurationManagerAttributes { IsDeveloperOnly = true, Indent = 1 }));

            DynamicHearingInfectionEffectPercent = Reg(
                GeneralSection,
                "动态听力 感染削弱强度（%）",
                DynamicHearingRange.NormalRangePercent,
                new ConfigDescription(
                    "缩放游戏当前配置的感染听力减益。默认 100%（游戏减益为 20% 时，累积后保留 80% 的动态距离）。0% 关闭，200% 加倍。",
                    new AcceptableValueRange<int>(0, DynamicHearingRange.MaxInfectionEffectPercent),
                    new ConfigurationManagerAttributes { IsDeveloperOnly = true, Indent = 1 }));

#if GAME_IL2CPP || GAME_4_1
#if GAME_IL2CPP
            const string nativeSubtitleDescription = "以模组字幕样式在底部独立显示游戏原生剧情与旁白，保留游戏的字幕语言和开关。";
#else
            const string nativeSubtitleDescription = "适配 VisitAPI，包括 Storyline Backport 和 Terminal Commander 通过 VisitAPI 显示的字幕。同时接管 SPT 4.1 原生剧情字幕，沿用字幕来源的语言和时间轴。";
#endif
            ReplaceNativeSubtitles = Reg(SubtitleGeneralSection, "接管游戏原生字幕", true,
                new ConfigDescription(nativeSubtitleDescription, null,
                    new ConfigurationManagerAttributes { }));
#endif
            SubtitleEffectsEnabled = Reg(
                SubtitleGeneralSection, "字幕 启用台词特效", true,
                new ConfigDescription("启用角色台词、自定义规则和玩家状态的字幕特效。", null,
                    new ConfigurationManagerAttributes { }));
            SubtitleTremorEffect = Reg(
                SubtitleGeneralSection, "字幕 手抖状态特效", true,
                new ConfigDescription("手抖期间让字幕随手部偏移持续抖动，状态结束后逐渐稳定。", null,
                    new ConfigurationManagerAttributes { Indent = 1 }));
            SubtitleStunEffect = Reg(
                SubtitleGeneralSection, "字幕 眩晕状态特效", true,
                new ConfigDescription("眩晕期间让字幕产生重影，在最后约三秒逐渐淡出。", null,
                    new ConfigurationManagerAttributes { Indent = 1 }));
            SubtitleTinnitusBlur = Reg(
                SubtitleGeneralSection, "字幕 耳鸣模糊", true,
                new ConfigDescription("脑震荡或耳鸣时让字幕模糊、产生重影并轻微摇晃。", null,
                    new ConfigurationManagerAttributes { DispName = "脑震荡与耳鸣特效", Indent = 1 }));

            SubtitleTremorMotionScale = Reg(
                SubtitleGeneralSection, "字幕 手抖幅度倍率", SubtitleStatusAnimation.DefaultTremorMotionScale,
                new ConfigDescription("调整玩家手抖驱动的字幕位移。1 为旧版幅度，0 关闭位移。", new AcceptableValueRange<float>(0f, 10f),
                    new ConfigurationManagerAttributes { IsDeveloperOnly = true, Indent = 1 }));
            SubtitleStunGhostJitter = Reg(
                SubtitleGeneralSection, "字幕 眩晕重影晃动（像素）", SubtitleStatusAnimation.DefaultStunGhostJitter,
                new ConfigDescription("调整眩晕时两层重影各自的随机位移上限。0 关闭随机晃动。", new AcceptableValueRange<float>(0f, 10f),
                    new ConfigurationManagerAttributes { IsDeveloperOnly = true, Indent = 1 }));
            SubtitleContusionGhostJitter = Reg(
                SubtitleGeneralSection, "字幕 脑震荡重影晃动（像素）", SubtitleStatusAnimation.DefaultContusionGhostJitter,
                new ConfigDescription("调整脑震荡或耳鸣时两层重影各自的随机位移上限。0 关闭随机晃动。", new AcceptableValueRange<float>(0f, 10f),
                    new ConfigurationManagerAttributes { IsDeveloperOnly = true, Indent = 1 }));
            SubtitleGhostJitterRate = Reg(
                SubtitleGeneralSection, "字幕 重影晃动速度（赫兹）", SubtitleStatusAnimation.DefaultGhostJitterRate,
                new ConfigDescription("每秒挑选多少次新的随机位置，位置之间平滑过渡。眩晕和脑震荡共用。", new AcceptableValueRange<float>(1f, 20f),
                    new ConfigurationManagerAttributes { IsDeveloperOnly = true, Indent = 1 }));
            SubtitleContusionSwayScale = Reg(
                SubtitleGeneralSection, "字幕 脑震荡整体摇晃倍率", SubtitleStatusAnimation.DefaultContusionSwayScale,
                new ConfigDescription("调整脑震荡或耳鸣时整行字幕的摇晃。0 关闭整行摇晃。", new AcceptableValueRange<float>(0f, 3f),
                    new ConfigurationManagerAttributes { IsDeveloperOnly = true, Indent = 1 }));
            SubtitleContusionWarp = Reg(
                SubtitleGeneralSection, "字幕 脑震荡扭曲幅度（像素）", SubtitleStatusAnimation.DefaultContusionWarp,
                new ConfigDescription("调整波形对文字字形的扭曲幅度。0 关闭扭曲。", new AcceptableValueRange<float>(0f, 12f),
                    new ConfigurationManagerAttributes { IsDeveloperOnly = true, Indent = 1 }));
            SubtitleContusionWarpRate = Reg(
                SubtitleGeneralSection, "字幕 脑震荡扭曲速度（赫兹）", SubtitleStatusAnimation.DefaultContusionWarpRate,
                new ConfigDescription("调整脑震荡或耳鸣时文字波形的变化速度。", new AcceptableValueRange<float>(.1f, 2f),
                    new ConfigurationManagerAttributes { IsDeveloperOnly = true, Indent = 1 }));

            const string ignoreDynamicHearingDescription = "开启后始终使用该频道的固定距离。关闭后，仅在以玩家为基准时应用动态听力。";
            SubtitleIgnoreDynamicHearing = Reg(GeneralSection, "字幕 无视动态听力限制", false,
                new ConfigDescription(ignoreDynamicHearingDescription, null, new ConfigurationManagerAttributes { Indent = 1 }));
            DanmakuIgnoreDynamicHearing = Reg(GeneralSection, "弹幕 无视动态听力限制", false,
                new ConfigDescription(ignoreDynamicHearingDescription, null, new ConfigurationManagerAttributes { Indent = 1 }));
            World3DIgnoreDynamicHearing = Reg(GeneralSection, "3D气泡 无视动态听力限制", false,
                new ConfigDescription(ignoreDynamicHearingDescription, null, new ConfigurationManagerAttributes { Indent = 1 }));

            // 主播模式：环境开关，不进预设快照（预设只管视觉样式）
            StreamerModeEnabled = Reg(
                GeneralSection,
                "主播模式启用",
                false,
                new ConfigDescription(
                    "启用后，字幕/弹幕/3D气泡与地图广播中的脏话会被打码。\n词表文件：locales/<界面语言>/StreamerWords.jsonc，缺失时回退 en，可自由增删。",
                    null,
                    new ConfigurationManagerAttributes { }), refresh: refreshSubtitleStyle);

            StreamerMaskStyle = Reg(
                GeneralSection,
                "主播模式 打码样式",
                Utils.StreamerMaskStyle.Asterisks,
                new ConfigDescription(
                    "主播模式的打码样式：\n- Asterisks：等长星号（他妈的 → ***）\n- Blocks：等长方块（他妈的 → ■■■）\n- Grawlix：整词替换为 @#$^#",
                    null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }), refresh: refreshSubtitleStyle);

            // 仅 Bind：图形化设置界面入口按钮，不进 折叠/预设快照/刷新 注册表
            entries.Add(SettingsWindowButton = Config.Bind(
                GeneralSection,
                "图形化设置界面",
                "",
                new ConfigDescription(
                    "打开图形化设置界面。所有设置项均在界面内调整，F12 仅保留本按钮与下方热键两个入口。",
                    null,
                    new ConfigurationManagerAttributes
                    {
                        CustomDrawer = DrawSettingsWindowButton,
                        HideSettingName = true,
                        HideDefaultButton = true
                    })));

            // 图形化设置界面热键：环境开关，不进预设快照
            SettingsWindowHotkey = Reg(
                GeneralSection,
                "设置界面 打开热键",
                new KeyboardShortcut(KeyCode.F9),
                new ConfigDescription(
                    "按 F9（默认）打开或关闭设置。若字幕窗口遮挡画面，按 Ctrl + Shift + F9 收起字幕工具窗口并释放输入。",
                    null,
                    new ConfigurationManagerAttributes { }));

            ShowAdvancedOptions = Reg(
                InterfaceSection,
                "显示进阶选项",
                false,
                new ConfigDescription(
                    "显示所有板块的进阶设置。收起后，已设好的进阶选项仍然生效。",
                    null,
                    new ConfigurationManagerAttributes { }));

            ShowDeveloperOptions = Reg(
                InterfaceSection,
                "开发者模式",
                false,
                new ConfigDescription(
                    "显示测试与诊断工具和听力调校等开发者选项。关闭后，已设好的选项仍然生效。",
                    null,
                    new ConfigurationManagerAttributes { }));

            InterfaceScale = Reg(
                InterfaceSection,
                "界面与文字缩放",
                1.0f,
                new ConfigDescription(
                    "图形化设置界面与台词过滤面板的整体缩放（0.75~1.30）。\n会同时放大文字、按钮和间距，适合高分辨率屏幕或远距离观看。",
                    new AcceptableValueRange<float>(0.75f, 1.30f),
                    new ConfigurationManagerAttributes { }),
                null, delegate
                {
                    SettingsUI.SettingsWindow.ApplyScale();
                    PhraseFilterPanel.ApplyScale();
                });

            SubtitleShowRoleTag = Reg(
               SubtitleGeneralSection,
               "字幕 显示说话者",
               true,
               new ConfigDescription(
                    "是否在字幕中显示说话者（roletag）。关闭后仅显示台词文本（及距离）\n开启：显示“你/Scav/Tagilla：”。关闭：只显示台词（可选加距离）。",
                    null,
                    new ConfigurationManagerAttributes
                    {
                    }),
               "SubtitleShowRoleTag");

            SubtitleShowPmcName = Reg(SubtitleGeneralSection, "字幕 显示PMC名字", false, new ConfigDescription("是否显示PMC游戏内的ID", null, new ConfigurationManagerAttributes { }), "SubtitleShowPmcName");
            SubtitleShowScavName = Reg(SubtitleGeneralSection, "字幕 显示Scav名字", false, new ConfigDescription("是否显示Scav游戏内的ID\n不推荐，因为Scav游戏名字太长可能会导致台词观感很差。", null, new ConfigurationManagerAttributes { }), "SubtitleShowScavName");
            RegisterAiRoleVisibility(SubtitleGeneralSection, Channel.Subtitle);

            SubtitlePlayerSelfPronoun = Reg(
                SubtitleGeneralSection,
                "字幕 玩家说话代称",
                SelfPronounOption.玩家名,
                new ConfigDescription(
                    "当玩家自己说话时字幕显示风格：\n- 略称：始终显示“你”。\n- 玩家名：显示该玩家昵称。\n- 声线名：显示声线标签（如 Michael）。",
                    null,
                    new ConfigurationManagerAttributes { }),
                "SubtitlePlayerSelfPronoun");

            SubtitleTeammateSelfPronoun = Reg(
                SubtitleGeneralSection,
                "字幕 队友说话代称",
                SelfPronounOption.玩家名,
                new ConfigDescription(
                    "当友军（队友）说话时字幕显示风格：\n- 略称：始终显示“队友”。\n- 玩家名：显示该玩家昵称。\n- 声线名：显示声线标签（如 Michael）。",
                    null,
                    new ConfigurationManagerAttributes { }),
                "SubtitleTeammateSelfPronoun");

            SubtitleMaxDistanceMeters = Reg(
               SubtitleGeneralSection,
               "字幕 最大语音接收距离（米）",
               30f,
               new ConfigDescription(
                   "当语音（其他玩家/AI）来源超出所选基准的距离范围时，不显示字幕。\n10~150 米，默认 30 米",
                   new AcceptableValueRange<float>(10f, 150f),
                   new ConfigurationManagerAttributes
                   {
                   }),
               "SubtitleMaxDistanceMeters");

            SubtitleShowDistance = Reg(
                SubtitleGeneralSection,
                "字幕 显示距离",
                false,
                new ConfigDescription(
                    "是否显示距离。开启后，会在语音后面添加一个类似“ ·10m”的字样",
                    null,
                    new ConfigurationManagerAttributes
                    {
                    }),
                "SubtitleShowDistance");

            SubtitleDisplayDelaySec = Reg(
                SubtitleGeneralSection,
                "字幕 台词显示延迟（秒）",
                0.5f,
                new ConfigDescription(
                    "字幕显示后，额外延迟消失的秒数，避免短语音瞬间出现又消失。",
                    new AcceptableValueRange<float>(0f, 3f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "SubtitleDisplayDelaySec");

            SubtitleAnimationEnabled = Reg(
                SubtitleGeneralSection,
                "字幕 启用淡入淡出动画",
                true,
                new ConfigDescription(
                    "控制普通字幕的透明度与行高展开/收缩动画；关闭后字幕会立即出现和退出。",
                    null,
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "SubtitleAnimationEnabled", refreshSubtitleStyle);

            SubtitleFadeInSec = Reg(
                SubtitleGeneralSection,
                "字幕 淡入时长（秒）",
                0.15f,
                new ConfigDescription(
                    "普通字幕淡入并展开行高的时长。",
                    new AcceptableValueRange<float>(0f, 0.8f),
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleFadeInSec", refreshSubtitleStyle);

            SubtitleFadeOutSec = Reg(
                SubtitleGeneralSection,
                "字幕 淡出时长（秒）",
                0.25f,
                new ConfigDescription(
                    "普通字幕淡出并收缩行高的时长。",
                    new AcceptableValueRange<float>(0f, 1.0f),
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleFadeOutSec", refreshSubtitleStyle);

            SubtitleReadingTimeEnabled = Reg(
                SubtitleGeneralSection,
                "字幕 启用阅读时间补偿",
                true,
                new ConfigDescription(
                    "根据可见字符数延长字幕停留时间，避免长台词在语音较短时过早消失。",
                    null,
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "SubtitleReadingTimeEnabled", refreshSubtitleStyle);

            SubtitleMinReadingSec = Reg(
                SubtitleGeneralSection,
                "字幕 最短阅读时长（秒）",
                1.2f,
                new ConfigDescription(
                    "启用阅读时间补偿时，任何字幕至少保留的时长。",
                    new AcceptableValueRange<float>(0.3f, 5f),
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleMinReadingSec", refreshSubtitleStyle);

            SubtitleReadingLeadSec = Reg(
                SubtitleGeneralSection,
                "字幕 阅读固定补偿（秒）",
                0.5f,
                new ConfigDescription(
                    "按字数计算阅读时长时额外增加的固定时间，用于留出视线定位和理解反应。",
                    new AcceptableValueRange<float>(0f, 3f),
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleReadingLeadSec", refreshSubtitleStyle);

            SubtitleReadingCharsPerSec = Reg(
                SubtitleGeneralSection,
                "字幕 阅读速度（字符/秒）",
                10f,
                new ConfigDescription(
                    "数值越小，按字数计算出的字幕停留时间越长。",
                    new AcceptableValueRange<float>(2f, 30f),
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleReadingCharsPerSec", refreshSubtitleStyle);

            SubtitleMaxReadingSec = Reg(
                SubtitleGeneralSection,
                "字幕 阅读补偿最长时长（秒）",
                6f,
                new ConfigDescription(
                    "普通台词按字数补偿时允许的最长阅读时长；超长滚动台词仍会保证完整滚动。",
                    new AcceptableValueRange<float>(2f, 20f),
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleMaxReadingSec", refreshSubtitleStyle);

            SubtitleMarqueeCharsPerSecond = Reg(
                SubtitleGeneralSection,
                "字幕 普通滚动速度（字符/秒）",
                2.5f,
                new ConfigDescription(
                    "没有可用语音时长时，普通单行滚动采用此速度，并按字号换算为像素。",
                    new AcceptableValueRange<float>(1f, 20f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "SubtitleMarqueeCharsPerSecond", refreshSubtitleStyle);

            SubtitleMarqueeEndHoldSec = Reg(
                SubtitleGeneralSection,
                "字幕 普通滚动句尾停留（秒）",
                0.8f,
                new ConfigDescription(
                    "非超长规则触发的滚动到达句尾后，淡出前额外停留的时长。",
                    new AcceptableValueRange<float>(0.2f, 3f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "SubtitleMarqueeEndHoldSec", refreshSubtitleStyle);

            SubtitleMaxVisibleLines = Reg(
                SubtitleGeneralSection,
                "字幕 同时显示最大条数",
                4,
                new ConfigDescription(
                    "普通字幕同时保留的最大台词条数（1~10）。达到上限后按照角色优先级决定替换或忽略。",
                    new AcceptableValueRange<int>(1, 10),
                    new ConfigurationManagerAttributes { }),
                "SubtitleMaxVisibleLines", refreshSubtitleStyle);

            SubtitleRolePriorityEnabled = Reg(
                SubtitleGeneralSection,
                "字幕 启用角色显示优先级",
                true,
                new ConfigDescription(
                    "同时出现的台词超过字幕行数上限时，优先保留高优先级角色；同优先级时保留较新的台词。关闭后所有角色按同一优先级处理。",
                    null,
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "SubtitleRolePriorityEnabled");

            SubtitlePriorityPlayer = Reg(SubtitleGeneralSection, "字幕 优先级 玩家", 100,
                new ConfigDescription("玩家自己说话的显示优先级（0~100，数值越大越优先）。", new AcceptableValueRange<int>(0, 100),
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }), "SubtitlePriorityPlayer");
            SubtitlePriorityTeammate = Reg(SubtitleGeneralSection, "字幕 优先级 队友", 90,
                new ConfigDescription("队友说话的显示优先级（0~100）。", new AcceptableValueRange<int>(0, 100),
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }), "SubtitlePriorityTeammate");
            SubtitlePriorityPmc = Reg(SubtitleGeneralSection, "字幕 优先级 PMC", 70,
                new ConfigDescription("BEAR 与 USEC 的显示优先级（0~100）。", new AcceptableValueRange<int>(0, 100),
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }), "SubtitlePriorityPmc");
            SubtitlePriorityScav = Reg(SubtitleGeneralSection, "字幕 优先级 Scav", 50,
                new ConfigDescription("普通 Scav 的显示优先级（0~100）。", new AcceptableValueRange<int>(0, 100),
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }), "SubtitlePriorityScav");
            SubtitlePriorityRaiderRogue = Reg(SubtitleGeneralSection, "字幕 优先级 Raider与Rogue", 65,
                new ConfigDescription("Raider 与 Rogue 的显示优先级（0~100）。", new AcceptableValueRange<int>(0, 100),
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }), "SubtitlePriorityRaiderRogue");
            SubtitlePriorityCultist = Reg(SubtitleGeneralSection, "字幕 优先级 邪教徒", 60,
                new ConfigDescription("邪教徒的显示优先级（0~100）。", new AcceptableValueRange<int>(0, 100),
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }), "SubtitlePriorityCultist");
            SubtitlePriorityBossFollower = Reg(SubtitleGeneralSection, "字幕 优先级 Boss小弟", 75,
                new ConfigDescription("Boss 小弟的显示优先级（0~100）。", new AcceptableValueRange<int>(0, 100),
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }), "SubtitlePriorityBossFollower");
            SubtitlePriorityZombie = Reg(SubtitleGeneralSection, "字幕 优先级 丧尸", 20,
                new ConfigDescription("普通丧尸的显示优先级（0~100）。", new AcceptableValueRange<int>(0, 100),
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }), "SubtitlePriorityZombie");
            SubtitlePriorityGoons = Reg(SubtitleGeneralSection, "字幕 优先级 三狗", 85,
                new ConfigDescription("三狗的显示优先级（0~100）。", new AcceptableValueRange<int>(0, 100),
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }), "SubtitlePriorityGoons");
            SubtitlePriorityBosses = Reg(SubtitleGeneralSection, "字幕 优先级 Boss", 85,
                new ConfigDescription("Boss 的显示优先级（0~100）。", new AcceptableValueRange<int>(0, 100),
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }), "SubtitlePriorityBosses");
            SubtitlePriorityOther = Reg(SubtitleGeneralSection, "字幕 优先级 其他角色", 40,
                new ConfigDescription("无法归入以上类别的角色与地图广播的显示优先级（0~100）。", new AcceptableValueRange<int>(0, 100),
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }), "SubtitlePriorityOther");

            EnableMapBroadcastSubtitle = Reg(
                SubtitleGeneralSection,
                "字幕 启动实验室广播",
                true,
                new ConfigDescription(
                    "启用后会把 实验室公共播报 显示为字幕（即实验室拉闸/开关的全图播报）。",
                    null,
                    new ConfigurationManagerAttributes
                    {
                    }),
                "EnableMapBroadcastSubtitle");

            SubtitleZombieEnabled = Reg(
                SubtitleGeneralSection,
                "字幕 丧尸显示台词（除 丧尸Tagilla）",
                true,
                new ConfigDescription(
                    "丧尸台词是否显示（不影响 丧尸Tagilla）。开启则正常显示丧尸台词，关闭则不显示所有普通丧尸的台词",
                    null,
                    new ConfigurationManagerAttributes
                    {
                    }),
                "SubtitleZombieEnabled");

            SubtitleZombieCooldownSec = Reg(
                SubtitleGeneralSection,
                "字幕 丧尸台词间隔（秒）",
                10,
                new ConfigDescription(
                    "丧尸类台词的最小间隔（秒）。第一条丧尸台词出现后，在此设置时间区间内其它丧尸台词会被忽略。\n0 表示不限制。推荐5-10以上，否则会导致大量的台词刷屏。",
                    new AcceptableValueRange<int>(0, 60),
                    new ConfigurationManagerAttributes
                    {
                        IsAdvanced = true,
                        Indent = 1
                    }),
                "SubtitleZombieCooldownSec");
            // —— 2.1) Subtitle-Advanced —— //
            SubtitleFontBundleName = Reg(
                SubtitleAdvancedSection, "字幕 字体资源包", "",
                new ConfigDescription(
                    "字幕本地：BepInEx\\plugins\\subtitle\\Fonts\nVolcano Font Replacer：BepInEx\\plugins\\FontReplace\\Font\nCustom UI Fonts：其 DLL 同级的 Fonts（通常为 BepInEx\\plugins\\CustomUIFonts\\Fonts），读取 .bundle。\n前两个目录也支持 TTF、OTF。留空使用默认字体。",
                    null,
                    new ConfigurationManagerAttributes
                    {
                        HideDefaultButton = true
                    }),
                "SubtitleFontBundleName", refreshSubtitleStyle);
            SubtitleChineseFont = Reg(SubtitleGeneralSection, "字幕 中文字体", "",
                NewFontChoiceDescription(), "SubtitleChineseFont", refreshSubtitleStyle);
            SubtitleWesternFont = Reg(SubtitleGeneralSection, "字幕 西文字体", "",
                NewFontChoiceDescription(), "SubtitleWesternFont", refreshSubtitleStyle);

            SubtitleFontFamilyCsv = Reg(
                SubtitleAdvancedSection, "字幕 字体类型",
                "SimHei;Microsoft YaHei;Microsoft YaHei UI;DengXian;Noto Sans CJK SC",
                new ConfigDescription("字体候选，分号;隔开(需要大写分号)\n支持 game:FontName 走游戏内置字体。\n游戏将优先从左往右依次检测支持的字体类型，最后退回Arial.ttf",
                    null, new ConfigurationManagerAttributes
                    {
                        IsAdvanced = true
                    }),
                "SubtitleFontFamilyCsv", refreshSubtitleStyle, csv: true);

            SubtitleFontSize = Reg(
                SubtitleAdvancedSection, "字幕 字体尺寸（px）", 26,
                new ConfigDescription("字体尺寸大小（px）", new AcceptableValueRange<int>(12, 64),
                    new ConfigurationManagerAttributes { }),
                "SubtitleFontSize", refreshSubtitleStyle);

            SubtitleFontBold = Reg(SubtitleAdvancedSection, "字幕 字体加粗", false,
                new ConfigDescription("字幕字体加粗。", null, new ConfigurationManagerAttributes { }),
                "SubtitleFontBold", refreshSubtitleStyle);
            SubtitleFontItalic = Reg(SubtitleAdvancedSection, "字幕 字体斜体", false,
                new ConfigDescription("字幕字体斜体。", null, new ConfigurationManagerAttributes { }),
                "SubtitleFontItalic", refreshSubtitleStyle);

            // 对齐 & 换行
            SubtitleAlignment = Reg(
                SubtitleAdvancedSection, "字幕 文本对齐", TextAnchorOption.MiddleCenter,
                new ConfigDescription("文本对齐（TextAnchor）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "SubtitleAlignment", refreshSubtitleStyle);

            SubtitleWrap = Reg(
                SubtitleAdvancedSection, "字幕 自动换行", true,
                new ConfigDescription("是否开启自动换行，若开启则按照下方换行限制进行，禁用则不换行", null,
                    new ConfigurationManagerAttributes { }),
                "SubtitleWrap", refreshSubtitleStyle);

            SubtitleWrapLength = Reg(
                SubtitleAdvancedSection, "字幕 自动换行长度阈值", 0,
                new ConfigDescription("超过 N 个可见字符后强制换行（0 关闭）。", null,
                    new ConfigurationManagerAttributes { Indent = 1 }),
                "SubtitleWrapLength", refreshSubtitleStyle);

            SubtitleMaxLineChars = Reg(
                SubtitleAdvancedSection, "字幕 台词长度上限", 0,
                new ConfigDescription("单行最多显示的可见字符数（0 不限制）。宽度按 字符数×字号 估算（中文每字约 1 个字号宽）。\n开启自动换行时：作为换行宽度上限，超出部分在框内换行；\n关闭自动换行时：超出后在固定宽窗口内横向滚动或截断（见下项）。", new AcceptableValueRange<int>(0, 200),
                    new ConfigurationManagerAttributes { Indent = 1 }),
                "SubtitleMaxLineChars", refreshSubtitleStyle);

            SubtitleMarqueeEnabled = Reg(
                SubtitleAdvancedSection, "字幕 超长滚动显示", true,
                new ConfigDescription("关闭自动换行时，超过布局可用宽度或台词长度上限的单行台词会横向滚动。长度上限为 0 时按布局宽度判断。", null,
                    new ConfigurationManagerAttributes { Indent = 1 }),
                "SubtitleMarqueeEnabled", refreshSubtitleStyle);

            SubtitleLongLineMarqueeEnabled = Reg(
                SubtitleAdvancedSection, "字幕 自动处理超长台词", true,
                new ConfigDescription("台词达到指定长度后，不再继续增加换行高度，而是在固定宽度窗口内滚动显示全文。适用于 Scav 超长喊话等特殊语音。",
                    null, new ConfigurationManagerAttributes { }),
                "SubtitleLongLineMarqueeEnabled", refreshSubtitleStyle);
            SubtitleLongLineThresholdChars = Reg(
                SubtitleAdvancedSection, "字幕 超长台词触发字数", 80,
                new ConfigDescription("可见字符数达到该值时自动切换为滚动窗口（40~300）。",
                    new AcceptableValueRange<int>(40, 300), new ConfigurationManagerAttributes { Indent = 1 }),
                "SubtitleLongLineThresholdChars", refreshSubtitleStyle);
            SubtitleLongLineWindowChars = Reg(
                SubtitleAdvancedSection, "字幕 超长台词窗口字数", 42,
                new ConfigDescription("滚动窗口约可容纳的中文字符数；实际宽度仍受屏幕安全宽度限制（20~100）。",
                    new AcceptableValueRange<int>(20, 100), new ConfigurationManagerAttributes { Indent = 1 }),
                "SubtitleLongLineWindowChars", refreshSubtitleStyle);
            SubtitleLongLineCharsPerSecond = Reg(
                SubtitleAdvancedSection, "字幕 超长台词滚动速度", 8f,
                new ConfigDescription("没有可用语音时长时，超长台词每秒滚动的近似字符数（2~20）。有语音时长时自动同步。",
                    new AcceptableValueRange<float>(2f, 20f), new ConfigurationManagerAttributes { Indent = 1 }),
                "SubtitleLongLineCharsPerSecond", refreshSubtitleStyle);
            SubtitleLongLineEndHoldSec = Reg(
                SubtitleAdvancedSection, "字幕 超长台词句尾停留", 1.0f,
                new ConfigDescription("超长台词滚动到句尾后的额外停留秒数（0.3~3.0）。",
                    new AcceptableValueRange<float>(0.3f, 3.0f), new ConfigurationManagerAttributes { Indent = 1 }),
                "SubtitleLongLineEndHoldSec");

            // 描边
            SubtitleOutlineEnabled = Reg(
                SubtitleAdvancedSection, "字幕 字体描边", true,
                new ConfigDescription("启用描边。", null,
                    new ConfigurationManagerAttributes { }),
                "SubtitleOutlineEnabled", refreshSubtitleStyle);

            SubtitleOutlineColor = Reg(
                SubtitleAdvancedSection, "字幕 字体描边颜色", new Color(0f, 0f, 0f, 0.95f),
                new ConfigDescription("描边颜色。", null,
                    new ConfigurationManagerAttributes { Indent = 1 }),
                "SubtitleOutlineColor", refreshSubtitleStyle);

            SubtitleOutlineDistX = Reg(
                SubtitleAdvancedSection, "字幕 字体描边位移（X轴）", 1.5f,
                new ConfigDescription("描边水平偏移（px）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleOutlineDistX", refreshSubtitleStyle);

            SubtitleOutlineDistY = Reg(
                SubtitleAdvancedSection, "字幕 字体描边位移（Y轴）", 1.5f,
                new ConfigDescription("描边垂直偏移（px）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleOutlineDistY", refreshSubtitleStyle);

            // 阴影
            SubtitleShadowEnabled = Reg(
                SubtitleAdvancedSection, "字幕 字体阴影", true,
                new ConfigDescription("启用阴影。", null,
                    new ConfigurationManagerAttributes { }),
                "SubtitleShadowEnabled", refreshSubtitleStyle);

            SubtitleShadowColor = Reg(
                SubtitleAdvancedSection, "字幕 字体阴影颜色", new Color(0f, 0f, 0f, 0.6f),
                new ConfigDescription("阴影颜色。", null,
                    new ConfigurationManagerAttributes { Indent = 1 }),
                "SubtitleShadowColor", refreshSubtitleStyle);

            SubtitleShadowDistX = Reg(
                SubtitleAdvancedSection, "字幕 字体阴影位移（X轴）", 2f,
                new ConfigDescription("阴影水平偏移（px）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleShadowDistX", refreshSubtitleStyle);

            SubtitleShadowDistY = Reg(
                SubtitleAdvancedSection, "字幕 字体阴影位移（Y轴）", -2f,
                new ConfigDescription("阴影垂直偏移（px）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleShadowDistY", refreshSubtitleStyle);

            SubtitleShadowUseGraphicAlpha = Reg(
                SubtitleAdvancedSection, "字幕 字体阴影叠乘文本透明度", true,
                new ConfigDescription("是否叠乘文本透明度。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleShadowUseGraphicAlpha", refreshSubtitleStyle);

            // 背景
            SubtitleBgEnabled = Reg(
                SubtitleAdvancedSection, "字幕 文本背景", true,
                new ConfigDescription("开启条形气泡背景。", null,
                    new ConfigurationManagerAttributes { }),
                "SubtitleBgEnabled", refreshSubtitleStyle);

            SubtitleBgFit = Reg(
                SubtitleAdvancedSection, "字幕 文本背景贴合", "text",
                new ConfigDescription("贴合策略：text（贴文字）/ fullRow（固定宽度）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleBgFit", refreshSubtitleStyle);

            SubtitleBgColor = Reg(
                SubtitleAdvancedSection, "字幕 文本背景颜色", new Color(0f, 0f, 0f, 0.35f),
                new ConfigDescription("背景色。", null,
                    new ConfigurationManagerAttributes { Indent = 1 }),
                "SubtitleBgColor", refreshSubtitleStyle);

            SubtitleBgPaddingX = Reg(
                SubtitleAdvancedSection, "字幕 文本背景内边距 X", 12f,
                new ConfigDescription("背景内边距 X（像素）", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleBgPaddingX", refreshSubtitleStyle);

            SubtitleBgPaddingY = Reg(
                SubtitleAdvancedSection, "字幕 文本背景内边距 Y", 6f,
                new ConfigDescription("背景内边距 Y（像素）", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleBgPaddingY", refreshSubtitleStyle);

#if GAME_4_1 && !GAME_IL2CPP
            Action refreshIntegration = MonoCompatibility.NativeSubtitleCompatibility.InvalidateStyle;
            IntegrationChineseFont = Reg(ModIntegrationSection, "兼容字幕 中文字体", "",
                NewFontChoiceDescription(), "IntegrationChineseFont", refreshIntegration);
            IntegrationWesternFont = Reg(ModIntegrationSection, "兼容字幕 西文字体", "",
                NewFontChoiceDescription(), "IntegrationWesternFont", refreshIntegration);
            IntegrationFontSize = Reg(ModIntegrationSection, "兼容字幕 文本尺寸", 0,
                new ConfigDescription("字号为 0 时沿用普通字幕的字号。", new AcceptableValueRange<int>(0, 120),
                    new ConfigurationManagerAttributes()), "IntegrationFontSize", refreshIntegration);
            IntegrationBackground = Reg(ModIntegrationSection, "兼容字幕 文本背景", SubtitleBgEnabled.Value,
                new ConfigDescription("显示兼容字幕的背景。", null, new ConfigurationManagerAttributes()),
                "IntegrationBackground", refreshIntegration);
            IntegrationBackgroundColor = Reg(ModIntegrationSection, "兼容字幕 背景颜色", SubtitleBgColor.Value,
                new ConfigDescription("设置背景颜色和透明度。", null, new ConfigurationManagerAttributes { Indent = 1 }),
                "IntegrationBackgroundColor", refreshIntegration);
            IntegrationPaddingX = Reg(ModIntegrationSection, "兼容字幕 背景内边距 X", SubtitleBgPaddingX.Value,
                new ConfigDescription("字幕背景的左右内边距。", new AcceptableValueRange<float>(0f, 128f),
                    new ConfigurationManagerAttributes { Indent = 1 }), "IntegrationPaddingX", refreshIntegration);
            IntegrationPaddingY = Reg(ModIntegrationSection, "兼容字幕 背景内边距 Y", SubtitleBgPaddingY.Value,
                new ConfigDescription("字幕背景的上下内边距。", new AcceptableValueRange<float>(0f, 128f),
                    new ConfigurationManagerAttributes { Indent = 1 }), "IntegrationPaddingY", refreshIntegration);
            IntegrationTypewriter = Reg(ModIntegrationSection, "兼容字幕 逐字显示", false,
                new ConfigDescription("按顺序显示新台词中的文字。台词结束和切换沿用来源的时间轴。", null,
                    new ConfigurationManagerAttributes()), "IntegrationTypewriter");
            IntegrationCharactersPerSecond = Reg(ModIntegrationSection, "兼容字幕 逐字显示速度", 35f,
                new ConfigDescription("每秒显示的字符数。", new AcceptableValueRange<float>(1f, 180f),
                    new ConfigurationManagerAttributes { Indent = 1 }), "IntegrationCharactersPerSecond");
            IntegrationOffsetX = Reg(ModIntegrationSection, "兼容字幕 屏幕偏移 X", 0,
                new ConfigDescription("相对于原字幕位置的横向屏幕像素偏移。正值向右。", new AcceptableValueRange<int>(-2000, 2000),
                    new ConfigurationManagerAttributes { IsAdvanced = true }), "IntegrationOffsetX");
            IntegrationOffsetY = Reg(ModIntegrationSection, "兼容字幕 屏幕偏移 Y", 100,
                new ConfigDescription("相对于原字幕位置的纵向屏幕像素偏移。正值向上。", new AcceptableValueRange<int>(-2000, 2000),
                    new ConfigurationManagerAttributes { IsAdvanced = true }), "IntegrationOffsetY");
#endif

            SubtitleBgMarginY = Reg(
                SubtitleAdvancedSection, "字幕 文本背景外边距 Y", 6f,
                new ConfigDescription("背景外边距 Y（像素）", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleBgMarginY", refreshSubtitleLayout);

            SubtitleBgSprite = Reg(
                SubtitleAdvancedSection, "字幕 文本背景九宫格名", "",
                new ConfigDescription("九宫格资源名（可选）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleBgSprite", refreshSubtitleStyle);

            // 背景阴影
            SubtitleBgShadowEnabled = Reg(
                SubtitleAdvancedSection, "字幕 背景阴影", false,
                new ConfigDescription("背景投影开关。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleBgShadowEnabled", refreshSubtitleStyle);

            SubtitleBgShadowColor = Reg(
                SubtitleAdvancedSection, "字幕 背景阴影颜色", new Color(0f, 0f, 0f, 0.45f),
                new ConfigDescription("背景投影颜色。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleBgShadowColor", refreshSubtitleStyle);

            SubtitleBgShadowDistX = Reg(
                SubtitleAdvancedSection, "字幕 背景阴影水平偏移 X", 2f,
                new ConfigDescription("背景阴影：水平偏移（px）", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleBgShadowDistX", refreshSubtitleStyle);

            SubtitleBgShadowDistY = Reg(
                SubtitleAdvancedSection, "字幕 背景阴影垂直偏移 Y", -2f,
                new ConfigDescription("背景阴影：垂直偏移（px）", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleBgShadowDistY", refreshSubtitleStyle);

            SubtitleBgShadowUseGraphicAlpha = Reg(
                SubtitleAdvancedSection, "字幕 背景阴影叠乘文字透明度", true,
                new ConfigDescription("背景阴影是否叠乘文字透明度", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "SubtitleBgShadowUseGraphicAlpha", refreshSubtitleStyle);

            // 布局
            SubtitleLayoutAnchor = Reg(
                SubtitleAdvancedSection, "字幕 布局锚点", TextAnchorOption.LowerCenter,
                new ConfigDescription("锚点（TextAnchor）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "SubtitleLayoutAnchor", refreshSubtitleLayout);

            SubtitleCustomPositionX = Reg(
                SubtitleAdvancedSection, "字幕 自定义位置 X", .5f,
                new ConfigDescription("自定义字幕在安全区内的水平位置（0~1）。",
                    new AcceptableValueRange<float>(0f, 1f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "SubtitleCustomPositionX", refreshSubtitleLayout);

            SubtitleCustomPositionY = Reg(
                SubtitleAdvancedSection, "字幕 自定义位置 Y", .12f,
                new ConfigDescription("自定义字幕在安全区内从底部起算的垂直位置（0~1）。",
                    new AcceptableValueRange<float>(0f, 1f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "SubtitleCustomPositionY", refreshSubtitleLayout);

            SubtitleLayoutOffsetX = Reg(
                SubtitleAdvancedSection, "字幕 布局锚点位移（X轴）", 0f,
                new ConfigDescription("相对锚点水平偏移（px）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "SubtitleLayoutOffsetX", refreshSubtitleLayout);

            SubtitleLayoutOffsetY = Reg(
                SubtitleAdvancedSection, "字幕 布局锚点位移（Y轴）", 0f,
                new ConfigDescription("相对锚点垂直偏移（px）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "SubtitleLayoutOffsetY", refreshSubtitleLayout);

            SubtitleLayoutSafeArea = Reg(
                SubtitleAdvancedSection, "字幕 布局安全区", true,
                new ConfigDescription("是否考虑安全区。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "SubtitleLayoutSafeArea", refreshSubtitleLayout);

            SubtitleLayoutMaxWidthPercent = Reg(
                SubtitleAdvancedSection, "字幕 布局最大宽度占比", 0.90f,
                new ConfigDescription("文本测量最大宽度占屏比例（0~1）。",
                    new AcceptableValueRange<float>(0.5f, 1.0f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "SubtitleLayoutMaxWidthPercent", refreshSubtitleStyle);

            SubtitleLayoutLineSpacing = Reg(
                SubtitleAdvancedSection, "字幕 布局行距", 4.0f,
                new ConfigDescription("额外行距（px）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "SubtitleLayoutLineSpacing", refreshSubtitleLayout);

            SubtitleLayoutOverrideAlign = Reg(
                SubtitleAdvancedSection, "字幕 布局覆盖文本对齐", TextAnchorOption.None,
                new ConfigDescription("可选：强制 Text 对齐（None 表示不改）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "SubtitleLayoutOverrideAlign", refreshSubtitleStyle);

            SubtitleLayoutStackOffsetPercent = Reg(
                SubtitleAdvancedSection, "字幕 布局底部堆叠上移", 0.12f,
                new ConfigDescription("字幕堆叠面板距底部相对高度（0~0.5）。",
                    new AcceptableValueRange<float>(0f, 0.5f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "SubtitleLayoutStackOffsetPercent", refreshSubtitleLayout);

            DanmakuShowRoleTag = Reg(
                DanmakuGeneralSection,
                "弹幕 显示说话者",
                true,
                new ConfigDescription(
                    "是否在弹幕中显示说话者（例如“你/Scav/Tagilla：”）。关闭后仅显示台词文本。",
                    null,
                    new ConfigurationManagerAttributes
                    {
                    }),
                "DanmakuShowRoleTag");

            DanmakuShowPmcName = Reg(DanmakuGeneralSection, "弹幕 显示PMC名字", false, new ConfigDescription("是否显示PMC游戏内的ID", null, new ConfigurationManagerAttributes { }), "DanmakuShowPmcName");
            DanmakuShowScavName = Reg(DanmakuGeneralSection, "弹幕 显示Scav名字", false, new ConfigDescription("是否显示Scav游戏内的ID\n不推荐，因为Scav游戏名字太长可能会导致台词观感很差。", null, new ConfigurationManagerAttributes { }), "DanmakuShowScavName");
            RegisterAiRoleVisibility(DanmakuGeneralSection, Channel.Danmaku);

            DanmakuPlayerSelfPronoun = Reg(
                DanmakuGeneralSection,
                "弹幕 玩家说话代称",
                SelfPronounOption.玩家名,
                new ConfigDescription(
                    "当玩家自己说话时弹幕显示风格：\n- 略称：始终显示“你”。\n- 玩家名：显示该玩家昵称。\n- 声线名：显示声线标签（如 Michael）。",
                    null,
                    new ConfigurationManagerAttributes { }),
                "DanmakuPlayerSelfPronoun");

            DanmakuTeammateSelfPronoun = Reg(
                DanmakuGeneralSection,
                "弹幕 队友说话代称",
                SelfPronounOption.玩家名,
                new ConfigDescription(
                    "当友军（队友）说话时弹幕显示风格：\n- 略称：始终显示“队友”。\n- 玩家名：显示该玩家昵称。\n- 声线名：显示声线标签（如 Michael）。",
                    null,
                    new ConfigurationManagerAttributes { }),
                "DanmakuTeammateSelfPronoun");

            DanmakuMaxDistanceMeters = Reg(
                DanmakuGeneralSection,
                "弹幕 最大语音接收距离（米）",
                100f,
                new ConfigDescription(
                    "当语音来源超出所选基准的距离范围时，不显示弹幕\n10~150 米，默认 100 米。",
                    new AcceptableValueRange<float>(10f, 150f),
                    new ConfigurationManagerAttributes
                    {
                    }),
                "DanmakuMaxDistanceMeters");

            DanmakuShowDistance = Reg(
                DanmakuGeneralSection,
                "弹幕 显示距离",
                false,
                new ConfigDescription(
                    "是否显示距离。开启后，会在语音后面添加一个类似“ ·10m”的字样",
                    null,
                    new ConfigurationManagerAttributes
                    {
                    }),
                "DanmakuShowDistance");

            EnableMapBroadcastDanmaku = Reg(
                DanmakuGeneralSection,
                "弹幕 启动实验室广播",
                true,
                new ConfigDescription(
                    "启用后会把 实验室公共播报 显示为字幕（即实验室拉闸/开关的全图播报）。",
                    null,
                    new ConfigurationManagerAttributes
                    {

                    }),
                "EnableMapBroadcastDanmaku");

            DanmakuZombieEnabled = Reg(
                DanmakuGeneralSection,
                "弹幕 丧尸显示台词（除 丧尸Tagilla）",
                true,
                new ConfigDescription(
                    "丧尸台词是否显示（不影响 丧尸Tagilla）。开启则正常显示丧尸台词，关闭则不显示所有普通丧尸的台词",
                    null,
                    new ConfigurationManagerAttributes
                    {
                    }),
                "DanmakuZombieEnabled");

            DanmakuZombieCooldownSec = Reg(
                DanmakuGeneralSection,
                "弹幕 丧尸台词间隔（秒）",
                5,
                new ConfigDescription(
                    "丧尸类台词的最小间隔（秒）。第一条丧尸台词出现后，在此设置时间区间内其它丧尸台词会被忽略。\n0 表示不限制。推荐5-10以上，否则会导致大量的台词刷屏。",
                    new AcceptableValueRange<int>(0, 60),
                    new ConfigurationManagerAttributes
                    {
                        IsAdvanced = true,
                        Indent = 1
                    }),
                "DanmakuZombieCooldownSec");

            // —— Danmaku 字体 ——
            DanmakuFontBundleName = Reg(
                DanmakuAdvancedSection, "弹幕 字体资源包", "",
                new ConfigDescription(
                    "字幕本地：BepInEx\\plugins\\subtitle\\Fonts\nVolcano Font Replacer：BepInEx\\plugins\\FontReplace\\Font\nCustom UI Fonts：其 DLL 同级的 Fonts（通常为 BepInEx\\plugins\\CustomUIFonts\\Fonts），读取 .bundle。\n前两个目录也支持 TTF、OTF。留空使用默认字体。",
                    null,
                    new ConfigurationManagerAttributes
                    {
                        HideDefaultButton = true
                    }),
                "DanmakuFontBundleName", refreshDanmakuStyle);
            DanmakuChineseFont = Reg(DanmakuGeneralSection, "弹幕 中文字体", "",
                NewFontChoiceDescription(), "DanmakuChineseFont", refreshDanmakuStyle);
            DanmakuWesternFont = Reg(DanmakuGeneralSection, "弹幕 西文字体", "",
                NewFontChoiceDescription(), "DanmakuWesternFont", refreshDanmakuStyle);

            DanmakuFontFamilyCsv = Reg(
                DanmakuAdvancedSection, "弹幕 字体类型",
                "SimHei;Microsoft YaHei;Microsoft YaHei UI;DengXian;Noto Sans CJK SC",
                new ConfigDescription("字体候选，逗号或分号分隔；支持 game:FontName 走游戏内置字体。\n游戏将优先从左往右依次检测支持的字体类型，最后退回Arial.ttf",
                    null, new ConfigurationManagerAttributes { IsAdvanced = true }),
                "DanmakuFontFamilyCsv", refreshDanmakuStyle, csv: true);

            DanmakuFontSize = Reg(
                DanmakuAdvancedSection, "弹幕 字体尺寸",
                24,
                new ConfigDescription("弹幕字体尺寸大小（px）。", new AcceptableValueRange<int>(12, 64),
                 new ConfigurationManagerAttributes { }),
                "DanmakuFontSize", refreshDanmakuStyle);

            DanmakuFontBold = Reg(
                DanmakuAdvancedSection, "弹幕 字体加粗", false,
                new ConfigDescription("弹幕字体加粗。", null,
                    new ConfigurationManagerAttributes { }),
                "DanmakuFontBold", refreshDanmakuStyle);

            DanmakuFontItalic = Reg(
                DanmakuAdvancedSection, "弹幕 字体斜体", false,
                new ConfigDescription("弹幕字体斜体。", null,
                    new ConfigurationManagerAttributes { }),
                "DanmakuFontItalic", refreshDanmakuStyle);

            // —— Danmaku 描边 ——
            DanmakuOutlineEnabled = Reg(
                DanmakuAdvancedSection, "弹幕 字体描边", true,
                new ConfigDescription("启用弹幕描边。", null,
                    new ConfigurationManagerAttributes { }),
                "DanmakuOutlineEnabled", refreshDanmakuStyle);

            DanmakuOutlineColor = Reg(
                DanmakuAdvancedSection, "弹幕 字体描边颜色", new Color(0f, 0f, 0f, 0.88f), // #000000E0 ≈ A=0.88
                new ConfigDescription("弹幕描边颜色。", null,
                    new ConfigurationManagerAttributes { Indent = 1 }),
                "DanmakuOutlineColor", refreshDanmakuStyle);

            DanmakuOutlineDistX = Reg(
                DanmakuAdvancedSection, "弹幕 字体描边水平位移（X轴）", 1.2f,
                new ConfigDescription("描边水平偏移（px）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "DanmakuOutlineDistX", refreshDanmakuStyle);

            DanmakuOutlineDistY = Reg(
                DanmakuAdvancedSection, "弹幕 字体描边水平位移（Y轴）", 1.2f,
                new ConfigDescription("描边垂直偏移（px）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "DanmakuOutlineDistY", refreshDanmakuStyle);

            // —— Danmaku 阴影 ——
            DanmakuShadowEnabled = Reg(
                DanmakuAdvancedSection, "弹幕 字体阴影", true,
                new ConfigDescription("启用弹幕阴影。", null,
                    new ConfigurationManagerAttributes { }),
                "DanmakuShadowEnabled", refreshDanmakuStyle);

            DanmakuShadowColor = Reg(
                DanmakuAdvancedSection, "弹幕 字体阴影颜色", new Color(0f, 0f, 0f, 0.55f),
                new ConfigDescription("弹幕阴影颜色。", null,
                    new ConfigurationManagerAttributes { Indent = 1 }),
                "DanmakuShadowColor", refreshDanmakuStyle);

            DanmakuShadowDistX = Reg(
                DanmakuAdvancedSection, "弹幕 字体阴影水平位移（X轴）", 2f,
                new ConfigDescription("阴影水平偏移（px）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "DanmakuShadowDistX", refreshDanmakuStyle);

            DanmakuShadowDistY = Reg(
                DanmakuAdvancedSection, "弹幕 字体阴影水平位移（Y轴）", -2f,
                new ConfigDescription("阴影垂直偏移（px）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "DanmakuShadowDistY", refreshDanmakuStyle);

            DanmakuShadowUseGraphicAlpha = Reg(
                DanmakuAdvancedSection, "弹幕 字体阴影叠乘文本透明度", true,
                new ConfigDescription("是否叠乘文本透明度。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "DanmakuShadowUseGraphicAlpha", refreshDanmakuStyle);

            // —— Danmaku 车道/速度/区间 ——
            DanmakuLanes = Reg(
                DanmakuAdvancedSection,
                "弹幕 车道数量",
                8,
                new ConfigDescription(
                    "弹幕车道数量。",
                    null,
                    new ConfigurationManagerAttributes
                    {
                        IsAdvanced = true
                    }),
                "DanmakuLanes", refreshDanmaku);

            DanmakuDensityMultiplier = Reg(
                DanmakuAdvancedSection,
                "弹幕 密度倍率",
                1.0f,
                new ConfigDescription(
                    "统一调整弹幕密度（0.25~3.0）。数值越大，输出间隔和同车道空隙越小；车道数量与占屏区域仍作为硬上限。",
                    new AcceptableValueRange<float>(0.25f, 3.0f),
                    new ConfigurationManagerAttributes { }),
                "DanmakuDensityMultiplier", refreshDanmaku);

            DanmakuOpacity = Reg(
                DanmakuAdvancedSection,
                "弹幕 不透明度",
                1.0f,
                new ConfigDescription(
                    "整条弹幕的不透明度（0.1~1.0），同时作用于正文、富文本角色标签、描边和阴影。",
                    new AcceptableValueRange<float>(0.1f, 1.0f),
                    new ConfigurationManagerAttributes { }),
                "DanmakuOpacity", refreshDanmaku);

            DanmakuSpeed = Reg(
                DanmakuAdvancedSection,
                "弹幕 速度（px/s）",
                180f,
                new ConfigDescription(
                    "弹幕速度（像素/秒）。",
                    null,
                    new ConfigurationManagerAttributes
                    {
                        IsAdvanced = true
                    }),
                "DanmakuSpeed", refreshDanmaku);

            DanmakuLengthSpeedEnabled = Reg(
                DanmakuAdvancedSection,
                "弹幕 按台词长度加速",
                false,
                new ConfigDescription(
                    "开启后，超过 20 个可见字符的弹幕会随字数增加而提高移动速度，减少超长弹幕长时间占用屏幕。",
                    null,
                    new ConfigurationManagerAttributes { }),
                "DanmakuLengthSpeedEnabled", refreshDanmaku);

            DanmakuLengthSpeedMultiplier = Reg(
                DanmakuAdvancedSection,
                "弹幕 长度加速倍率",
                0.5f,
                new ConfigDescription(
                    "长度加速强度（0~2）。默认 0.5 时，40 个可见字符约为基础速度的 1.5 倍；最终速度最高限制为基础速度的 4 倍。",
                    new AcceptableValueRange<float>(0f, 2f),
                    new ConfigurationManagerAttributes { Indent = 1 }),
                "DanmakuLengthSpeedMultiplier", refreshDanmaku);

            DanmakuLengthSpeedStartChars = Reg(
                DanmakuAdvancedSection,
                "弹幕 长度加速起始字数",
                20,
                new ConfigDescription(
                    "可见字符数超过该值后开始按长度加速。",
                    new AcceptableValueRange<int>(0, 200),
                    new ConfigurationManagerAttributes { Indent = 1 }),
                "DanmakuLengthSpeedStartChars", refreshDanmaku);

            DanmakuLengthSpeedStepChars = Reg(
                DanmakuAdvancedSection,
                "弹幕 每级加速字数",
                20,
                new ConfigDescription(
                    "超过起始字数后，每增加这些字符应用一次长度加速倍率。",
                    new AcceptableValueRange<int>(1, 100),
                    new ConfigurationManagerAttributes { Indent = 1 }),
                "DanmakuLengthSpeedStepChars", refreshDanmaku);

            DanmakuLengthSpeedMaxMultiplier = Reg(
                DanmakuAdvancedSection,
                "弹幕 长度加速上限倍率",
                4f,
                new ConfigDescription(
                    "按长度加速后的最终速度上限，相对于基础弹幕速度。",
                    new AcceptableValueRange<float>(1f, 10f),
                    new ConfigurationManagerAttributes { Indent = 1 }),
                "DanmakuLengthSpeedMaxMultiplier", refreshDanmaku);

            DanmakuLaneVerticalSpacingPx = Reg(
                DanmakuAdvancedSection,
                "弹幕 车道垂直间距（px）",
                8f,
                new ConfigDescription(
                    "每条弹幕文字高度之外额外保留的上下车道间距。",
                    new AcceptableValueRange<float>(0f, 50f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "DanmakuLaneVerticalSpacingPx", refreshDanmaku);

            DanmakuMinGapPx = Reg(
                DanmakuAdvancedSection,
                "弹幕 同车道最小间隔",
                40,
                new ConfigDescription(
                    "同车道最小间隔像素。",
                    null,
                    new ConfigurationManagerAttributes
                    {
                        IsAdvanced = true
                    }),
                "DanmakuMinGapPx", refreshDanmaku);

            DanmakuSpawnDelaySec = Reg(
                DanmakuAdvancedSection,
                "弹幕 新弹幕输出间隔（秒）",
                0.20f,
                new ConfigDescription(
                    "两条弹幕之间的最小发送间隔（秒）。建议 0.1~0.3。",
                    new AcceptableValueRange<float>(0f, 1f),
                    new ConfigurationManagerAttributes
                    {
                        DispName = "新弹幕 输出间隔（秒）",
                        IsAdvanced = true
                    }),
                "DanmakuSpawnDelaySec", refreshDanmaku);

            DanmakuTopOffsetPercent = Reg(
                DanmakuAdvancedSection,
                "弹幕 顶部起始位置（相对）",
                0.10f,
                new ConfigDescription(
                    "弹幕距屏幕顶部的相对起始高度（0~0.5，默认 0.10）。",
                    null,
                    new ConfigurationManagerAttributes
                    {
                        IsAdvanced = true
                    }),
                "DanmakuTopOffsetPercent", refreshDanmaku);

            DanmakuAreaMaxPercent = Reg(
                DanmakuAdvancedSection,
                "弹幕 最大垂直占比",
                0.35f,
                new ConfigDescription(
                    "弹幕允许占用的最大垂直高度（0~1，默认 0.35）。",
                    null,
                    new ConfigurationManagerAttributes
                    {
                        IsAdvanced = true
                    }),
                "DanmakuAreaMaxPercent", refreshDanmaku);

            // —— 4) World3D —— //
            World3DShowRoleTag = Reg(
                World3DGeneralSection,
                "3D气泡 显示说话者",
                true,
                new ConfigDescription(
                    "是否在气泡中显示说话者（roletag）。关闭后仅显示台词文本（可选加距离）。",
                    null,
                    new ConfigurationManagerAttributes { }),
                "World3DShowRoleTag");

            World3DShowPmcName = Reg(
                World3DGeneralSection,
                "3D气泡 显示PMC名字",
                false,
                new ConfigDescription("是否显示PMC游戏内的ID", null, new ConfigurationManagerAttributes { }),
                "World3DShowPmcName");

            World3DShowScavName = Reg(
                World3DGeneralSection,
                "3D气泡 显示Scav名字",
                false,
                new ConfigDescription("是否显示Scav游戏内的ID\n不推荐，因为Scav游戏名字太长可能会导致台词观感很差。", null, new ConfigurationManagerAttributes { }),
                "World3DShowScavName");
            RegisterAiRoleVisibility(World3DGeneralSection, Channel.World3D);

            World3DPlayerSelfPronoun = Reg(
                World3DGeneralSection,
                "3D气泡 玩家说话代称",
                SelfPronounOption.玩家名,
                new ConfigDescription(
                    "当玩家自己说话时3D气泡显示风格：\n- 略称：始终显示“你”。\n- 玩家名：显示该玩家昵称。\n- 声线名：显示声线标签（如 Michael）。",
                    null,
                    new ConfigurationManagerAttributes { }),
                "World3DPlayerSelfPronoun");

            World3DTeammateSelfPronoun = Reg(
                World3DGeneralSection,
                "3D气泡 队友说话代称",
                SelfPronounOption.玩家名,
                new ConfigDescription(
                    "当友军（队友）说话时3D气泡显示风格：\n- 略称：始终显示“队友”。\n- 玩家名：显示该玩家昵称。\n- 声线名：显示声线标签（如 Michael）。",
                    null,
                    new ConfigurationManagerAttributes { }),
                "World3DTeammateSelfPronoun");

            Action clampWorld3DRange = () =>
            {
                if (World3DMinDistanceMeters == null || World3DMaxDistanceMeters == null) return;
                float minimum = World3DBubbleRules.ClampNearDistance(World3DMinDistanceMeters.Value, World3DMaxDistanceMeters.Value);
                if (World3DMinDistanceMeters.Value != minimum) World3DMinDistanceMeters.Value = minimum;
            };
            World3DMinDistanceMeters = Reg(
                World3DGeneralSection, "3D气泡 近距离隐藏（米）", 0f,
                new ConfigDescription("语音来源比此距离更近时隐藏气泡。0 米表示不限制近距离。",
                    new AcceptableValueRange<float>(0f, 150f), new ConfigurationManagerAttributes { }),
                "World3DMinDistanceMeters", clampWorld3DRange);

            World3DMaxDistanceMeters = Reg(
                World3DGeneralSection,
                "3D气泡 最大语音接收距离（米）",
                30f,
                new ConfigDescription(
                    "当语音来源超出所选基准的距离范围时，不显示气泡。\n10~150 米，默认 30 米",
                    new AcceptableValueRange<float>(10f, 150f),
                    new ConfigurationManagerAttributes { }),
                "World3DMaxDistanceMeters", clampWorld3DRange);
            clampWorld3DRange();

            World3DMaxVisibleCharacters = Reg(
                World3DGeneralSection,
                "3D气泡 同时显示最大角色数",
                0,
                new ConfigDescription(
                    "范围内同时显示气泡的最大角色数量（0~50，0 表示不限制）。达到上限时优先保留距离当前视角更近的角色。",
                    new AcceptableValueRange<int>(0, 50),
                    new ConfigurationManagerAttributes { }),
                "World3DMaxVisibleCharacters", refreshWorld3DStyle);

            World3DShowDistance = Reg(
                World3DGeneralSection,
                "3D气泡 显示距离",
                false,
                new ConfigDescription(
                    "是否显示距离。开启后，会在语音后面添加一个类似“ ·10m”的字样",
                    null,
                    new ConfigurationManagerAttributes { }),
                "World3DShowDistance");

            World3DDisplayDelaySec = Reg(
                World3DGeneralSection,
                "3D气泡 台词显示延迟（秒）",
                0.5f,
                new ConfigDescription(
                    "3D气泡显示后，额外延迟消失的秒数，避免短语音瞬间出现又消失。",
                    new AcceptableValueRange<float>(0f, 3f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "World3DDisplayDelaySec");

            World3DShowSelf = Reg(
                World3DGeneralSection,
                "3D气泡 显示自己",
                false,
                new ConfigDescription(
                    "是否显示玩家自己说话的气泡。",
                    null,
                    new ConfigurationManagerAttributes { }),
                "World3DShowSelf", refreshWorld3DStyle);

            World3DZombieEnabled = Reg(
                World3DGeneralSection,
                "3D气泡 丧尸显示台词（除 丧尸Tagilla）",
                true,
                new ConfigDescription(
                    "丧尸台词是否显示（不影响 丧尸Tagilla）。开启则正常显示丧尸台词，关闭则不显示所有普通丧尸的台词",
                    null,
                    new ConfigurationManagerAttributes { }),
                "World3DZombieEnabled");

            World3DZombieCooldownSec = Reg(
                World3DGeneralSection,
                "3D气泡 丧尸台词间隔（秒）",
                10,
                new ConfigDescription(
                    "丧尸类台词的最小间隔（秒）。第一条丧尸台词出现后，在此设置时间区间内其它丧尸台词会被忽略。\n0 表示不限制。推荐5-10以上，否则会导致大量的台词刷屏。",
                    new AcceptableValueRange<int>(0, 60),
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "World3DZombieCooldownSec");

            World3DVerticalOffsetY = Reg(
                World3DGeneralSection,
                "3D气泡 垂直偏移（米）",
                0.2f,
                new ConfigDescription(
                    "气泡整体向上/向下的偏移量（米）。正值向上，负值向下。",
                    new AcceptableValueRange<float>(-1.0f, 1.0f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "World3DVerticalOffsetY", refreshWorld3DStyle);

            World3DOverlayEnabled = Reg(
                World3DGeneralSection,
                "3D气泡 高清渲染",
                true,
                new ConfigDescription(
                    "使用屏幕 UI 层绘制角色头顶的气泡。关闭可切回原版世界空间渲染。",
                    null,
                    new ConfigurationManagerAttributes { }),
                "World3DOverlayEnabled", refreshWorld3DStyle);

            World3DFacePlayer = Reg(
                World3DGeneralSection,
                "3D气泡 朝向玩家",
                true,
                new ConfigDescription(
                    "原版世界空间渲染下，是否让气泡始终朝向玩家视角。",
                    null,
                    new ConfigurationManagerAttributes { }),
                "World3DFacePlayer", refreshWorld3DStyle);

            World3DBGEnabled = Reg(
                World3DGeneralSection,
                "3D气泡 背景",
                true,
                new ConfigDescription(
                    "是否显示气泡背景。",
                    null,
                    new ConfigurationManagerAttributes { }),
                "World3DBGEnabled", refreshWorld3DStyle);

            World3DBGColor = Reg(
                World3DGeneralSection,
                "3D气泡 背景颜色",
                new Color(0f, 0f, 0f, 0.65f),
                new ConfigDescription(
                    "气泡背景颜色（含透明度）。",
                    null,
                    new ConfigurationManagerAttributes { Indent = 1 }),
                "World3DBGColor", refreshWorld3DStyle);

            // —— World3D 字体 ——
            World3DFontBundleName = Reg(
                World3DAdvancedSection, "3D气泡 字体资源包", "",
                new ConfigDescription(
                    "字幕本地：BepInEx\\plugins\\subtitle\\Fonts\nVolcano Font Replacer：BepInEx\\plugins\\FontReplace\\Font\nCustom UI Fonts：其 DLL 同级的 Fonts（通常为 BepInEx\\plugins\\CustomUIFonts\\Fonts），读取 .bundle。\n前两个目录也支持 TTF、OTF。留空使用默认字体。",
                    null,
                    new ConfigurationManagerAttributes
                    {
                        HideDefaultButton = true
                    }),
                "World3DFontBundleName", refreshWorld3DStyle);
            World3DChineseFont = Reg(World3DGeneralSection, "3D气泡 中文字体", "",
                NewFontChoiceDescription(), "World3DChineseFont", refreshWorld3DStyle);
            World3DWesternFont = Reg(World3DGeneralSection, "3D气泡 西文字体", "",
                NewFontChoiceDescription(), "World3DWesternFont", refreshWorld3DStyle);

            World3DFontFamilyCsv = Reg(
                World3DAdvancedSection, "3D气泡 字体类型",
                "SimHei;Microsoft YaHei;Microsoft YaHei UI;DengXian;Noto Sans CJK SC",
                new ConfigDescription("字体候选，分号;隔开(需要大写分号)\n支持 game:FontName 走游戏内置字体。",
                    null, new ConfigurationManagerAttributes { IsAdvanced = true }),
                "World3DFontFamilyCsv", refreshWorld3DStyle, csv: true);

            World3DFontSize = Reg(
                World3DAdvancedSection, "3D气泡 字体尺寸（px）", 26,
                new ConfigDescription("字体尺寸大小（px）", new AcceptableValueRange<int>(12, 64),
                    new ConfigurationManagerAttributes { }),
                "World3DFontSize", refreshWorld3DStyle);

            World3DPreferSdfText = Reg(
                World3DAdvancedSection, "3D气泡 优先使用SDF字体", true,
                new ConfigDescription("优先使用字体资源包内的 TextMeshPro SDF 字体提高远距离清晰度；找不到兼容 SDF 字体时自动回退旧 Text 渲染。",
                    null, new ConfigurationManagerAttributes { IsAdvanced = true }),
                "World3DPreferSdfText", refreshWorld3DStyle);

            World3DFontBold = Reg(
                World3DAdvancedSection, "3D气泡 字体加粗", false,
                new ConfigDescription("3D气泡字体加粗。", null, new ConfigurationManagerAttributes { }),
                "World3DFontBold", refreshWorld3DStyle);

            World3DFontItalic = Reg(
                World3DAdvancedSection, "3D气泡 字体斜体", false,
                new ConfigDescription("3D气泡字体斜体。", null, new ConfigurationManagerAttributes { }),
                "World3DFontItalic", refreshWorld3DStyle);

            World3DAlignment = Reg(
                World3DAdvancedSection, "3D气泡 文本对齐", TextAnchorOption.MiddleCenter,
                new ConfigDescription("文本对齐（TextAnchor）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "World3DAlignment", refreshWorld3DStyle);

            World3DWrap = Reg(
                World3DAdvancedSection, "3D气泡 自动换行", true,
                new ConfigDescription("是否开启自动换行，若开启则按照下方换行限制进行，禁用则不换行", null,
                    new ConfigurationManagerAttributes { }),
                "World3DWrap", refreshWorld3DStyle);

            World3DWrapLength = Reg(
                World3DAdvancedSection, "3D气泡 自动换行长度阈值", 0,
                new ConfigDescription("超过 N 个可见字符后强制换行（0 关闭）。", null,
                    new ConfigurationManagerAttributes { Indent = 1 }),
                "World3DWrapLength", refreshWorld3DStyle);

            // —— World3D 描边 ——
            World3DOutlineEnabled = Reg(
                World3DAdvancedSection, "3D气泡 字体描边", true,
                new ConfigDescription("启用描边。", null,
                    new ConfigurationManagerAttributes { }),
                "World3DOutlineEnabled", refreshWorld3DStyle);

            World3DOutlineColor = Reg(
                World3DAdvancedSection, "3D气泡 字体描边颜色", new Color(0f, 0f, 0f, 0.95f),
                new ConfigDescription("描边颜色。", null,
                    new ConfigurationManagerAttributes { Indent = 1 }),
                "World3DOutlineColor", refreshWorld3DStyle);

            World3DOutlineDistX = Reg(
                World3DAdvancedSection, "3D气泡 字体描边位移（X轴）", 1.5f,
                new ConfigDescription("描边水平偏移（px）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "World3DOutlineDistX", refreshWorld3DStyle);

            World3DOutlineDistY = Reg(
                World3DAdvancedSection, "3D气泡 字体描边位移（Y轴）", 1.5f,
                new ConfigDescription("描边垂直偏移（px）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "World3DOutlineDistY", refreshWorld3DStyle);

            // —— World3D 阴影 ——
            World3DShadowEnabled = Reg(
                World3DAdvancedSection, "3D气泡 字体阴影", true,
                new ConfigDescription("启用阴影。", null,
                    new ConfigurationManagerAttributes { }),
                "World3DShadowEnabled", refreshWorld3DStyle);

            World3DShadowColor = Reg(
                World3DAdvancedSection, "3D气泡 字体阴影颜色", new Color(0f, 0f, 0f, 0.6f),
                new ConfigDescription("阴影颜色。", null,
                    new ConfigurationManagerAttributes { Indent = 1 }),
                "World3DShadowColor", refreshWorld3DStyle);

            World3DShadowDistX = Reg(
                World3DAdvancedSection, "3D气泡 字体阴影位移（X轴）", 2f,
                new ConfigDescription("阴影水平偏移（px）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "World3DShadowDistX", refreshWorld3DStyle);

            World3DShadowDistY = Reg(
                World3DAdvancedSection, "3D气泡 字体阴影位移（Y轴）", -2f,
                new ConfigDescription("阴影垂直偏移（px）。", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "World3DShadowDistY", refreshWorld3DStyle);

            World3DShadowUseGraphicAlpha = Reg(
                World3DAdvancedSection, "3D气泡 字体阴影叠乘文本透明度", true,
                new ConfigDescription("阴影是否叠乘文字透明度", null,
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "World3DShadowUseGraphicAlpha", refreshWorld3DStyle);

            // —— World3D 缩放/朝向/堆叠/淡入淡出 ——
            World3DShrinkWithDistance = Reg(
                World3DAdvancedSection, "3D气泡 远距离缩小", false,
                new ConfigDescription("从指定距离开始缩小气泡，直到达到最小比例。开启时优先使用该模式。",
                    null, new ConfigurationManagerAttributes { }),
                "World3DShrinkWithDistance", refreshWorld3DStyle);
            World3DShrinkStartMeters = Reg(
                World3DAdvancedSection, "3D气泡 开始缩小距离（米）", 8f,
                new ConfigDescription("超过此距离后开始缩小。",
                    new AcceptableValueRange<float>(1f, 150f), new ConfigurationManagerAttributes { Indent = 1 }),
                "World3DShrinkStartMeters", refreshWorld3DStyle);
            World3DShrinkMinPercent = Reg(
                World3DAdvancedSection, "3D气泡 最小显示比例（%）", 55f,
                new ConfigDescription("远距离气泡保留的最小尺寸百分比。",
                    new AcceptableValueRange<float>(10f, 100f), new ConfigurationManagerAttributes { Indent = 1 }),
                "World3DShrinkMinPercent", refreshWorld3DStyle);

            World3DDistanceScaleEnabled = Reg(
                World3DAdvancedSection, "3D气泡 启用距离尺寸补偿", false,
                new ConfigDescription("根据观察距离调整世界缩放：近处缩小、远处放大，使气泡在屏幕上的视觉尺寸更稳定。",
                    null, new ConfigurationManagerAttributes { }),
                "World3DDistanceScaleEnabled", refreshWorld3DStyle);

            World3DDistanceScaleReferenceMeters = Reg(
                World3DAdvancedSection, "3D气泡 距离补偿基准（米）", 15f,
                new ConfigDescription("在该距离使用原始世界缩放；比它更近时缩小，更远时放大。",
                    new AcceptableValueRange<float>(2f, 100f), new ConfigurationManagerAttributes { Indent = 1 }),
                "World3DDistanceScaleReferenceMeters", refreshWorld3DStyle);

            World3DDistanceScaleMinMultiplier = Reg(
                World3DAdvancedSection, "3D气泡 距离补偿最小倍率", 0.6f,
                new ConfigDescription("近距离缩小时允许的最小倍率（0.1~1.0）。",
                    new AcceptableValueRange<float>(0.1f, 1.0f), new ConfigurationManagerAttributes { Indent = 1 }),
                "World3DDistanceScaleMinMultiplier", refreshWorld3DStyle);

            World3DDistanceScaleMaxMultiplier = Reg(
                World3DAdvancedSection, "3D气泡 距离补偿最大倍率", 2.5f,
                new ConfigDescription("远距离放大时允许的最大倍率（1.0~8.0）。",
                    new AcceptableValueRange<float>(1.0f, 8.0f), new ConfigurationManagerAttributes { Indent = 1 }),
                "World3DDistanceScaleMaxMultiplier", refreshWorld3DStyle);

            World3DWorldScale = Reg(
                World3DAdvancedSection, "3D气泡 世界缩放", 0.01f,
                new ConfigDescription("世界空间缩放系数；值越大越清晰也越大。默认 0.01。", new AcceptableValueRange<float>(0.002f, 0.05f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "World3DWorldScale", refreshWorld3DStyle);

            World3DDynamicPixelsPerUnit = Reg(
                World3DAdvancedSection, "3D气泡 动态像素密度", 20f,
                new ConfigDescription("CanvasScaler.dynamicPixelsPerUnit；越大越清晰但更耗性能。", new AcceptableValueRange<float>(5f, 120f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "World3DDynamicPixelsPerUnit", refreshWorld3DStyle);

            World3DFaceUpdateIntervalSec = Reg(
                World3DAdvancedSection, "3D气泡 朝向更新间隔（秒）", 0f,
                new ConfigDescription("0 表示每帧朝向玩家；>0 则按间隔更新，减少抖动/模糊。", new AcceptableValueRange<float>(0f, 0.5f),
                    new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "World3DFaceUpdateIntervalSec", refreshWorld3DStyle);

            World3DStackMaxLines = Reg(
                World3DAdvancedSection, "3D气泡 叠加最大行数", 3,
                new ConfigDescription("同一角色连续说话时可叠加的最大行数。", new AcceptableValueRange<int>(1, 6),
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "World3DStackMaxLines", refreshWorld3DStyle);

            World3DStackOffsetY = Reg(
                World3DAdvancedSection, "3D气泡 叠加上移间距", 0.18f,
                new ConfigDescription("多行叠加时每行向上偏移的高度。", new AcceptableValueRange<float>(0.05f, 0.6f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "World3DStackOffsetY", refreshWorld3DStyle);

            World3DFadeInSec = Reg(
                World3DAdvancedSection, "3D气泡 淡入时长（秒）", World3DBubbleRules.DefaultFadeIn,
                new ConfigDescription("3D气泡淡入耗时。", new AcceptableValueRange<float>(0f, 1.0f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "World3DFadeInSec", refreshWorld3DStyle);

            World3DFadeOutSec = Reg(
                World3DAdvancedSection, "3D气泡 淡出时长（秒）", World3DBubbleRules.DefaultFadeOut,
                new ConfigDescription("3D气泡淡出耗时。", new AcceptableValueRange<float>(0f, 1.5f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }),
                "World3DFadeOutSec", refreshWorld3DStyle);

            // 旧版写入 cfg 的默认值只迁移一次。自定义时长（包括 0）仍然可用。
            World3DShortFadesMigrated = Reg("Migration", "ShortWorld3DBubbleFades", false,
                new ConfigDescription("记录旧版气泡淡入淡出默认值是否已迁移。关闭后下次启动会重新检查，并仅替换与旧默认值相同的时长。",
                    null, new ConfigurationManagerAttributes { Browsable = false, IsDeveloperOnly = true }));
            if (!World3DShortFadesMigrated.Value)
            {
                if (World3DFadeInSec.Value == .15f) World3DFadeInSec.Value = World3DBubbleRules.DefaultFadeIn;
                if (World3DFadeOutSec.Value == .25f) World3DFadeOutSec.Value = World3DBubbleRules.DefaultFadeOut;
                World3DShortFadesMigrated.Value = true;
            }

            World3DMaxWidthPx = Reg(
                World3DAdvancedSection, "3D气泡 最大文本宽度（px）", 420f,
                new ConfigDescription("气泡文本区域的最大画布宽度；启用换行时会在该宽度内排版。",
                    new AcceptableValueRange<float>(120f, 1000f), new ConfigurationManagerAttributes { IsAdvanced = true }),
                "World3DMaxWidthPx", refreshWorld3DStyle);

            World3DPaddingX = Reg(
                World3DAdvancedSection, "3D气泡 水平内边距（px）", 14f,
                new ConfigDescription("文字左右两侧与气泡背景边缘的距离。",
                    new AcceptableValueRange<float>(0f, 80f), new ConfigurationManagerAttributes { IsAdvanced = true }),
                "World3DPaddingX", refreshWorld3DStyle);

            World3DPaddingY = Reg(
                World3DAdvancedSection, "3D气泡 垂直内边距（px）", 8f,
                new ConfigDescription("文字上下两侧与气泡背景边缘的距离。",
                    new AcceptableValueRange<float>(0f, 50f), new ConfigurationManagerAttributes { IsAdvanced = true }),
                "World3DPaddingY", refreshWorld3DStyle);

            World3DMaxDurationSec = Reg(
                World3DAdvancedSection, "3D气泡 最长显示时长（秒）", 20f,
                new ConfigDescription("限制单条3D气泡的最长生命周期，避免异常语音时长长期占用角色气泡。",
                    new AcceptableValueRange<float>(2f, 60f), new ConfigurationManagerAttributes { IsAdvanced = true }),
                "World3DMaxDurationSec", refreshWorld3DStyle);

            World3DSmoothingEnabled = Reg(
                World3DAdvancedSection, "3D气泡 启用跟随平滑", false,
                new ConfigDescription("平滑气泡跟随和面向相机的变化，降低骨骼抖动；关闭时保持原有即时跟随。",
                    null, new ConfigurationManagerAttributes { IsAdvanced = true }),
                "World3DSmoothingEnabled", refreshWorld3DStyle);

            World3DPositionSmoothSpeed = Reg(
                World3DAdvancedSection, "3D气泡 位置跟随速度", 16f,
                new ConfigDescription("启用跟随平滑后的位置响应速度；数值越大越紧跟角色。",
                    new AcceptableValueRange<float>(1f, 40f), new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "World3DPositionSmoothSpeed", refreshWorld3DStyle);

            World3DRotationSmoothSpeed = Reg(
                World3DAdvancedSection, "3D气泡 朝向跟随速度", 12f,
                new ConfigDescription("启用跟随平滑后的相机朝向响应速度；数值越大转向越快。",
                    new AcceptableValueRange<float>(1f, 40f), new ConfigurationManagerAttributes { IsAdvanced = true, Indent = 1 }),
                "World3DRotationSmoothSpeed", refreshWorld3DStyle);

            // ——  Color —— //
#if GAME_IL2CPP
            SubRole_Narrator = Reg(SubRoleColorSection, "旁白 角色颜色", new Color(.95f, .82f, .47f, 1f),
                new ConfigDescription("游戏原生字幕的旁白标签颜色。", null, new ConfigurationManagerAttributes { }), "SubRole_Narrator", refreshSubtitleStyle);
#endif
#if GAME_IL2CPP || GAME_4_1
            SubRole_NativeStory = Reg(SubRoleColorSection, "剧情与磁带角色 角色颜色", new Color(.53f, .84f, 1f, 1f),
                new ConfigDescription("游戏原生剧情与磁带里具名角色的标签颜色。", null, new ConfigurationManagerAttributes { }), "SubRole_NativeStory", refreshSubtitleStyle);
#endif
#if GAME_IL2CPP
            SubRole_NativeMerchant = Reg(SubRoleColorSection, "商人与剧情设备 角色颜色", new Color(.63f, .91f, .70f, 1f),
                new ConfigDescription("游戏原生商人与剧情设备的说话者标签颜色。", null, new ConfigurationManagerAttributes { }), "SubRole_NativeMerchant", refreshSubtitleStyle);
#endif
            SubRole_Player = Reg(SubRoleColorSection, "玩家 角色颜色", new Color(1f, 1f, 1f, 1f), new ConfigDescription("字幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "SubRole_Player");
            SubRole_Teammate = Reg(SubRoleColorSection, "队友 角色颜色", new Color(0.15f, 0.35f, 0.95f, 1f), new ConfigDescription("字幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "SubRole_Teammate");
            SubRole_PmcBear = Reg(SubRoleColorSection, "Bear 角色颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("字幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "SubRole_PmcBear");
            SubRole_PmcUsec = Reg(SubRoleColorSection, "Usec 角色颜色", new Color(1f, 1f, 0f, 1f), new ConfigDescription("字幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "SubRole_PmcUsec");
            SubRole_Scav = Reg(SubRoleColorSection, "Scav 角色颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("字幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "SubRole_Scav");
            SubRole_Raider = Reg(SubRoleColorSection, "Raider 角色颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("字幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "SubRole_Raider");
            SubRole_Rogue = Reg(SubRoleColorSection, "Rogue 角色颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("字幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "SubRole_Rogue");
            SubRole_Cultist = Reg(SubRoleColorSection, "邪教徒 角色颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("字幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "SubRole_Cultist");
            SubRole_BossFollower = Reg(SubRoleColorSection, "Boss小弟 角色颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("字幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "SubRole_BossFollower");
            SubRole_Zombie = Reg(SubRoleColorSection, "丧尸 角色颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("字幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "SubRole_Zombie");
            SubRole_Goons = Reg(SubRoleColorSection, "三狗 角色颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("字幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "SubRole_Goons");
            SubRole_Bosses = Reg(SubRoleColorSection, "Boss 角色颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("字幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "SubRole_Bosses");
            SubRole_LabAnnouncer = Reg(SubRoleColorSection, "实验室广播 角色颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("字幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "SubRole_LabAnnouncer");

#if GAME_IL2CPP
            SubRole_Player.SettingChanged += (_, __) => NativeNarration.InvalidateStyle();
            SubRole_LabAnnouncer.SettingChanged += (_, __) => NativeNarration.InvalidateStyle();
#endif
#if GAME_IL2CPP || GAME_4_1
            SubText_Narrator = Reg(SubRoleTextColorSection, "旁白 文本颜色", Color.white,
                new ConfigDescription("所有游戏原生字幕共用的正文颜色。", null, new ConfigurationManagerAttributes { }), "SubText_Narrator", refreshSubtitleStyle);
#endif
            SubText_Player = Reg(SubRoleTextColorSection, "玩家 文本颜色", new Color(1f, 1f, 1f, 1f), new ConfigDescription("字幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "SubText_Player");
            SubText_Teammate = Reg(SubRoleTextColorSection, "队友 文本颜色", new Color(0.15f, 0.35f, 0.95f, 1f), new ConfigDescription("字幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "SubText_Teammate");
            SubText_PmcBear = Reg(SubRoleTextColorSection, "Bear 文本颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("字幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "SubText_PmcBear");
            SubText_PmcUsec = Reg(SubRoleTextColorSection, "Usec 文本颜色", new Color(1f, 1f, 0f, 1f), new ConfigDescription("字幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "SubText_PmcUsec");
            SubText_Scav = Reg(SubRoleTextColorSection, "Scav 文本颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("字幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "SubText_Scav");
            SubText_Raider = Reg(SubRoleTextColorSection, "Raider 文本颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("字幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "SubText_Raider");
            SubText_Rogue = Reg(SubRoleTextColorSection, "Rogue 文本颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("字幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "SubText_Rogue");
            SubText_Cultist = Reg(SubRoleTextColorSection, "邪教徒 文本颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("字幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "SubText_Cultist");
            SubText_BossFollower = Reg(SubRoleTextColorSection, "Boss小弟 文本颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("字幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "SubText_BossFollower");
            SubText_Zombie = Reg(SubRoleTextColorSection, "丧尸 文本颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("字幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "SubText_Zombie");
            SubText_Goons = Reg(SubRoleTextColorSection, "三狗 文本颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("字幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "SubText_Goons");
            SubText_Bosses = Reg(SubRoleTextColorSection, "Boss 文本颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("字幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "SubText_Bosses");
            SubText_LabAnnouncer = Reg(SubRoleTextColorSection, "实验室广播 文本颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("字幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "SubText_LabAnnouncer");

            DmRole_Player = Reg(DmRoleColorSection, "玩家 角色颜色", new Color(1f, 1f, 1f, 1f), new ConfigDescription("弹幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "DmRole_Player");
            DmRole_Teammate = Reg(DmRoleColorSection, "队友 角色颜色", new Color(0.15f, 0.35f, 0.95f, 1f), new ConfigDescription("弹幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "DmRole_Teammate");
            DmRole_PmcBear = Reg(DmRoleColorSection, "Bear 角色颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("弹幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "DmRole_PmcBear");
            DmRole_PmcUsec = Reg(DmRoleColorSection, "Usec 角色颜色", new Color(1f, 1f, 0f, 1f), new ConfigDescription("弹幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "DmRole_PmcUsec");
            DmRole_Scav = Reg(DmRoleColorSection, "Scav 角色颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("弹幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "DmRole_Scav");
            DmRole_Raider = Reg(DmRoleColorSection, "Raider 角色颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("弹幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "DmRole_Raider");
            DmRole_Rogue = Reg(DmRoleColorSection, "Rogue 角色颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("弹幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "DmRole_Rogue");
            DmRole_Cultist = Reg(DmRoleColorSection, "邪教徒 角色颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("弹幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "DmRole_Cultist");
            DmRole_BossFollower = Reg(DmRoleColorSection, "Boss小弟 角色颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("弹幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "DmRole_BossFollower");
            DmRole_Zombie = Reg(DmRoleColorSection, "丧尸 角色颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("弹幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "DmRole_Zombie");
            DmRole_Goons = Reg(DmRoleColorSection, "三狗 角色颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("弹幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "DmRole_Goons");
            DmRole_Bosses = Reg(DmRoleColorSection, "Boss 角色颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("弹幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "DmRole_Bosses");
            DmRole_LabAnnouncer = Reg(DmRoleColorSection, "实验室广播 角色颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("弹幕-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "DmRole_LabAnnouncer");

            DmText_Player = Reg(DmRoleTextColorSection, "玩家 文本颜色", new Color(1f, 1f, 1f, 1f), new ConfigDescription("弹幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "DmText_Player");
            DmText_Teammate = Reg(DmRoleTextColorSection, "队友 文本颜色", new Color(0.15f, 0.35f, 0.95f, 1f), new ConfigDescription("弹幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "DmText_Teammate");
            DmText_PmcBear = Reg(DmRoleTextColorSection, "Bear 文本颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("弹幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "DmText_PmcBear");
            DmText_PmcUsec = Reg(DmRoleTextColorSection, "Usec 文本颜色", new Color(1f, 1f, 0f, 1f), new ConfigDescription("弹幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "DmText_PmcUsec");
            DmText_Scav = Reg(DmRoleTextColorSection, "Scav 文本颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("弹幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "DmText_Scav");
            DmText_Raider = Reg(DmRoleTextColorSection, "Raider 文本颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("弹幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "DmText_Raider");
            DmText_Rogue = Reg(DmRoleTextColorSection, "Rogue 文本颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("弹幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "DmText_Rogue");
            DmText_Cultist = Reg(DmRoleTextColorSection, "邪教徒 文本颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("弹幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "DmText_Cultist");
            DmText_BossFollower = Reg(DmRoleTextColorSection, "Boss小弟 文本颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("弹幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "DmText_BossFollower");
            DmText_Zombie = Reg(DmRoleTextColorSection, "丧尸 文本颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("弹幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "DmText_Zombie");
            DmText_Goons = Reg(DmRoleTextColorSection, "三狗 文本颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("弹幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "DmText_Goons");
            DmText_Bosses = Reg(DmRoleTextColorSection, "Boss 文本颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("弹幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "DmText_Bosses");
            DmText_LabAnnouncer = Reg(DmRoleTextColorSection, "实验室广播 文本颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("弹幕-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "DmText_LabAnnouncer");

            W3dRole_Player = Reg(W3dRoleColorSection, "玩家 角色颜色", new Color(1f, 1f, 1f, 1f), new ConfigDescription("3D气泡-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "W3dRole_Player");
            W3dRole_Teammate = Reg(W3dRoleColorSection, "队友 角色颜色", new Color(0.15f, 0.35f, 0.95f, 1f), new ConfigDescription("3D气泡-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "W3dRole_Teammate");
            W3dRole_PmcBear = Reg(W3dRoleColorSection, "Bear 角色颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("3D气泡-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "W3dRole_PmcBear");
            W3dRole_PmcUsec = Reg(W3dRoleColorSection, "Usec 角色颜色", new Color(1f, 1f, 0f, 1f), new ConfigDescription("3D气泡-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "W3dRole_PmcUsec");
            W3dRole_Scav = Reg(W3dRoleColorSection, "Scav 角色颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("3D气泡-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "W3dRole_Scav");
            W3dRole_Raider = Reg(W3dRoleColorSection, "Raider 角色颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("3D气泡-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "W3dRole_Raider");
            W3dRole_Rogue = Reg(W3dRoleColorSection, "Rogue 角色颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("3D气泡-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "W3dRole_Rogue");
            W3dRole_Cultist = Reg(W3dRoleColorSection, "邪教徒 角色颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("3D气泡-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "W3dRole_Cultist");
            W3dRole_BossFollower = Reg(W3dRoleColorSection, "Boss小弟 角色颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("3D气泡-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "W3dRole_BossFollower");
            W3dRole_Zombie = Reg(W3dRoleColorSection, "丧尸 角色颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("3D气泡-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "W3dRole_Zombie");
            W3dRole_Goons = Reg(W3dRoleColorSection, "三狗 角色颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("3D气泡-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "W3dRole_Goons");
            W3dRole_Bosses = Reg(W3dRoleColorSection, "Boss 角色颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("3D气泡-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "W3dRole_Bosses");
            W3dRole_LabAnnouncer = Reg(W3dRoleColorSection, "实验室广播 角色颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("3D气泡-说话角色的颜色", null, new ConfigurationManagerAttributes { }), "W3dRole_LabAnnouncer");

            W3dText_Player = Reg(W3dRoleTextColorSection, "玩家 文本颜色", new Color(1f, 1f, 1f, 1f), new ConfigDescription("3D气泡-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "W3dText_Player");
            W3dText_Teammate = Reg(W3dRoleTextColorSection, "队友 文本颜色", new Color(0.15f, 0.35f, 0.95f, 1f), new ConfigDescription("3D气泡-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "W3dText_Teammate");
            W3dText_PmcBear = Reg(W3dRoleTextColorSection, "Bear 文本颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("3D气泡-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "W3dText_PmcBear");
            W3dText_PmcUsec = Reg(W3dRoleTextColorSection, "Usec 文本颜色", new Color(1f, 1f, 0f, 1f), new ConfigDescription("3D气泡-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "W3dText_PmcUsec");
            W3dText_Scav = Reg(W3dRoleTextColorSection, "Scav 文本颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("3D气泡-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "W3dText_Scav");
            W3dText_Raider = Reg(W3dRoleTextColorSection, "Raider 文本颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("3D气泡-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "W3dText_Raider");
            W3dText_Rogue = Reg(W3dRoleTextColorSection, "Rogue 文本颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("3D气泡-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "W3dText_Rogue");
            W3dText_Cultist = Reg(W3dRoleTextColorSection, "邪教徒 文本颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("3D气泡-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "W3dText_Cultist");
            W3dText_BossFollower = Reg(W3dRoleTextColorSection, "Boss小弟 文本颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("3D气泡-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "W3dText_BossFollower");
            W3dText_Zombie = Reg(W3dRoleTextColorSection, "丧尸 文本颜色", new Color(1f, 0.45f, 0.007f, 1f), new ConfigDescription("3D气泡-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "W3dText_Zombie");
            W3dText_Goons = Reg(W3dRoleTextColorSection, "三狗 文本颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("3D气泡-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "W3dText_Goons");
            W3dText_Bosses = Reg(W3dRoleTextColorSection, "Boss 文本颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("3D气泡-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "W3dText_Bosses");
            W3dText_LabAnnouncer = Reg(W3dRoleTextColorSection, "实验室广播 文本颜色", new Color(1f, 0f, 0f, 1f), new ConfigDescription("3D气泡-说话角色的 台词文本 颜色", null, new ConfigurationManagerAttributes { }), "W3dText_LabAnnouncer");


            // —— 99) Debug —— //
            // 仅 Bind：调试项不进 折叠/预设快照/刷新 注册表
            entries.Add(EnableDebugTools = Config.Bind(
                DebugSection,
                "启动调试工具",
                false,
                new ConfigDescription(
                    "启用语音浏览与字幕诊断工具（仅开发、听写和问题排查）。关闭后不创建调试界面，不影响正式游戏。",
                    null,
                    new ConfigurationManagerAttributes
                    {
                        DispName = "启用开发者工具",
                        Category = "99.调试",
                        Description = "启用语音浏览与字幕诊断工具。",
            IsAdvanced = true
                    })));

            entries.Add(DebugPanelHotkey = Config.Bind(
                DebugSection,
                "短句调试面板 快捷键",
                new KeyboardShortcut(KeyCode.F8),
                new ConfigDescription(
                    "显示/隐藏 短句调试面板 的热键。",
                    null,
                    new ConfigurationManagerAttributes
                    {
                        DispName = "调试面板 热键",
                        Category = "99.调试",
                        Description = "显示/隐藏 短句调试面板 的热键。",
            IsAdvanced = true
                    })));

            HoldAltForCursor = Reg(
                DebugSection, "按住 Alt 呼出光标", false,
                new ConfigDescription("开启后，可在已打开的字幕界面中按住左或右 Alt 临时使用鼠标。观察战局时，松开 Alt 恢复游戏操作。",
                    null, new ConfigurationManagerAttributes { IsDeveloperOnly = true }));

            BotPlaybackOpacityPercent = Reg(
                DebugSection, "Bot 播放窗口不透明度（%）", 75,
                new ConfigDescription("设置 Bot 播放窗口的不透明度。窗口顶部按钮也能快速切换。",
                    new AcceptableValueRange<int>(30, 100), new ConfigurationManagerAttributes { IsDeveloperOnly = true }),
                null, DebugTools.DebugPhrasePanel.ApplyBotOpacity);

            entries.Add(VoiceDedupWindowSec = Config.Bind(
                DebugSection,
                "语音去重窗口（秒）",
                0.40f,
                new ConfigDescription(
                    "同一说话者在窗口内的同类语音事件（同触发类型/同网络索引）只显示一次；0 表示关闭去重。",
                    new AcceptableValueRange<float>(0f, 1.0f),
                    new ConfigurationManagerAttributes
                    {
                        DispName = "语音去重窗口（秒）",
                        Category = "99.调试",
                        Description = "0~1.0，默认 0.40。窗口内重复触发只显示一次。设为 0 可关闭。",
                        IsAdvanced = true,
                        IsDeveloperOnly = true
                    })));

            entries.Add(VoiceEventDebugLog = Config.Bind(
                DebugSection,
                "实时语音事件日志",
                false,
                new ConfigDescription(
                    "把实时语音事件的 VoiceKey、Trigger、NetId、角色与频道处理结果写入 BepInEx 日志。此开关与调试面板相互独立。",
                    null,
                    new ConfigurationManagerAttributes
                    {
                        DispName = "实时语音事件日志",
                        Category = "99.调试",
                        Description = "输出实时语音事件及字幕处理结果。",
                        IsAdvanced = true
                    })));

            entries.Add(DanmakuDebugVerbose = Config.Bind(
                DebugSection,
                "弹幕：详细调试日志",
                false,
                new ConfigDescription(
                    "输出弹幕队列、语音去重命中与输出管线的详细日志。日志量较大，仅建议临时开启。",
                    null,
                    new ConfigurationManagerAttributes
                    {
                        DispName = "输出管线详细日志",
                        Category = "99.调试",
                        Description = "输出弹幕、语音去重与投递管线的详细日志。",
            IsAdvanced = true
                    })));

            entries.Add(MapBroadcastDebug = Config.Bind(
                DebugSection,
                "地图广播：调试日志",
                false,
                new ConfigDescription(
                    "输出地图广播音频的捕获、序列匹配与拦截详情。日志量较大，仅建议临时开启。",
                    null,
                    new ConfigurationManagerAttributes
                    {
                        DispName = "地图广播：调试日志",
                        Category = "99.调试",
                        Description = "地图广播：调试日志（打印匹配与拦截详情）",
            IsAdvanced = true
                    })));

            // 保留旧 cfg 键，仅在新版 GUI 中虚拟归入“界面”板块；同时作用于设置窗口和台词过滤面板。
            SettingsWindowOpacity = Reg(
                DebugSection,
                "设置界面 不透明度",
                1.0f,
                new ConfigDescription(
                    "图形化设置界面与台词过滤面板的整体不透明度（0.2~1.0）。",
                    new AcceptableValueRange<float>(0.2f, 1.0f),
                    new ConfigurationManagerAttributes
                    {
                        DispName = "界面不透明度",
                        Category = "99.调试",
                        Description = "图形化设置界面与台词过滤面板的整体不透明度（0.2~1.0）。"
                    }),
                null, delegate
                {
                    SettingsUI.SettingsWindow.ApplyOpacity();
                    PhraseFilterPanel.ApplyOpacity();
                });

            // —— 最后：把 entries 赋回，并统一设置 Order —— //
            // （预设快照 / 变更刷新 已在上面的 Reg 统一注册中顺带完成）
            ConfigEntries = entries ?? new List<ConfigEntryBase>();
            EnsureConfigurationManagerAttributes(ConfigEntries);
            EnsureConfigurationManagerAttributes(DanmakuFontSize);
            RecalcOrder();
            ApplySlimConfigurationManagerVisibility();

            // 动作入口与一次性迁移状态不参与普通重置。
            // TextPresetName/三个字体资源包名是值条目（默认值有效），仍可重置。
            s_NonResettable.Clear();
            if (SettingsWindowButton != null) s_NonResettable.Add(SettingsWindowButton);
            s_NonResettable.Add(World3DShortFadesMigrated);

            // 加载界面语言文件（ locales/<语言>/UI.jsonc ）；缺失/损坏时所有显示回落到上面的中文原文
            I18n.Init(UiLanguage.Value);
            ApplySlimConfigurationManagerLocalization();
        }

        /// <summary>重置时跳过动作入口和一次性迁移状态。</summary>
        public static bool IsResettable(ConfigEntryBase entry)
        {
            return entry != null && !s_NonResettable.Contains(entry);
        }

        /// <summary>把单个条目恢复为默认值：BoxedValue 赋值即触发 SettingChanged，运行期刷新沿用既有链路。</summary>
        public static void ResetEntryToDefault(ConfigEntryBase entry)
        {
            if (entry == null) return;
            entry.BoxedValue = entry.DefaultValue;
        }
    }

}
