using System;
using System.Collections.Generic;
using System.Linq;
using Subtitle.Config;
using Subtitle.Utils;
using SubtitleSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Subtitle.SettingsUI
{
    public partial class SettingsWindow
    {
        private GameObject _customDialogue;
        private Func<bool> _canCloseCustomDialogue;
        private const int DialogueGroupsPerPage = 12;

        internal static void OpenCustomDialogue()
        {
            if (s_instance == null) return;
            try { s_instance.BuildCustomDialogue(); }
            catch (Exception ex)
            {
                s_instance.CloseCustomDialogue();
                Subtitle.Plugin.Log?.LogError("[SettingsUI] Could not open custom dialogue: " + ex);
                s_instance.SetHint(I18n.Text("CustomDialogue.OpenFailed", "无法打开自定义台词，请查看日志。"));
            }
        }

        private void CloseCustomDialogue()
        {
            _canCloseCustomDialogue = null;
            if (_customDialogue == null) return;
            _customDialogue.SetActive(false);
            Destroy(_customDialogue);
            _customDialogue = null;
        }

        private void BuildCustomDialogue()
        {
            if (_customDialogue != null || _windowRt == null) return;
            HideFloatingHintInstance();
            var shield = UiWidgets.CreateRect(_windowRt, "CustomDialogueShield", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            shield.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, .85f);
            _customDialogue = shield.gameObject;
            var box = UiWidgets.CreateRect(shield, "CustomDialogue", Vector2.zero, Vector2.one, new Vector2(14f, 14f), new Vector2(-14f, -14f));
            box.gameObject.AddComponent<Image>().color = UiWidgets.DialogueWindow;

            var header = UiWidgets.CreateRect(box, "Heading", Vector2.up, Vector2.one, new Vector2(12f, -45f), new Vector2(-12f, -6f));
            header.gameObject.AddComponent<Image>().color = UiWidgets.DialogueHeader;
            DialogueLabel(header, "Title", I18n.Text("CustomDialogue.Title", "台词自定义修改界面"), 20, new Vector2(8f, 0f), new Vector2(-300f, 0f));
            var languageButton = DialogueButton(header, "DialogueLanguage", "", Vector2.right, Vector2.one,
                new Vector2(-288f, 4f), new Vector2(-92f, -4f));
            var close = DialogueButton(header, "Close", I18n.Text("Close", "关闭"), Vector2.right, Vector2.one, new Vector2(-86f, 4f), new Vector2(0f, -4f));
            var statusRow = UiWidgets.CreateRect(box, "StatusRow", Vector2.zero, Vector2.right, new Vector2(12f, 8f), new Vector2(-12f, 38f));
            statusRow.gameObject.AddComponent<Image>().color = UiWidgets.DialogueHeader;
            var status = DialogueLabel(statusRow, "Status", "", 13, new Vector2(8f, 0f), Vector2.zero);

            var body = UiWidgets.CreateRect(box, "Body", Vector2.zero, Vector2.one, new Vector2(12f, 42f), new Vector2(-12f, -50f));
            var voicePane = UiWidgets.CreateRect(body, "Voices", Vector2.zero, new Vector2(.23f, 1f), Vector2.zero, new Vector2(-8f, 0f));
            var listPane = UiWidgets.CreateRect(body, "Lines", new Vector2(.23f, 0f), new Vector2(.60f, 1f), Vector2.zero, new Vector2(-10f, 0f));
            var editPane = UiWidgets.CreateRect(body, "Editor", new Vector2(.60f, 0f), Vector2.one, Vector2.zero, Vector2.zero);

            var voiceSearch = DialogueField(voicePane, "VoiceSearch", I18n.Text("PhraseFilter.SearchPlaceholder", "搜索角色或声线"),
                Vector2.up, Vector2.one, new Vector2(0f, -33f), new Vector2(-35f, 0f));
            var addVoice = DialogueButton(voicePane, "AddVoice", "+", Vector2.one, Vector2.one,
                new Vector2(-32f, -33f), Vector2.zero);
            var voiceLanguage = DialogueButton(voicePane, "VoiceLanguage", "", Vector2.up, Vector2.one,
                new Vector2(0f, -68f), new Vector2(0f, -37f));
            var lineSearch = DialogueField(listPane, "LineSearch", I18n.Text("CustomDialogue.Search", "搜索触发器、NetId 或台词"),
                Vector2.up, Vector2.one, new Vector2(0f, -33f), new Vector2(-74f, 0f));
            var add = DialogueButton(listPane, "Add", I18n.Text("CustomDialogue.Add", "新增"),
                Vector2.one, Vector2.one, new Vector2(-70f, -33f), Vector2.zero);
            var expandAll = DialogueButton(listPane, "ExpandAll", I18n.Text("PhraseFilter.ExpandAll", "全部展开"),
                Vector2.up, new Vector2(.5f, 1f), new Vector2(0f, -63f), new Vector2(-2f, -38f));
            var collapseAll = DialogueButton(listPane, "CollapseAll", I18n.Text("PhraseFilter.CollapseAll", "全部收起"),
                new Vector2(.5f, 1f), Vector2.one, new Vector2(2f, -63f), new Vector2(0f, -38f));
            var voiceScroll = UiWidgets.CreateRect(voicePane, "VoiceScroll", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0f, -74f));
            var lineScroll = UiWidgets.CreateRect(listPane, "LineScroll", Vector2.zero, Vector2.one, new Vector2(0f, 37f), new Vector2(0f, -69f));
            voiceScroll.gameObject.AddComponent<Image>().color = UiWidgets.DialoguePanel;
            lineScroll.gameObject.AddComponent<Image>().color = UiWidgets.DialoguePanel;
            UiWidgets.MakeScrollWithContent(voiceScroll, out var voiceScrollRect, out var voiceContent, true);
            UiWidgets.MakeScrollWithContent(lineScroll, out var lineScrollRect, out var lineContent, true);
            var template = UiWidgets.CreateFlatButtonTemplate(box, "DialogueListButton", 28f, UiWidgets.DialogueRow, false,
                new Color(.38f, .38f, .38f, 1f), UiWidgets.DialogueRow, 13, "", new Vector2(7f, 0f), new Vector2(-6f, 0f), false);

            var previous = DialogueButton(listPane, "Previous", "<", Vector2.zero, Vector2.zero, new Vector2(0f, 0f), new Vector2(42f, 31f));
            var next = DialogueButton(listPane, "Next", ">", Vector2.right, Vector2.right, new Vector2(-42f, 0f), new Vector2(0f, 31f));
            var pageLabelRect = UiWidgets.CreateRect(listPane, "PageCount", Vector2.zero, Vector2.right, new Vector2(45f, 0f), new Vector2(-45f, 31f));
            var pageLabel = DialogueLabel(pageLabelRect, "Label", "", 13, Vector2.zero, Vector2.zero);
            pageLabel.alignment = TextAnchor.MiddleCenter;

            var triggerField = DialogueField(editPane, "Trigger", I18n.Text("CustomDialogue.Trigger", "触发器，例如 OnFight"),
                Vector2.up, new Vector2(.68f, 1f), new Vector2(0f, -33f), new Vector2(-5f, 0f));
            var netIdField = DialogueField(editPane, "NetId", "NetId / General",
                new Vector2(.68f, 1f), Vector2.one, new Vector2(0f, -33f), Vector2.zero);
            var originalArea = UiWidgets.CreateRect(editPane, "OriginalCaption", Vector2.up, Vector2.one, new Vector2(0f, -62f), new Vector2(0f, -36f));
            DialogueLabel(originalArea, "Label", I18n.Text("CustomDialogue.Original", "原文（通用台词可能有多条）"), 13, Vector2.zero, Vector2.zero);
            var original = DialogueField(editPane, "OriginalText", I18n.Text("CustomDialogue.NoOriginal", "没有原文"),
                Vector2.up, Vector2.one, new Vector2(0f, -146f), new Vector2(0f, -64f), true);
            original.readOnly = true;
            original.characterLimit = 0;
            var editArea = UiWidgets.CreateRect(editPane, "EditCaption", Vector2.up, Vector2.one, new Vector2(0f, -173f), new Vector2(0f, -149f));
            DialogueLabel(editArea, "Label", I18n.Text("CustomDialogue.Edit", "自定义文本"), 13, Vector2.zero, Vector2.zero);
            var editor = DialogueField(editPane, "Entry", I18n.Text("CustomDialogue.Enter", "输入台词"),
                Vector2.up, Vector2.one, new Vector2(0f, -259f), new Vector2(0f, -176f), true);
            var previewArea = UiWidgets.CreateRect(editPane, "DialoguePreview", Vector2.zero, Vector2.one, new Vector2(0f, 39f), new Vector2(0f, -265f));
            previewArea.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, .45f);
            var previewRect = UiWidgets.CreateRect(previewArea, "Text", Vector2.zero, Vector2.one, new Vector2(8f, 4f), new Vector2(-8f, -4f));
            var preview = previewRect.gameObject.AddComponent<TextMeshProUGUI>();
            Settings.ApplySubtitleTextOverrides(preview);
            preview.enableWordWrapping = true;
            preview.overflowMode = TextOverflowModes.Ellipsis;
            preview.alignment = TextAlignmentOptions.Center;
            preview.fontSize = Mathf.Min(24f, preview.fontSize);
            var revert = DialogueButton(editPane, "Revert", I18n.Text("CustomDialogue.Revert", "恢复原文"),
                Vector2.zero, new Vector2(.32f, 0f), Vector2.zero, new Vector2(-4f, 32f));
            var discard = DialogueButton(editPane, "Discard", I18n.Text("CustomDialogue.Discard", "放弃编辑"),
                new Vector2(.32f, 0f), new Vector2(.66f, 0f), Vector2.zero, new Vector2(-4f, 32f));
            var save = DialogueButton(editPane, "Save", I18n.Text("PhraseFilter.Save", "保存"),
                new Vector2(.66f, 0f), Vector2.right, Vector2.zero, new Vector2(0f, 32f));

            var languages = PhraseSubtitle.GetEditorLanguages();
            int languageIndex = Math.Max(0, languages.FindIndex(code => string.Equals(code, I18n.CurrentLanguage, StringComparison.OrdinalIgnoreCase)));
            string language = languages[languageIndex];
            var languageLabel = languageButton.GetComponentInChildren<Text>(true);
            void UpdateLanguageLabel() => languageLabel.text = I18n.Format("CustomDialogue.Language",
                "台词语言 · {0}", SettingControlFactory.LanguageDisplayName(language));

            var voices = PhraseSubtitle.GetEditorVoices();
            string voice = voices[0], trigger = null, netId = null, savedText = "", originalSample = "";
            var originalLanguages = new List<string> { null, "ru", "en", VoiceLanguages.Unknown };
            foreach (string code in languages)
                if (!originalLanguages.Exists(value => string.Equals(value, code, StringComparison.OrdinalIgnoreCase)))
                    originalLanguages.Add(code);
            var voiceLanguageLabel = voiceLanguage.GetComponentInChildren<Text>(true);
            void RefreshVoiceLanguage()
            {
                voiceLanguage.interactable = VoiceLanguages.IsVoice(voice);
                string marked = voiceLanguage.interactable ? VoiceLanguages.VoiceOverride(voice) : VoiceLanguages.Unknown;
                string name = marked == VoiceLanguages.Unknown ? I18n.Text("CustomDialogue.OriginalUnknown", "未知") :
                    marked != null ? SettingControlFactory.LanguageDisplayName(marked) :
                    I18n.Format("CustomDialogue.OriginalDefault", "默认（{0}）",
                        SettingControlFactory.LanguageDisplayName(VoiceLanguages.ForVoice(voice)));
                voiceLanguageLabel.text = I18n.Format("CustomDialogue.OriginalLanguage", "原声语言 · {0}", name);
                voiceLanguage.gameObject.SetActive(voiceLanguage.interactable);
            }
            var index = PhraseSubtitle.GetEditorIndex(language, voice);
            var expanded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var searchCollapsed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool adding = false, originalIsUnchanged = true;
            int page = 0;
            string hint = I18n.Text("CustomDialogue.Hint", "先选择台词语言，再展开语音事件编辑条目。修改按语言保存。");
            bool HasDraft() => editor.text != savedText ||
                (adding && (triggerField.text.Length != 0 || netIdField.text.Length != 0));
            bool CanSwitch()
            {
                if (!HasDraft()) return true;
                status.text = I18n.Text("CustomDialogue.Unsaved", "请先保存或放弃当前编辑。");
                return false;
            }
            _canCloseCustomDialogue = CanSwitch;

            void RefreshPreview()
            {
                string text = editor.text;
                if (string.IsNullOrWhiteSpace(text) || (originalIsUnchanged && text == savedText)) text = originalSample;
                else text = PhraseSubtitle.SafeCustomDialogue(text);
                if (string.Equals(language, I18n.CurrentLanguage, StringComparison.OrdinalIgnoreCase))
                    text = StreamerFilter.Apply(text);
                SubtitleChannelFonts.SetText(preview, text ?? "", Settings.Channel.Subtitle);
                save.interactable = (adding || trigger != null) && HasDraft() && !string.IsNullOrWhiteSpace(editor.text);
                discard.interactable = HasDraft();
            }

            void SelectLine(string nextTrigger, string nextNetId, bool isNew)
            {
                trigger = nextTrigger;
                netId = nextNetId;
                adding = isNew;
                triggerField.SetTextWithoutNotify(trigger ?? "");
                netIdField.SetTextWithoutNotify(netId ?? "");
                triggerField.interactable = adding;
                netIdField.interactable = adding;
                var entry = trigger == null ? (Original: (List<string>)null, Edited: (string)null)
                    : PhraseSubtitle.GetEditorText(language, voice, trigger, netId);
                originalSample = entry.Original?.FirstOrDefault() ?? "";
                originalIsUnchanged = entry.Edited == null;
                original.SetTextWithoutNotify(entry.Original == null ? "" : string.Join("\n", entry.Original));
                savedText = entry.Edited ?? originalSample;
                editor.SetTextWithoutNotify(savedText);
                editor.interactable = adding || trigger != null;
                revert.interactable = entry.Edited != null;
                status.text = voice + (trigger == null ? "  ·  " + hint : "  /  " + trigger + "  /  " + netId);
                RefreshPreview();
            }

            bool Contains(string value, string query) => value != null && value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

            Button AddRow(RectTransform parent, string label, bool selected, float indent = 7f)
            {
                var row = UiWidgets.InstantiateButton(template, parent, label, new Vector2(indent, 0f), new Vector2(-6f, 0f), true, 0f);
                row.GetComponentInChildren<Text>(true).supportRichText = false;
                UiWidgets.SetDialogueRowColor(row, selected ? Color.Lerp(UiWidgets.DialogueSelected, UiWidgets.DialogueAccent, .25f) : UiWidgets.DialogueRow);
                return row;
            }

            void RefreshLines(bool resetPage)
            {
                string query = lineSearch.text.Trim();
                bool searching = query.Length != 0;
                var groups = index.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                    .Select(pair =>
                    {
                        string label = PhraseFilterPanel.FormatTriggerLabel(pair.Key);
                        var ids = !searching || Contains(label, query) ? new List<string>(pair.Value) :
                            pair.Value.Where(id => Contains(id, query) || Contains(PhraseFilterPanel.GetNetIdLabel(id), query) ||
                                ContainsEditorLine(language, voice, pair.Key, id, query)).ToList();
                        return (Trigger: pair.Key, Label: label, Ids: ids);
                    }).Where(group => group.Ids.Count > 0).ToArray();
                int pages = Math.Max(1, (groups.Length + DialogueGroupsPerPage - 1) / DialogueGroupsPerPage);
                page = resetPage ? 0 : Mathf.Clamp(page, 0, pages - 1);
                UiWidgets.ClearChildren(lineContent);
                foreach (var group in groups.Skip(page * DialogueGroupsPerPage).Take(DialogueGroupsPerPage))
                {
                    bool open = searching ? !searchCollapsed.Contains(group.Trigger) : expanded.Contains(group.Trigger);
                    var groupRow = UiWidgets.CreateDialogueGroupRow(lineContent);
                    var fold = UiWidgets.CreateDialogueFoldButton(template, groupRow, open, UiWidgets.DialogueAccent);
                    var title = AddRow(groupRow, group.Label + "  ·  " + group.Ids.Count, string.Equals(trigger, group.Trigger, StringComparison.OrdinalIgnoreCase));
                    title.GetComponent<LayoutElement>().flexibleWidth = 1f;
                    void ToggleGroup()
                    {
                        var state = searching ? searchCollapsed : expanded;
                        if (!state.Add(group.Trigger)) state.Remove(group.Trigger);
                        RefreshLines(false);
                    }
                    fold.onClick.AddManagedListener(ToggleGroup);
                    title.onClick.AddManagedListener(ToggleGroup);
                    if (!open) continue;

                    PhraseFilterPanel.SortNetIdList(group.Ids);
                    foreach (var id in group.Ids)
                    {
                        var entry = PhraseSubtitle.GetEditorText(language, voice, group.Trigger, id);
                        string sample = entry.Edited ?? entry.Original?.FirstOrDefault() ?? "";
                        string label = (entry.Edited == null ? "" : "● ") + PhraseFilterPanel.GetNetIdLabel(id) + "   " +
                            sample.Replace('\n', ' ').Replace('\r', ' ');
                        var row = AddRow(lineContent, label, group.Trigger == trigger && id == netId, 36f);
                        row.name = "DialogueLine";
                        row.onClick.AddManagedListener(() =>
                        {
                            if (!CanSwitch()) return;
                            SelectLine(group.Trigger, id, false);
                            RefreshLines(false);
                        });
                    }
                }
                if (groups.Length == 0)
                    UiWidgets.AddInfoRow(lineContent, I18n.Text("CustomDialogue.NoMatches", "没有符合条件的台词。"), true, Color.white);
                pageLabel.text = (page + 1) + " / " + pages + "  ·  " + groups.Sum(group => group.Ids.Count);
                previous.interactable = page > 0;
                next.interactable = page + 1 < pages;
                expandAll.interactable = collapseAll.interactable = groups.Length > 0;
                LayoutRebuilder.ForceRebuildLayoutImmediate(lineContent);
                if (resetPage) lineScrollRect.verticalNormalizedPosition = 1f;
            }

            void SelectVoice(string key)
            {
                voice = key;
                RefreshVoiceLanguage();
                index = PhraseSubtitle.GetEditorIndex(language, voice);
                expanded.Clear();
                searchCollapsed.Clear();
                lineSearch.SetTextWithoutNotify("");
                SelectLine(null, null, false);
                RefreshLines(true);
                RefreshVoices();
            }

            void RefreshVoices()
            {
                UiWidgets.ClearChildren(voiceContent);
                string query = voiceSearch.text.Trim();
                foreach (string key in voices)
                {
                    string label = PhraseFilterPanel.GetVoiceDisplayName(key);
                    if (!Contains(label, query) && !Contains(key, query)) continue;
                    var row = AddRow(voiceContent, label, voice == key);
                    row.onClick.AddManagedListener(() =>
                    {
                        if (voice == key || !CanSwitch()) return;
                        SelectVoice(key);
                    });
                }
                LayoutRebuilder.ForceRebuildLayoutImmediate(voiceContent);
            }

            void SaveLine(bool restore)
            {
                string keyTrigger = triggerField.text.Trim();
                string keyId = netIdField.text.Trim();
                if (keyTrigger.Length == 0 || keyId.Length == 0)
                {
                    status.text = I18n.Text("CustomDialogue.NeedKey", "请填写触发器和 NetId。");
                    return;
                }
                if (!PhraseSubtitle.SaveEditorText(language, voice, keyTrigger, keyId, restore ? null : editor.text))
                {
                    status.text = I18n.Text("PhraseFilter.SaveFailed", "保存失败，请查看日志。");
                    return;
                }
                index = PhraseSubtitle.GetEditorIndex(language, voice);
                if (index.TryGetValue(keyTrigger, out var ids) && ids.Exists(id => string.Equals(id, keyId, StringComparison.OrdinalIgnoreCase)))
                {
                    expanded.Add(keyTrigger);
                    searchCollapsed.Remove(keyTrigger);
                    SelectLine(keyTrigger, keyId, false);
                }
                else SelectLine(null, null, false);
                RefreshLines(false);
                status.text = restore ? I18n.Text("CustomDialogue.Restored", "已恢复原文。") : I18n.Text("PhraseFilter.Saved", "修改已保存。");
            }

            close.onClick.AddManagedListener(() => { if (CanSwitch()) CloseCustomDialogue(); });
            languageButton.interactable = languages.Count > 1;
            languageButton.onClick.AddManagedListener(() =>
            {
                if (!CanSwitch()) return;
                languageIndex = (languageIndex + 1) % languages.Count;
                language = languages[languageIndex];
                voiceSearch.SetTextWithoutNotify("");
                UpdateLanguageLabel();
                SelectVoice(voice);
                voiceScrollRect.verticalNormalizedPosition = 1f;
            });
            voiceLanguage.onClick.AddManagedListener(delegate
            {
                string current = VoiceLanguages.VoiceOverride(voice);
                int choice = originalLanguages.FindIndex(code => string.Equals(code, current, StringComparison.OrdinalIgnoreCase));
                string nextLanguage = originalLanguages[(choice + 1) % originalLanguages.Count];
                if (VoiceLanguages.SaveVoice(voice, nextLanguage))
                {
                    RefreshVoiceLanguage();
                    Settings.TryRefreshSubtitleStyleRuntime();
                }
                else status.text = I18n.Text("PhraseFilter.SaveFailed", "保存失败，请查看日志。");
            });
            addVoice.onClick.AddManagedListener(delegate
            {
                if (!CanSwitch()) return;
                string key = voiceSearch.text.Trim();
                string known = voices.Find(value => string.Equals(value, key, StringComparison.OrdinalIgnoreCase));
                if (known == null && !VoiceLanguages.SaveVoice(key, VoiceLanguages.DefaultLanguage))
                {
                    status.text = I18n.Text("CustomDialogue.EnterVoiceKey", "请在声线搜索框填写有效的 VoiceKey。");
                    return;
                }
                voices = PhraseSubtitle.GetEditorVoices();
                voiceSearch.SetTextWithoutNotify("");
                SelectVoice(known ?? key);
            });
            voiceSearch.onValueChanged.AddManagedListener(delegate { RefreshVoices(); voiceScrollRect.verticalNormalizedPosition = 1f; });
            lineSearch.onValueChanged.AddManagedListener(delegate { searchCollapsed.Clear(); RefreshLines(true); });
            expandAll.onClick.AddManagedListener(() => { expanded.UnionWith(index.Keys); searchCollapsed.Clear(); RefreshLines(false); });
            collapseAll.onClick.AddManagedListener(() => { expanded.Clear(); searchCollapsed.UnionWith(index.Keys); RefreshLines(false); });
            editor.onValueChanged.AddManagedListener(delegate { RefreshPreview(); });
            triggerField.onValueChanged.AddManagedListener(delegate { RefreshPreview(); });
            netIdField.onValueChanged.AddManagedListener(delegate { RefreshPreview(); });
            previous.onClick.AddManagedListener(() => { --page; RefreshLines(false); lineScrollRect.verticalNormalizedPosition = 1f; });
            next.onClick.AddManagedListener(() => { ++page; RefreshLines(false); lineScrollRect.verticalNormalizedPosition = 1f; });
            add.onClick.AddManagedListener(() => { if (CanSwitch()) SelectLine(null, null, true); });
            revert.onClick.AddManagedListener(() => SaveLine(true));
            discard.onClick.AddManagedListener(() => SelectLine(trigger, netId, adding));
            save.onClick.AddManagedListener(() => SaveLine(false));
            UpdateLanguageLabel();
            RefreshVoiceLanguage();
            SelectLine(null, null, false);
            RefreshVoices();
            RefreshLines(true);
        }

        private static bool ContainsEditorLine(string language, string voice, string trigger, string id, string query)
        {
            var entry = PhraseSubtitle.GetEditorText(language, voice, trigger, id);
            return (entry.Edited?.IndexOf(query, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0 ||
                entry.Original?.Exists(text => text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) == true;
        }

        private static Text DialogueLabel(RectTransform parent, string name, string label, int size, Vector2 min, Vector2 max)
        {
            var text = UiWidgets.CreateText(parent, name, label, size, TextAnchor.MiddleLeft, min, max);
            text.supportRichText = false;
            text.raycastTarget = false;
            return text;
        }

        private static Button DialogueButton(RectTransform parent, string name, string label,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 min, Vector2 max)
        {
            var button = UiWidgets.CreateButton(parent, name, label, anchorMin, anchorMax, UiWidgets.DialogueButton, 13, false);
            UiWidgets.SetDialogueRowColor(button, UiWidgets.DialogueButton);
            var rect = (RectTransform)button.transform;
            rect.offsetMin = min;
            rect.offsetMax = max;
            return button;
        }

        private static InputField DialogueField(RectTransform parent, string name, string hint,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 min, Vector2 max, bool multiline = false)
        {
            var rect = UiWidgets.CreateRect(parent, name, anchorMin, anchorMax, min, max);
            var bg = rect.gameObject.AddComponent<Image>();
            bg.color = new Color(.16f, .16f, .16f, 1f);
            var input = rect.gameObject.AddComponent<InputField>();
            input.targetGraphic = bg;
            input.lineType = multiline ? InputField.LineType.MultiLineNewline : InputField.LineType.SingleLine;
            input.characterLimit = multiline ? CustomDialogueStore.MaxLength : 96;
            var text = DialogueLabel(rect, "Text", "", 13, new Vector2(7f, 3f), new Vector2(-7f, -3f));
            if (multiline) text.alignment = TextAnchor.UpperLeft;
            input.textComponent = text;
            var placeholder = DialogueLabel(rect, "Placeholder", hint, 13, new Vector2(7f, 3f), new Vector2(-7f, -3f));
            if (multiline) placeholder.alignment = TextAnchor.UpperLeft;
            placeholder.color = new Color(.65f, .65f, .65f, 1f);
            input.placeholder = placeholder;
            return input;
        }
    }
}
