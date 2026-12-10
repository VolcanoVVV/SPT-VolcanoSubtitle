using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using Subtitle.Config;
using Subtitle.Utils;
using UnityEngine;

namespace Subtitle.SettingsUI
{
    internal static partial class SettingControlFactory
    {
        internal sealed class LayoutOption
        {
            internal string Id;
            internal string Title;
            internal LayoutTier DefaultTier;
            internal ConfigEntryBase Entry;
            internal ConfigEntryBase[] RelatedEntries;
            internal bool FixedTier => ReferenceEquals(Entry, Settings.ShowAdvancedOptions) ||
                ReferenceEquals(Entry, Settings.ShowDeveloperOptions);
            internal Action<RectTransform, Action<string>, Action> Render;
        }

        private sealed class LayoutAppearance
        {
            internal LayoutOption Option;
            internal string Name;
            internal LayoutTier Tier;
            internal RectTransform Parent;
            internal bool RowCreated;
        }

        private static LayoutAppearance s_LayoutAppearance;
        private const string VoiceRangeGroup = "group:voice-range";
        private const string BilingualGroup = "group:bilingual-subtitles";
        private const string AiRoleVisibilityGroup = "group:ai-role-visibility:";

        internal static string OptionId(ConfigEntryBase entry) =>
            "setting:" + entry.Definition.Section + "/" + entry.Definition.Key;

        internal static SettingsLayout DescribeLayout(out Dictionary<string, LayoutOption> options)
        {
            var layout = new SettingsLayout();
            var catalog = new Dictionary<string, LayoutOption>(StringComparer.Ordinal);
            var bySection = Settings.ConfigEntries.Where(entry => !ShouldSkip(entry))
                .GroupBy(GetDisplaySection, StringComparer.Ordinal);
            foreach (var entries in bySection)
            {
                var section = new LayoutSection { Id = entries.Key };
                layout.Sections.Add(section);
                foreach (var special in GetSpecialLayoutOptions(section.Id))
                {
                    catalog.Add(special.Id, special);
                    section.Rows.Add(new LayoutRow { Id = special.Id });
                }

                var normal = entries.ToList();
#if GAME_4_1 && !GAME_IL2CPP
                if (section.Id == Settings.ModIntegrationSection && normal.Remove(Settings.ReplaceNativeSubtitles))
                {
                    var visitApi = AddOption(Settings.ReplaceNativeSubtitles, catalog);
                    section.Rows.Add(visitApi);
                    var children = normal.Where(IsVisitApiOption).ToList();
                    AppendOptions(children, visitApi.GetChildren(), catalog);
                    normal.RemoveAll(entry => children.Contains(entry));
                }
#endif
                AppendOptions(normal, section.Rows, catalog);
            }
            options = catalog;
            return layout;
        }

        private static void AppendOptions(List<ConfigEntryBase> entries, List<LayoutRow> rows,
            Dictionary<string, LayoutOption> catalog)
        {
            var groups = FindSettingGroups(entries);
            bool addedBilingualGroup = false;
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (IsVoiceRangeEntry(entry)) continue;
                if (IsAiRoleVisibilityOption(entry))
                {
                    rows.Add(AddAiRoleVisibilityGroup(entries, ref i, catalog));
                    continue;
                }
                if (entry.SettingType == typeof(BilingualMode))
                {
                    if (!addedBilingualGroup) rows.Add(AddBilingualGroup(entries, catalog));
                    addedBilingualGroup = true;
                    continue;
                }
                var row = AddOption(entry, catalog);
                rows.Add(row);
                if (groups.TryGetValue(i, out var children))
                {
                    foreach (int child in children) row.GetChildren().Add(AddOption(entries[child], catalog));
                    i = children[children.Count - 1];
                }
                if (ReferenceEquals(entry, Settings.DynamicHearingRangeEnabled))
                    rows.Add(AddVoiceRange(catalog));
            }
        }

        private static bool IsAiRoleVisibilityOption(ConfigEntryBase entry) =>
            entry.Definition.Key.StartsWith(Settings.AiRoleVisibilityKeyPrefix, StringComparison.Ordinal);

