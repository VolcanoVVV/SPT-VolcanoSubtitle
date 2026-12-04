using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Subtitle.Config;
using Subtitle.Utils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using LayoutOption = Subtitle.SettingsUI.SettingControlFactory.LayoutOption;

namespace Subtitle.SettingsUI
{
    public partial class SettingsWindow
    {
        private SettingsLayout _appliedLayout;
        private Dictionary<string, LayoutOption> _layoutOptions;
        private SettingsLayout _layoutDraft;
        private Dictionary<string, LayoutOption> _editorOptions;
        private LayoutSection _editorSection;
        private LayoutRow _editorRow;
        private Button _openLayoutEditor;
        private RectTransform _layoutEditor, _layoutSections, _layoutRows, _layoutInspector;
        private ScrollRect _layoutSectionScroll, _layoutRowScroll;
        private InputField _layoutTemplateName, _layoutSearch;
        private Button _addLayoutOptionGroup;
        private Text _layoutStatus;
        private readonly HashSet<string> _collapsedLayoutRows = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _collapsedLayoutSections = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<int, LayoutDropTarget> _layoutDropTargets = new Dictionary<int, LayoutDropTarget>();
        private readonly Dictionary<string, Text> _layoutLabels = new Dictionary<string, Text>(StringComparer.Ordinal);
        private LayoutDropTarget _layoutDrag, _layoutHover;
        private bool _layoutDropAfter, _layoutDropInside;

        private sealed class LayoutDropTarget
        {
            internal LayoutSection Section;
            internal LayoutRow Row;
            internal RectTransform Rect;
            internal Image Background;
            internal RectTransform DropLine;
            internal Color NormalColor;
        }

        private void LoadSettingsLayout()
        {
            foreach (string file in new[] { SettingsLayoutStore.ActivePath, SettingsLayoutStore.DefaultPath })
            {
                try
                {
                    if (!File.Exists(file)) continue;
                    _appliedLayout = ReadSettingsLayout(file);
                    return;
                }
                catch (Exception error)
                {
                    Plugin.Log?.LogWarning("[Settings layout] " + file + ": " + error.Message);
                }
            }
        }

        private static SettingsLayout ReadSettingsLayout(string file)
        {
            var layout = SettingsLayoutStore.Read(file);
            if (layout.Version == 1) GroupDefaultSections(layout);
            return layout;
        }

        private static string DefaultSectionGroupId(string section)
        {
            switch (GetCategorySortOrder(section) / 100)
            {
                case 2: return "section-group:subtitle";
                case 3: return "section-group:danmaku";
                case 4: return "section-group:world3d";
                default: return null;
            }
        }

        private static void GroupDefaultSections(SettingsLayout layout)
        {
            var sections = layout.Sections;
            for (int i = 0; i < sections.Count; i++)
            {
                string id = DefaultSectionGroupId(sections[i].Id);
                if (id == null || sections.FindIndex(section => DefaultSectionGroupId(section.Id) == id) != i) continue;
                int last = sections.FindLastIndex(section => DefaultSectionGroupId(section.Id) == id);
                var children = sections.GetRange(i, last - i + 1);
                if (children.Any(section => DefaultSectionGroupId(section.Id) != id)) continue;
                sections.RemoveRange(i, children.Count);
                sections.Insert(i, new LayoutSection { Id = id, Children = children });
            }
            layout.Version = 2;
        }

        private SettingsLayout DescribeFactoryLayout(out Dictionary<string, LayoutOption> options)
        {
            var defaults = SettingControlFactory.DescribeLayout(out options);
            defaults.Sections.Sort((a, b) =>
            {
                int order = GetCategorySortOrder(a.Id).CompareTo(GetCategorySortOrder(b.Id));
                return order == 0 ? string.CompareOrdinal(a.Id, b.Id) : order;
            });
            GroupDefaultSections(defaults);
            return defaults;
        }

