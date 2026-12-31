using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using Subtitle.Api;
using Subtitle.Config;
using Subtitle.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace Subtitle.SettingsUI
{
    public partial class SettingsWindow
    {
        private Dictionary<string, SettingControlFactory.LayoutOption> _layoutOptions;
        private RectTransform _languageBar;
        private InputField _settingsSearch;
        private float _searchAt = -1;
        private int _roleChannel, _roleView;
        private DialogueEffectKind _demoKind = DialogueEffectKind.Wave;
        private bool _playerInitialized;
        private readonly List<(int Channel, int Part, LayoutRow Row)> _roleOptions =
            new List<(int Channel, int Part, LayoutRow Row)>();
        private const string Quick = "Quick", Roles = "Roles", Library = "Library";
        private static string PlayerText(string key) => I18n.Text("Player." + key, key);
        private static string ChannelTitle(int i) => i == 0 ? PlayerText("Subtitle") :
            i == 1 ? I18n.Text("PhraseFilter.Channel.Danmaku", "弹幕") : I18n.Text("PhraseFilter.Channel.World3D", "3D 气泡");

        private void BuildPlayerCategories()
        {
            _roleOptions.Clear();
            var source = SettingControlFactory.DescribeSections(out _layoutOptions);
            if (!_playerInitialized)
            {
                SettingControlFactory.ExpandLayoutGroup(SettingControlFactory.OptionId(Settings.CombatSubtitleEnabled));
                SettingControlFactory.ExpandLayoutGroup("group:bilingual-subtitles");
                SettingControlFactory.ExpandLayoutGroup("group:voice-range");
                SettingControlFactory.ExpandLayoutGroup(SettingControlFactory.OptionId(Settings.SubtitleEffectsEnabled));
                SettingControlFactory.ExpandLayoutGroup(SettingControlFactory.OptionId(Settings.StreamerModeEnabled));
                SettingControlFactory.ExpandLayoutGroup(SettingControlFactory.OptionId(Settings.DynamicHearingRangeEnabled));
                _playerInitialized = true;
            }
            Category Page(string id, string title = null)
            {
                var page = new Category { Section = id, DisplayName = title ?? PlayerText(id),
                    Entries = new List<ConfigEntryBase>() };
                _categories.Add(page);
                return page;
            }

            var quick = Page(Quick);
            var channels = Enumerable.Range(0, 3).Select(i => Page("channel" + i, ChannelTitle(i))).ToArray();
            var roles = Page(Roles);
            var hearing = Page("Hearing");
            var combat = Page("Combat");
            var language = Page("Language");
            var streamer = Page("Streamer");
            Page(Library, I18n.Text("DialogueManager.Title", "台词管理"));
            var effects = Page("Effects");
            Page("EffectDemo");
            var presets = Page("Presets");
            var system = Page("System");
            var compat = Page("Compat");
            var debug = _showDeveloperOptions ? Page(Settings.DebugSection, I18n.Category(Settings.DebugSection, "测试/调试")) : null;
            var switches = new[] { Settings.EnableSubtitle, Settings.EnableDanmaku, Settings.EnableWorld3D };
            var basics = new HashSet<ConfigEntryBase> {
                Settings.SubtitleFontSize, Settings.DanmakuFontSize, Settings.World3DFontSize,
                Settings.SubtitleLayoutAnchor, Settings.SubtitleLayoutOffsetX, Settings.SubtitleLayoutOffsetY,
                Settings.SubtitleCustomPositionX, Settings.SubtitleCustomPositionY,
                Settings.SubtitleLayoutMaxWidthPercent, Settings.SubtitleMaxVisibleLines,
                Settings.DanmakuSpeed, Settings.DanmakuOpacity, Settings.DanmakuDensityMultiplier, Settings.DanmakuLanes,
                Settings.DanmakuTopOffsetPercent, Settings.DanmakuAreaMaxPercent,
                Settings.World3DVerticalOffsetY, Settings.World3DWorldScale, Settings.World3DSmoothingEnabled,
                Settings.SubtitleOutlineEnabled, Settings.DanmakuOutlineEnabled, Settings.World3DOutlineEnabled,
                Settings.SubtitleBgEnabled, Settings.World3DBGEnabled,
                Settings.SubtitleChineseFont, Settings.SubtitleRussianFont, Settings.SubtitleWesternFont,
                Settings.DanmakuChineseFont, Settings.DanmakuRussianFont, Settings.DanmakuWesternFont,
                Settings.World3DChineseFont, Settings.World3DRussianFont, Settings.World3DWesternFont,
                Settings.SubtitleAnimationEnabled, Settings.World3DFadeInSec, Settings.World3DFadeOutSec,
                Settings.SubtitleWrap, Settings.World3DWrap, Settings.SubtitleMarqueeEnabled
            };
            void Add(Category page, string group, LayoutRow row)
            {
                if (page == null) return;
                string id = "group:page/" + page.Section + "/" + group;
                var block = page.Rows.Find(g => g.Id == id);
                if (block == null)
                {
                    block = new LayoutRow { Id = id, Name = PlayerText(group) };
                    page.Rows.Add(block);
                }
                block.GetChildren().Add(row);
            }
            void Link(Category page, string group, ConfigEntryBase entry, string label = null)
            {
                if (entry == null) return;
                string id = SettingControlFactory.OptionId(entry);
                if (_layoutOptions.ContainsKey(id)) Add(page, group, new LayoutRow { Id = id, Name = label, Tier = LayoutTier.Basic });
            }
            Add(quick, "Basics", new LayoutRow { Id = "action:preset-picker" });
            Add(quick, "Basics", new LayoutRow { Id = "action:language" });
            for (int i = 0; i < 3; ++i)
            {
                Link(quick, "Channels", switches[i], ChannelTitle(i));
                Link(channels[i], "Channels", switches[i], ChannelTitle(i));
            }
            Link(quick, "Common", Settings.SubtitleFontSize, PlayerText("Size"));
            Link(quick, "Common", Settings.SubtitleLayoutAnchor, PlayerText("Position"));
            Link(quick, "Assist", Settings.DynamicHearingRangeEnabled);
            Link(quick, "Assist", Settings.StreamerModeEnabled);

            foreach (var section in source.OrderBy(pair => GetCategorySortOrder(pair.Key)).ThenBy(pair => pair.Key, StringComparer.Ordinal))
            foreach (var row in section.Value)
            {
                _layoutOptions.TryGetValue(row.Id, out var option);
                var e = option?.Entry;
                if (option?.DefaultTier == LayoutTier.Developer || section.Key == Settings.DebugSection)
                {
                    Add(debug, "Tools", row);
                    continue;
                }
                if (row.Id == "action:custom-dialogue" || switches.Any(s => s != null && ReferenceEquals(s, e))) continue;
                if (row.Id == "action:preset-dialogue") Add(presets, "SharedDialogue", row);
                else if (row.Id == "action:preset-filters") Add(presets, "SharedFilters", row);
                else if (row.Id.StartsWith("action:preset-", StringComparison.Ordinal)) Add(presets, "Style", row);
                else if (row.Id == "action:language" || row.Id == "group:bilingual-subtitles") Add(language, "Language", row);
                else if (row.Id == "group:voice-range" || e == Settings.DistanceOrigin || e == Settings.DynamicHearingRangeEnabled) Add(hearing, "Hearing", row);
                else if (e == Settings.StreamerModeEnabled || e == Settings.StreamerMaskStyle) Add(streamer, "Streamer", row);
                else if (e == Settings.CombatSubtitleEnabled || e == Settings.CombatSubtitleOnFire ||
                    e?.Definition.Key.StartsWith("瞄准简化 ", StringComparison.Ordinal) == true) Add(combat, "Combat", row);
                else if (e == Settings.SubtitleEffectsEnabled || e == Settings.SubtitleTremorEffect ||
                    e == Settings.SubtitleStunEffect || e == Settings.SubtitleTinnitusBlur) Add(effects, "Effects", row);
                else if (e?.Definition.Key == "接管游戏原生字幕") Add(compat, "Compat", row);
                else if (section.Key == Settings.InterfaceSection || section.Key == Settings.GeneralSection)
                    Add(system, e == Settings.ShowAdvancedOptions || e == Settings.ShowDeveloperOptions ? "OptionLevels" : "System", row);
                else
                {
                    int ch = GetCategorySortOrder(section.Key) / 100 - 2;
                    if (ch < 0 || ch > 2) { Add(compat, "Compat", row); continue; }
                    if (section.Key.EndsWith("颜色", StringComparison.Ordinal) || row.Id.StartsWith("group:ai-role-visibility:", StringComparison.Ordinal))
                    {
                        int part = row.IsGroup ? 0 : section.Key.EndsWith("文本颜色", StringComparison.Ordinal) ? 2 : 1;
                        _roleOptions.Add((ch, part, row));
                        if (ch == _roleChannel)
                        {
                            row.Tier = LayoutTier.Basic;
                            Add(roles, RolePart(part), row);
                        }
                        continue;
                    }
                    bool basic = basics.Contains(e);
                    if (basic) row.Tier = LayoutTier.Basic;
                    if (e == Settings.SubtitleLayoutAnchor) row.Name = PlayerText("Position");
                    string block = ChannelBlock(e);
                    Add(channels[ch], block, row);
                }
            }
            foreach (var page in _categories)
            {
                page.Rows = page.Rows.OrderBy(Order).ToList();
                int Order(LayoutRow block)
                {
                    if (!page.Section.StartsWith("channel", StringComparison.Ordinal)) return 0;
                    string key = block.Id.Substring(block.Id.LastIndexOf('/') + 1);
                    return Array.IndexOf(ChannelOrder, key);
                }
                if (page == roles) Collect(page.Rows.Where(IsRolePart).ToList(), page.Entries);
                else Collect(page.Rows, page.Entries);
            }
            void Collect(List<LayoutRow> rows, List<ConfigEntryBase> entries)
            {
                if (rows == null) return;
                foreach (var row in rows)
                {
                    if (_layoutOptions.TryGetValue(row.Id, out var item) && item.Entry != null &&
                        (item.DefaultTier != LayoutTier.Developer || _showDeveloperOptions))
                    {
                        entries.Add(item.Entry);
                        if (item.RelatedEntries != null) entries.AddRange(item.RelatedEntries);
                    }
                    Collect(row.Children, entries);
                }
            }
            _categories.RemoveAll(c => c.Section != Library && c.Section != "EffectDemo" && c.Rows.Count == 0);
        }

        private static readonly string[] ChannelOrder =
            { "Channels", "Typography", "Placement", "Content", "Timing", "Decoration", "Motion", "More" };

        // Classify the parent entry. Its dependent controls keep their own gates and reset behavior.
        private static string ChannelBlock(ConfigEntryBase entry)
        {
            if (entry == null) return "More";
            if (entry == Settings.SubtitleFontSize || entry == Settings.DanmakuFontSize || entry == Settings.World3DFontSize ||
                entry == Settings.SubtitleFontBold || entry == Settings.DanmakuFontBold || entry == Settings.World3DFontBold ||
                entry == Settings.SubtitleFontItalic || entry == Settings.DanmakuFontItalic || entry == Settings.World3DFontItalic ||
                entry == Settings.SubtitleAlignment || entry == Settings.World3DAlignment ||
                entry.Definition.Key.Contains("字体")) return "Typography";
            if (entry == Settings.SubtitleBgEnabled || entry == Settings.World3DBGEnabled || entry == Settings.DanmakuOpacity ||
                entry.Definition.Key.Contains("背景") || entry.Definition.Key.Contains("描边") ||
                entry.Definition.Key.Contains("阴影") || entry.Definition.Key.Contains("投影")) return "Decoration";
            if (entry == Settings.SubtitleLayoutAnchor || entry == Settings.SubtitleCustomPositionX || entry == Settings.SubtitleCustomPositionY ||
                entry == Settings.SubtitleMaxVisibleLines ||
                entry == Settings.SubtitleMaxLineChars || entry == Settings.SubtitleWrap || entry == Settings.World3DWrap ||
                entry == Settings.DanmakuLanes || entry == Settings.DanmakuTopOffsetPercent || entry == Settings.DanmakuAreaMaxPercent ||
                entry == Settings.DanmakuLaneVerticalSpacingPx || entry == Settings.World3DVerticalOffsetY ||
                entry == Settings.World3DWorldScale || entry == Settings.World3DOverlayEnabled || entry == Settings.World3DFacePlayer ||
                entry == Settings.World3DStackMaxLines || entry == Settings.World3DStackOffsetY || entry == Settings.World3DMaxWidthPx ||
                entry == Settings.World3DMaxVisibleCharacters || entry.Definition.Key.Contains("布局")) return "Placement";
            if (entry == Settings.SubtitleReadingTimeEnabled || entry == Settings.SubtitleDisplayDelaySec ||
                entry == Settings.World3DDisplayDelaySec || entry == Settings.World3DMaxDurationSec ||
                entry == Settings.DanmakuSpawnDelaySec || entry == Settings.DanmakuMinGapPx ||
                entry == Settings.DanmakuDensityMultiplier || entry == Settings.DanmakuSpeed ||
                entry == Settings.DanmakuLengthSpeedEnabled) return "Timing";
            if (entry == Settings.SubtitleAnimationEnabled || entry == Settings.SubtitleMarqueeEnabled ||
                entry == Settings.SubtitleLongLineMarqueeEnabled || entry == Settings.World3DSmoothingEnabled ||
                entry == Settings.World3DShrinkWithDistance || entry == Settings.World3DDistanceScaleEnabled ||
                entry == Settings.World3DFadeInSec || entry == Settings.World3DFadeOutSec) return "Motion";
            if (entry == Settings.SubtitleRolePriorityEnabled || entry == Settings.EnableMapBroadcastSubtitle ||
                entry == Settings.EnableMapBroadcastDanmaku || entry == Settings.World3DShowSelf ||
                entry.Definition.Key.Contains("显示") || entry.Definition.Key.Contains("丧尸") ||
                entry.Definition.Key.Contains("称谓") || entry.Definition.Key.Contains("称呼")) return "Content";
            return SettingControlFactory.GetCmAttributes(entry)?.IsAdvanced == true ? "More" : "Content";
        }

        private static string RolePart(int part) => part == 0 ? "Visibility" : part == 1 ? "Names" : "Lines";
        private bool IsRolePart(LayoutRow block) => block.Id.EndsWith("/" + RolePart(_roleView), StringComparison.Ordinal);

        private static void Caption(RectTransform parent, string title, float height = 38)
        {
            var bar = UiWidgets.CreateRect(parent, "Section", Vector2.zero, Vector2.right, Vector2.zero, Vector2.zero);
            var layout = bar.gameObject.AddComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = height;
            bool section = height == 38;
            if (section)
            {
                bar.gameObject.AddComponent<Image>().color = ShellHeader;
                DrawIcon(bar, "key-value", 24, 23, Gold);
            }
            var text = UiWidgets.CreateText(bar, "Label", title, section ? 19 : 15, TextAnchor.MiddleLeft,
                new Vector2(section ? 47 : 14, 0), new Vector2(-8, 0));
            text.color = section ? Gold : Muted;
            text.fontStyle = section ? FontStyle.Bold : FontStyle.Normal;
            Fit(text, section ? 19 : 15);
            text.supportRichText = false;
        }

        private void BuildPlayerPage(Category page)
        {
            if (page.Section == Settings.DebugSection) BuildPerformancePanel();
            if (page.Section == "EffectDemo")
            {
                _resetCatLabel.transform.parent.gameObject.SetActive(false);
                Caption(_centerContent, PlayerText("EffectDemo"));
                var names = EffectNames();
                var buttons = new Button[names.Length];
                void Choose(DialogueEffectKind kind)
                {
                    _demoKind = kind;
                    for (int i = 0; i < buttons.Length; i++)
                        UiWidgets.SetDialogueRowColor(buttons[i], i + 1 == (int)kind ? UiWidgets.DialogueSelected : ShellHeader);
                    _previewPanel.SetDemo(kind);
                }
                RectTransform row = null;
                for (int i = 0; i < names.Length; i++)
                {
                    int col = i % 2;
                    if (col == 0)
                    {
                        row = UiWidgets.CreateRect(_centerContent, "Effects", Vector2.zero, Vector2.right, Vector2.zero, Vector2.zero);
                        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 55;
                    }
                    var kind = (DialogueEffectKind)(i + 1);
                    buttons[i] = DialogueButton(row, kind.ToString(), names[i], new Vector2(.5f*col,0),
                        new Vector2(.5f*(col+1),1), new Vector2(2,2), new Vector2(-2,-2));
                    Fit(buttons[i].GetComponentInChildren<Text>(true), 18);
                    buttons[i].onClick.AddManagedListener(() => Choose(kind));
                }
                Choose(_demoKind);
                Caption(_centerContent, PlayerText("DemoHelp"), 74);
                return;
            }
            if (page.Section == Roles)
            {
                void Tabs(bool channels)
                {
                    var bar = UiWidgets.CreateRect(_centerContent, "Tabs", Vector2.zero, Vector2.right, Vector2.zero, Vector2.zero);
                    bar.gameObject.AddComponent<LayoutElement>().preferredHeight = 36;
                    for (int i = 0; i < 3; ++i)
                    {
                        int index = i;
                        var tab = DialogueTab(bar, "Channel", channels ? ChannelTitle(i) : PlayerText(RolePart(i)), i);
                        bool active = i == (channels ? _roleChannel : _roleView);
                        if (channels)
                        {
                            DecorateTab(tab, TabIcon("channel" + i));
                            StyleTab(tab, active);
                        }
                        else if (active) UiWidgets.SetDialogueRowColor(tab, UiWidgets.DialogueSelected);
                        tab.onClick.AddManagedListener(() =>
                        {
                            if (index == (channels ? _roleChannel : _roleView)) return;
                            if (channels) _roleChannel = index;
                            else _roleView = index;
                            RebuildCategoryNavigation();
                            FadePage(_centerContent);
                        });
                    }
                }
                Tabs(true);
                Tabs(false);
            }
            foreach (var block in page.Rows)
            {
                if (page.Section == Roles && !IsRolePart(block)) continue;
                if (block.Id.EndsWith("/More", StringComparison.Ordinal) && !_showAdvancedOptions)
                {
                    DrawOptions(new List<LayoutRow> { block });
                    continue;
                }
                Caption(_centerContent, block.Name);
                if (!_showAdvancedOptions && page.Section.StartsWith("channel", StringComparison.Ordinal))
                {
                    // Keep fine adjustments in context, under the corresponding basic controls.
                    var fine = new LayoutRow { Id = block.Id + "/More", Name = PlayerText("More") };
                    var common = new List<LayoutRow>();
                    foreach (var row in block.Children)
                    {
                        _layoutOptions.TryGetValue(row.Id, out var option);
                        if (SettingControlFactory.EffectiveTier(row, option) == LayoutTier.Advanced) fine.GetChildren().Add(row);
                        else common.Add(row);
                    }
                    if (fine.Children != null) common.Add(fine);
                    DrawOptions(common);
                }
                else if (block.Children.Count == 1 && block.Children[0].IsGroup)
                    DrawOptions(block.Children[0].Children, block.Children[0].Id == "group:bilingual-subtitles");
                else DrawOptions(block.Children);
            }
            if (page.Section == "Presets" || page.Section == Quick)
                Caption(_centerContent, PlayerText("PresetHint"), 44);
            if (page.Section == "Language") Caption(_centerContent, I18n.Text("Bilingual.CoverageHint", ""), 50);
        }

        private void DrawOptions(List<LayoutRow> rows, bool bilingual = false) =>
            SettingControlFactory.BuildLayoutRows(rows, _layoutOptions, _centerContent, true, _showDeveloperOptions,
                SetHint, RefreshCurrentCategoryKeepScroll, bilingual);

        private void SearchSettings()
        {
            _searchAt = -1;
            _previewPanel.SetDemo(null);
            string q = _settingsSearch.text.Trim();
            if (q.Length == 0) { SelectCategory(Math.Max(0, _currentCategory)); return; }
            HideFloatingHintInstance();
            UiWidgets.ClearChildren(_centerContent);
            _resetCatLabel.transform.parent.gameObject.SetActive(false);
            _currentCategoryTitle.text = PlayerText("Results");
            bool Match(string s) => s?.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
            var seen = new HashSet<string>();
            bool Matches(LayoutRow row)
            {
                if (_layoutOptions.TryGetValue(row.Id, out var o) && o.DefaultTier == LayoutTier.Developer && !_showDeveloperOptions)
                    return false;
                bool child = row.Children?.Any(Matches) == true;
                if (child) SettingControlFactory.ExpandLayoutGroup(row.Id);
                return child || Match(SettingControlFactory.LayoutTitle(row, o)) || Match(o?.Title) || Match(o?.Entry?.Definition.Key)
                    || (o?.Entry == Settings.SubtitleFontSize && Match(PlayerText("Size")));
            }
            foreach (var p in _categories)
            {
                if (p.Section == Quick) continue;
                if (p.Section == Roles)
                {
                    // Jump to the matching tab instead of constructing all RGBA editors for every keystroke.
                    foreach (var group in _roleOptions.GroupBy(o => (o.Channel, o.Part)))
                    {
                        var target = group.Key;
                        string title = ChannelTitle(target.Channel) + "  /  " + PlayerText(RolePart(target.Part));
                        if (!Match(title) && !Match(p.DisplayName) && !group.Any(o => Matches(o.Row))) continue;
                        var jump = UiWidgets.InstantiateButton(_catBtnTpl, _centerContent, title,
                            new Vector2(10,0), new Vector2(-6,0), true, 35);
                        UseButtonIcon(jump, "chevron-right", size: 17);
                        jump.onClick.AddManagedListener(() =>
                        {
                            _roleChannel = target.Channel;
                            _roleView = target.Part;
                            _settingsSearch.SetTextWithoutNotify("");
                            _currentCategory = _categories.FindIndex(c => c.Section == Roles);
                            RebuildCategoryNavigation();
                        });
                    }
                    continue;
                }
                if (p.Section == Library && (Match(p.DisplayName) || Match(PlayerText("AllVoices"))))
                {
                    DrawOptions(new List<LayoutRow> { new LayoutRow { Id = "action:custom-dialogue" } });
                    continue;
                }
                var hits = p.Rows.SelectMany(b => b.Children).Where(r => (Matches(r) || Match(p.DisplayName)) && seen.Add(r.Id)).ToList();
                if (hits.Count == 0) continue;
                Caption(_centerContent, p.DisplayName);
                DrawOptions(hits);
            }
            if (_centerContent.childCount == 0) Caption(_centerContent, PlayerText("NoResults"), 50);
            _centerScroll.verticalNormalizedPosition = 1f;
            LayoutRebuilder.ForceRebuildLayoutImmediate(_centerContent);
        }

        private void BuildLanguageShortcut(RectTransform top)
        {
            _languageBar = UiWidgets.CreateRect(top, "Language", Vector2.right, Vector2.one,
                new Vector2(-366,9), new Vector2(-18,-9));
            _languageBar.gameObject.AddComponent<Image>().color = UiWidgets.DialoguePanel;
            SyncLanguageShortcut();
        }

        private void SyncLanguageShortcut()
        {
            if (_languageBar == null) return;
            UiWidgets.ClearChildren(_languageBar);
            var languages = I18n.ScanLanguages();
            // The signpost and each language's native name stay readable after an accidental switch.
            var label = UiWidgets.CreateText(_languageBar, "LanguageLabel", "Language", 14, TextAnchor.MiddleLeft,
                new Vector2(9,0), new Vector2(-260,0));
            label.color = UiWidgets.DialogueAccent;
            label.fontStyle = FontStyle.Bold;
            var choices = UiWidgets.CreateRect(_languageBar, "Choices", Vector2.zero, Vector2.one,
                new Vector2(88,1), new Vector2(-1,-1));
            if (languages.Length <= 3)
            {
                for (int i = 0; i < languages.Length; ++i)
                {
                    string code = languages[i];
                    var button = DialogueButton(choices, code, SettingControlFactory.LanguageDisplayName(code),
                        new Vector2((float)i/languages.Length,0), new Vector2((float)(i+1)/languages.Length,1),
                        new Vector2(1,0), new Vector2(-1,0));
                    if (string.Equals(code, I18n.CurrentLanguage, StringComparison.OrdinalIgnoreCase))
                    {
                        UiWidgets.SetDialogueRowColor(button, UiWidgets.DialogueSelected);
                        button.GetComponentInChildren<Text>(true).color = UiWidgets.DialogueAccent;
                    }
                    button.onClick.AddManagedListener(() => Settings.UiLanguage.Value = code);
                }
                return;
            }
            var picker = SettingControlFactory.CreatePicker(choices);
            var options = picker.options;
            foreach (string lang in languages)
                options.Add(new Dropdown.OptionData(SettingControlFactory.LanguageDisplayName(lang)));
            int selected = Array.FindIndex(languages, l => string.Equals(l, I18n.CurrentLanguage, StringComparison.OrdinalIgnoreCase));
            picker.SetValueWithoutNotify(Math.Max(0, selected));
            picker.RefreshShownValue();
            picker.onValueChanged.AddManagedListener<int>(i =>
            {
                if (i >= 0 && i < languages.Length) Settings.UiLanguage.Value = languages[i];
            });
        }
    }
}