        private static LayoutRow AddAiRoleVisibilityGroup(IList<ConfigEntryBase> entries, ref int index,
            Dictionary<string, LayoutOption> catalog)
        {
            string section = entries[index].Definition.Section;
            var group = new LayoutRow { Id = AiRoleVisibilityGroup + section };
            group.GetChildren().Add(AddOption(entries[index], catalog));
            while (index + 1 < entries.Count && entries[index + 1].Definition.Section == section &&
                IsAiRoleVisibilityOption(entries[index + 1]))
                group.GetChildren().Add(AddOption(entries[++index], catalog));
            return group;
        }

        private static LayoutRow AddBilingualGroup(IEnumerable<ConfigEntryBase> entries, Dictionary<string, LayoutOption> catalog)
        {
            var group = new LayoutRow { Id = BilingualGroup };
            foreach (var entry in entries)
                if (entry.SettingType == typeof(BilingualMode)) group.GetChildren().Add(AddOption(entry, catalog));
            return group;
        }

        private static string BilingualChannelName(ConfigEntryBase entry)
        {
            if (ReferenceEquals(entry, Settings.BilingualSubtitleMode))
                return I18n.Text("PhraseFilter.Channel.Subtitle", "字幕");
            if (ReferenceEquals(entry, Settings.BilingualDanmakuMode))
                return I18n.Text("PhraseFilter.Channel.Danmaku", "弹幕");
            if (ReferenceEquals(entry, Settings.BilingualWorld3DMode))
                return I18n.Text("PhraseFilter.Channel.World3D", "3D 气泡");
            return null;
        }

        private static LayoutRow AddOption(ConfigEntryBase entry, Dictionary<string, LayoutOption> catalog)
        {
            string id = OptionId(entry);
            string key = GetEntryTextKey(entry);
            catalog.Add(id, new LayoutOption
            {
                Id = id,
                Entry = entry,
                Title = I18n.SettingName(key, FormatEntryLabel(key)),
                DefaultTier = (LayoutTier)GetSettingTier(entry),
                Render = (parent, hint, rebuild) => Build(entry, parent, hint, rebuild)
            });
            return new LayoutRow { Id = id };
        }

        private static LayoutRow AddVoiceRange(Dictionary<string, LayoutOption> catalog)
        {
            var group = new LayoutRow { Id = VoiceRangeGroup };
            void AddChannel(string id, string label, ConfigEntry<bool> ignore, ConfigEntry<float> distance,
                ConfigEntry<float> minimum = null)
            {
                catalog.Add(id, new LayoutOption
                {
                    Id = id,
                    Entry = distance,
                    RelatedEntries = minimum == null ? new ConfigEntryBase[] { ignore } : new ConfigEntryBase[] { ignore, minimum },
                    Title = label,
                    Render = (parent, hint, rebuild) => BuildVoiceRangeChannel(parent, label, ignore, distance,
                        Settings.DynamicHearingRangeEnabled?.Value == true, hint, rebuild)
                });
                group.GetChildren().Add(new LayoutRow { Id = id });
            }
            AddChannel("range:subtitle", I18n.Text("PhraseFilter.Channel.Subtitle", "字幕"),
                Settings.SubtitleIgnoreDynamicHearing, Settings.SubtitleMaxDistanceMeters);
            AddChannel("range:danmaku", I18n.Text("PhraseFilter.Channel.Danmaku", "弹幕"),
                Settings.DanmakuIgnoreDynamicHearing, Settings.DanmakuMaxDistanceMeters);
            AddChannel("range:world3d", I18n.Text("PhraseFilter.Channel.World3D", "3D气泡"),
                Settings.World3DIgnoreDynamicHearing, Settings.World3DMaxDistanceMeters, Settings.World3DMinDistanceMeters);
            return group;
        }