        private void BuildCustomCategories()
        {
            _appliedLayout.AddMissingOptions(DescribeFactoryLayout(out _layoutOptions));
            foreach (var section in _appliedLayout.AllSections())
            {
                var category = new Category { Section = section.Id, DisplayName = LayoutSectionName(section),
                    Entries = new List<BepInEx.Configuration.ConfigEntryBase>(), Layout = section,
                    SortOrder = GetCategorySortOrder(section.Id) };
                void AddVisibleEntries(List<LayoutRow> rows)
                {
                    if (rows == null) return;
                    foreach (var row in rows)
                    {
                        if (_layoutOptions.TryGetValue(row.Id, out var option))
                        {
                            var tier = SettingControlFactory.EffectiveTier(row, option);
                            if (option.Entry != null && (tier == LayoutTier.Basic ||
                                (tier == LayoutTier.Advanced ? _showAdvancedOptions : _showDeveloperOptions)))
                            {
                                category.Entries.Add(option.Entry);
                                if (option.RelatedEntries != null) category.Entries.AddRange(option.RelatedEntries);
                            }
                        }
                        AddVisibleEntries(row.Children);
                    }
                }
                AddVisibleEntries(section.Rows);
                if (section.Rows.Any(row => SettingControlFactory.LayoutRowVisible(row, _layoutOptions,
                    _showAdvancedOptions, _showDeveloperOptions)))
                    _categories.Add(category);
            }
        }

        private static string LayoutSectionName(LayoutSection section)
        {
            if (section.Name != null) return section.Name;
            switch (section.Id)
            {
                case "section-group:subtitle": return I18n.Text("PhraseFilter.Channel.Subtitle", "字幕");
                case "section-group:danmaku": return I18n.Text("PhraseFilter.Channel.Danmaku", "弹幕");
                case "section-group:world3d": return I18n.Text("PhraseFilter.Channel.World3D", "3D气泡");
            }
            if (section.IsGroup) return I18n.Text("Layout.UntitledSectionGroup", "新板块分组");
            return section.Id.StartsWith("custom:", StringComparison.Ordinal)
                ? I18n.Text("Layout.UntitledSection", "新板块")
                : I18n.Category(section.Id, FormatSectionName(section.Id));
        }

        private void BuildLayoutEditorButton(RectTransform top)
        {
            _openLayoutEditor = DialogueButton(top, "EditLayout", I18n.Text("Layout.Edit", "编辑选项布局"),
                Vector2.right, Vector2.one, new Vector2(-332f, 6f), new Vector2(-185f, -6f));
            _openLayoutEditor.onClick.AddManagedListener(OpenLayoutEditor);
            UpdateLayoutEditorButton();
        }

        private void UpdateLayoutEditorButton()
        {
            if (_openLayoutEditor == null) return;
            _openLayoutEditor.gameObject.SetActive(_showDeveloperOptions);
            _openLayoutEditor.GetComponentInChildren<Text>(true).text = I18n.Text("Layout.Edit", "编辑选项布局");
            if (!_showDeveloperOptions) CloseLayoutEditor();
        }

        private void OpenLayoutEditor()
        {
            if (!_showDeveloperOptions || _layoutEditor != null) return;
            CloseCustomDialogue();
            HideFloatingHintInstance();
            var defaults = DescribeFactoryLayout(out _editorOptions);
            _layoutDraft = _appliedLayout == null ? defaults : SettingsLayout.Parse(_appliedLayout.ToJson());
            _layoutDraft.AddMissingOptions(defaults);
            _editorSection = _layoutDraft.AllSections().FirstOrDefault(s =>
                _currentCategory >= 0 && _currentCategory < _categories.Count && _categories[_currentCategory].Section == s.Id)
                ?? _layoutDraft.Sections.FirstOrDefault();
            _collapsedLayoutRows.Clear();
            _collapsedLayoutSections.Clear();
            BuildLayoutEditor();
            RefreshLayoutLists();
            RefreshLayoutInspector();
        }

        private void CloseLayoutEditor()
        {
            if (_layoutEditor == null) return;
            CancelLayoutDrag();
            _layoutEditor.gameObject.SetActive(false);
            Destroy(_layoutEditor.gameObject);
            _layoutEditor = null;
            _layoutDraft = null;
            _editorOptions = null;
            _editorRow = null;
            _editorSection = null;
            _layoutDropTargets.Clear();
            _layoutLabels.Clear();
        }

