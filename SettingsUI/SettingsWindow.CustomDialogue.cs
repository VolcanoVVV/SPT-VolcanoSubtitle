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
        private SubtitleEffectRenderer _linePreviewEffects;
        private enum LibraryScope { All, Recent, Mine, Voice }
        private Action _tickLibrary, _tickEffects, _stopEffects, _refreshPersonalRules;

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
            var panel = _customDialogue;
            if (panel != null) panel.SetActive(false);
            _customDialogue = null;
            _canCloseCustomDialogue = null;
            OverlaySafety.Attempt("filter close", PhraseFilterPanel.CloseForDialogue);
            if (_stopEffects != null) OverlaySafety.Attempt("preview stop", _stopEffects);
            if (_linePreviewEffects != null) OverlaySafety.Attempt("preview clear", _linePreviewEffects.Clear);
            _linePreviewEffects = null;
            _tickLibrary = _tickEffects = _stopEffects = _refreshPersonalRules = null;
            if (panel == null) return;
            Destroy(panel);
            if (_previewPanel != null) _previewPanel.gameObject.SetActive(true);
            UpdateCategoryHighlight();
        }

        private void BuildCustomDialogue()
        {
            if (_customDialogue != null || _windowRt == null) return;
            HideFloatingHintInstance();
            var shield = UiWidgets.CreateRect(_windowRt, "CustomDialogueShield", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0,-88));
            _customDialogue = shield.gameObject;
            shield.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, .85f);
            _previewPanel.gameObject.SetActive(false);
            UpdateCategoryHighlight();
            var box = Panel(shield, "CustomDialogue", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, ShellBase);

            var header = Panel(box, "Subnav", Vector2.up, Vector2.one, new Vector2(0, -71), Vector2.zero, ShellPanel);
            Panel(header, "Rule", Vector2.zero, Vector2.right, Vector2.zero, new Vector2(0, 1), Rule);
            var nav = UiWidgets.CreateRect(header, "LibraryNav", Vector2.zero, Vector2.one, new Vector2(22, 9), new Vector2(-306, -9));
            var allButton = DialogueTab(nav, "Library", PlayerText("AllVoices"), 0);
            var recentButton = DialogueTab(nav, "Recent", PlayerText("Recent"), 1);
            var mineButton = DialogueTab(nav, "Mine", PlayerText("Mine"), 2);
            DecorateTab(allButton, TabIcon(Library));
            DecorateTab(recentButton, "history");
            DecorateTab(mineButton, "highlight");
            var batch = DialogueButton(header, "Batch", PlayerText("Rules"), Vector2.right, Vector2.one,
                new Vector2(-286, 11), new Vector2(-126, -11));
            var close = DialogueButton(header, "Close", I18n.Text("DialogueManager.Back", "返回"), Vector2.right, Vector2.one, new Vector2(-116, 11), new Vector2(-20, -11));
            var statusRow = Panel(box, "Footer", Vector2.zero, Vector2.right, Vector2.zero, new Vector2(0, 59), ShellPanel);
            Panel(statusRow, "Rule", Vector2.up, Vector2.one, new Vector2(0, -1), Vector2.zero, Rule);
            DrawIcon(statusRow, "alert", 35, 26, Muted);
            var status = DialogueLabel(statusRow, "Status", "", 16, new Vector2(60, 4), new Vector2(-20, -4));
            status.color = Muted;
            Fit(status, 16);

            var body = UiWidgets.CreateRect(box, "Body", Vector2.zero, Vector2.one, new Vector2(20, 71), new Vector2(-20, -82));
            var browser = Panel(body, "Browser", Vector2.zero, new Vector2(.415f, 1), Vector2.zero, new Vector2(-7, 0), ShellPanel);
            var browsePane = UiWidgets.CreateRect(browser, "Browse", Vector2.zero, Vector2.one,
                new Vector2(10, 10), new Vector2(-10, -10));
            var voicePanel = Panel(browsePane, "Voices", Vector2.zero, new Vector2(.44f, 1),
                Vector2.zero, new Vector2(-5, 0), ShellBase);
            var linePanel = Panel(browsePane, "Lines", new Vector2(.44f, 0), Vector2.one,
                new Vector2(5, 0), Vector2.zero, ShellBase);
            RectTransform BrowserContent(RectTransform panel, string title, string icon)
            {
                var panelHeader = Panel(panel, "Heading", Vector2.up, Vector2.one, new Vector2(0, -38), Vector2.zero, ShellHeader);
                DrawIcon(panelHeader, icon, 19, 21, Gold);
                var heading = DialogueLabel(panelHeader, "Title", title, 16, new Vector2(36, 0), new Vector2(-8, 0));
                heading.color = Gold;
                Fit(heading, 16);
                Panel(panelHeader, "Rule", Vector2.zero, Vector2.right, Vector2.zero, new Vector2(0, 1), Rule);
                return UiWidgets.CreateRect(panel, "Content", Vector2.zero, Vector2.one, new Vector2(5, 5), new Vector2(-5, -44));
            }
            var voicePane = BrowserContent(voicePanel, I18n.Text("PhraseFilter.Voices", "角色与声线"), "user");
            var listPane = BrowserContent(linePanel, PlayerText("AllVoices"), "bubble-");
            var detail = Panel(body, "Details", new Vector2(.415f, 0), Vector2.one,
                new Vector2(7, 0), Vector2.zero, ShellPanel);
            var detailHeading = Panel(detail, "Page", Vector2.up, Vector2.one, new Vector2(0, -50), Vector2.zero, ShellHeader);
            DrawIcon(detailHeading, "key-value", 26, 22, Gold);
            var context = DialogueLabel(detailHeading, "Selection", "", 19, new Vector2(51, 0), new Vector2(-15, 0));
            Fit(context, 19);
            var tabs = UiWidgets.CreateRect(detail, "Tabs", Vector2.up, Vector2.one, new Vector2(8, -101), new Vector2(-8, -56));
            var textTab = DialogueTab(tabs, "Text", I18n.Text("DialogueManager.Text", "文本"), 0);
            var displayTab = DialogueTab(tabs, "Display", I18n.Text("DialogueManager.Display", "显示"), 1);
            var effectsTab = DialogueTab(tabs, "Effects", I18n.Text("DialogueEffect.Button", "特效"), 2);
            var detailBody = UiWidgets.CreateRect(detail, "Pages", Vector2.zero, Vector2.one, new Vector2(9, 9), new Vector2(-9, -110));
            var textPreview = Panel(detailBody, "TextPreview", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, ShellPanel);
            var editPane = Panel(browser, "TextEditor", Vector2.zero, new Vector2(1, .49f),
                new Vector2(10, 10), new Vector2(-10, -6), ShellPanel);
            var displayPane = UiWidgets.CreateRect(detailBody, "Display", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var effectsPane = UiWidgets.CreateRect(shield, "EffectStudio", Vector2.zero, Vector2.one,
                new Vector2(14, 14), new Vector2(-14, -14));
            effectsPane.gameObject.AddComponent<Image>().color = ShellBase;
            var detailPanes = new[] { textPreview, displayPane, effectsPane };
            var detailTabs = new[] { textTab, displayTab, effectsTab };
            DecorateTab(textTab, "font");
            DecorateTab(displayTab, "eye");
            DecorateTab(effectsTab, "sparkle");
            var languageButton = DialogueButton(editPane, "DialogueLanguage", "", Vector2.up, Vector2.one,
                new Vector2(0f, -31f), Vector2.zero);

            var voiceSearch = DialogueField(voicePane, "VoiceSearch", I18n.Text("PhraseFilter.SearchPlaceholder", "搜索角色或声线"),
                Vector2.up, Vector2.one, new Vector2(0f, -35f), new Vector2(-64f, 0f));
            var addVoice = DialogueButton(voicePane, "AddVoice", I18n.Text("CustomDialogue.Add", "新增"), Vector2.one, Vector2.one,
                new Vector2(-60f, -35f), Vector2.zero);
            var voiceInfo = DialogueButton(voicePane, "VoiceInfo", "", Vector2.up, Vector2.one,
                new Vector2(0f, -64f), new Vector2(0f, -37f));
            var voiceFold = UseButtonIcon(voiceInfo, "chevron-right", size: 17);
            var voiceLanguage = DialogueButton(voicePane, "VoiceLanguage", "", Vector2.up, Vector2.one,
                new Vector2(0f, -99f), new Vector2(0f, -68f));
            UseButtonIcon(voiceLanguage, "globe", size: 17);
            var lineSearch = DialogueField(listPane, "LineSearch", PlayerText("FindLine"),
                Vector2.up, Vector2.one, new Vector2(0,-33), new Vector2(-37,0));
            StyleSearchField(voiceSearch);
            StyleSearchField(lineSearch);
            var clearQuery = DialogueButton(listPane, "ClearSearch", "", Vector2.one, Vector2.one, new Vector2(-34,-33), Vector2.zero);
            UseButtonIcon(clearQuery, "close", iconOnly: true, size: 16);
            var add = DialogueButton(listPane, "Add", I18n.Text("CustomDialogue.Add", "新增"),
                Vector2.one, Vector2.one, new Vector2(-69,-65), new Vector2(0,-37));
            var scopeBar = UiWidgets.CreateRect(listPane, "Scope", Vector2.up, Vector2.one, new Vector2(0,-66), new Vector2(-72,-34));
            var scopeText = DialogueLabel(scopeBar, "Label", "", 12, new Vector2(5,0), Vector2.zero);
            scopeText.color = Muted;
            Fit(scopeText, 14);
            var voiceScroll = UiWidgets.CreateRect(voicePane, "VoiceScroll", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0f, -70f));
            var lineScroll = UiWidgets.CreateRect(listPane, "LineScroll", Vector2.zero, Vector2.one, new Vector2(0f, 37f), new Vector2(0f, -69f));

            UiWidgets.MakeScrollWithContent(voiceScroll, out var voiceScrollRect, out var voiceContent, true);
            UiWidgets.MakeScrollWithContent(lineScroll, out var lineScrollRect, out var lineContent, true);
            foreach (var scroll in new[] { voiceScrollRect, lineScrollRect })
            {
                scroll.GetComponent<Image>().color = ShellPanel;
                var scrollbar = scroll.verticalScrollbar;
                if (scrollbar != null)
                {
                    scrollbar.GetComponent<Image>().color = ShellBase;
                    scrollbar.targetGraphic.color = Gold;
                }
            }
            var template = UiWidgets.CreateFlatButtonTemplate(box, "DialogueListButton", 36f, ShellPanel, false,
                Color.white, Color.white, 14, "", new Vector2(10, 0), new Vector2(-8, 0), false);

            var previous = DialogueButton(listPane, "Previous", "", Vector2.zero, Vector2.zero, new Vector2(0f, 0f), new Vector2(42f, 31f));
            var next = DialogueButton(listPane, "Next", "", Vector2.right, Vector2.right, new Vector2(-42f, 0f), new Vector2(0f, 31f));
            UseButtonIcon(previous, "chevron-right", iconOnly: true, rotation: 180, size: 17);
            UseButtonIcon(next, "chevron-right", iconOnly: true, size: 17);
            var pageLabelRect = Panel(listPane, "PageCount", Vector2.zero, Vector2.right, new Vector2(45f, 0f), new Vector2(-45f, 31f), ShellHeader);
            var pageLabel = DialogueLabel(pageLabelRect, "Label", "", 13, Vector2.zero, Vector2.zero);
            pageLabel.alignment = TextAnchor.MiddleCenter;
            pageLabel.color = Muted;

            var keyRow = UiWidgets.CreateRect(editPane, "LineKey", Vector2.up, Vector2.one, new Vector2(0f, -66f), new Vector2(0f, -35f));
            var triggerField = DialogueField(keyRow, "Trigger", I18n.Text("CustomDialogue.Trigger", "触发器，例如 OnFight"),
                Vector2.zero, new Vector2(.68f, 1f), Vector2.zero, new Vector2(-5f, 0f));
            var netIdField = DialogueField(keyRow, "NetId", "NetId / General",
                new Vector2(.68f, 0f), Vector2.one, Vector2.zero, Vector2.zero);
            var textBody = UiWidgets.CreateRect(editPane, "TextBody", Vector2.zero, Vector2.one, new Vector2(0f, 38f), new Vector2(0f, -36f));
            var originalArea = UiWidgets.CreateRect(textBody, "OriginalCaption", new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -22f), Vector2.zero);
            var sourceHeading = DialogueLabel(originalArea, "Label", "", 13, Vector2.zero, Vector2.zero);
            sourceHeading.color = UiWidgets.DialogueAccent;
            var original = DialogueField(textBody, "OriginalText", I18n.Text("CustomDialogue.NoOriginal", "没有原文"),
                new Vector2(0f, .60f), Vector2.one, new Vector2(0f, 4f), new Vector2(0f, -24f), true);
            original.readOnly = true;
            original.characterLimit = 0;
            var choices = UiWidgets.CreateRect(textBody, "RandomOriginals", new Vector2(0,.60f), Vector2.one,
                new Vector2(-6,0), new Vector2(6,-18));
            UiWidgets.MakeScrollWithContent(choices, out var choiceScroll, out var choiceRows, true);
            var variants = new List<Button>();
            bool randomOriginals = false;
            int previewIndex = -1;
            var editArea = UiWidgets.CreateRect(textBody, "EditCaption", new Vector2(0f, .60f), new Vector2(1f, .60f), new Vector2(0f, -39f), Vector2.zero);
            var editHeading = DialogueLabel(editArea, "Label", "", 13, Vector2.zero, Vector2.zero);
            editHeading.color = UiWidgets.DialogueAccent;
            var editor = DialogueField(textBody, "Entry", I18n.Text("CustomDialogue.Enter", "输入台词"),
                new Vector2(0f, 0), new Vector2(1f, .60f), new Vector2(0f, 3f), new Vector2(0f, -36f), true);
            var previewArea = Panel(textPreview, "DialoguePreview", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, ShellHeader);
            previewArea.gameObject.AddComponent<RectMask2D>();
            var previewStage = Panel(previewArea, "TextStage", Vector2.zero, Vector2.one,
                new Vector2(1, 1), new Vector2(-1, -42), ShellBase);
            AddPreviewBackdrop(previewStage, .57f);
            var captionPlate = Panel(previewStage, "CaptionPlate", new Vector2(.065f, .22f), new Vector2(.935f, .70f),
                Vector2.zero, Vector2.zero, new Color(.04f,.05f,.05f,.84f));
            var previewBar = UiWidgets.CreateRect(previewArea, "PreviewBar", Vector2.up, Vector2.one, new Vector2(0,-42), Vector2.zero);
            DrawIcon(previewBar, "play", 24, 21, Gold);
            var previewTitle = DialogueLabel(previewBar, "PreviewTitle", "", 15, new Vector2(35,0), new Vector2(-10,0));
            previewTitle.color = UiWidgets.DialogueAccent;
            var previewRect = UiWidgets.CreateRect(captionPlate, "Text", Vector2.zero, Vector2.one, new Vector2(12, 6), new Vector2(-12, -6));
            var preview = previewRect.gameObject.AddComponent<TextMeshProUGUI>();
            _linePreviewEffects = new SubtitleEffectRenderer(preview, preview: true);
            Settings.ApplySubtitleTextOverrides(preview);
            preview.enableWordWrapping = true;
            preview.overflowMode = TextOverflowModes.Ellipsis;
            preview.alignment = TextAlignmentOptions.Center;
            preview.fontSize = Mathf.Clamp(preview.fontSize, 22f, 42f);
            var revert = DialogueButton(editPane, "Revert", I18n.Text("CustomDialogue.Revert", "恢复原文"),
                Vector2.zero, new Vector2(.32f, 0f), Vector2.zero, new Vector2(-4f, 32f));
            var discard = DialogueButton(editPane, "Discard", I18n.Text("CustomDialogue.Discard", "放弃编辑"),
                new Vector2(.32f, 0f), new Vector2(.66f, 0f), Vector2.zero, new Vector2(-4f, 32f));
            var save = DialogueButton(editPane, "Save", I18n.Text("PhraseFilter.Save", "保存"),
                new Vector2(.66f, 0f), Vector2.right, Vector2.zero, new Vector2(0f, 32f));

            UiWidgets.SetDialogueRowColor(save, new Color(.23f,.4f,.28f,1));
            var empty = Panel(detail, "Guide", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0,-112), ShellBase);
            var guide = DialogueLabel(empty, "GuideText", PlayerText("Guide"), 15, new Vector2(22,20), new Vector2(-22,-20));
            guide.alignment = TextAnchor.MiddleCenter;
            guide.color = UiWidgets.DialogueAccent;
            var addBox = UiWidgets.CreateRect(box, "NewVoice", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            addBox.gameObject.AddComponent<Image>().color = new Color(0,0,0,.79f);
            var form = UiWidgets.CreateRect(addBox, "Form", new Vector2(.5f,.5f), new Vector2(.5f,.5f),
                new Vector2(-212,-83), new Vector2(212,83));
            form.gameObject.AddComponent<Image>().color = UiWidgets.DialogueHeader;
            var formLabel = DialogueLabel(form, "Title", PlayerText("AddVoice"), 16, new Vector2(16,119), new Vector2(-16,-6));
            formLabel.color = UiWidgets.DialogueAccent;
            var voiceKey = DialogueField(form, "VoiceKey", PlayerText("VoiceKey"), Vector2.zero, Vector2.one,
                new Vector2(16,75), new Vector2(-16,-52));
            var createVoice = DialogueButton(form, "Confirm", PlayerText("AddVoice"), Vector2.zero, Vector2.one,
                new Vector2(218,15), new Vector2(-16,-114));
            var cancelVoice = DialogueButton(form, "Cancel", PlayerText("Cancel"), Vector2.zero, Vector2.one,
                new Vector2(16,15), new Vector2(-218,-114));
            cancelVoice.onClick.AddManagedListener(() => addBox.gameObject.SetActive(false));
            addBox.gameObject.SetActive(false);
            var languages = PhraseSubtitle.GetEditorLanguages();
            if (languages.Count == 0) languages.Add(I18n.DefaultLanguage);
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
            var voiceInfoLabel = voiceInfo.GetComponentInChildren<Text>(true);
            bool showVoiceInfo = false;
            void RefreshVoiceLanguage()
            {
                voiceLanguage.interactable = VoiceLanguages.IsVoice(voice);
                string marked = voiceLanguage.interactable ? VoiceLanguages.VoiceOverride(voice) : VoiceLanguages.Unknown;
                string name = marked == VoiceLanguages.Unknown ? I18n.Text("CustomDialogue.OriginalUnknown", "未知") :
                    marked != null ? SettingControlFactory.LanguageDisplayName(marked) :
                    I18n.Format("CustomDialogue.OriginalDefault", "默认（{0}）",
                        SettingControlFactory.LanguageDisplayName(VoiceLanguages.ForVoice(voice)));
                voiceLanguageLabel.text = I18n.Format("CustomDialogue.OriginalLanguage", "原声语言 · {0}", name);
                voiceInfo.interactable = voiceLanguage.interactable;
                bool expandedInfo = voiceLanguage.interactable && showVoiceInfo;
                voiceInfoLabel.text = I18n.Text("DialogueManager.VoiceInfo", "声线信息");
                var angle = voiceFold.localRotation;
                var targetAngle = Quaternion.Euler(0, 0, expandedInfo ? -90f : 0f);
                if (Quaternion.Angle(angle, targetAngle) > 1f)
                    Animate(voiceFold, FoldDuration, t => voiceFold.localRotation = Quaternion.Slerp(angle, targetAngle, t));
                voiceLanguage.gameObject.SetActive(expandedInfo);
                voiceScroll.offsetMax = new Vector2(0f, expandedInfo ? -105f : -70f);
            }
            float restoreUntil = -1;
            var restoreLabel = revert.GetComponentInChildren<Text>(true);
            void CancelRestore()
            {
                restoreUntil = -1;
                restoreLabel.text = randomOriginals ? PlayerText("RestoreRandom") : I18n.Text("CustomDialogue.Revert", "恢复原文");
            }
            bool adding = false, originalIsUnchanged = true;
            int page = 0;
            int activeTab = 0;
            Func<bool> hasEffectDraft = null;
            string hint = PlayerText("GuideShort");
            bool HasDraft() => editor.text != savedText ||
                (adding && (triggerField.text.Length != 0 || netIdField.text.Length != 0));
            bool CanSwitch()
            {
                if (!HasDraft() && hasEffectDraft?.Invoke() != true) return true;
                status.text = PlayerText("SwitchHint");
                return false;
            }
            _canCloseCustomDialogue = () =>
            {
                if (PhraseFilterPanel.IsOpen) return false;
                if (addBox.gameObject.activeSelf) { addBox.gameObject.SetActive(false); return false; }
                if (activeTab == 2)
                {
                    if (CanSwitch()) CloseEffects();
                    return false;
                }
                return CanSwitch();
            };

            void CloseEffects()
            {
                activeTab = 0;
                status.text = "";
                RefreshDetail(animate: true);
                UiWidgets.ClearChildren(effectsPane);
            }

            void RefreshDetail(bool animate = false)
            {
                bool selected = !adding && trigger != null;
                for (int i = 0; i < detailPanes.Length; i++)
                {
                    detailPanes[i].gameObject.SetActive(i == activeTab);
                    detailTabs[i].interactable = i != activeTab && (i == 0 || selected);
                    StyleTab(detailTabs[i], i == activeTab, underline: false);
                }
                bool editingText = activeTab == 0 && (selected || adding);
                editPane.gameObject.SetActive(editingText);
                browsePane.anchorMin = new Vector2(0, editingText ? .49f : 0);
                SlideTabUnderline(tabs, detailTabs[activeTab]);
                empty.gameObject.SetActive(!selected && !adding);
                context.text = selected ? PhraseFilterPanel.GetVoiceDisplayName(voice) + "  /  " +
                    PhraseFilterPanel.FormatTriggerLabel(trigger) + "  /  " + PhraseFilterPanel.GetNetIdLabel(netId) :
                    adding ? voice : PlayerText("Details");
                context.color = UiWidgets.DialogueAccent;
                _stopEffects?.Invoke();
                _tickEffects = _stopEffects = null;
                hasEffectDraft = null;
                if (activeTab == 0) RefreshPreview();
                else _linePreviewEffects.Clear();
                if (activeTab == 1)
                    BuildDialogueDisplay(displayPane, voice, trigger, netId, status);
                if (activeTab == 2)
                    hasEffectDraft = BuildDialogueEffects(effectsPane, language, voice, trigger, netId, originalSample, CloseEffects);
                if (animate)
                {
                    FadePage(detailPanes[activeTab]);
                    if (editingText) FadePage(editPane);
                }
            }

            void RefreshPreview()
            {
                bool general = string.Equals(netIdField.text.Trim(), "General", StringComparison.OrdinalIgnoreCase);
                editHeading.text = randomOriginals
                    ? PlayerText(originalIsUnchanged ? "RandomOverride" : "FixedOverride")
                    : general ? PlayerText("FixedText") : I18n.Text("CustomDialogue.Edit", "自定义文本");
                previewTitle.text = previewIndex >= 0
                    ? PlayerText("PreviewOption") + " " + (previewIndex + 1)
                    : I18n.Text("PreviewTitle", "预览");
                string text = editor.text;
                if (previewIndex >= 0 || string.IsNullOrWhiteSpace(text) || (originalIsUnchanged && text == savedText)) text = originalSample;
                else text = PhraseSubtitle.SafeCustomDialogue(text);
                text = StreamerFilter.Apply(text, language);
                SubtitleChannelFonts.SetText(preview, text ?? "", Settings.Channel.Subtitle);
                var plan = activeTab != 0 || trigger == null ? null : SubtitleEffectRules.Build(null, text,
                    voice: voice, trigger: trigger, netId: netId, sourceVoice: voice, sourceId: netId, language: language);
                _linePreviewEffects.SetPlan(plan, Time.unscaledTime, 23);
                save.interactable = (adding || trigger != null) && HasDraft() && !string.IsNullOrWhiteSpace(editor.text);
                discard.interactable = HasDraft();
            }

            void SelectOriginal(int index)
            {
                previewIndex = index;
                for (int n = 0; n < variants.Count; ++n)
                    UiWidgets.SetDialogueRowColor(variants[n], n == index ? UiWidgets.DialogueSelected : UiWidgets.DialogueRow);
                RefreshPreview();
            }

            void ShowOriginals(List<string> lines, string preferred, bool hasOverride)
            {
                randomOriginals = string.Equals(netId, "General", StringComparison.OrdinalIgnoreCase) && lines?.Count > 1;
                original.gameObject.SetActive(!randomOriginals);
                choices.gameObject.SetActive(randomOriginals);
                variants.Clear();
                UiWidgets.ClearChildren(choiceRows);
                previewIndex = -1;
                sourceHeading.text = I18n.Text("CustomDialogue.Original", "原文");
                if (!randomOriginals)
                {
                    original.SetTextWithoutNotify(lines == null ? "" : string.Join("\n", lines));
                    return;
                }
                sourceHeading.text = I18n.Format("Player.Variants", "随机原文 · 每次从 {0} 条中选 1 条 · 点击预览", lines.Count);
                for (int n = 0; n < lines.Count; ++n)
                {
                    int index = n;
                    var row = DialogueButton(choiceRows, "Variant", "", Vector2.zero, Vector2.right, Vector2.zero, Vector2.zero);
                    var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
                    layout.childControlWidth = layout.childControlHeight = true;
                    layout.childForceExpandHeight = layout.childForceExpandWidth = false;
                    layout.padding = new RectOffset(9,9,7,7);
                    layout.childAlignment = TextAnchor.MiddleLeft;
                    var number = row.GetComponentInChildren<Text>(true);
                    number.text = (n + 1).ToString("00");
                    number.color = UiWidgets.DialogueAccent;
                    number.alignment = TextAnchor.MiddleLeft;
                    var width = number.gameObject.AddComponent<LayoutElement>();
                    width.minWidth = width.preferredWidth = 32;
                    var line = DialogueLabel((RectTransform)row.transform, "Text", lines[n], 14, Vector2.zero, Vector2.zero);
                    line.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                    row.onClick.AddManagedListener(() =>
                    {
                        originalSample = lines[index];
                        SelectOriginal(index == previewIndex && editor.text.Length > 0 ? -1 : index);
                    });
                    variants.Add(row);
                }
                int match = preferred == null ? -1 : lines.IndexOf(preferred);
                if (!hasOverride)
                {
                    previewIndex = Math.Max(0, match);
                    originalSample = lines[previewIndex];
                }
                LayoutRebuilder.ForceRebuildLayoutImmediate(choiceRows);
                choiceScroll.StopMovement();
                choiceScroll.verticalNormalizedPosition = 1f - (float)Math.Max(0, match) / (lines.Count - 1);
            }

            void SelectLine(string nextTrigger, string nextNetId, bool isNew, string preferred = null)
            {
                CancelRestore();
                trigger = nextTrigger;
                netId = nextNetId;
                adding = isNew;
                if (adding || trigger == null) activeTab = 0;
                keyRow.gameObject.SetActive(adding);
                textBody.offsetMax = new Vector2(0f, adding ? -71f : -36f);
                triggerField.SetTextWithoutNotify(trigger ?? "");
                netIdField.SetTextWithoutNotify(netId ?? "");
                triggerField.interactable = adding;
                netIdField.interactable = adding;
                var entry = trigger == null ? (Original: (List<string>)null, Edited: (string)null)
                    : PhraseSubtitle.GetEditorText(language, voice, trigger, netId);
                originalSample = entry.Original?.FirstOrDefault() ?? "";
                originalIsUnchanged = entry.Edited == null;
                ShowOriginals(entry.Original, preferred, entry.Edited != null);
                savedText = entry.Edited ?? (randomOriginals ? "" : originalSample);
                editor.placeholder.GetComponent<Text>().text = randomOriginals && entry.Edited == null ? PlayerText("KeepRandom") : I18n.Text("CustomDialogue.Enter", "输入台词");
                editor.SetTextWithoutNotify(savedText);
                editor.interactable = adding || trigger != null;
                revert.interactable = entry.Edited != null;
                restoreLabel.text = randomOriginals ? PlayerText("RestoreRandom") : I18n.Text("CustomDialogue.Revert", "恢复原文");
                status.text = trigger == null && !adding ? hint : "";
                if (!adding && trigger != null && (string.Equals(netId, "General", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(voice, "Default_Voice", StringComparison.OrdinalIgnoreCase))) status.text = PlayerText("Shared");
                SelectOriginal(previewIndex);
                RefreshDetail();
            }

            bool Contains(string value, string query) => value != null && value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

            Button AddRow(RectTransform parent, string label, bool selected, float indent = 7f)
            {
                var row = UiWidgets.InstantiateButton(template, parent, label, new Vector2(indent, 0f), new Vector2(-6f, 0f), true, 0f);
                var text = row.GetComponentInChildren<Text>(true);
                Fit(text, 15);
                text.color = selected ? Gold : Color.white;
                UiWidgets.SetDialogueRowColor(row, selected ? UiWidgets.DialogueSelected : ShellPanel);
                Panel(row.transform, "Underline", Vector2.zero, Vector2.right, Vector2.zero,
                    new Vector2(0, selected ? 2 : 1), selected ? Gold : Rule);
                return row;
            }

            const int perPage = 24;
            var hits = new List<(string Voice, string Trigger, string Id, string Text, string Mark)>();
            int scan = -1;
            float due = 0;
            var effects = SubtitleEffectRules.EditedKeys(language);
            var scopes = new[] { allButton, recentButton, mineButton };
            string EventTitle(string value)
            {
                string label = PhraseFilterPanel.FormatTriggerLabel(value);
                int separator = label.IndexOf(" - ", StringComparison.Ordinal);
                return separator < 0 ? label : label.Substring(separator + 3);
            }
            LibraryScope scope = PhraseSubtitle.RecentLines().Any(r => r.Language == language)
                ? LibraryScope.Recent : LibraryScope.All;

            void UpdateScope()
            {
                for (int i = 0; i < scopes.Length; i++)
                    StyleTab(scopes[i], i == (int)scope, underline: false);
                SlideTabUnderline(nav, scope == LibraryScope.Voice ? null : scopes[(int)scope]);
                scopeText.text = scope == LibraryScope.Voice ? PhraseFilterPanel.GetVoiceDisplayName(voice) :
                    PlayerText(scope == LibraryScope.All ? "AllVoices" : scope == LibraryScope.Mine ? "MineHint" : "RecentHint");
                add.gameObject.SetActive(scope == LibraryScope.Voice);
                voiceInfo.gameObject.SetActive(scope == LibraryScope.Voice);
                if (scope != LibraryScope.Voice)
                {
                    voiceLanguage.gameObject.SetActive(false);
                    voiceScroll.offsetMax = new Vector2(0, -39);
                }
                else RefreshVoiceLanguage();
            }

            void RenderHits(bool reset)
            {
                UiWidgets.ClearChildren(lineContent);
                int pages = Math.Max(1, (hits.Count + perPage - 1) / perPage);
                page = Mathf.Clamp(page, 0, pages - 1);
                foreach (var hit in hits.Skip(page * perPage).Take(perPage))
                {
                    bool selected = string.Equals(hit.Voice, voice, StringComparison.OrdinalIgnoreCase) &&
                        hit.Trigger == trigger && hit.Id == netId;
                    var row = AddRow(lineContent, "", selected);
                    row.GetComponent<LayoutElement>().preferredHeight = 53;
                    var label = row.GetComponentInChildren<Text>(true);
                    label.text = hit.Text.Replace('\n', ' ').Replace('\r', ' ');
                    label.fontSize = 15;
                    label.horizontalOverflow = HorizontalWrapMode.Wrap;
                    label.rectTransform.offsetMin = new Vector2(10, 2);
                    label.rectTransform.offsetMax = new Vector2(-6, -22);
                    var meta = DialogueLabel((RectTransform)row.transform, "Source",
                        (effects.Contains(hit.Voice + "|" + hit.Trigger + "|" + hit.Id) ? PlayerText("Fx") + " · " : "") +
                        hit.Mark + PhraseFilterPanel.GetVoiceDisplayName(hit.Voice) + "  /  " +
                        EventTitle(hit.Trigger) + "  ·  " + PhraseFilterPanel.GetNetIdLabel(hit.Id),
                        12, new Vector2(10, 28), new Vector2(-5, -2));
                    meta.color = Muted;
                    Fit(meta, 12);
                    meta.horizontalOverflow = HorizontalWrapMode.Wrap;
                    row.onClick.AddManagedListener(() =>
                    {
                        if (!CanSwitch()) return;
                        voice = hit.Voice;
                        if (activeTab != 2) activeTab = 0;
                        SelectLine(hit.Trigger, hit.Id, false, hit.Text);
                        RenderHits(false);
                    });
                }
                if (hits.Count == 0)
                    Caption(lineContent, scan >= 0 ? PlayerText("Scanning") :
                        scope == LibraryScope.Recent && lineSearch.text.Length == 0 ? PlayerText("EmptyRecent") :
                        scope == LibraryScope.Mine && lineSearch.text.Length == 0 ? PlayerText("EmptyMine") :
                        I18n.Text("CustomDialogue.NoMatches", "没有符合条件的台词。"), 78);
                pageLabel.text = (page + 1) + " / " + pages + "  ·  " + hits.Count +
                    (scan >= 0 ? "  ·  " + scan + "/" + voices.Count : "");
                previous.interactable = page > 0;
                next.interactable = page + 1 < pages;
                LayoutRebuilder.ForceRebuildLayoutImmediate(lineContent);
                if (reset) lineScrollRect.verticalNormalizedPosition = 1;
            }

            void FindInVoice(string key, string query)
            {
                bool allVoice = query.Length == 0 || Contains(key, query) || Contains(PhraseFilterPanel.GetVoiceDisplayName(key), query);
                foreach (var group in PhraseSubtitle.SortedEditorIndex(language, key))
                {
                    bool allEvent = allVoice || Contains(group.Key, query) || Contains(PhraseFilterPanel.FormatTriggerLabel(group.Key), query);
                    foreach (string id in group.Value)
                    {
                        var entry = PhraseSubtitle.GetEditorText(language, key, group.Key, id);
                        string matched = null;
                        if (!allEvent && !Contains(id, query) && !Contains(entry.Edited, query))
                        {
                            if (entry.Original != null)
                                foreach (var line in entry.Original)
                                    if (Contains(line, query)) { matched = line; break; }
                            if (matched == null) continue;
                        }
                        string mark = entry.Edited == null ? "" : I18n.Text("Player.Edited", "已编辑") + " · ";
                        if (scope == LibraryScope.Mine)
                        {
                            foreach (string channel in PhraseFilterManager.Channels)
                                if (PhraseFilterManager.EvaluateLine(channel, key, group.Key, id, out _, out _) == PhraseFilterManager.LineRule.Explicit)
                                { mark += PlayerText("Rule") + " · "; break; }
                            if (mark.Length == 0 && !effects.Contains(key + "|" + group.Key + "|" + id)) continue;
                        }
                        if (string.Equals(id, "General", StringComparison.OrdinalIgnoreCase) && entry.Original?.Count > 1)
                            mark += (entry.Edited == null ? PlayerText("Random") + " ×" + entry.Original.Count : PlayerText("Fixed")) + "  ·  ";
                        hits.Add((key, group.Key, id, entry.Edited ?? matched ?? entry.Original?.FirstOrDefault() ?? "—", mark));
                    }
                }
            }

            void RefreshLines(bool resetPage)
            {
                if (resetPage) page = 0;
                hits.Clear();
                scan = -1;
                UpdateScope();
                string q = lineSearch.text.Trim();
                if (scope == LibraryScope.Recent)
                {
                    foreach (var line in PhraseSubtitle.RecentLines())
                    {
                        if (line.Language != language) continue;
                        if (q.Length > 0 && !Contains(line.Text, q) && !Contains(line.Speaker, q) && !Contains(line.Voice, q) &&
                            !Contains(line.Id, q) && !Contains(PhraseFilterPanel.FormatTriggerLabel(line.Trigger), q)) continue;
                        string source = string.Equals(line.Speaker, line.Voice, StringComparison.OrdinalIgnoreCase)
                            ? "" : line.Speaker + " → ";
                        hits.Add((line.Voice, line.Trigger, line.Id, line.Text, source));
                    }
                }
                else if (scope == LibraryScope.Voice) FindInVoice(voice, q);
                else
                {
                    scan = 0;
                }
                if (scan < 0 || resetPage) RenderHits(resetPage);
                else
                {
                    previous.interactable = next.interactable = false;
                    pageLabel.text = PlayerText("Scanning");
                }
            }

            // Incremental work on the Unity thread. No background access to the game's locale and rule caches.
            _tickLibrary = () =>
            {
                if (PhraseFilterPanel.IsOpen) return;
                if (activeTab == 0) _linePreviewEffects.UpdateDialogue(Time.unscaledTime);
                _tickEffects?.Invoke();
                if (restoreUntil > 0 && Time.unscaledTime > restoreUntil) CancelRestore();
                if (due > 0)
                {
                    if (Time.unscaledTime < due) return;
                    due = 0;
                    RefreshLines(true);
                }
                if (scan < 0) return;
                int before = hits.Count;
                float stop = Time.realtimeSinceStartup + .003f;
                string query = lineSearch.text.Trim();
                do { FindInVoice(voices[scan++], query); }
                while (scan < voices.Count && Time.realtimeSinceStartup < stop);
                if (scan >= voices.Count) scan = -1;
                if (scan < 0 || (page == 0 && before < perPage && hits.Count >= perPage)) RenderHits(false);
            };

            void SetScope(LibraryScope target, string key = null)
            {
                if (!CanSwitch()) return;
                bool changed = scope != target;
                scope = target;
                if (changed || target == LibraryScope.Voice) FadePage(lineScrollRect.viewport);
                if (key != null) voice = key;
                due = 0;
                SelectLine(null, null, false);
                RefreshLines(true);
                RefreshVoices();
            }

            void SelectVoice(string key) => SetScope(LibraryScope.Voice, key);
            allButton.onClick.AddManagedListener(() => SetScope(LibraryScope.All));
            recentButton.onClick.AddManagedListener(() => SetScope(LibraryScope.Recent));
            mineButton.onClick.AddManagedListener(() => SetScope(LibraryScope.Mine));
            clearQuery.onClick.AddManagedListener(() => lineSearch.text = "");
            _refreshPersonalRules = () =>
            {
                effects = SubtitleEffectRules.EditedKeys(language);
                if (scope == LibraryScope.Mine) RefreshLines(false);
                else RenderHits(false);
            };


            void RefreshVoices()
            {
                UiWidgets.ClearChildren(voiceContent);
                string query = voiceSearch.text.Trim();
                foreach (string key in voices)
                {
                    string label = PhraseFilterPanel.GetVoiceDisplayName(key);
                    if (!Contains(label, query) && !Contains(key, query)) continue;
                    var row = AddRow(voiceContent, label, scope == LibraryScope.Voice && voice == key);
                    row.onClick.AddManagedListener(() =>
                    {
                        if (scope == LibraryScope.Voice && voice == key) return;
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
                var index = PhraseSubtitle.GetEditorIndex(language, voice);
                if (index.TryGetValue(keyTrigger, out var ids) && ids.Exists(id => string.Equals(id, keyId, StringComparison.OrdinalIgnoreCase)))
                {
                    SelectLine(keyTrigger, keyId, false);
                }
                else SelectLine(null, null, false);
                RefreshLines(false);
                status.text = restore ? I18n.Text("CustomDialogue.Restored", "已恢复原文。") : I18n.Text("PhraseFilter.Saved", "修改已保存。");
            }

            close.onClick.AddManagedListener(() => { if (CanSwitch()) CloseCustomDialogue(); });
            batch.onClick.AddManagedListener(() =>
            {
                if (!CanSwitch()) return;
                try { PhraseFilterPanel.OpenForDialogue(trigger != null || scope == LibraryScope.Voice ? voice : null, trigger, () => { RefreshDetail(); _refreshPersonalRules?.Invoke(); }); }
                catch (Exception ex)
                {
                    PhraseFilterPanel.CloseForDialogue();
                    Subtitle.Plugin.Log?.LogError("[SettingsUI] Could not open batch filters: " + ex);
                    status.text = I18n.Text("CustomDialogue.OpenFailed", "无法打开自定义台词，请查看日志。");
                }
            });
            for (int i = 0; i < detailTabs.Length; i++)
            {
                int tab = i;
                detailTabs[i].onClick.AddManagedListener(() =>
                {
                    if (!CanSwitch()) return;
                    activeTab = tab;
                    status.text = "";
                    RefreshDetail(animate: true);
                });
            }
            languageButton.interactable = languages.Count > 1;
            languageButton.onClick.AddManagedListener(() =>
            {
                if (!CanSwitch()) return;
                languageIndex = (languageIndex + 1) % languages.Count;
                language = languages[languageIndex];
                effects = SubtitleEffectRules.EditedKeys(language);
                UpdateLanguageLabel();
                SetScope(scope);
            });
            voiceInfo.onClick.AddManagedListener(() => { showVoiceInfo = !showVoiceInfo; RefreshVoiceLanguage(); });
            voiceLanguage.onClick.AddManagedListener(delegate
            {
                string current = VoiceLanguages.VoiceOverride(voice);
                int choice = originalLanguages.FindIndex(code => string.Equals(code, current, StringComparison.OrdinalIgnoreCase));
                string nextLanguage = originalLanguages[(choice + 1) % originalLanguages.Count];
                if (VoiceLanguages.SaveVoice(voice, nextLanguage))
                {
                    _ = SubtitleSystem.PhraseSubtitle.WarmCurrentLocaleAsync(originalsOnly: true);
                    RefreshVoiceLanguage();
                    Settings.TryRefreshSubtitleStyleRuntime();
                }
                else status.text = I18n.Text("PhraseFilter.SaveFailed", "保存失败，请查看日志。");
            });
            addVoice.onClick.AddManagedListener(delegate
            {
                if (!CanSwitch()) return;
                voiceKey.SetTextWithoutNotify("");
                formLabel.text = PlayerText("AddVoice");
                addBox.gameObject.SetActive(true);
                voiceKey.ActivateInputField();
            });
            createVoice.onClick.AddManagedListener(delegate
            {
                string key = voiceKey.text.Trim();
                string known = voices.Find(value => string.Equals(value, key, StringComparison.OrdinalIgnoreCase));
                if (key.Length == 0 || (known == null && !VoiceLanguages.SaveVoice(key, VoiceLanguages.DefaultLanguage)))
                {
                    formLabel.text = PlayerText("VoiceKey");
                    return;
                }
                addBox.gameObject.SetActive(false);
                voices = PhraseSubtitle.GetEditorVoices();
                voiceSearch.SetTextWithoutNotify("");
                SelectVoice(known ?? key);
            });
            voiceSearch.onValueChanged.AddManagedListener(delegate { RefreshVoices(); voiceScrollRect.verticalNormalizedPosition = 1f; });
            lineSearch.onValueChanged.AddManagedListener(delegate { scan = -1; due = Time.unscaledTime + .20f; });
            editor.onValueChanged.AddManagedListener(delegate { CancelRestore(); SelectOriginal(-1); });
            triggerField.onValueChanged.AddManagedListener(delegate { RefreshPreview(); });
            netIdField.onValueChanged.AddManagedListener(delegate { RefreshPreview(); });
            previous.onClick.AddManagedListener(() => { --page; RenderHits(true); });
            next.onClick.AddManagedListener(() => { ++page; RenderHits(true); });
            add.onClick.AddManagedListener(() => { if (CanSwitch()) SelectLine(null, null, true); });
            revert.onClick.AddManagedListener(() =>
            {
                if (restoreUntil >= Time.unscaledTime) { CancelRestore(); SaveLine(true); return; }
                restoreUntil = Time.unscaledTime + 4;
                restoreLabel.text = PlayerText("Confirm");
            });
            discard.onClick.AddManagedListener(() => SelectLine(trigger, netId, false));
            save.onClick.AddManagedListener(() => SaveLine(false));
            UpdateLanguageLabel();
            RefreshVoiceLanguage();
            SelectLine(null, null, false);
            RefreshVoices();
            RefreshLines(true);
        }

        private static Button DialogueTab(RectTransform row, string name, string label, int column) =>
            DialogueButton(row, name, label, new Vector2(column / 3f, 0f), new Vector2((column + 1) / 3f, 1f),
                new Vector2(column == 0 ? 0f : 2f, 0f), new Vector2(column == 2 ? 0f : -2f, 0f));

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
            bg.color = UiWidgets.DialogueHeader;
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