        private static IEnumerable<LayoutOption> GetSpecialLayoutOptions(string section)
        {
            if (section == Settings.GeneralSection)
            {
                yield return new LayoutOption { Id = "action:language", Entry = Settings.UiLanguage,
                    Title = I18n.SettingName(Settings.UiLanguage.Definition.Key, "语言"), Render = (p, h, _) => BuildLanguageRow(p, h) };
                yield return new LayoutOption { Id = "action:preset-picker", Title = I18n.Text("PresetPicker.Label", "文本样式预设"), Render = BuildPresetPickerRow };
                yield return new LayoutOption { Id = "action:preset-save", Title = I18n.Text("SavePreset.Label", "保存当前为预设"), Render = BuildSavePresetRow };
                yield return ActionOption("custom-dialogue", I18n.Text("CustomDialogue.Title", "台词自定义修改界面"),
                    I18n.Text("PhraseFilterPanel.Button", "打开面板"),
                    I18n.Text("CustomDialogue.Hint", "先选择台词语言，再展开语音事件编辑条目。修改按语言保存。"), SettingsWindow.OpenCustomDialogue, LayoutTier.Basic);
                yield return ActionOption("phrase-filter", I18n.Text("PhraseFilterPanel.Label", "台词过滤面板"),
                    I18n.Text("PhraseFilterPanel.Button", "打开面板"),
                    I18n.Text("PhraseFilterPanel.Tooltip", "打开台词过滤面板，用于选择声线/触发器/NetId 的显示规则。"),
                    delegate { try { PhraseFilterPanel.ToggleVisible(); } catch { } }, LayoutTier.Advanced);
            }
            else if (section == DebugSectionName)
            {
                yield return ActionOption("voice-browser", I18n.Text("Debug.OpenVoiceBrowser.Label", "语音浏览与导出"),
                    I18n.Text("Debug.OpenVoiceBrowser.Button", "打开"),
                    I18n.Text("Debug.OpenVoiceBrowser.Tooltip", "打开 VoiceKey / Trigger / NetId 浏览、试听与语音导出面板。需要先启用开发者工具并进入藏身处或战局。"), Settings.OpenVoiceDebugPanel);
                yield return ActionOption("diagnostics", I18n.Text("Debug.OpenDiagnostics.Label", "实时事件与资源诊断"),
                    I18n.Text("Debug.OpenDiagnostics.Button", "打开"),
                    I18n.Text("Debug.OpenDiagnostics.Tooltip", "打开实时语音事件检查器和当前语言资源检查工具。"), Settings.OpenDiagnosticsPanel);
                yield return ActionOption("reload-locale", I18n.Text("Debug.ReloadLocale.Label", "重新加载本地化资源"),
                    I18n.Text("Debug.ReloadLocale.Button", "重新加载"),
                    I18n.Text("Debug.ReloadLocale.Tooltip", "清理台词、角色名、主播词表和广播缓存，并重新读取当前语言文件。"), Settings.ReloadCurrentLocaleResources);
                yield return ActionOption("test-subtitle", I18n.Text("TestSubtitle.Label", "随机测试字幕"),
                    I18n.Text("TestSubtitle.Button", "▶ 发送"),
                    I18n.Text("TestSubtitle.Tooltip", "随机发送一条测试字幕（任意场景可用）。"), Settings.SendRandomTestSubtitle);
                yield return ActionOption("test-danmaku", I18n.Text("TestDanmaku.Label", "随机测试弹幕"),
                    I18n.Text("TestDanmaku.Button", "▶ 发送 3 条"),
                    I18n.Text("TestDanmaku.Tooltip", "随机发送 3 条测试弹幕（任意场景可用）。"), Settings.SendRandomTestDanmaku);
                yield return ActionOption("test-bubble", I18n.Text("TestWorld3D.Label", "随机测试 3D 气泡"),
                    I18n.Text("TestWorld3D.Button", "▶ 发送"),
                    I18n.Text("TestWorld3D.Tooltip", "在本地玩家位置发送一条随机 3D 气泡测试；需要进入藏身处或战局。"), Settings.SendRandomTestWorld3D);
            }
        }

        private static LayoutOption ActionOption(string id, string title, string button, string tooltip, Action action,
            LayoutTier tier = LayoutTier.Developer) =>
            new LayoutOption { Id = "action:" + id, Title = title, DefaultTier = tier,
                Render = (parent, hint, _) => BuildActionRow(parent, title, button, tooltip, hint, action, (SettingTier)tier) };