        private void BuildLayoutEditor()
        {
            _layoutEditor = UiWidgets.CreateRect(_windowRt, "LayoutEditor", Vector2.zero, Vector2.one,
                new Vector2(8f, 8f), new Vector2(-8f, -44f));
            _layoutEditor.gameObject.AddComponent<Image>().color = UiWidgets.DialogueWindow;
            RectTransform toolbar = UiWidgets.CreateRect(_layoutEditor, "LayoutToolbar", Vector2.up, Vector2.one,
                new Vector2(4f, -38f), new Vector2(-4f, -4f));
            var tools = toolbar.gameObject.AddComponent<HorizontalLayoutGroup>();
            tools.childControlWidth = tools.childControlHeight = true;
            tools.childForceExpandWidth = false;
            tools.spacing = 4f;
            _layoutTemplateName = DialogueField(toolbar, "TemplateName", I18n.Text("Layout.TemplateName", "模板文件名"),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _layoutTemplateName.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            _layoutTemplateName.text = "MyLayout";
            LayoutToolbarButton(toolbar, "‹", 29f, () => CycleLayoutTemplate(-1));
            LayoutToolbarButton(toolbar, "›", 29f, () => CycleLayoutTemplate(1));
            LayoutToolbarButton(toolbar, I18n.Text("Layout.Import", "导入"), 82f, () => LoadLayoutDraft(false));
            LayoutToolbarButton(toolbar, I18n.Text("Layout.Export", "导出"), 82f, ExportLayoutDraft);
            LayoutToolbarButton(toolbar, I18n.Text("Layout.LoadDefault", "载入默认"), 130f, () => LoadLayoutDraft(true));
            LayoutToolbarButton(toolbar, I18n.Text("Layout.Apply", "保存并应用"), 126f, ApplyLayoutDraft);
            LayoutToolbarButton(toolbar, I18n.Text("Layout.Cancel", "取消"), 78f, CloseLayoutEditor);

            var left = LayoutColumn("LayoutSections", 0f, .23f);
            var center = LayoutColumn("LayoutOptions", .23f, .73f);
            _layoutInspector = LayoutColumn("LayoutInspector", .73f, 1f);
            var leftTop = LayoutColumnTop(left);
            var addSection = DialogueButton(leftTop, "AddSection", I18n.Text("Layout.NewSection", "＋ 板块"),
                Vector2.zero, new Vector2(.5f, 1f), Vector2.zero, new Vector2(-2f, 0f));
            addSection.onClick.AddManagedListener(AddLayoutSection);
            var addSectionGroup = DialogueButton(leftTop, "AddSectionGroup", I18n.Text("Layout.NewSectionGroup", "＋ 板块分组"),
                new Vector2(.5f, 0f), Vector2.one, new Vector2(2f, 0f), Vector2.zero);
            addSectionGroup.onClick.AddManagedListener(AddLayoutSectionGroup);
            var centerTop = LayoutColumnTop(center);
            _layoutSearch = DialogueField(centerTop, "FindOption", I18n.Text("Layout.Search", "搜索选项"),
                Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-106f, 0f));
            _layoutSearch.onValueChanged.AddManagedListener((string _) => RefreshLayoutLists(resetScroll: true));
            _addLayoutOptionGroup = DialogueButton(centerTop, "AddGroup", I18n.Text("Layout.NewGroup", "＋ 分组"),
                Vector2.right, Vector2.one, new Vector2(-102f, 0f), Vector2.zero);
            _addLayoutOptionGroup.onClick.AddManagedListener(AddLayoutGroup);
            MakeLayoutScroll(left, out _layoutSectionScroll, out _layoutSections);
            MakeLayoutScroll(center, out _layoutRowScroll, out _layoutRows);
            _layoutStatus = UiWidgets.CreateText(_layoutEditor, "LayoutStatus",
                I18n.Text("Layout.DragHint", "拖动 ≡ 排序。拖到分组中央可收纳，拖到上沿或下沿可放在分组外侧。"),
                13, TextAnchor.MiddleLeft, new Vector2(8f, 0f), new Vector2(-8f, 30f));
            _layoutStatus.rectTransform.anchorMax = Vector2.right;
            _layoutStatus.rectTransform.offsetMax = new Vector2(-8f, 30f);
            _layoutStatus.raycastTarget = false;
        }

