#if GAME_IL2CPP
using KeyboardShortcut = BepInEx.Unity.IL2CPP.Configuration.KeyboardShortcut;
#endif
using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Subtitle.Config;
using Subtitle.Utils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Subtitle.SettingsUI
{
    /// <summary>
    /// 按 ConfigEntry 的 SettingType 自动生成对应控件。
    /// 所有控件只读写 entry.Value（BoxedValue），SettingChanged → 运行期刷新走现有链路。
    /// </summary>
    // partial：*FontFamilyCsv 字体列表编辑器在 SettingControlFactory.FontListEditor.cs
    internal static partial class SettingControlFactory
    {
        private static readonly Color RowBg = new Color(1f, 1f, 1f, 0.02f);
        private static readonly Color BtnNormal = new Color(0.25f, 0.25f, 0.25f, 1f);
        private static readonly Color BtnOn = new Color(0.20f, 0.45f, 0.20f, 1f);
        private static readonly Color SliderBg = new Color(0.30f, 0.30f, 0.30f, 1f);
        private static readonly Color SliderHandle = new Color(0.60f, 0.60f, 0.60f, 1f);
        private static readonly Color InputBg = new Color(0.16f, 0.16f, 0.16f, 1f);
        private static readonly Color HintGray = new Color(0.65f, 0.65f, 0.65f, 1f);

        // 键名里冗余的频道前缀，显示时剥掉（仅外观，不改实际 Key）
        private static readonly string[] s_ChannelPrefixes = { "字幕 ", "弹幕 ", "3D气泡 ", "主播模式 " };

        // 各 section 名与 Setting.cs 中 private const 保持一致（字面量副本）
        private const string DebugSectionName = "99. 测试";

        // ---------- 过滤 ----------

        internal static bool ShouldSkip(ConfigEntryBase entry)
        {
            if (entry == null || entry.Definition == null) return true;
            // 图形化设置入口仍是 F12 的 IMGUI 按钮，不在设置窗口内重复生成。
            // 注意："99. 测试" 调试区不再整体跳过，作为普通分类进 GUI（显示名见 SettingsWindow.FormatSectionName）。
            var attrs = GetCmAttributes(entry);
            if (attrs != null && attrs.CustomDrawer != null) return true;
            // 以下值由 BuildSpecialRows 的专用行渲染，普通列表里不再生成泛型字符串控件。
            if (ReferenceEquals(entry, Settings.UiLanguage) ||
                ReferenceEquals(entry, Settings.TextPresetName) ||
                ReferenceEquals(entry, Settings.SubtitleFontBundleName) ||
                ReferenceEquals(entry, Settings.DanmakuFontBundleName) ||
                ReferenceEquals(entry, Settings.World3DFontBundleName) ||
                ReferenceEquals(entry, Settings.World3DPreferSdfText) || IsFontFamilyCsvEntry(entry)) return true;
            // Preserve old cfg/preset keys. TMP underlay inherits the text alpha,
            // and Lab broadcasts have no actor anchor for a 3D bubble.
            if (ReferenceEquals(entry, Settings.SubtitleShadowUseGraphicAlpha) ||
                ReferenceEquals(entry, Settings.DanmakuShadowUseGraphicAlpha) ||
                ReferenceEquals(entry, Settings.World3DShadowUseGraphicAlpha) ||
                ReferenceEquals(entry, Settings.W3dRole_LabAnnouncer) ||
                ReferenceEquals(entry, Settings.W3dText_LabAnnouncer)) return true;
            return false;
        }

        internal static string GetDisplaySection(ConfigEntryBase entry)
        {
            // 继续使用旧配置键，界面内按用途显示。
            if (ReferenceEquals(entry, Settings.SettingsWindowOpacity)) return Settings.InterfaceSection;
            if (ReferenceEquals(entry, Settings.VoiceDedupWindowSec)) return Settings.CompatibilitySection;
#if GAME_4_1 && !GAME_IL2CPP
            if (ReferenceEquals(entry, Settings.ReplaceNativeSubtitles) ||
                ReferenceEquals(entry, Settings.SubRole_NativeStory) ||
                ReferenceEquals(entry, Settings.SubText_Narrator)) return Settings.ModIntegrationSection;
#endif
            if (ReferenceEquals(entry, Settings.World3DShortFadesMigrated)) return Settings.DebugSection;
            if (IsVoiceRangeEntry(entry) || entry.SettingType == typeof(BilingualMode) ||
                ReferenceEquals(entry, Settings.CombatSubtitleEnabled) ||
                ReferenceEquals(entry, Settings.CombatSubtitleOnFire) ||
                entry.Definition.Key.StartsWith("瞄准简化 ", StringComparison.Ordinal))
                return Settings.GeneralSection;
            return entry.Definition.Section;
        }

        private static bool IsVoiceRangeEntry(ConfigEntryBase entry)
        {
            return ReferenceEquals(entry, Settings.SubtitleMaxDistanceMeters) ||
                   ReferenceEquals(entry, Settings.DanmakuMaxDistanceMeters) ||
                   ReferenceEquals(entry, Settings.World3DMinDistanceMeters) ||
                   ReferenceEquals(entry, Settings.World3DMaxDistanceMeters) ||
                   ReferenceEquals(entry, Settings.SubtitleIgnoreDynamicHearing) ||
                   ReferenceEquals(entry, Settings.DanmakuIgnoreDynamicHearing) ||
                   ReferenceEquals(entry, Settings.World3DIgnoreDynamicHearing);
        }

        internal enum SettingTier
        {
            Basic,
            Advanced,
            Developer
        }

        internal static SettingTier GetSettingTier(ConfigEntryBase entry)
        {
            if (s_LayoutAppearance != null && ReferenceEquals(s_LayoutAppearance.Option.Entry, entry))
                return (SettingTier)s_LayoutAppearance.Tier;
            var attributes = GetCmAttributes(entry);
            string section = GetDisplaySection(entry);
            if (attributes?.IsDeveloperOnly == true || section == DebugSectionName)
                return SettingTier.Developer;
            if (attributes?.IsAdvanced == true ||
                section.EndsWith(" - 进阶", StringComparison.Ordinal) ||
                section.EndsWith(" - 角色颜色", StringComparison.Ordinal) ||
                section.EndsWith(" - 角色文本颜色", StringComparison.Ordinal))
                return SettingTier.Advanced;
            return SettingTier.Basic;
        }

        internal static ConfigurationManagerAttributes GetCmAttributes(ConfigEntryBase entry)
        {
            var tags = entry != null && entry.Description != null ? entry.Description.Tags : null;
            if (tags == null) return null;
            for (int i = 0; i < tags.Length; i++)
            {
                var attrs = tags[i] as ConfigurationManagerAttributes;
                if (attrs != null) return attrs;
            }
            return null;
        }

        internal static string FormatEntryLabel(string key)
        {
            if (string.IsNullOrEmpty(key)) return key;
            for (int i = 0; i < s_ChannelPrefixes.Length; i++)
            {
                var p = s_ChannelPrefixes[i];
                if (key.StartsWith(p, StringComparison.Ordinal) && key.Length > p.Length)
                    return key.Substring(p.Length);
            }
            return key;
        }

        // 子选项缩进：Config 侧在 ConfigurationManagerAttributes.Indent 标记从属级别（0=普通项），
        // 这里按级别给整行/整块左侧加布局留白（不动标签文本 —— 标签在 I18n 等处也按原文查找）
        private const int IndentPxPerLevel = 24;

        private static int GetIndentLevel(ConfigEntryBase entry)
        {
            if (s_LayoutAppearance != null && ReferenceEquals(s_LayoutAppearance.Option.Entry, entry)) return 0;
            var attrs = GetCmAttributes(entry);
            return attrs != null && attrs.Indent > 0 ? attrs.Indent : 0;
        }

        // ---------- 入口 ----------

        // requestRebuild：仅“子选项组的父开关”行传入 —— 父 bool 被切换/重置后子项组要刷新置灰状态，
        // 由调用方（SettingsWindow）重建中栏；普通行保持 null，行为不变
        internal static void Build(ConfigEntryBase entry, RectTransform parent, Action<string> setHint, Action requestRebuild = null)
        {
            // 显示名/悬停说明走 I18n；语言表缺失时回落到 剥频道前缀的键 / ConfigDescription 原文
            string key = GetEntryTextKey(entry);
            string label = s_LayoutAppearance?.Name ?? I18n.SettingName(key, FormatEntryLabel(key));
            string tooltip = I18n.SettingDesc(key, entry.Description != null ? entry.Description.Description : null);
            var type = entry.SettingType;
            if (type == typeof(BilingualMode))
                tooltip += "\n" + I18n.Text("Bilingual.CoverageHint", "角色原声台词资源暂未补齐，随包目前仅部分英语角色支持双语。");

            if (type == typeof(bool))
            {
                BuildBool(entry, parent, label, tooltip, setHint, requestRebuild);
            }
            else if (type == typeof(Color))
            {
                BuildColor(entry, parent, label, tooltip, setHint);
            }
            else if (type.IsEnum)
            {
                BuildEnumCycle(entry, parent, label, tooltip, setHint);
            }
            else if (type == typeof(KeyboardShortcut))
            {
                BuildShortcut(entry, parent, label, tooltip, setHint);
            }
            else if (type == typeof(string))
            {
                if (Settings.IsChannelFontEntry(entry))
                    BuildFontBundleRow(parent, (ConfigEntry<string>)entry, label, setHint);
                else
                {
                    var list = GetAcceptableList(entry);
                    if (list != null) BuildListCycle(entry, parent, label, tooltip, setHint, list);
                    else BuildStringInput(entry, parent, label, tooltip, setHint);
                }
            }
            else if (type == typeof(int) || type == typeof(float))
            {
                var list = GetAcceptableList(entry);
                if (list != null) BuildListCycle(entry, parent, label, tooltip, setHint, list);
                else BuildNumber(entry, parent, label, tooltip, setHint);
            }
            else
            {
                BuildUnsupported(entry, parent, label, tooltip, setHint);
            }
        }

        private static string GetEntryTextKey(ConfigEntryBase entry)
        {
            string key = entry.Definition.Key;
#if GAME_4_1 && !GAME_IL2CPP
            if (ReferenceEquals(entry, Settings.ReplaceNativeSubtitles)) key = "VisitAPI 接管游戏原生字幕";
            if (ReferenceEquals(entry, Settings.SubText_Narrator)) key = "兼容字幕 文本颜色";
            if (ReferenceEquals(entry, Settings.SubRole_NativeStory)) key = "兼容字幕 角色名颜色";
#endif
            return key;
        }

        // ---------- 子选项组（Indent 折叠） ----------

        // 记录本次游戏会话中展开的组。相同角色名在不同颜色页各用独立状态。
        private static readonly HashSet<string> s_ExpandedGroups = new HashSet<string>(StringComparer.Ordinal);

        private static string GetCollapseKey(ConfigEntryBase entry) => entry.Definition.ToString();

        internal static void BuildCategoryEntries(string section, IList<ConfigEntryBase> entries, RectTransform parent,
            Action<string> setHint, Action requestRebuild)
        {
#if GAME_4_1 && !GAME_IL2CPP
            var visitApiSwitch = Settings.ReplaceNativeSubtitles;
            if (section == Settings.ModIntegrationSection && entries.Contains(visitApiSwitch))
            {
                var visitApiEntries = new List<ConfigEntryBase>();
                var otherEntries = new List<ConfigEntryBase>();
                foreach (var entry in entries)
                {
                    if (ReferenceEquals(entry, visitApiSwitch)) continue;
                    if (IsVisitApiOption(entry)) visitApiEntries.Add(entry);
                    else otherEntries.Add(entry);
                }

                Build(visitApiSwitch, parent, setHint, requestRebuild);
                var header = parent.GetChild(parent.childCount - 1);
                var rows = UiWidgets.CreateNestedRows(parent, "VisitApiOptions", 14);
                BuildGrouped(visitApiEntries, rows, setHint, requestRebuild);
                var group = new List<GameObject> { rows.gameObject };
                ApplyGroupGrayState(group, IsGroupOn(visitApiSwitch));
                AddGroupCollapseButton(header, GetCollapseKey(visitApiSwitch), group);
                entries = otherEntries;
            }
#endif
            BuildGrouped(entries, parent, setHint, requestRebuild);
        }

#if GAME_4_1 && !GAME_IL2CPP
        private static bool IsVisitApiOption(ConfigEntryBase entry) =>
            ReferenceEquals(entry, Settings.SubText_Narrator) ||
            ReferenceEquals(entry, Settings.SubRole_NativeStory) ||
            ReferenceEquals(entry, Settings.IntegrationChineseFont) ||
            ReferenceEquals(entry, Settings.IntegrationWesternFont) ||
            ReferenceEquals(entry, Settings.IntegrationFontSize) ||
            ReferenceEquals(entry, Settings.IntegrationBackground) ||
            ReferenceEquals(entry, Settings.IntegrationBackgroundColor) ||
            ReferenceEquals(entry, Settings.IntegrationPaddingX) ||
            ReferenceEquals(entry, Settings.IntegrationPaddingY) ||
            ReferenceEquals(entry, Settings.IntegrationOffsetX) ||
            ReferenceEquals(entry, Settings.IntegrationOffsetY) ||
            ReferenceEquals(entry, Settings.IntegrationTypewriter) ||
            ReferenceEquals(entry, Settings.IntegrationCharactersPerSecond);
#endif

        // 按显示顺序构建整个分类的普通条目，并把连续的 Indent>=1 条目归到最近一个 bool 开关父项下：
        // - 子项始终构建（默认收起），父行最左侧始终带 ▼/▶ 折叠按钮；
        // - 父开关为 false：子项整组置灰不可编辑（CanvasGroup 半透明 + 禁交互），开启后恢复正常；
        // - 孤儿（缩进条目上方最近的非缩进项不是 bool 开关，如 4.1 进阶的“朝向更新间隔”——
        //   它真正的父项“朝向玩家”在 4.0 分类）：不建组、不置灰，按原样缩进渲染。
        // requestRebuild：父开关被切换/重置后由 SettingsWindow 重建中栏（保留滚动位置），
        // 子项置灰状态在重建构建时按父开关当前值统一应用，无需额外的实时联动。
        private static Dictionary<int, List<int>> FindSettingGroups(IList<ConfigEntryBase> entries)
        {
            // 第一遍：识别分组。父项必须是 bool 开关 —— 当前配置里所有合法父项都是启用类开关；
            // 非 bool 的非缩进项（数值/枚举等）不构成父项，其后的缩进条目按孤儿处理
            var childrenOf = new Dictionary<int, List<int>>();
            int lastHead = -1;  // 最近一个 Indent==0 条目下标
            int openGroup = -1; // 当前已开组的父项下标（-1 = 不在组内）
            for (int i = 0; i < entries.Count; i++)
            {
                if (IsVoiceRangeEntry(entries[i])) continue;
                if (GetIndentLevel(entries[i]) <= 0)
                {
                    lastHead = i;
                    openGroup = -1;
                    continue;
                }
                if (openGroup >= 0)
                {
                    childrenOf[openGroup].Add(i); // 组已开：后续缩进条目延续本组
                    continue;
                }
                if (lastHead >= 0 && entries[lastHead].SettingType == typeof(bool))
                {
                    var list = new List<int> { i };
                    childrenOf.Add(lastHead, list);
                    openGroup = lastHead;
                }
                // 否则：孤儿，不建组
            }

            return childrenOf;
        }

        private static void BuildGrouped(IList<ConfigEntryBase> entries, RectTransform parent,
            Action<string> setHint, Action requestRebuild)
        {
            if (entries == null || parent == null) return;
            var childrenOf = FindSettingGroups(entries);
            bool addedBilingualGroup = false;

            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (IsVoiceRangeEntry(entry)) continue;
                if (IsAiRoleVisibilityOption(entry))
                {
                    var catalog = new Dictionary<string, LayoutOption>(StringComparer.Ordinal);
                    var group = AddAiRoleVisibilityGroup(entries, ref i, catalog);
                    BuildLayoutRows(new List<LayoutRow> { group }, catalog, parent,
                        advanced: false, developer: false, hint: setHint, rebuild: requestRebuild);
                    continue;
                }
                if (entry.SettingType == typeof(BilingualMode))
                {
                    if (!addedBilingualGroup)
                    {
                        var catalog = new Dictionary<string, LayoutOption>(StringComparer.Ordinal);
                        var group = AddBilingualGroup(entries, catalog);
                        BuildLayoutRows(new List<LayoutRow> { group }, catalog, parent,
                            advanced: false, developer: false, hint: setHint, rebuild: requestRebuild);
                        addedBilingualGroup = true;
                    }
                    continue;
                }
                bool dynamicHearing = ReferenceEquals(entry, Settings.DynamicHearingRangeEnabled);
                List<int> kids;
                if (!childrenOf.TryGetValue(i, out kids))
                {
                    Build(entry, parent, setHint, dynamicHearing ? requestRebuild : null);
                    if (dynamicHearing) BuildVoiceRangeGroup(parent, setHint, requestRebuild);
                    continue;
                }

                var head = entries[i];
                string key = GetCollapseKey(head);

                // 父行：bool 开关，切换/重置后需整栏重建以刷新子项组的置灰状态
                Build(head, parent, setHint, requestRebuild);
                var headRow = parent.GetChild(parent.childCount - 1);

                // 子行：始终构建；先按父开关当前值置灰/恢复，再按折叠状态 SetActive 显隐
                // （两条轴互不干扰：折叠只动 active，置灰挂在 CanvasGroup 上，重建后两者都按最新状态应用）
                var childRows = new List<GameObject>(kids.Count);
                for (int k = 0; k < kids.Count; k++)
                {
                    int before = parent.childCount;
                    Build(entries[kids[k]], parent, setHint);
                    for (int c = before; c < parent.childCount; c++)
                        childRows.Add(parent.GetChild(c).gameObject);
                }
                i = kids[kids.Count - 1];

                ApplyGroupGrayState(childRows, IsGroupOn(head));
                AddGroupCollapseButton(headRow, key, childRows);
                if (dynamicHearing) BuildVoiceRangeGroup(parent, setHint, requestRebuild);
            }
        }

        // 父项“功能是否开启”：bool 开关取当前值；万一出现非 bool 父项，视为常开（不置灰）
        private static bool IsGroupOn(ConfigEntryBase head)
        {
            var v = head.BoxedValue;
            return !(v is bool) || (bool)v;
        }

        // 父开关关闭时子项整组置灰：半透明 + 不可交互 + 不接收射线（悬停提示也随之失效，属预期：
        // 功能已关闭，子项不可改也不需要说明）；父开关开启后完全恢复。
        // 折叠按钮在父行上，不在 childRows 里，永远不会被置灰。
        private const float GroupDisabledAlpha = 0.4f;

        private static void ApplyGroupGrayState(List<GameObject> childRows, bool groupOn)
        {
            for (int c = 0; c < childRows.Count; c++)
            {
                var go = childRows[c];
                if (go == null) continue;
                var cg = go.GetComponent<CanvasGroup>();
                if (cg == null) cg = go.AddComponent<CanvasGroup>();
                cg.alpha = groupOn ? 1f : GroupDisabledAlpha;
                cg.interactable = groupOn;
                cg.blocksRaycasts = groupOn;
            }
        }

        private static void AddGroupCollapseButton(Transform headRow, string key, List<GameObject> childRows,
            Action<bool> onExpanded = null)
        {
            var btn = CreateLayoutButton(headRow as RectTransform, "GroupFold", "", 22f);
            btn.transform.SetSiblingIndex(0);
            var img = btn.GetComponent<Image>();
            if (img != null) img.color = new Color(0.18f, 0.18f, 0.18f, 1f);
            var txt = btn.GetComponentInChildren<Text>(true);
            if (txt != null) txt.fontSize = 11;

            void SetExpanded(bool expanded)
            {
                for (int i = 0; i < childRows.Count; i++)
                    if (childRows[i] != null) childRows[i].SetActive(expanded);
                if (txt != null) txt.text = expanded ? "▼" : "▶";
                onExpanded?.Invoke(expanded);
            }

            SetExpanded(s_ExpandedGroups.Contains(key));
            btn.onClick.AddManagedListener(delegate
            {
                bool expanded = s_ExpandedGroups.Add(key);
                if (!expanded) s_ExpandedGroups.Remove(key);
                SetExpanded(expanded);
                if (headRow is RectTransform rect) LayoutRebuilder.MarkLayoutForRebuild(rect);
            });
        }

        private static void BuildVoiceRangeGroup(RectTransform parent, Action<string> setHint, Action requestRebuild)
        {
            const string groupKey = "VoiceRange.Group";
            bool useDynamic = Settings.DynamicHearingRangeEnabled?.Value == true;
            var head = CreateRow(parent, I18n.Text("VoiceRange.Group", "最大语音接收距离"),
                I18n.Text("VoiceRange.GroupHint", "分别设置字幕、弹幕和 3D 气泡的接收距离。"), 30f, setHint, out _);
            int firstRow = parent.childCount;
            BuildVoiceRangeChannel(parent, I18n.Text("PhraseFilter.Channel.Subtitle", "字幕"),
                Settings.SubtitleIgnoreDynamicHearing, Settings.SubtitleMaxDistanceMeters, useDynamic, setHint, requestRebuild);
            BuildVoiceRangeChannel(parent, I18n.Text("PhraseFilter.Channel.Danmaku", "弹幕"),
                Settings.DanmakuIgnoreDynamicHearing, Settings.DanmakuMaxDistanceMeters, useDynamic, setHint, requestRebuild);
            BuildVoiceRangeChannel(parent, I18n.Text("PhraseFilter.Channel.World3D", "3D气泡"),
                Settings.World3DIgnoreDynamicHearing, Settings.World3DMaxDistanceMeters, useDynamic, setHint, requestRebuild);

            var childRows = new List<GameObject>(parent.childCount - firstRow);
            for (int i = firstRow; i < parent.childCount; i++)
                childRows.Add(parent.GetChild(i).gameObject);
            AddGroupCollapseButton(head, groupKey, childRows);
        }

        private static void BuildVoiceRangeChannel(RectTransform parent, string channel, ConfigEntry<bool> ignoreDynamic,
            ConfigEntry<float> fixedDistance, bool useDynamic, Action<string> setHint, Action requestRebuild)
        {
            bool worldBubbles = ReferenceEquals(fixedDistance, Settings.World3DMaxDistanceMeters);
            if (useDynamic)
            {
                BuildBool(ignoreDynamic, parent,
                    I18n.Format("VoiceRange.ChannelOverride", "{0} · 无视动态听力限制", channel),
                    I18n.Text("VoiceRange.OverrideHint", "该频道始终使用自己的固定距离。关闭后跟随动态听力。"),
                    setHint, requestRebuild);
                if (!ignoreDynamic.Value)
                {
                    if (worldBubbles) BuildWorld3DRange(parent, false, setHint, 2);
                    return;
                }
            }
            if (worldBubbles)
            {
                BuildWorld3DRange(parent, true, setHint, useDynamic ? 2 : 1);
                return;
            }

            string label = useDynamic
                ? I18n.Text("VoiceRange.FixedDistance", "固定距离（米）")
                : I18n.Format("VoiceRange.ChannelDistance", "{0} · 固定距离（米）", channel);
            string tooltip = I18n.SettingDesc(fixedDistance.Definition.Key, fixedDistance.Description.Description);
            BuildNumber(fixedDistance, parent, label, tooltip, setHint, useDynamic ? 2 : 1);
        }

        private static void BuildWorld3DRange(RectTransform parent, bool fixedMaximum, Action<string> setHint, int indent)
        {
            var minimum = Settings.World3DMinDistanceMeters;
            var maximum = Settings.World3DMaxDistanceMeters;
            var outerRange = (AcceptableValueRange<float>)maximum.Description.AcceptableValues;
            float rangeEnd = outerRange.MaxValue;

            string label = fixedMaximum
                ? I18n.Text("VoiceRange.BubbleRange", "3D气泡 · 显示范围（米）")
                : I18n.Text("VoiceRange.BubbleNear", "3D气泡 · 近距离隐藏（米）");
            string hint = fixedMaximum
                ? I18n.Text("VoiceRange.BubbleRangeHint", "两个手柄分别控制最近与最远距离。最近距离为 0 时不隐藏近处气泡。")
                : I18n.Text("VoiceRange.BubbleNearHint", "远端跟随动态听力。近端为 0 时不限制；当听力上限低于近端时不显示气泡。");
            CreateRow(parent, label, hint, 30f, setHint, out var area, indent);

            var control = UiWidgets.CreateRect(area, "BubbleRangeSlider", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var layout = control.gameObject.AddComponent<LayoutElement>();
            layout.minWidth = 68f;
            layout.flexibleWidth = 1f;
            layout.preferredHeight = 24f;
            control.gameObject.AddComponent<Image>().color = new Color(1f, 1f, 1f, .01f);

            var track = UiWidgets.CreateRect(control, "Track", Vector2.zero, Vector2.one,
                new Vector2(7f, 0f), new Vector2(-7f, 0f));
            var background = UiWidgets.CreateRect(track, "Background", new Vector2(0f, .5f), new Vector2(1f, .5f),
                new Vector2(0f, -3f), new Vector2(0f, 3f)).gameObject.AddComponent<Image>();
            background.color = SliderBg;
            background.raycastTarget = false;

            var fill = UiWidgets.CreateRect(track, "Range", new Vector2(0f, .5f), new Vector2(1f, .5f),
                new Vector2(0f, -2f), new Vector2(0f, 2f));
            var fillImage = fill.gameObject.AddComponent<Image>();
            fillImage.color = new Color(.31f, .63f, .60f, 1f);
            fillImage.raycastTarget = false;
            fillImage.enabled = fixedMaximum;

            RectTransform CreateThumb(string name, Color color)
            {
                var thumb = UiWidgets.CreateRect(track, name, Vector2.zero, Vector2.zero,
                    new Vector2(-6f, -6f), new Vector2(6f, 6f));
                var image = thumb.gameObject.AddComponent<Image>();
                image.color = color;
                image.raycastTarget = false;
                return thumb;
            }

            var nearThumb = CreateThumb("Near", new Color(.51f, .83f, .79f, 1f));
            var farThumb = fixedMaximum ? CreateThumb("Far", SliderHandle) : null;
            var valueLabel = AddAreaText(area, fixedMaximum ? 99f : 54f);

            void Refresh()
            {
                float near = World3DBubbleRules.ClampNearDistance(minimum.Value, maximum.Value);
                float n = near / rangeEnd;
                float f = maximum.Value / rangeEnd;
                nearThumb.anchorMin = nearThumb.anchorMax = new Vector2(n, fixedMaximum ? .3f : .5f);
                if (farThumb != null) farThumb.anchorMin = farThumb.anchorMax = new Vector2(f, .7f);
                fill.anchorMin = new Vector2(n, .5f);
                fill.anchorMax = new Vector2(f, .5f);
                valueLabel.text = fixedMaximum
                    ? I18n.Format("VoiceRange.BubbleRangeValues", "{0:0.#}–{1:0.#} 米", near, maximum.Value)
                    : I18n.Format("VoiceRange.BubbleNearValue", "{0:0.#} 米", near);
            }

            bool dragFar = false;
            void MoveThumb(BaseEventData data, bool selectThumb)
            {
#if GAME_IL2CPP
                var pointer = data?.TryCast<PointerEventData>();
#else
                var pointer = data as PointerEventData;
#endif
                if (pointer == null || pointer.button != PointerEventData.InputButton.Left ||
                    !RectTransformUtility.ScreenPointToLocalPointInRectangle(track, pointer.position,
                        pointer.pressEventCamera, out var point)) return;

                Rect bounds = track.rect;
                if (bounds.width <= 0f) return;
                float normalized = Mathf.InverseLerp(bounds.xMin, bounds.xMax, point.x);
                float meters = Mathf.Round(normalized * rangeEnd);
                if (selectThumb && fixedMaximum)
                {
                    float pixelNear = Mathf.Abs(normalized - minimum.Value / rangeEnd) * bounds.width;
                    float pixelFar = Mathf.Abs(normalized - maximum.Value / rangeEnd) * bounds.width;
                    dragFar = pixelNear < 8f && pixelFar < 8f ? point.y >= bounds.center.y : pixelFar < pixelNear;
                }

                if (dragFar)
                    maximum.Value = Mathf.Clamp(meters, Mathf.Max(outerRange.MinValue, minimum.Value), rangeEnd);
                else
                    minimum.Value = Mathf.Clamp(meters, 0f, maximum.Value);
                Refresh();
            }

            var trigger = control.gameObject.AddComponent<EventTrigger>();
            var down = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
            down.callback.AddManagedListener((BaseEventData data) => MoveThumb(data, true));
            trigger.triggers.Add(down);
            var drag = new EventTrigger.Entry { eventID = EventTriggerType.Drag };
            drag.callback.AddManagedListener((BaseEventData data) => MoveThumb(data, false));
            trigger.triggers.Add(drag);

            var reset = CreateLayoutButton(area, "Reset", I18n.Text("Reset.Option", "重置"), 40f);
            reset.onClick.AddManagedListener(delegate
            {
                Settings.ResetEntryToDefault(minimum);
                if (fixedMaximum) Settings.ResetEntryToDefault(maximum);
                Refresh();
            });
            Refresh();
        }

        // ---------- 特殊行（原 F12 CustomDrawer 功能的 GUI 等价物） ----------

        // 构建指定分类顶部的特殊行（在自动生成的控件之前）。
        // requestRebuild：应用预设后大量 entry 被批量改写，由调用方（SettingsWindow）重建中栏刷新所有控件。
        internal static void BuildSpecialRows(string section, bool showAdvanced, RectTransform parent,
            Action<string> setHint, Action requestRebuild)
        {
            foreach (var option in GetSpecialLayoutOptions(section))
                if (option.DefaultTier != LayoutTier.Advanced || showAdvanced)
                    option.Render(parent, setHint, requestRebuild);
        }

        // 单按钮操作行（台词面板 / 测试按钮）
        private static void BuildActionRow(RectTransform parent, string label, string buttonText, string tooltip,
            Action<string> setHint, Action onClick, SettingTier tier)
        {
            RectTransform area;
            CreateRow(parent, label, tooltip, 30f, setHint, out area, tier: tier);
            var btn = CreateLayoutButton(area, "Action", buttonText, 120f);
            if (onClick != null) btn.onClick.AddManagedListener(delegate { onClick(); });
        }

        // 语言的本地名称（native name，非翻译文本，故写死在代码里）：已知代码映射，未知目录显示原始目录名
        internal static string LanguageDisplayName(string code)
        {
            switch (code)
            {
                case "ch": return "简体中文";
                case "en": return "English";
                case "ru": return "Русский";
                case "ja": return "日本語";
                case "ko": return "한국어";
                case "de": return "Deutsch";
                case "fr": return "Français";
                case "es": return "Español";
                case "it": return "Italiano";
                default: return code;
            }
        }

        // 语言选择行：所有语言以按钮并排显示，每行最多两个；语言增加时自动向下换行。
        // 每次构建时实时扫描 locales 根目录（ScanLanguages 保证默认语言置顶），
        // 新增 locales/xx/ 目录后下次打开窗口即出现在可选项里。
        // 切换写 UiLanguage.Value → SettingChanged 钩子（I18n.Reload + SettingsWindow.RebuildAll）整体重建界面。
        private static void BuildLanguageRow(RectTransform parent, Action<string> setHint)
        {
            var entry = Settings.UiLanguage;
            if (entry == null) return;

            // 一行两个按钮，在最窄的允许窗口宽度下仍能完整显示；更多语言自动增加行高。
            var langs = new List<string>(I18n.ScanLanguages());
            const int buttonsPerRow = 2;
            int buttonRows = Math.Max(1, (langs.Count + buttonsPerRow - 1) / buttonsPerRow);
            float rowHeight = 4f + buttonRows * 24f + (buttonRows - 1) * 4f;

            RectTransform area;
            CreateRow(parent, I18n.SettingName(entry.Definition.Key, "语言"),
                I18n.SettingDesc(entry.Definition.Key, entry.Description != null ? entry.Description.Description : null),
                rowHeight, setHint, out area);

            var stackGo = new GameObject("LanguageButtons");
            stackGo.transform.SetParent(area, false);
            var stackRt = stackGo.AddComponent<RectTransform>();
            var stackLe = stackGo.AddComponent<LayoutElement>();
            stackLe.flexibleWidth = 1f;
            stackLe.preferredHeight = rowHeight - 4f;
            var stack = stackGo.AddComponent<VerticalLayoutGroup>();
            stack.childControlWidth = true;
            stack.childControlHeight = true;
            stack.childForceExpandWidth = true;
            stack.childForceExpandHeight = false;
            stack.spacing = 4f;

            for (int rowIndex = 0; rowIndex < buttonRows; rowIndex++)
            {
                var buttonRow = CreateInnerRow(stackRt, 24f);
                int first = rowIndex * buttonsPerRow;
                for (int column = 0; column < buttonsPerRow; column++)
                {
                    int languageIndex = first + column;
                    if (languageIndex >= langs.Count)
                    {
                        // 奇数个语言时保留半行空位，使最后一个按钮仍与上方按钮等宽。
                        var spacerGo = new GameObject("Spacer");
                        spacerGo.transform.SetParent(buttonRow, false);
                        spacerGo.AddComponent<RectTransform>();
                        spacerGo.AddComponent<LayoutElement>().flexibleWidth = 1f;
                        continue;
                    }

                    string languageCode = langs[languageIndex];
                    var button = CreateLayoutButton(buttonRow, "Language_" + languageCode,
                        LanguageDisplayName(languageCode), 0f);
                    bool selected = string.Equals(entry.Value, languageCode, StringComparison.OrdinalIgnoreCase) ||
                        (string.IsNullOrEmpty(entry.Value) && string.Equals(languageCode, I18n.DefaultLanguage, StringComparison.OrdinalIgnoreCase));
                    var image = button.GetComponent<Image>();
                    if (image != null) image.color = selected ? BtnOn : BtnNormal;

                    button.onClick.AddManagedListener(delegate
                    {
                        if (string.Equals(entry.Value, languageCode, StringComparison.OrdinalIgnoreCase)) return;
                        entry.Value = languageCode; // 触发 SettingChanged → 所有本地化资源与界面整体重建
                    });
                }
            }
        }

        // 预设选择行：◀ 名称 ▶ + 刷新 + 应用；显示始终回同步到 TextPresetName.Value
        private static void BuildPresetPickerRow(RectTransform parent, Action<string> setHint, Action requestRebuild)
        {
            RectTransform area;
            CreateRow(parent, I18n.Text("PresetPicker.Label", "文本样式预设"),
                I18n.Text("PresetPicker.Tooltip", "从 presets 文件夹读取所有 .jsonc 预设文件。点击“应用”后，会将预设中所有包含选项一次性导入本配置。"),
                30f, setHint, out area);

            Settings.SyncPresetSelectionToCurrent();

            var prev = CreateLayoutButton(area, "Prev", "◀", 28f);
            var nameLabel = AddAreaText(area, 0f);
            var next = CreateLayoutButton(area, "Next", "▶", 28f);
            var refresh = CreateLayoutButton(area, "Refresh", I18n.Text("BtnRefresh", "刷新"), 56f);
            var apply = CreateLayoutButton(area, "Apply", I18n.Text("BtnApply", "应用"), 56f);

            Action refreshLabel = delegate
            {
                var list = Settings.GetPresetNames();
                int idx = Settings.GetSelectedPresetIndex();
                nameLabel.text = (list != null && list.Count > 0 && idx >= 0 && idx < list.Count)
                    ? Settings.FormatPresetLabel(list[idx]) : I18n.Text("PresetPicker.Empty", "(无预设)");
            };
            refreshLabel();

            prev.onClick.AddManagedListener(delegate
            {
                Settings.SetSelectedPresetIndex(Settings.GetSelectedPresetIndex() - 1);
                refreshLabel();
            });
            next.onClick.AddManagedListener(delegate
            {
                Settings.SetSelectedPresetIndex(Settings.GetSelectedPresetIndex() + 1);
                refreshLabel();
            });
            refresh.onClick.AddManagedListener(delegate
            {
                Settings.RefreshPresetList();
                refreshLabel();
            });
            apply.onClick.AddManagedListener(delegate
            {
                var pick = Settings.ApplySelectedPreset();
                if (pick == null) return;
                // 预设批量改写了大量 entry：重建当前分类，让中栏已建控件重新读取最新值
                if (requestRebuild != null) requestRebuild();
            });
        }

        // 保存预设行：预设名输入框 + “保存为预设”按钮（旧抽屉 保存预设/确定 流程的 GUI 等价物）
        private static void BuildSavePresetRow(RectTransform parent, Action<string> setHint, Action requestRebuild)
        {
            RectTransform area;
            CreateRow(parent, I18n.Text("SavePreset.Label", "保存当前为预设"),
                I18n.Text("SavePreset.Tooltip", "把当前所有设置保存为 presets 文件夹下的 .jsonc 预设文件（同名覆盖）。保存成功后上面的预设选择器即可选到新预设。"),
                30f, setHint, out area);

            // 输入框（样式与 BuildStringInput 一致）
            var go = new GameObject("Input");
            go.transform.SetParent(area, false);
            var rt = go.AddComponent<RectTransform>();
            var le = go.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.preferredHeight = 24f;
            var img = go.AddComponent<Image>();
            img.color = InputBg;

            var input = go.AddComponent<InputField>();
            var text = CreateFullChildText(rt, "Text", 13, Color.white);
            text.supportRichText = false;
            var ph = CreateFullChildText(rt, "Placeholder", 13, HintGray);
            ph.text = I18n.Text("SavePreset.Placeholder", "新预设名…");
            input.textComponent = text;
            input.placeholder = ph;

            // 初始建议名与旧抽屉一致：预设选择器当前选中的名字
            var names = Settings.GetPresetNames();
            int sel = Settings.GetSelectedPresetIndex();
            if (names != null && names.Count > 0 && sel >= 0 && sel < names.Count)
                input.SetTextWithoutNotify(names[sel]);

            var save = CreateLayoutButton(area, "Save", I18n.Text("SavePreset.Button", "保存为预设"), 84f);
            save.onClick.AddManagedListener(delegate
            {
                var name = input.text != null ? input.text.Trim() : "";
                if (string.IsNullOrEmpty(name))
                {
                    if (setHint != null) setHint(I18n.Text("SavePreset.HintEmpty", "请输入预设名。"));
                    return;
                }
                var saved = Settings.SavePresetAs(name);
                if (saved == null)
                {
                    if (setHint != null) setHint(I18n.Text("SavePreset.HintFail", "保存失败，请查看日志。"));
                    return;
                }
                // 成功后列表已重扫：重建中栏，预设选择行立即包含新预设
                // （选择回同步到当前 cfg 值，不自动选中新预设 —— 与旧抽屉行为一致）
                if (requestRebuild != null) requestRebuild();
            });
        }

        // 字体包选择行：< 名称 > + 刷新 + 应用（三个渠道各一行，选择索引按 entry 分别记忆）
        private static void BuildFontBundleRow(RectTransform parent, ConfigEntry<string> entry, string label, Action<string> setHint)
        {
            if (entry == null) return;
            RectTransform area;
            // 行标题即该隐藏条目的配置键显示名（走 I18n.SettingName，与 GUI 普通行一致）
            string tooltip = I18n.Text("FontBundle.RawTooltip",
                "字幕本地：BepInEx\\plugins\\subtitle\\Fonts\nVolcano Font Replacer：BepInEx\\plugins\\FontReplace\\Font\nCustom UI Fonts：其 DLL 同级的 Fonts（通常为 BepInEx\\plugins\\CustomUIFonts\\Fonts），读取 .bundle。\n前两个目录也支持 TTF、OTF。留空使用默认字体。");
            CreateRow(parent, I18n.SettingName(entry.Definition.Key, label), tooltip,
                30f, setHint, out area, tier: GetSettingTier(entry));
            Settings.GetFontBundleNames(entry); // 确保已扫描

            var prev = CreateLayoutButton(area, "Prev", "<", 28f);
            var nameLabel = AddAreaText(area, 0f);
            var next = CreateLayoutButton(area, "Next", ">", 28f);
            var refresh = CreateLayoutButton(area, "Refresh", I18n.Text("BtnRefresh", "刷新"), 56f);
            var apply = CreateLayoutButton(area, "Apply", I18n.Text("BtnApply", "应用"), 56f);

            Action refreshLabel = delegate
            {
                var list = Settings.GetFontBundleNames(entry);
                int idx = Settings.GetFontBundleSelection(entry, entry.Value);
                nameLabel.text = (list != null && list.Count > 0 && idx >= 0 && idx < list.Count)
                    ? Settings.FormatFontBundleLabel(list[idx]) : I18n.Text("FontBundle.Empty", "(无字体)");
            };
            refreshLabel();

            prev.onClick.AddManagedListener(delegate
            {
                var list = Settings.GetFontBundleNames(entry);
                int count = list != null ? list.Count : 0;
                int idx = Settings.GetFontBundleSelection(entry, entry.Value);
                if (count > 0) idx = (idx - 1 + count) % count;
                Settings.SetFontBundleSelection(entry, idx, entry.Value);
                refreshLabel();
            });
            next.onClick.AddManagedListener(delegate
            {
                var list = Settings.GetFontBundleNames(entry);
                int count = list != null ? list.Count : 0;
                int idx = Settings.GetFontBundleSelection(entry, entry.Value);
                if (count > 0) idx = (idx + 1) % count;
                Settings.SetFontBundleSelection(entry, idx, entry.Value);
                refreshLabel();
            });
            refresh.onClick.AddManagedListener(delegate
            {
                Settings.RefreshFontBundles(entry);
                refreshLabel();
            });
            apply.onClick.AddManagedListener(delegate
            {
                // 应用会把选择写入 entry.Value 并触发对应渠道的运行期样式刷新；只改隐藏条目，无需整栏重建
                Settings.ApplyFontBundleSelection(entry);
                refreshLabel();
            });
        }

        // ---------- 各类型控件 ----------

        private static void BuildBool(ConfigEntryBase entry, RectTransform parent, string label, string tooltip,
            Action<string> setHint, Action requestRebuild = null)
        {
            RectTransform area;
            CreateSettingRow(entry, parent, label, tooltip, setHint, out area);

            var btn = CreateLayoutButton(area, "Toggle", "", 72f);
            var txt = btn.GetComponentInChildren<Text>(true);
            var img = btn.GetComponent<Image>();

            Action refresh = delegate
            {
                bool v = entry.BoxedValue is bool && (bool)entry.BoxedValue;
                txt.text = v ? I18n.Text("ToggleOn", "开") : I18n.Text("ToggleOff", "关");
                img.color = v ? BtnOn : BtnNormal;
            };
            refresh();
            btn.onClick.AddManagedListener(delegate
            {
                bool cur = entry.BoxedValue is bool && (bool)entry.BoxedValue;
                entry.BoxedValue = !cur;
                refresh();
                // 组父开关：子项组的置灰状态随开关变化 → 重建中栏（普通行此回调为空，无影响）
                if (requestRebuild != null) requestRebuild();
            });
            // 单项重置也可能翻转父开关的 bool 值（如默认开启被关后再重置），同样触发重建刷新置灰
            AddResetButton(area, entry, delegate
            {
                refresh();
                if (requestRebuild != null) requestRebuild();
            });
        }

        private static void BuildNumber(ConfigEntryBase entry, RectTransform parent, string label, string tooltip,
            Action<string> setHint, int? indentLevel = null)
        {
            bool isInt = entry.SettingType == typeof(int);
            bool hasRange = TryGetRange(entry, isInt, out float min, out float max);
            bool percent = hasRange && IsShowAsPercent(entry);
            CreateRow(parent, label, tooltip, 30f, setHint, out var area,
                indentLevel ?? GetIndentLevel(entry), GetSettingTier(entry));

            var slider = hasRange ? CreateSlider(area, min, max, isInt) : null;
            var minus = hasRange ? null : CreateLayoutButton(area, "Minus", "-", 30f);
            var input = CreateSettingInput(area, "NumberInput", hasRange ? 64f : 80f);
            var plus = hasRange ? null : CreateLayoutButton(area, "Plus", "+", 30f);
            input.textComponent.alignment = TextAnchor.MiddleCenter;

            string FormatValue()
            {
                if (percent)
                    return ((GetNumber(entry, isInt) - min) / (max - min)).ToString("P0");
                if (isInt) return ((int)entry.BoxedValue).ToString();
                return NumericSettingValue.Format((float)entry.BoxedValue);
            }

            void WriteValue(string text)
            {
                if (isInt && !percent)
                {
                    if (NumericSettingValue.TryParseInteger(text, out int integer)) entry.BoxedValue = integer;
                    return;
                }

                if (percent) text = text.Trim().TrimEnd('%');
                if (!NumericSettingValue.TryParseFloat(text, out float value)) return;
                if (percent) value = Mathf.Lerp(min, max, value / 100f);
                if (isInt) entry.BoxedValue = Mathf.RoundToInt(value);
                else entry.BoxedValue = value;
            }

            var refresh = BindNumericInput(input, FormatValue, WriteValue, delegate
            {
                if (slider != null) slider.SetValueWithoutNotify(GetNumber(entry, isInt));
            });
            if (hasRange)
            {
                slider.onValueChanged.AddManagedListener(delegate (float value)
                {
                    if (isInt) entry.BoxedValue = (int)value;
                    else entry.BoxedValue = value;
                    refresh();
                });
            }
            else
            {
                float step = isInt ? 1f : 0.1f;
                minus.onClick.AddManagedListener(delegate { StepNumber(entry, isInt, -step); refresh(); });
                plus.onClick.AddManagedListener(delegate { StepNumber(entry, isInt, step); refresh(); });
            }
            AddResetButton(area, entry, refresh);
        }

        private static void BuildEnumCycle(ConfigEntryBase entry, RectTransform parent, string label, string tooltip, Action<string> setHint)
        {
            RectTransform area;
            CreateSettingRow(entry, parent, label, tooltip, setHint, out area);

            bool bilingual = entry.SettingType == typeof(BilingualMode);
            Array values = bilingual ? BilingualSubtitles.Options(BilingualSubtitles.PrimaryLanguage) : Enum.GetValues(entry.SettingType);
            var btn = CreateLayoutButton(area, "Cycle", "", 160f);
            var txt = btn.GetComponentInChildren<Text>(true);

            Action refresh = delegate
            {
                var cur = entry.BoxedValue;
                if (bilingual && Array.IndexOf(values, cur) < 0)
                {
                    cur = (BilingualMode)cur == BilingualMode.EnglishAndRussian ? values.GetValue(1) : BilingualMode.Off;
                }
                // 枚举值显示名走 I18n（Enum.<类型名>.<值名>），语言表缺失时回落到原始枚举名
                txt.text = cur != null
                    ? I18n.Text("Enum." + entry.SettingType.Name + "." + cur, cur.ToString())
                    : "?";
            };
            refresh();
            btn.onClick.AddManagedListener(delegate
            {
                // 点击切到下一个枚举值（循环）
                var cur = entry.BoxedValue;
                int idx = -1;
                for (int i = 0; i < values.Length; i++)
                {
                    if (Equals(values.GetValue(i), cur)) { idx = i; break; }
                }
                if (bilingual && idx < 0 && (BilingualMode)cur == BilingualMode.EnglishAndRussian) idx = 1;
                idx = (idx + 1) % values.Length;
                entry.BoxedValue = values.GetValue(idx);
                refresh();
            });
            AddResetButton(area, entry, refresh);
        }

        private static void BuildListCycle(ConfigEntryBase entry, RectTransform parent, string label, string tooltip,
            Action<string> setHint, object[] values)
        {
            RectTransform area;
            CreateSettingRow(entry, parent, label, tooltip, setHint, out area);

            var btn = CreateLayoutButton(area, "Cycle", "", 160f);
            var txt = btn.GetComponentInChildren<Text>(true);

            Action refresh = delegate
            {
                var cur = entry.BoxedValue;
                txt.text = cur != null ? cur.ToString() : "?";
            };
            refresh();
            btn.onClick.AddManagedListener(delegate
            {
                // 点击在可选项列表里循环
                var cur = entry.BoxedValue;
                int idx = -1;
                for (int i = 0; i < values.Length; i++)
                {
                    if (Equals(values[i], cur)) { idx = i; break; }
                }
                idx = (idx + 1) % values.Length;
                entry.BoxedValue = values[idx];
                refresh();
            });
            AddResetButton(area, entry, refresh);
        }

        private static void BuildStringInput(ConfigEntryBase entry, RectTransform parent, string label, string tooltip, Action<string> setHint)
        {
            RectTransform area;
            CreateSettingRow(entry, parent, label, tooltip, setHint, out area);

            var input = CreateSettingInput(area, "Input", 0f);
            var rt = (RectTransform)input.transform;
            var ph = CreateFullChildText(rt, "Placeholder", 13, HintGray);
            ph.text = I18n.Text("InputPlaceholder", "输入文本…");
            input.placeholder = ph;
            input.SetTextWithoutNotify(entry.BoxedValue as string ?? string.Empty);
            input.onEndEdit.AddManagedListener(delegate (string v) { entry.BoxedValue = v; });

            AddResetButton(area, entry, delegate
            {
                input.SetTextWithoutNotify(entry.BoxedValue as string ?? string.Empty);
            });
        }

        private static InputField CreateSettingInput(RectTransform parent, string name, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            var le = go.AddComponent<LayoutElement>();
            if (width > 0f) le.minWidth = le.preferredWidth = width;
            else le.flexibleWidth = 1f;
            le.preferredHeight = 24f;
            var img = go.AddComponent<Image>();
            img.color = InputBg;

            var input = go.AddComponent<InputField>();
            input.targetGraphic = img;
            var text = CreateFullChildText(rt, "Text", 13, Color.white);
            text.supportRichText = false;
            input.textComponent = text;
            return input;
        }

        private static Action BindNumericInput(InputField input, Func<string> read, Action<string> write, Action sync)
        {
            string displayed = null;
            void Refresh()
            {
                displayed = read();
                input.SetTextWithoutNotify(displayed);
                sync();
            }

            Refresh();
            input.onEndEdit.AddManagedListener(delegate (string value)
            {
                if (!input.wasCanceled && !string.Equals(value, displayed, StringComparison.Ordinal)) write(value);
                Refresh();
            });
            return Refresh;
        }

        private static void BuildColor(ConfigEntryBase entry, RectTransform parent, string label, string tooltip, Action<string> setHint)
        {
            // 颜色块：标题行（名称 + 色板）+ 4 行 RGBA 滑条
            var blockGo = new GameObject("ColorBlock");
            blockGo.transform.SetParent(parent, false);
            var blockRt = blockGo.AddComponent<RectTransform>();
            var le = blockGo.AddComponent<LayoutElement>();
            var bg = blockGo.AddComponent<Image>();
            bg.color = RowBg;

            var v = blockGo.AddComponent<VerticalLayoutGroup>();
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            v.spacing = 2f;
            v.padding = new RectOffset(8 + GetIndentLevel(entry) * IndentPxPerLevel, 8, 2, 2);

            // 标题行
            var head = CreateInnerRow(blockRt, 26f);
            AddSettingTag(head, GetSettingTier(entry));
            CreateLayoutLabel(head, label, 0f, 14, TextAnchor.MiddleLeft, Color.white);

            var swGo = new GameObject("Swatch");
            swGo.transform.SetParent(head, false);
            swGo.AddComponent<RectTransform>();
            var swLe = swGo.AddComponent<LayoutElement>();
            swLe.preferredWidth = 48f;
            swLe.minWidth = 48f;
            swLe.preferredHeight = 18f;
            var swatch = swGo.AddComponent<Image>();
            swatch.color = GetColor(entry);

            AttachHint(blockGo, tooltip, setHint);

            string[] names = { "R", "G", "B", "A" };
            var refreshChannels = new List<Action>(4);
            var channelRows = new List<GameObject>(4);
            for (int ch = 0; ch < 4; ch++)
            {
                var row = CreateInnerRow(blockRt, 24f);
                channelRows.Add(row.gameObject);
                CreateLayoutLabel(row, names[ch], 20f, 12, TextAnchor.MiddleCenter, HintGray);

                int captured = ch;
                var slider = CreateSlider(row, 0f, 1f, false);
                var input = CreateSettingInput(row, "ChannelInput", 64f);
                input.textComponent.alignment = TextAnchor.MiddleCenter;

                void WriteChannel(float value)
                {
                    entry.BoxedValue = SetChannel(GetColor(entry), captured, Mathf.Clamp01(value));
                }

                var refresh = BindNumericInput(input,
                    () => NumericSettingValue.Format(GetChannel(GetColor(entry), captured)),
                    text =>
                    {
                        if (NumericSettingValue.TryParseFloat(text, out float value)) WriteChannel(value);
                    },
                    delegate
                    {
                        var color = GetColor(entry);
                        slider.SetValueWithoutNotify(GetChannel(color, captured));
                        swatch.color = color;
                    });
                refreshChannels.Add(refresh);
                slider.onValueChanged.AddManagedListener(delegate (float value)
                {
                    WriteChannel(value);
                    refresh();
                });
            }

            AddGroupCollapseButton(head, GetCollapseKey(entry), channelRows, expanded =>
            {
                le.minHeight = le.preferredHeight = expanded ? 134f : 30f;
            });

            // 整块重置（标题行右端）：色板 + 4 条 RGBA 滑条一并回同步到默认值
            AddResetButton(head, entry, delegate
            {
                foreach (var refresh in refreshChannels) refresh();
            });
        }

        private static void BuildShortcut(ConfigEntryBase entry, RectTransform parent, string label, string tooltip, Action<string> setHint)
        {
            RectTransform area;
            CreateSettingRow(entry, parent, label, tooltip, setHint, out area);

            // 第一阶段不在界面内捕获按键改绑，只显示当前绑定；改键仍走 F12
            var txt = AddAreaText(area, 160f);
            txt.color = HintGray;
            Action refresh = delegate
            {
                var v = entry.BoxedValue;
                txt.text = v != null ? v.ToString() : "?";
            };
            refresh();
            AddResetButton(area, entry, refresh);
        }

        private static void BuildUnsupported(ConfigEntryBase entry, RectTransform parent, string label, string tooltip, Action<string> setHint)
        {
            RectTransform area;
            CreateSettingRow(entry, parent, label, tooltip, setHint, out area);
            var txt = AddAreaText(area, 160f);
            txt.text = I18n.Text("Unsupported", "暂不支持在GUI编辑");
            txt.color = HintGray;
        }

        // ---------- 单项重置 ----------

        // 行最右端 40px 小按钮：把该 entry 恢复默认值（BoxedValue=DefaultValue 触发 SettingChanged → 既有刷新链路），
        // 再调用 refresh 让本行控件立即显示默认值。单项重置无需确认。
        private static void AddResetButton(RectTransform area, ConfigEntryBase entry, Action refresh)
        {
            if (!Settings.IsResettable(entry)) return;

            var btn = CreateLayoutButton(area, "Reset", I18n.Text("Reset.Option", "重置"), 40f);
            btn.onClick.AddManagedListener(delegate
            {
                Settings.ResetEntryToDefault(entry);
                if (refresh != null) refresh();
            });
        }

        // ---------- 数值辅助 ----------

        private static float GetNumber(ConfigEntryBase entry, bool isInt)
        {
            var v = entry.BoxedValue;
            if (v == null) return 0f;
            return isInt ? (int)v : (float)v;
        }

        private static void StepNumber(ConfigEntryBase entry, bool isInt, float delta)
        {
            if (isInt)
            {
                long stepped = (long)(int)entry.BoxedValue + (int)delta;
                entry.BoxedValue = (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, stepped));
            }
            else entry.BoxedValue = (float)entry.BoxedValue + delta;
        }

        private static bool TryGetRange(ConfigEntryBase entry, bool isInt, out float min, out float max)
        {
            min = 0f;
            max = 0f;
            var av = entry.Description != null ? entry.Description.AcceptableValues : null;
            if (av == null) return false;

            if (isInt)
            {
                var r = av as AcceptableValueRange<int>;
                if (r == null) return false;
                min = r.MinValue;
                max = r.MaxValue;
            }
            else
            {
                var r = av as AcceptableValueRange<float>;
                if (r == null) return false;
                min = r.MinValue;
                max = r.MaxValue;
            }
            return max > min;
        }

        private static bool IsShowAsPercent(ConfigEntryBase entry)
        {
            var attrs = GetCmAttributes(entry);
            return attrs != null && attrs.ShowRangeAsPercent == true;
        }

        // AcceptableValueList<T> 只在泛型子类上暴露 GetAcceptableValues()，反射取一次
        private static object[] GetAcceptableList(ConfigEntryBase entry)
        {
            var av = entry.Description != null ? entry.Description.AcceptableValues : null;
            if (av == null) return null;
            var t = av.GetType();
            if (!t.IsGenericType || t.GetGenericTypeDefinition() != typeof(AcceptableValueList<>)) return null;

            var m = t.GetMethod("GetAcceptableValues");
            var arr = m != null ? m.Invoke(av, null) as Array : null;
            if (arr == null || arr.Length == 0) return null;

            var result = new object[arr.Length];
            for (int i = 0; i < arr.Length; i++) result[i] = arr.GetValue(i);
            return result;
        }

        // ---------- 颜色辅助 ----------

        private static Color GetColor(ConfigEntryBase entry)
        {
            var v = entry.BoxedValue;
            return v is Color ? (Color)v : Color.white;
        }

        private static float GetChannel(Color c, int ch)
        {
            switch (ch)
            {
                case 0: return c.r;
                case 1: return c.g;
                case 2: return c.b;
                default: return c.a;
            }
        }

        private static Color SetChannel(Color c, int ch, float v)
        {
            switch (ch)
            {
                case 0: c.r = v; break;
                case 1: c.g = v; break;
                case 2: c.b = v; break;
                default: c.a = v; break;
            }
            return c;
        }

        // ---------- 布局小件 ----------

        private static RectTransform CreateSettingRow(ConfigEntryBase entry, RectTransform parent, string label,
            string tooltip, Action<string> setHint, out RectTransform area)
        {
            return CreateRow(parent, label, tooltip, 30f, setHint, out area, GetIndentLevel(entry), GetSettingTier(entry));
        }

        private static void AddSettingTag(RectTransform parent, SettingTier tier)
        {
            if (tier == SettingTier.Basic) return;

            bool developer = tier == SettingTier.Developer;
            var badge = new GameObject(developer ? "DeveloperTag" : "AdvancedTag");
            badge.transform.SetParent(parent, false);
            var rect = badge.AddComponent<RectTransform>();
            var layout = badge.AddComponent<LayoutElement>();
            layout.minWidth = layout.preferredWidth = developer ? 38f : 24f;
            layout.minHeight = layout.preferredHeight = 24f;
            var background = badge.AddComponent<Image>();
            background.color = developer
                ? new Color(0.36f, 0.25f, 0.47f, 1f)
                : new Color(0.24f, 0.34f, 0.50f, 1f);
            background.raycastTarget = false;

            var text = CreateFullChildText(rect, "Label", 10, Color.white);
            text.rectTransform.offsetMin = Vector2.zero;
            text.rectTransform.offsetMax = Vector2.zero;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.text = developer
                ? I18n.Text("Settings.DeveloperTag", "开发者")
                : I18n.Text("Settings.AdvancedTag", "进阶");
            text.alignment = TextAnchor.MiddleCenter;
            text.fontStyle = FontStyle.Bold;
            text.raycastTarget = false;
        }

        // 一行：左侧名称 + 右侧控件区；整行挂悬停提示。indentLevel>0 时左侧按级别留白（子选项缩进）
        private static RectTransform CreateRow(RectTransform parent, string label, string tooltip, float height,
            Action<string> setHint, out RectTransform controlArea, int indentLevel = 0, SettingTier tier = SettingTier.Basic)
        {
            var appearance = s_LayoutAppearance;
            if (appearance != null && !appearance.RowCreated && UnityCompat.SameObject(appearance.Parent, parent))
            {
                appearance.RowCreated = true;
                label = appearance.Name ?? label;
                tier = (SettingTier)appearance.Tier;
            }
            var rowGo = new GameObject("Row");
            rowGo.transform.SetParent(parent, false);
            var rowRt = rowGo.AddComponent<RectTransform>();
            var le = rowGo.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            // 近乎透明的底：只为让整行都能接收悬停事件
            var bg = rowGo.AddComponent<Image>();
            bg.color = RowBg;

            var h = rowGo.AddComponent<HorizontalLayoutGroup>();
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            h.spacing = 6f;
            h.padding = new RectOffset(8 + indentLevel * IndentPxPerLevel, 8, 2, 2);
            h.childAlignment = TextAnchor.MiddleLeft;

            AddSettingTag(rowRt, tier);
            CreateLayoutLabel(rowRt, label, 0f, 14, TextAnchor.MiddleLeft, Color.white)
                .GetComponent<LayoutElement>().flexibleWidth = 1f;

            var areaGo = new GameObject("Controls");
            areaGo.transform.SetParent(rowRt, false);
            controlArea = areaGo.AddComponent<RectTransform>();
            var areaLe = areaGo.AddComponent<LayoutElement>();
            areaLe.flexibleWidth = 1.2f;
            var areaLayout = areaGo.AddComponent<HorizontalLayoutGroup>();
            areaLayout.childControlWidth = true;
            areaLayout.childControlHeight = true;
            areaLayout.childForceExpandWidth = false;
            areaLayout.childForceExpandHeight = false;
            areaLayout.spacing = 4f;
            areaLayout.childAlignment = TextAnchor.MiddleRight;

            AttachHint(rowGo, tooltip, setHint);
            return rowRt;
        }

        private static RectTransform CreateInnerRow(RectTransform parent, float height)
        {
            var go = new GameObject("Row");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            var h = go.AddComponent<HorizontalLayoutGroup>();
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            h.spacing = 4f;
            h.childAlignment = TextAnchor.MiddleLeft;
            return rt;
        }

        // width > 0 → 固定宽；width <= 0 → 弹性宽
        private static Text CreateLayoutLabel(RectTransform parent, string text, float width, int size,
            TextAnchor align, Color color)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            var le = go.AddComponent<LayoutElement>();
            if (width > 0f)
            {
                le.preferredWidth = width;
                le.minWidth = width;
            }
            else
            {
                le.flexibleWidth = 1f;
            }
            var t = go.AddComponent<Text>();
            t.font = UiWidgets.DefaultFont;
            t.supportRichText = false;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            return t;
        }

        private static Text AddAreaText(RectTransform parent, float width)
        {
            return CreateLayoutLabel(parent, "", width, 13, TextAnchor.MiddleCenter, Color.white);
        }

        private static Button CreateLayoutButton(RectTransform parent, string name, string label, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            var le = go.AddComponent<LayoutElement>();
            if (width > 0f)
            {
                le.preferredWidth = width;
                le.minWidth = width;
            }
            else
            {
                le.flexibleWidth = 1f;
            }
            le.preferredHeight = 24f;

            var img = go.AddComponent<Image>();
            img.color = BtnNormal;

            var btn = go.AddComponent<Button>();
            var colors = btn.colors;
            colors.highlightedColor = new Color(0.38f, 0.38f, 0.38f, 1f);
            colors.pressedColor = new Color(0.20f, 0.20f, 0.20f, 1f);
            btn.colors = colors;

            UiWidgets.CreateText(rt, "Label", label, 13, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
            return btn;
        }

        private static Slider CreateSlider(RectTransform parent, float min, float max, bool wholeNumbers)
        {
            var go = new GameObject("Slider");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            var le = go.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.minWidth = 60f;
            le.preferredHeight = 24f;

            // 底条
            var bgGo = new GameObject("Background");
            bgGo.transform.SetParent(rt, false);
            var bgRt = bgGo.AddComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0f, 0.5f);
            bgRt.anchorMax = new Vector2(1f, 0.5f);
            bgRt.sizeDelta = new Vector2(0f, 6f);
            bgRt.anchoredPosition = Vector2.zero;
            var bgImg = bgGo.AddComponent<Image>();
            bgImg.color = SliderBg;

            // 手柄滑动区
            var areaGo = new GameObject("Handle Slide Area");
            areaGo.transform.SetParent(rt, false);
            var areaRt = areaGo.AddComponent<RectTransform>();
            areaRt.anchorMin = Vector2.zero;
            areaRt.anchorMax = Vector2.one;
            areaRt.offsetMin = new Vector2(7f, 0f);
            areaRt.offsetMax = new Vector2(-7f, 0f);

            var handleGo = new GameObject("Handle");
            handleGo.transform.SetParent(areaRt, false);
            var handleRt = handleGo.AddComponent<RectTransform>();
            handleRt.sizeDelta = new Vector2(14f, 0f);
            var handleImg = handleGo.AddComponent<Image>();
            handleImg.color = SliderHandle;

            var slider = go.AddComponent<Slider>();
            slider.handleRect = handleRt;
            slider.targetGraphic = handleImg;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = wholeNumbers;

            return slider;
        }

        private static Text CreateFullChildText(RectTransform parent, string name, int size, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = UiWidgets.DefaultFont;
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAnchor.MiddleLeft;
            var rt = t.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(6f, 0f);
            rt.offsetMax = new Vector2(-6f, 0f);
            return t;
        }

        // 悬停时把 Description.Description 显示到中栏底部说明栏，同时弹出跟随鼠标的浮动说明框
        // （浮动框文本为空时 SettingsWindow 内部自动不显示，说明栏默认文本行为不变）
        private static void AttachHint(GameObject go, string tooltip, Action<string> setHint)
        {
            if (go == null || setHint == null) return;
            var trigger = go.AddComponent<EventTrigger>();

            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddManagedListener(delegate (BaseEventData d)
            {
                setHint(tooltip);
                SettingsWindow.ShowFloatingHint(tooltip);
            });
            trigger.triggers.Add(enter);

            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddManagedListener(delegate (BaseEventData d)
            {
                setHint(null);
                SettingsWindow.HideFloatingHint();
            });
            trigger.triggers.Add(exit);
        }
    }
}