        internal static string LayoutTitle(LayoutRow row, LayoutOption option)
        {
            if (row.Name != null) return row.Name;
            if (option?.Title != null) return option.Title;
            if (row.Id.StartsWith(AiRoleVisibilityGroup, StringComparison.Ordinal))
                return I18n.Text("AiRoleVisibility.Group", "AI 角色显示");
            switch (row.Id)
            {
                case VoiceRangeGroup: return I18n.Text("VoiceRange.Group", "最大语音接收距离");
                case BilingualGroup: return I18n.Text("Bilingual.Group", "双语字幕");
                default: return row.IsGroup ? I18n.Text("Layout.UntitledGroup", "新分组") : row.Id;
            }
        }

        internal static LayoutTier EffectiveTier(LayoutRow row, LayoutOption option) =>
            option?.FixedTier == true ? LayoutTier.Basic : (row.Tier ?? option?.DefaultTier ?? LayoutTier.Basic);

        private static bool ShowTier(LayoutTier tier, bool advanced, bool developer) =>
            tier == LayoutTier.Basic || (tier == LayoutTier.Advanced ? advanced : developer);

        internal static bool LayoutRowVisible(LayoutRow row, Dictionary<string, LayoutOption> catalog, bool advanced, bool developer)
        {
            if (catalog.TryGetValue(row.Id, out var option) && ShowTier(EffectiveTier(row, option), advanced, developer))
                return true;
            return row.Children?.Any(child => LayoutRowVisible(child, catalog, advanced, developer)) == true;
        }

        internal static void BuildLayoutRows(List<LayoutRow> rows, Dictionary<string, LayoutOption> catalog, RectTransform parent,
            bool advanced, bool developer, Action<string> hint, Action rebuild, bool bilingualChildren = false)
        {
            if (rows == null) return;
            foreach (var row in rows)
            {
                catalog.TryGetValue(row.Id, out var option);
                var tier = EffectiveTier(row, option);
                bool hasChildren = row.Children?.Any(child => LayoutRowVisible(child, catalog, advanced, developer)) == true;
                bool showHeader = option != null ? ShowTier(tier, advanced, developer) : row.IsGroup && hasChildren;
                Transform header = null;
                if (showHeader && option != null)
                {
                    int index = parent.childCount;
                    s_LayoutAppearance = new LayoutAppearance { Option = option, Tier = tier, Parent = parent,
                        Name = row.Name ?? (bilingualChildren ? BilingualChannelName(option.Entry) : null) };
                    try { option.Render(parent, hint, option.Entry?.SettingType == typeof(bool) && !hasChildren ? null : rebuild); }
                    finally { s_LayoutAppearance = null; }
                    if (index < parent.childCount) header = parent.GetChild(index);
                }
                else if (showHeader)
                {
                    string tooltip = null;
                    if (row.Id == BilingualGroup)
                        tooltip = I18n.Text("Bilingual.CoverageHint", "角色原声台词资源暂未补齐，随包目前仅部分英语角色支持双语。");
                    else if (row.Id.StartsWith(AiRoleVisibilityGroup, StringComparison.Ordinal))
                        tooltip = I18n.Text("AiRoleVisibility.Hint", "选择当前频道显示哪些 AI 的台词。真人玩家及联机队友不受影响。");
                    header = CreateRow(parent, LayoutTitle(row, null), tooltip, 30f, hint, out _, tier: (SettingTier)tier);
                }
                if (!hasChildren) continue;
                if (header == null)
                {
                    BuildLayoutRows(row.Children, catalog, parent, advanced, developer, hint, rebuild);
                    continue;
                }
                var children = UiWidgets.CreateNestedRows(parent, "LayoutGroup", 14);
                BuildLayoutRows(row.Children, catalog, children, advanced, developer, hint, rebuild,
                    bilingualChildren: row.Id == BilingualGroup);
                var targets = new List<GameObject> { children.gameObject };
                if (option?.Entry is ConfigEntry<bool> gate) ApplyGroupGrayState(targets, gate.Value);
                AddGroupCollapseButton(header, "layout:" + row.Id, targets);
            }
        }
    }
}