        private RectTransform LayoutColumn(string name, float left, float right)
        {
            var rect = UiWidgets.CreateRect(_layoutEditor, name, new Vector2(left, 0f), new Vector2(right, 1f),
                new Vector2(4f, 34f), new Vector2(-4f, -44f));
            rect.gameObject.AddComponent<Image>().color = UiWidgets.DialoguePanel;
            return rect;
        }

        private static RectTransform LayoutColumnTop(RectTransform parent) =>
            UiWidgets.CreateRect(parent, "Header", Vector2.up, Vector2.one, new Vector2(6f, -34f), new Vector2(-6f, -6f));

        private static void MakeLayoutScroll(RectTransform parent, out ScrollRect scroll, out RectTransform rows)
        {
            var region = UiWidgets.CreateRect(parent, "LayoutList", Vector2.zero, Vector2.one,
                Vector2.zero, new Vector2(0f, -36f));
            UiWidgets.MakeScrollWithContent(region, out scroll, out rows, true);
        }

        private static void LayoutToolbarButton(RectTransform parent, string label, float width, Action click)
        {
            var button = DialogueButton(parent, "LayoutTool", label, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var size = button.gameObject.AddComponent<LayoutElement>();
            size.minWidth = size.preferredWidth = width;
            button.onClick.AddManagedListener(click);
        }

        private void RefreshLayoutLists(bool resetScroll = false)
        {
            if (_layoutEditor == null) return;
            float leftScroll = _layoutSectionScroll.verticalNormalizedPosition;
            float rowScroll = _layoutRowScroll.verticalNormalizedPosition;
            CancelLayoutDrag();
            _layoutDropTargets.Clear();
            _layoutLabels.Clear();
            UiWidgets.ClearChildren(_layoutSections);
            UiWidgets.ClearChildren(_layoutRows);
            foreach (var section in _layoutDraft.Sections)
            {
                AddLayoutListRow(_layoutSections, section, null, 0);
                if (section.Children != null && !_collapsedLayoutSections.Contains(section.Id))
                    foreach (var child in section.Children) AddLayoutListRow(_layoutSections, child, null, 1);
            }
            string query = _layoutSearch.text.Trim();
            _addLayoutOptionGroup.interactable = _editorSection != null && !_editorSection.IsGroup;
            if (_addLayoutOptionGroup.interactable) AddLayoutTree(_editorSection.Rows, query, 0);
            Canvas.ForceUpdateCanvases();
            _layoutSectionScroll.verticalNormalizedPosition = leftScroll;
            _layoutRowScroll.verticalNormalizedPosition = resetScroll ? 1f : rowScroll;
        }

        private bool LayoutMatches(LayoutRow row, string query)
        {
            if (query.Length == 0) return true;
            _editorOptions.TryGetValue(row.Id, out var option);
            return SettingControlFactory.LayoutTitle(row, option).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                row.Id.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                row.Children?.Any(child => LayoutMatches(child, query)) == true;
        }

        private void AddLayoutTree(List<LayoutRow> rows, string query, int depth)
        {
            foreach (var row in rows)
            {
                if (!LayoutMatches(row, query)) continue;
                AddLayoutListRow(_layoutRows, _editorSection, row, depth);
                if (row.Children?.Count > 0 && (query.Length > 0 || !_collapsedLayoutRows.Contains(row.Id)))
                    AddLayoutTree(row.Children, query, depth + 1);
            }
        }

        private void AddLayoutListRow(RectTransform list, LayoutSection section, LayoutRow row, int depth)
        {
            var rect = UiWidgets.CreateDialogueGroupRow(list);
            var layout = rect.GetComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(depth * 14, 2, 0, 0);
            // 这些按钮只定义了宽度，让布局组为它们分配整行高度。
            layout.childForceExpandHeight = true;
            var background = rect.gameObject.AddComponent<Image>();
            bool selected = section == _editorSection && row == _editorRow;
            background.color = selected ? UiWidgets.DialogueSelected : UiWidgets.DialogueRow;
            var target = new LayoutDropTarget { Section = section, Row = row, Rect = rect, NormalColor = background.color };
            _layoutDropTargets.Add(rect.GetInstanceID(), target);

            var handle = DialogueButton(rect, "Reorder", "≡", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            handle.gameObject.AddComponent<LayoutElement>().minWidth = 26f;
            BindLayoutDrag(handle.gameObject, target);
            if (row == null ? section.IsGroup : row.Children?.Count > 0)
            {
                var collapsed = row == null ? _collapsedLayoutSections : _collapsedLayoutRows;
                string id = row?.Id ?? section.Id;
                bool expanded = !collapsed.Contains(id);
                var toggle = DialogueButton(rect, "Fold", expanded ? "▼" : "▶",
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                toggle.gameObject.AddComponent<LayoutElement>().minWidth = 24f;
                toggle.onClick.AddManagedListener(() =>
                {
                    if (!collapsed.Add(id)) collapsed.Remove(id);
                    RefreshLayoutLists();
                });
            }
            string name = row == null ? LayoutSectionName(section) : EditorLayoutTitle(row);
            var button = DialogueButton(rect, "Select", name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            button.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            target.Background = button.GetComponent<Image>();
            target.Background.color = target.NormalColor;
            target.DropLine = UiWidgets.CreateRect(rect, "DropPosition", Vector2.up, Vector2.one,
                new Vector2(2f, -2f), new Vector2(-2f, 0f));
            target.DropLine.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var line = target.DropLine.gameObject.AddComponent<Image>();
            line.color = UiWidgets.DialogueAccent;
            line.raycastTarget = false;
            target.DropLine.gameObject.SetActive(false);
            var label = button.GetComponentInChildren<Text>(true);
            label.alignment = TextAnchor.MiddleLeft;
            label.supportRichText = false;
            _layoutLabels[(row == null ? "section:" : "row:") + (row?.Id ?? section.Id)] = label;
            button.onClick.AddManagedListener(() =>
            {
                bool switched = _editorSection != section;
                _editorSection = section;
                _editorRow = row;
                RefreshLayoutLists(switched);
                RefreshLayoutInspector();
            });
        }

        private string EditorLayoutTitle(LayoutRow row)
        {
            _editorOptions.TryGetValue(row.Id, out var option);
            string title = SettingControlFactory.LayoutTitle(row, option);
            var tier = SettingControlFactory.EffectiveTier(row, option);
            return tier == LayoutTier.Basic ? title : LayoutTierName(tier) + " · " + title;
        }

        private static string LayoutTierName(LayoutTier tier)
        {
            switch (tier)
            {
                case LayoutTier.Advanced: return I18n.Text("Layout.Advanced", "进阶");
                case LayoutTier.Developer: return I18n.Text("Layout.Developer", "开发者");
                default: return I18n.Text("Layout.Basic", "普通");
            }
        }

        private void RefreshLayoutInspector()
        {
            if (_layoutInspector == null) return;
            UiWidgets.ClearChildren(_layoutInspector);
            var section = _editorSection;
            var row = _editorRow;
            if (section == null) return;
            LayoutOption option = null;
            if (row != null) _editorOptions.TryGetValue(row.Id, out option);
            var field = DialogueField(_layoutInspector, "LayoutName", I18n.Text("Layout.Name", "显示名称"),
                Vector2.up, Vector2.one, new Vector2(8f, -38f), new Vector2(-8f, -8f));
            field.SetTextWithoutNotify(row == null ? section.Name ?? "" : row.Name ?? "");
            field.onEndEdit.AddManagedListener((string value) =>
            {
                string name = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
                if (row == null) section.Name = name;
                else row.Name = name;
                if (_layoutLabels.TryGetValue((row == null ? "section:" : "row:") + (row?.Id ?? section.Id), out var text))
                    text.text = row == null ? LayoutSectionName(section) : EditorLayoutTitle(row);
            });
            var help = UiWidgets.CreateText(_layoutInspector, "NameHint",
                I18n.Text("Layout.NameHint", "清空名称可恢复本地化名称。"), 12, TextAnchor.UpperLeft,
                new Vector2(8f, -81f), new Vector2(-8f, -45f));
            help.rectTransform.anchorMin = Vector2.up;
            help.rectTransform.anchorMax = Vector2.one;
            help.rectTransform.offsetMin = new Vector2(8f, -81f);
            help.rectTransform.offsetMax = new Vector2(-8f, -45f);

            if (row != null && !row.IsGroup && option?.FixedTier != true)
            {
                string TierLabel() => I18n.Format("Layout.Tier", "级别 · {0}", row.Tier.HasValue
                    ? LayoutTierName(row.Tier.Value)
                    : I18n.Format("Layout.DefaultTier", "默认（{0}）", LayoutTierName(SettingControlFactory.EffectiveTier(row, option))));
                var tier = InspectorLayoutButton("Tier", TierLabel(), 82f, () =>
                {
                    row.Tier = !row.Tier.HasValue ? (LayoutTier?)LayoutTier.Basic :
                        row.Tier == LayoutTier.Developer ? null : (LayoutTier?)((int)row.Tier.Value + 1);
                    RefreshLayoutLists();
                    RefreshLayoutInspector();
                });
                tier.GetComponentInChildren<Text>(true).supportRichText = false;
            }
            if (row?.IsGroup == true)
            {
                InspectorLayoutButton("Ungroup", I18n.Text("Layout.Ungroup", "解散分组"), 120f, () =>
                {
                    _layoutDraft.Ungroup(row);
                    _editorRow = null;
                    RefreshLayoutLists();
                    RefreshLayoutInspector();
                });
            }
            else if (row == null && section.IsGroup)
            {
                InspectorLayoutButton("UngroupSection", I18n.Text("Layout.Ungroup", "解散分组"), 82f, () =>
                {
                    _layoutDraft.Ungroup(section);
                    _editorSection = section.Children?.FirstOrDefault() ?? _layoutDraft.Sections.FirstOrDefault();
                    RefreshLayoutLists();
                    RefreshLayoutInspector();
                });
            }
            else if (row == null && section.Rows.Count == 0)
            {
                InspectorLayoutButton("DeleteSection", I18n.Text("Layout.RemoveEmpty", "移除空板块"), 82f, () =>
                {
                    _layoutDraft.ParentOf(section)?.Remove(section);
                    _editorSection = _layoutDraft.Sections.FirstOrDefault();
                    RefreshLayoutLists();
                    RefreshLayoutInspector();
                });
            }
        }

        private Button InspectorLayoutButton(string id, string label, float top, Action click)
        {
            var button = DialogueButton(_layoutInspector, id, label, Vector2.up, Vector2.one,
                new Vector2(8f, -top - 30f), new Vector2(-8f, -top));
            button.onClick.AddManagedListener(click);
            return button;
        }

        private void AddLayoutSection()
        {
            var group = _editorSection?.IsGroup == true ? _editorSection : _layoutDraft.GroupOf(_editorSection);
            _editorSection = new LayoutSection { Id = "custom:" + Guid.NewGuid().ToString("N"),
                Name = I18n.Text("Layout.UntitledSection", "新板块") };
            (group?.GetChildren() ?? _layoutDraft.Sections).Add(_editorSection);
            if (group != null) _collapsedLayoutSections.Remove(group.Id);
            SelectNewLayoutSection(group == null);
        }

        private void AddLayoutSectionGroup()
        {
            _editorSection = new LayoutSection { Id = "section-group:" + Guid.NewGuid().ToString("N") };
            _layoutDraft.Sections.Add(_editorSection);
            SelectNewLayoutSection(scrollToEnd: true);
        }

        private void SelectNewLayoutSection(bool scrollToEnd)
        {
            _editorRow = null;
            RefreshLayoutLists(true);
            if (scrollToEnd) _layoutSectionScroll.verticalNormalizedPosition = 0f;
            RefreshLayoutInspector();
        }

        private void AddLayoutGroup()
        {
            if (_editorSection == null || _editorSection.IsGroup) return;
            _layoutSearch.SetTextWithoutNotify("");
            var group = new LayoutRow { Id = "group:" + Guid.NewGuid().ToString("N"),
                Name = I18n.Text("Layout.UntitledGroup", "新分组") };
            // Insert at the beginning of the current level so the new drop target is easy to find.
            var destination = _editorRow == null ? _editorSection.Rows : _layoutDraft.ParentOf(_editorRow);
            destination.Insert(_editorRow == null ? 0 : destination.IndexOf(_editorRow), group);
            _editorRow = group;
            RefreshLayoutLists();
            RefreshLayoutInspector();
        }

        private void CycleLayoutTemplate(int delta)
        {
            try
            {
                string dir = SettingsLayoutStore.TemplateDirectory;
                string[] names = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.json")
                    .Select(Path.GetFileNameWithoutExtension).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray() : Array.Empty<string>();
                if (names.Length == 0) { _layoutStatus.text = I18n.Text("Layout.NoTemplates", "模板目录还没有 JSON 文件。"); return; }
                int index = Array.FindIndex(names, name => string.Equals(name, _layoutTemplateName.text, StringComparison.OrdinalIgnoreCase));
                _layoutTemplateName.SetTextWithoutNotify(names[index < 0 ? (delta > 0 ? 0 : names.Length - 1) :
                    (index + delta + names.Length) % names.Length]);
            }
            catch (Exception error) { ReportLayoutError(error); }
        }

        private void LoadLayoutDraft(bool defaultsOnly)
        {
            try
            {
                var builtIn = DescribeFactoryLayout(out _editorOptions);
                string path = defaultsOnly ? SettingsLayoutStore.DefaultPath : SettingsLayoutStore.TemplatePath(_layoutTemplateName.text);
                var template = defaultsOnly && !File.Exists(path) ? builtIn : ReadSettingsLayout(path);
                template.AddMissingOptions(builtIn);
                _layoutDraft = template;
                _editorSection = _layoutDraft.Sections.FirstOrDefault();
                _editorRow = null;
                _collapsedLayoutRows.Clear();
                _collapsedLayoutSections.Clear();
                _layoutSearch.SetTextWithoutNotify("");
                RefreshLayoutLists(true);
                RefreshLayoutInspector();
                _layoutStatus.text = I18n.Text("Layout.Loaded", "模板已载入。保存并应用后生效。");
            }
            catch (Exception error) { ReportLayoutError(error); }
        }

        private void ExportLayoutDraft()
        {
            try
            {
                string path = SettingsLayoutStore.TemplatePath(_layoutTemplateName.text);
                SettingsLayoutStore.Write(path, _layoutDraft);
                _layoutStatus.text = I18n.Format("Layout.Exported", "已导出到 {0}", path);
            }
            catch (Exception error) { ReportLayoutError(error); }
        }

        private void ApplyLayoutDraft()
        {
            try
            {
                SettingsLayoutStore.Write(SettingsLayoutStore.ActivePath, _layoutDraft);
                _appliedLayout = _layoutDraft;
                CloseLayoutEditor();
                RebuildCategoryNavigation();
            }
            catch (Exception error)
            {
                if (_layoutEditor != null) ReportLayoutError(error);
                else Plugin.Log?.LogError("[Settings layout] " + error);
            }
        }

        private void ReportLayoutError(Exception error)
        {
            _layoutStatus.text = I18n.Format("Layout.Error", "模板操作失败：{0}", error.Message);
        }

        private void BindLayoutDrag(GameObject handle, LayoutDropTarget source)
        {
            var events = handle.AddComponent<EventTrigger>();
            void Bind(EventTriggerType type, Action<PointerEventData> action)
            {
                var entry = new EventTrigger.Entry { eventID = type };
                entry.callback.AddManagedListener((BaseEventData data) =>
                {
#if GAME_IL2CPP
                    var pointer = data?.TryCast<PointerEventData>();
#else
                    var pointer = data as PointerEventData;
#endif
                    if (pointer != null && pointer.button == PointerEventData.InputButton.Left) action(pointer);
                });
                events.triggers.Add(entry);
            }
            Bind(EventTriggerType.BeginDrag, _ => _layoutDrag = source);
            Bind(EventTriggerType.Drag, UpdateLayoutDrag);
            Bind(EventTriggerType.EndDrag, FinishLayoutDrag);
        }

        private void UpdateLayoutDrag(PointerEventData pointer)
        {
            ClearLayoutHover();
            if (_layoutDrag == null) return;
            for (var hit = pointer.pointerCurrentRaycast.gameObject?.transform; hit != null; hit = hit.parent)
            {
                if (!_layoutDropTargets.TryGetValue(hit.GetInstanceID(), out var target)) continue;
                if (target == _layoutDrag || (_layoutDrag.Row == null && target.Row != null) ||
                    (_layoutDrag.Row != null && target.Section.IsGroup) ||
                    (_layoutDrag.Row == null && _layoutDrag.Section.IsGroup && _layoutDraft.GroupOf(target.Section) != null))
                    break;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(target.Rect, pointer.position,
                    pointer.pressEventCamera, out var local)) break;
                var bounds = target.Rect.rect;
                float fraction = Mathf.InverseLerp(bounds.yMin, bounds.yMax, local.y);
                _layoutDropAfter = fraction < .5f;
                bool center = fraction >= .24f && fraction <= .76f;
                _layoutDropInside = _layoutDrag.Row != null
                    ? target.Row == null || ((target.Row.IsGroup || target.Row.Children?.Count > 0) && center)
                    : !_layoutDrag.Section.IsGroup && target.Section.IsGroup && center;
                _layoutHover = target;
                if (_layoutDropInside)
                    target.Background.color = Color.Lerp(target.NormalColor, UiWidgets.DialogueAccent, .60f);
                else
                {
                    float edge = _layoutDropAfter ? 0f : 1f;
                    target.DropLine.anchorMin = new Vector2(0f, edge);
                    target.DropLine.anchorMax = new Vector2(1f, edge);
                    target.DropLine.offsetMin = new Vector2(2f, _layoutDropAfter ? 0f : -2f);
                    target.DropLine.offsetMax = new Vector2(-2f, _layoutDropAfter ? 2f : 0f);
                    target.DropLine.gameObject.SetActive(true);
                }
                break;
            }
            AutoScrollLayoutList(_layoutSectionScroll, pointer);
            if (_layoutDrag.Row != null) AutoScrollLayoutList(_layoutRowScroll, pointer);
        }

        private static void AutoScrollLayoutList(ScrollRect list, PointerEventData pointer)
        {
            var viewport = list.viewport;
            if (viewport == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, pointer.position,
                pointer.pressEventCamera, out var local) || !viewport.rect.Contains(local)) return;
            const float edge = 22f;
            float direction = local.y > viewport.rect.yMax - edge ? 1f : local.y < viewport.rect.yMin + edge ? -1f : 0f;
            float travel = list.content.rect.height - viewport.rect.height;
            if (direction != 0f && travel > 1f)
                list.verticalNormalizedPosition = Mathf.Clamp01(list.verticalNormalizedPosition + direction * 24f / travel);
        }

        private void FinishLayoutDrag(PointerEventData pointer)
        {
            UpdateLayoutDrag(pointer);
            var source = _layoutDrag;
            var target = _layoutHover;
            bool changed = source != null && target != null && (source.Row == null
                ? _layoutDraft.Move(source.Section, target.Section, _layoutDropAfter, _layoutDropInside)
                : _layoutDraft.Move(source.Row, target.Section, target.Row, _layoutDropAfter, _layoutDropInside));
            if (changed && _layoutDropInside)
            {
                if (source.Row == null) _collapsedLayoutSections.Remove(target.Section.Id);
                else if (target.Row != null) _collapsedLayoutRows.Remove(target.Row.Id);
            }
            CancelLayoutDrag();
            if (!changed) return;
            var section = source.Row == null ? source.Section : target.Section;
            bool switched = _editorSection != section;
            _editorSection = section;
            _editorRow = source.Row;
            RefreshLayoutLists(switched);
            RefreshLayoutInspector();
        }

        private void ClearLayoutHover()
        {
            if (_layoutHover?.Background != null) _layoutHover.Background.color = _layoutHover.NormalColor;
            if (_layoutHover?.DropLine != null) _layoutHover.DropLine.gameObject.SetActive(false);
            _layoutHover = null;
        }

        private void CancelLayoutDrag()
        {
            ClearLayoutHover();
            _layoutDrag = null;
        }
    }
}
