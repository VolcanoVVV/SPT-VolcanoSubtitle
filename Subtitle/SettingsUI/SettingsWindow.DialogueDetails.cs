using System;
using Subtitle.Api;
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
        private void BuildDialogueDisplay(RectTransform pane, string voice, string trigger, string id, Text status)
        {
            UiWidgets.ClearChildren(pane);
            bool generalLine = string.Equals(id, "General", StringComparison.OrdinalIgnoreCase);
            for (int i = 0; i < PhraseFilterManager.Channels.Count; i++)
            {
                string channel = PhraseFilterManager.Channels[i];
                var rule = PhraseFilterManager.EvaluateLine(channel, voice, trigger, id, out bool exact, out bool general);
                bool allowed = generalLine ? general : exact;
                bool editable = !generalLine && !PhraseFilterPanel.HasPendingChanges &&
                    (rule == PhraseFilterManager.LineRule.Inherited || rule == PhraseFilterManager.LineRule.Explicit);

                float top = -i * 76f;
                var row = UiWidgets.CreateRect(pane, channel, Vector2.up, Vector2.one,
                    new Vector2(0f, top - 71f), new Vector2(0f, top));
                row.gameObject.AddComponent<Image>().color = ShellHeader;
                var heading = UiWidgets.CreateRect(row, "Heading", Vector2.up, Vector2.one,
                    new Vector2(8, -34), new Vector2(-226, -3));
                DrawIcon(heading, TabIcon("channel" + i), 17, 21, Gold);
                var channelLabel = DialogueLabel(heading, "Channel", PhraseFilterPanel.GetChannelDisplayName(channel), 17,
                    new Vector2(35, 0), Vector2.zero);
                channelLabel.color = Gold;
                var choices = UiWidgets.CreateRect(row, "Rule", Vector2.one, Vector2.one, new Vector2(-226,-32), new Vector2(-5,-4));
                bool inherited = rule != PhraseFilterManager.LineRule.Explicit;
                var inherit = DialogueTab(choices, "Inherit", I18n.Text("DialogueManager.Inherit", "继承"), 0);
                var allowLine = DialogueTab(choices, "Allow", I18n.Text("DialogueManager.Allow", "允许"), 1);
                var blockLine = DialogueTab(choices, "Block", I18n.Text("DialogueManager.Block", "屏蔽"), 2);
                inherit.interactable = editable && !inherited;
                allowLine.interactable = editable && (inherited || !allowed);
                blockLine.interactable = editable && (inherited || allowed);
                UiWidgets.SetDialogueRowColor(inherited ? inherit : allowed ? allowLine : blockLine,
                    inherited ? UiWidgets.DialogueSelected : allowed ? new Color(.24f,.44f,.29f,1) : new Color(.5f,.23f,.2f,1));
                string reason = (allowed ? I18n.Text("DialogueManager.Allow", "允许") : I18n.Text("DialogueManager.Block", "屏蔽"))
                    + " · " + DescribeDialogueRule(rule, generalLine);
                string extra = !IsDialogueChannelEnabled(channel)
                    ? I18n.Text("DialogueManager.ChannelOff", "渠道总开关已关闭")
                    : !generalLine && !exact && general
                        ? I18n.Text("DialogueManager.GeneralAllowed", "仍允许查找通用台词") : null;
                var note = DialogueLabel(row, "Reason", extra == null ? reason : reason + " · " + extra, 12,
                    new Vector2(8f, 1f), new Vector2(-8f, -33f));
                note.verticalOverflow = VerticalWrapMode.Truncate;

                void SaveRule(bool? allow)
                {
                    bool saved = PhraseFilterManager.TrySetLineRule(channel, voice, trigger, id, allow);
                    status.text = saved ? I18n.Text("PhraseFilter.Saved", "修改已保存。")
                        : I18n.Text("PhraseFilter.SaveFailed", "保存失败，请查看日志。");
                    if (saved) { BuildDialogueDisplay(pane, voice, trigger, id, status); _refreshPersonalRules?.Invoke(); }
                }

                allowLine.onClick.AddManagedListener(() => SaveRule(true));
                blockLine.onClick.AddManagedListener(() => SaveRule(false));
                inherit.onClick.AddManagedListener(() => SaveRule(null));
            }
            var hint = UiWidgets.CreateRect(pane, "DisplayHint", Vector2.up, Vector2.one, new Vector2(7f, -292f), new Vector2(-5f, -229f));
            var label = DialogueLabel(hint, "Text", PhraseFilterPanel.HasPendingChanges
                ? I18n.Text("DialogueManager.BatchUnsaved", "请先保存批量规则，或点击刷新以放弃修改。")
                : I18n.Text("DialogueManager.DisplayHint", "这里显示台词过滤结果。角色类别、距离和战斗显示设置也会影响实际显示。"),
                12, Vector2.zero, Vector2.zero);
            label.alignment = TextAnchor.UpperLeft;
        }

        private static bool IsDialogueChannelEnabled(string channel)
        {
            switch (channel)
            {
                case "Danmaku": return Settings.EnableDanmaku?.Value == true;
                case "World3D": return Settings.EnableWorld3D?.Value == true;
                default: return Settings.EnableSubtitle?.Value == true;
            }
        }

        private static string DescribeDialogueRule(PhraseFilterManager.LineRule rule, bool generalLine)
        {
            switch (rule)
            {
                case PhraseFilterManager.LineRule.GlobalDisabled:
                    return I18n.Text("DialogueManager.GlobalDisabled", "全局规则已停用该语音事件");
                case PhraseFilterManager.LineRule.GlobalGeneralOnly:
                    return I18n.Text("DialogueManager.GlobalGeneralOnly", "全局规则仅允许通用台词");
                case PhraseFilterManager.LineRule.VoiceDisabled:
                    return I18n.Text("DialogueManager.VoiceDisabled", "整套声线已停用");
                case PhraseFilterManager.LineRule.EventDisabled:
                    return I18n.Text("DialogueManager.EventDisabled", "该声线的语音事件已停用");
                case PhraseFilterManager.LineRule.EventGeneralOnly:
                    return I18n.Text("DialogueManager.EventGeneralOnly", "该声线的事件仅使用通用台词");
                default:
                    if (generalLine) return I18n.Text("DialogueManager.GeneralRule", "在「批量过滤」中调整通用台词");
                    return rule == PhraseFilterManager.LineRule.Explicit
                        ? I18n.Text("DialogueManager.Explicit", "此台词的独立规则")
                        : I18n.Text("DialogueManager.Inherited", "继承当前过滤规则");
            }
        }

        private static string[] EffectNames() => new[] { I18n.Text("DialogueEffect.Shake", "颤抖"), I18n.Text("DialogueEffect.Garble", "乱码"),
                I18n.Text("DialogueEffect.Blur", "模糊"), I18n.Text("Studio.Style", "文字样式"),
                I18n.Text("Studio.Wave", "波浪"), I18n.Text("Studio.Jitter", "逐字抖动"),
                I18n.Text("Studio.Pulse", "脉冲缩放"), I18n.Text("Studio.Breathe", "呼吸淡化") };

        private Func<bool> BuildDialogueEffects(RectTransform pane, string language, string voice, string trigger,
            string id, string preferred, Action close)
        {
            UiWidgets.ClearChildren(pane);
            var entry = PhraseSubtitle.GetEditorText(language, voice, trigger, id);
            bool general = string.Equals(id, "General", StringComparison.OrdinalIgnoreCase);
            bool shared = general || string.Equals(voice, "Default_Voice", StringComparison.OrdinalIgnoreCase);
            int variants = general && entry.Edited == null ? Math.Max(1, entry.Original?.Count ?? 0) : 1;
            int index = variants > 1 ? Math.Max(0, entry.Original.IndexOf(preferred)) : 0;
            var lines = new string[variants];
            var plain = new string[variants];
            for (int i = 0; i < variants; i++)
            {
                string line = entry.Edited != null ? PhraseSubtitle.SafeCustomDialogue(entry.Edited)
                    : entry.Original?.Count > 0 ? entry.Original[i] : "";
                lines[i] = StreamerFilter.Apply(line, language);
                plain[i] = SubtitleEffectText.VisibleText(lines[i]);
            }

            var header = Panel(pane, "Heading", Vector2.up, Vector2.one, new Vector2(0, -60), Vector2.zero, ShellHeader);
            DrawIcon(header, "sparkle", 26, 26, Gold);
            var editorTitle = DialogueLabel(header, "Title", I18n.Text("DialogueEffect.Editor", "台词特效"), 22,
                new Vector2(50, 27), new Vector2(-565, -1));
            editorTitle.color = Gold;
            var context = DialogueLabel(header, "Context", PhraseFilterPanel.GetVoiceDisplayName(voice) + "   /   " +
                PhraseFilterPanel.FormatTriggerLabel(trigger) + "   /   " + PhraseFilterPanel.GetNetIdLabel(id), 15,
                new Vector2(50, 2), new Vector2(-565, -29));
            context.color = Muted;
            Fit(context, 15);
            var share = DialogueButton(header, "Export", I18n.Text("PresetShare.ExportLine", "导出本句"),
                Vector2.right, Vector2.one, new Vector2(-551, 10), new Vector2(-413, -10));
            Fit(share.GetComponentInChildren<Text>(true), 16);
            var discard = DialogueButton(header, "Discard", I18n.Text("CustomDialogue.Discard", "放弃编辑"),
                Vector2.right, Vector2.one, new Vector2(-405, 10), new Vector2(-271, -10));
            Fit(discard.GetComponentInChildren<Text>(true), 16);
            var save = ActionButton(header, "Apply", I18n.Text("PhraseFilter.Save", "保存"), -264, -132, out var saveLabel, 10);
            var back = ActionButton(header, "Close", I18n.Text("DialogueManager.Back", "返回"), -125, -10, out _, 10);

            var body = UiWidgets.CreateRect(pane, "Body", Vector2.zero, Vector2.one,
                new Vector2(10, 55), new Vector2(-10, -70));
            var editor = Panel(body, "Editor", Vector2.zero, new Vector2(.415f, 1), Vector2.zero, new Vector2(-6, 0), ShellPanel);
            var rackHeader = Panel(editor, "LayersHeading", Vector2.up, Vector2.one,
                new Vector2(0, -43), Vector2.zero, ShellHeader);
            DrawIcon(rackHeader, "sparkle", 24, 23, Gold);
            var rackTitle = DialogueLabel(rackHeader, "Title", "", 17, new Vector2(46, 0), new Vector2(-10, 0));
            rackTitle.color = Gold;
            var cards = UiWidgets.CreateRect(editor, "Effects", Vector2.up, Vector2.one,
                new Vector2(6, -259), new Vector2(-6, -45));

            var inspector = Panel(editor, "Parameters", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0, -267), ShellPanel);
            var preview = Panel(body, "Preview", new Vector2(.415f, 0), Vector2.one, new Vector2(6, 0), Vector2.zero, ShellPanel);
            var previewHeader = Panel(preview, "PreviewHeader", Vector2.up, Vector2.one,
                new Vector2(0, -48), Vector2.zero, ShellHeader);
            DrawIcon(previewHeader, "play", 26, 24, Gold);
            var previewTitle = DialogueLabel(previewHeader, "Title", I18n.Text("PreviewTitle", "效果预览"), 20,
                new Vector2(48, 0), new Vector2(0, 0));
            previewTitle.rectTransform.anchorMax = new Vector2(.48f, 1);
            previewTitle.color = Gold;
            Fit(previewTitle, 20);
            var scope = DialogueLabel(previewHeader, "Scope", I18n.Format("DialogueManager.EffectScope", "全部频道 · {0}",
                SettingControlFactory.LanguageDisplayName(language)), 15, Vector2.zero, new Vector2(-14, 0));
            scope.rectTransform.anchorMin = new Vector2(.48f, 0);
            scope.alignment = TextAnchor.MiddleRight;
            scope.color = Muted;
            Fit(scope, 15);

            var stage = Panel(preview, "Scene", Vector2.zero, Vector2.one,
                new Vector2(0, 88), new Vector2(0, -49), new Color(.037f, .043f, .041f, 1f));
            AddPreviewBackdrop(stage, .51f);
            var samplePlate = Panel(stage, "Sample", new Vector2(.075f, .27f), new Vector2(.925f, .73f),
                Vector2.zero, Vector2.zero, new Color(.035f, .047f, .047f, .88f));
            Panel(samplePlate, "TopRule", Vector2.up, Vector2.one, new Vector2(0, -1), Vector2.zero, Rule);
            Panel(samplePlate, "BottomRule", Vector2.zero, Vector2.right, Vector2.zero, new Vector2(0, 1), Rule);
            var sample = UiWidgets.CreateRect(samplePlate, "Text", Vector2.zero, Vector2.one,
                new Vector2(18, 12), new Vector2(-18, -12)).gameObject.AddComponent<TextMeshProUGUI>();
            Settings.ApplySubtitleTextOverrides(sample);
            sample.fontSize = 28f;
            sample.enableWordWrapping = true;
            sample.overflowMode = TextOverflowModes.Ellipsis;
            sample.alignment = TextAlignmentOptions.Center;
            var renderer = new SubtitleEffectRenderer(sample, preview: true);

            var player = Panel(preview, "Playback", Vector2.zero, Vector2.right, new Vector2(0, 0), new Vector2(0, 87), ShellHeader);
            var replay = DialogueButton(player, "Replay", I18n.Text("DialogueEffect.Replay", "重播预览"),
                new Vector2(0, .5f), new Vector2(.27f, 1), new Vector2(8, 1), new Vector2(-4, -6));
            DrawIcon((RectTransform)replay.transform, "play", 19, 19, Gold);
            var replayLabel = replay.GetComponentInChildren<Text>(true);
            replayLabel.rectTransform.offsetMin = new Vector2(30, 0);
            replayLabel.rectTransform.offsetMax = new Vector2(-4, 0);
            Fit(replayLabel, 15);
            var loopGroup = UiWidgets.CreateRect(player, "LoopControl", new Vector2(.27f, .5f), new Vector2(.56f, 1),
                new Vector2(4, 1), new Vector2(-4, -6));
            var loopLabel = DialogueLabel(loopGroup, "Label", I18n.Text("Studio.Loop", "循环播放"), 15,
                new Vector2(7, 0), new Vector2(-72, 0));
            Fit(loopLabel, 15);
            var loop = DialogueButton(loopGroup, "Loop", "", Vector2.right, Vector2.one,
                new Vector2(-68, 0), Vector2.zero);
            var setLoop = SettingControlFactory.BuildSwitchVisual(loop, true);
            var variantRow = UiWidgets.CreateRect(player, "Variants", new Vector2(.56f, .5f), Vector2.one,
                new Vector2(4, 1), new Vector2(-8, -6));
            variantRow.gameObject.SetActive(variants > 1);
            var coverage = DialogueLabel(player, "Coverage", "", 14, new Vector2(12, 0), new Vector2(0, 0));
            coverage.rectTransform.anchorMax = new Vector2(.65f, .48f);
            coverage.color = Gold;
            Fit(coverage, 14);
            var state = DialogueLabel(player, "State", "", 14, new Vector2(0, 0), new Vector2(-12, 0));
            state.rectTransform.anchorMin = new Vector2(.65f, 0);
            state.rectTransform.anchorMax = new Vector2(1f, .48f);
            state.alignment = TextAnchor.MiddleRight;
            Fit(state, 14);

            var footer = Panel(pane, "Status", Vector2.zero, Vector2.right, new Vector2(10, 6), new Vector2(-10, 47), ShellHeader);
            DrawIcon(footer, "alert", 23, 22, Muted);
            var feedback = DialogueLabel(footer, "Message", "", 15, new Vector2(43, 0), new Vector2(-12, 0));
            feedback.color = Gold;
            Fit(feedback, 15);
            UiWidgets.MakeScrollWithContent(inspector, out var scroll, out var content, true);
            RectTransform Row(string name, float height)
            {
                var row = UiWidgets.CreateRect(content, name, Vector2.zero, Vector2.right, Vector2.zero, Vector2.zero);
                var layout = row.gameObject.AddComponent<LayoutElement>();
                layout.minHeight = layout.preferredHeight = height;
                return row;
            }
            Text Stepper(RectTransform row, Action<int> step)
            {
                var left = DialogueButton(row, "Previous", "", Vector2.zero, Vector2.up, Vector2.zero, new Vector2(38, 0));
                var right = DialogueButton(row, "Next", "", Vector2.right, Vector2.one, new Vector2(-38, 0), Vector2.zero);
                UseButtonIcon(left, "chevron-right", iconOnly: true, rotation: 180, size: 16);
                UseButtonIcon(right, "chevron-right", iconOnly: true, size: 16);
                left.onClick.AddManagedListener(() => step(-1));
                right.onClick.AddManagedListener(() => step(1));
                var label = DialogueLabel(row, "Value", "", 13, new Vector2(40, 0), new Vector2(-40, 0));
                label.alignment = TextAnchor.MiddleCenter;
                label.color = UiWidgets.DialogueAccent;
                return label;
            }
            Button Option(RectTransform parent, string name, string label, float start, float end) =>
                DialogueButton(parent, name, label, new Vector2(start, 0), new Vector2(end, 1), new Vector2(2, 2), new Vector2(-2, -2));
            void Select(Button button, bool on) =>
                UiWidgets.SetDialogueRowColor(button, on ? UiWidgets.DialogueSelected : UiWidgets.DialogueButton);

            var names = EffectNames();
            int slots = names.Length;
            var titles = new Button[slots];
            var toggles = new Button[slots];
            var rails = new Image[slots];
            var summaries = new Text[slots];
            var setSwitch = new Action<bool, bool>[slots];
            for (int i = 0; i < slots; i++)
            {
                int column = i % 2;
                int row = i / 2;
                var card = UiWidgets.CreateRect(cards, "Effect", new Vector2(column * .5f, 1f), new Vector2((column + 1) * .5f, 1f),
                    new Vector2(3, -51 * (row + 1)), new Vector2(-3, -51 * row - 3));
                titles[i] = DialogueButton(card, "Select", "", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                rails[i] = UiWidgets.CreateRect(card, "Active", Vector2.zero, Vector2.up, Vector2.zero,
                    new Vector2(3, 0)).gameObject.AddComponent<Image>();
                rails[i].raycastTarget = false;
                var title = DialogueLabel(card, "Name", names[i], 15, new Vector2(12, 18), new Vector2(-79, -1));
                title.color = Gold;
                Fit(title, 15);
                summaries[i] = DialogueLabel(card, "Target", "", 12, new Vector2(12, -20), new Vector2(-99, -8));
                summaries[i].rectTransform.anchorMin = new Vector2(0, .5f);
                summaries[i].rectTransform.anchorMax = new Vector2(1, .5f);
                summaries[i].rectTransform.offsetMin = new Vector2(12, -21);
                summaries[i].rectTransform.offsetMax = new Vector2(-78, -3);
                toggles[i] = DialogueButton(card, "Toggle", "", new Vector2(1, .5f), new Vector2(1, .5f),
                    new Vector2(-74, -14), new Vector2(-7, 14));
                setSwitch[i] = SettingControlFactory.BuildSwitchVisual(toggles[i], false);
            }

            Caption(content, I18n.Text("Studio.Parameters", "特效参数"));
            var heading = Row("Target", 39);
            var headingLabel = DialogueLabel(heading, "Label", "", 16, new Vector2(6, 0), new Vector2(0, 0));
            headingLabel.rectTransform.anchorMax = new Vector2(.4f, 1);
            headingLabel.color = UiWidgets.DialogueAccent;
            string wholeText = I18n.Text("DialogueEffect.Whole", "整句");
            var whole = Option(heading, "Whole", wholeText, .4f, .68f);
            var phrase = Option(heading, "Phrase", I18n.Text("DialogueEffect.Phrase", "指定词句"), .68f, 1);
            var selectRow = Row("Selection", 55);
            var source = DialogueField(selectRow, "Source", "", Vector2.zero, Vector2.one, new Vector2(2, 2), new Vector2(-131, -2), true);
            source.characterLimit = 0;
            source.readOnly = true;
            source.selectionColor = new Color(.93f, .72f, .32f, .55f);
            var use = DialogueButton(selectRow, "Use", I18n.Text("DialogueEffect.Use", "使用选中"), Vector2.right, Vector2.one,
                new Vector2(-126, 2), new Vector2(-2, -2));
            var wordRow = Row("Word", 37);
            var word = DialogueField(wordRow, "Match", I18n.Text("DialogueEffect.Target", "输入目标词句"),
                Vector2.zero, Vector2.one, new Vector2(2, 2), new Vector2(-2, -2));
            word.characterLimit = 0;
            var occurrenceRow = UiWidgets.CreateRect(wordRow, "Occurrence", new Vector2(.55f, 0), Vector2.one,
                new Vector2(2, 2), new Vector2(-2, -2));
            var info = DialogueLabel(Row("Help", 40), "Description", "", 13, new Vector2(6, 0), new Vector2(-4, 0));
            var modeRow = Row("Mode", 38);
            var once = Option(modeRow, "Once", I18n.Text("Studio.Once", "短暂"), 0, .5f);
            var continuous = Option(modeRow, "Continuous", I18n.Text("Studio.Continuous", "持续到台词结束"), .5f, 1);
            Slider Parameter(RectTransform row, out Text label, out Text value)
            {
                label = DialogueLabel(row, "Property", "", 13, new Vector2(6, 0), Vector2.zero);
                label.rectTransform.anchorMax = new Vector2(.30f, 1);
                value = DialogueLabel(row, "Value", "", 14, new Vector2(-87, 0), new Vector2(-7, 0));
                value.rectTransform.anchorMin = Vector2.right;
                value.rectTransform.offsetMin = new Vector2(-87, 0);
                value.alignment = TextAnchor.MiddleRight;
                value.color = UiWidgets.DialogueAccent;
                var slider = SettingControlFactory.CreateSlider(row, 1, 40, true);
                var rect = (RectTransform)slider.transform;
                rect.anchorMin = new Vector2(.31f, 0);
                rect.anchorMax = Vector2.one;
                rect.offsetMin = new Vector2(0, 10);
                rect.offsetMax = new Vector2(-96, -10);
                return slider;
            }
            var amountRow = Row("Amount", 45);
            var amount = Parameter(amountRow, out var amountName, out var amountValue);
            var rateRow = Row("Rate", 45);
            var rate = Parameter(rateRow, out var rateName, out var rateValue);
            var fontRow = Row("Font", 40);
            var bold = Option(fontRow, "Bold", I18n.Text("Studio.Bold", "加粗"), 0, .5f);
            var italic = Option(fontRow, "Italic", I18n.Text("Studio.Italic", "斜体"), .5f, 1);
            bold.GetComponentInChildren<Text>(true).fontStyle = FontStyle.Bold;
            italic.GetComponentInChildren<Text>(true).fontStyle = FontStyle.Italic;
            var tintRow = Row("Tint", 44);
            var tints = new Button[SubtitleEffectText.Tints.Length];
            for (int i = 0; i < tints.Length; i++)
            {
                var b = tints[i] = Option(tintRow, "Swatch", i == 0 ? I18n.Text("Studio.Original", "原色") : "",
                    i / (float)tints.Length, (i + 1f) / tints.Length);
                if (i == 0) continue;
                var swatch = UiWidgets.CreateRect((RectTransform)b.transform, "Tint", Vector2.zero, Vector2.one,
                    new Vector2(6, 6), new Vector2(-6, -6)).gameObject.AddComponent<Image>();
                swatch.raycastTarget = false;
                string hex = SubtitleEffectText.Tints[i];
                swatch.color = new Color32(Convert.ToByte(hex.Substring(1, 2), 16), Convert.ToByte(hex.Substring(3, 2), 16),
                    Convert.ToByte(hex.Substring(5, 2), 16), 255);
            }

            var initial = SubtitleEffectRules.GetLayers(voice, trigger, id, language);
            var saved = new DialogueEffect[slots];
            foreach (var layer in initial)
                if (!layer.IsCustom) saved[(int)layer.Kind - 1] = layer;
            var extensionsHost = Panel(editor, "ExtensionParameters", Vector2.zero, Vector2.one,
                Vector2.zero, new Vector2(0, -267), ShellPanel);
            Action<bool> refreshExtensions = null;
            var custom = BuildCustomEffectEditor(extensionsHost, initial.FindAll(effect => effect.IsCustom), typing => refreshExtensions?.Invoke(typing));
            extensionsHost.gameObject.SetActive(false);
            var extensionTab = DialogueButton(rackHeader, "Extensions", I18n.Text("Studio.Extensions", "扩展特效"),
                Vector2.right, Vector2.one, new Vector2(-153, 5), new Vector2(-8, -5));
            Fit(extensionTab.GetComponentInChildren<Text>(true), 15);
            rackTitle.rectTransform.offsetMax = new Vector2(-163, 0);
            void ShowExtensions(bool show)
            {
                extensionsHost.gameObject.SetActive(show);
                inspector.gameObject.SetActive(!show);
                UiWidgets.SetDialogueRowColor(extensionTab, show ? UiWidgets.DialogueSelected : ShellPanel);
                FadePage(show ? extensionsHost : inspector);
            }
            extensionTab.onClick.AddManagedListener(() => ShowExtensions(!extensionsHost.gameObject.activeSelf));
            var draft = new DialogueEffect[slots];
            var enabled = new bool[slots];
            var partial = new bool[slots];
            int selected = Math.Max(0, Array.FindIndex(saved, x => x != null));
            bool looping = true, binding = false, valid = true;
            int maximum = 0, from = 0, to = 0;
            float started = -1, playAt = -1, clearUntil = -1;
            string baseText = "", idleText = "";
            SubtitleEffectPlan plan = null;
            Text variant = null, occurrence = null;
            DialogueEffect Current() => draft[selected];
            bool Dirty()
            {
                for (int i = 0; i < slots; i++)
                    if (enabled[i] ? !draft[i].SameAs(saved[i]) || (partial[i] && string.IsNullOrWhiteSpace(draft[i].Match))
                        : saved[i] != null) return true;
                return custom.Dirty();
            }
            bool BlockExit()
            {
                if (!Dirty()) return false;
                feedback.text = PlayerText("SwitchHint");
                return true;
            }
            void Stop()
            {
                if (started >= 0) renderer.EndPreview(started);
                started = playAt = -1;
                if (sample) sample.text = idleText;
            }
            void Play()
            {
                Stop();
                if (plan == null) return;
                sample.text = baseText;
                started = Time.unscaledTime;
                renderer.SetPlan(plan, started, 23);
                renderer.UpdatePreview(started, started);
            }
            void ShowLine()
            {
                Stop();
                source.SetTextWithoutNotify(plain[index]);
                from = to = 0;
                use.interactable = false;
                SubtitleChannelFonts.SetText(sample, string.IsNullOrWhiteSpace(plain[index])
                    ? I18n.Text("DialogueEffect.NoLine", "当前语言没有这条台词") : lines[index], Settings.Channel.Subtitle);
                baseText = idleText = sample.text;
                variant.text = I18n.Format("DialogueEffect.Variant", "随机候选 {0} / {1}", index + 1, variants);
            }
            void LoopState()
            {
                setLoop(looping, true);
            }
            void CancelClear()
            {
                clearUntil = -1;
                saveLabel.text = I18n.Text("PhraseFilter.Save", "保存");
                UiWidgets.SetDialogueRowColor(save, new Color(.19f, .38f, .27f, 1f));
            }

            void Refresh(bool typing = false)
            {
                Stop();
                CancelClear();
                var current = Current();
                var starts = SubtitleEffectText.VisibleGlyphs(plain[index]);
                var next = new SubtitleEffectPlan(0, new DialogueEffectKind[starts.Count]);
                int count = 0, affected = 0, hits = 0;
                maximum = 0;
                bool painted = false;
                int invalid = -1;
                for (int i = 0; i < slots; i++)
                {
                    var rule = draft[i];
                    int covered = 0;
                    bool missing = partial[i] && string.IsNullOrWhiteSpace(rule.Match);
                    if (!missing && (enabled[i] || selected == i))
                    {
                        for (int n = 0; n < variants; n++)
                        {
                            int found = partial[i] ? SubtitleEffectText.CountMatches(plain[n], rule.Match, -1, out _)
                                : string.IsNullOrWhiteSpace(plain[n]) ? 0 : 1;
                            if (i == selected)
                            {
                                maximum = Math.Max(maximum, found);
                                if (n == index) hits = rule.Occurrence > 0 ? (found >= rule.Occurrence ? 1 : 0) : found;
                            }
                            if (found > 0 && found >= rule.Occurrence) covered++;
                        }
                        if (i == selected) affected = covered;
                    }
                    bool emptyStyle = i == 3 && !rule.Bold && !rule.Italic && rule.Tint == 0;
                    bool bad = enabled[i] && (covered == 0 || emptyStyle);
                    if (bad && invalid < 0) invalid = i;
                    if (enabled[i])
                    {
                        count++;
                        if (!bad) painted |= next.Add(plain[index], starts, rule);
                    }
                    rails[i].color = selected == i ? UiWidgets.DialogueAccent : Color.clear;
                    UiWidgets.SetDialogueRowColor(titles[i], selected == i ? UiWidgets.DialogueSelected : UiWidgets.DialogueRow);
                    setSwitch[i](enabled[i], true);
                    summaries[i].text = bad ? I18n.Text("Studio.Incomplete", "请检查设置") : !enabled[i] ? "—"
                        : !partial[i] ? wholeText : (rule.Occurrence > 0 ? "#" + rule.Occurrence + "  " : "") + rule.Match;
                    summaries[i].color = bad ? new Color(1, .65f, .5f) : new Color(.84f, .84f, .80f);
                }
                var extensionEffects = new System.Collections.Generic.List<DialogueEffect>();
                bool extensionValid = custom.Read(extensionEffects);
                if (extensionValid)
                    foreach (var effect in extensionEffects)
                        if (SubtitleEffects.TryGet(effect.EffectId, out _)) painted |= next.Add(plain[index], starts, effect);
                plan = painted ? next : null;
                valid = invalid < 0 && extensionValid;
                count += custom.Count;
                idleText = baseText;
                if (partial[selected] && hits > 0)
                {
                    var mask = new DialogueEffectKind[starts.Count];
                    if (SubtitleEffectText.Apply(mask, plain[index], starts, current))
                        idleText = SubtitleEffectText.HighlightTargets(baseText, new SubtitleEffectPlan(0, mask));
                }
                sample.text = idleText;
                bool dirty = Dirty();
                state.text = dirty ? I18n.Text("DialogueEffect.Draft", "未保存") :
                    count == 0 ? I18n.Text("Studio.Empty", "尚未添加特效") : I18n.Text("DialogueEffect.Saved", "已保存");
                state.color = dirty ? UiWidgets.DialogueAccent : Color.white;
                rackTitle.text = I18n.Format("Studio.Stack", "已启用的效果  {0} / {1}", count - custom.Count, slots);
                headingLabel.text = names[selected];
                Select(whole, !partial[selected]);
                Select(phrase, partial[selected]);
                selectRow.gameObject.SetActive(partial[selected]);
                wordRow.gameObject.SetActive(partial[selected]);
                bool choose = maximum > 1 || current.Occurrence > 0;
                occurrenceRow.gameObject.SetActive(choose);
                ((RectTransform)word.transform).anchorMax = new Vector2(choose ? .55f : 1f, 1);
                occurrence.text = current.Occurrence == 0 ? I18n.Text("DialogueEffect.All", "全部匹配") :
                    I18n.Format("DialogueEffect.Nth", "仅第 {0} 处", current.Occurrence);
                Select(once, !current.Continuous);
                Select(continuous, current.Continuous);
                Select(bold, current.Bold);
                Select(italic, current.Italic);
                for (int i = 0; i < tints.Length; i++)
                    UiWidgets.SetDialogueRowColor(tints[i], current.Tint == i ? UiWidgets.DialogueSelected : UiWidgets.DialogueButton);
                amountValue.text = current.Amount + (current.MaxAmount > 10 ? " %" : " px");
                rateValue.text = current.Frequency.ToString("0.#") + " Hz";
                info.text = selected == 0 ? (current.Continuous ? I18n.Text("Studio.ShakeLoop", "在整句显示期间保持颤抖。") :
                    I18n.Text("DialogueEffect.ShakeHint", "文字短暂抖动，随后逐渐平稳。")) :
                    selected == 1 ? I18n.Text("Studio.Noise", "按设定频率随机替换字符。比例越高，越难辨认原文。") :
                    selected == 2 ? I18n.Text("DialogueEffect.BlurHint", "文字在整段显示期间保持模糊。") :
                    current.Kind == DialogueEffectKind.Wave ? I18n.Text("Studio.WaveHint", "相邻字符依次起伏，形成流动的波浪。") :
                    current.Kind == DialogueEffectKind.Jitter ? I18n.Text("Studio.JitterHint", "每个字向不同方向轻微抖动。") :
                    current.Kind == DialogueEffectKind.Pulse ? I18n.Text("Studio.PulseHint", "每个字从原始大小放大后回落。放大过多时文字可能重叠。") :
                    current.Kind == DialogueEffectKind.Breathe ? I18n.Text("Studio.BreatheHint", "文字周期性变淡再恢复，淡化幅度越高，最低亮度越低。") :
                    I18n.Text("Studio.StyleHint", "可叠加加粗、斜体和颜色。原始台词不会被改写。");
                coverage.text = !enabled[selected] ? names[selected] + "  ·  " + PlayerText("Disabled") : variants > 1 ? I18n.Format("DialogueEffect.Coverage", "适用于 {0}/{1} 条候选", affected, variants) :
                    partial[selected] ? I18n.Format("DialogueEffect.Hits", "本句命中 {0} 处", hits) : wholeText;
                feedback.text = !extensionValid ? I18n.Text("Studio.ExtensionInvalid", "参数必须为 JSON 对象，匹配序号必须为非负整数。") :
                    invalid >= 0 ? names[invalid] + "  ·  " +
                    (invalid == 3 && !draft[3].Bold && !draft[3].Italic && draft[3].Tint == 0
                        ? I18n.Text("Studio.NeedStyle", "请选择一种样式或颜色。") :
                    string.IsNullOrWhiteSpace(draft[invalid].Match) ? I18n.Text("DialogueEffect.SelectHint", "拖选文字或输入目标词句。") :
                        I18n.Text("DialogueEffect.NoMatch", "当前台词中找不到此文字片段。")) :
                    partial[selected] && hits == 0 ? I18n.Text("DialogueEffect.NoMatch", "当前台词中找不到此文字片段。") :
                    !enabled[selected] ? I18n.Text("Studio.GetStarted", "打开开关启用所选效果，调整参数也会自动启用。") :
                    partial[selected] ? I18n.Text("DialogueEffect.SelectHint", "拖选文字或输入目标词句。") :
                    shared ? PlayerText("Shared") : I18n.Text("Studio.Combine", "可叠加不同效果，每种效果都能单独指定词句。");
                if (Settings.SubtitleEffectsEnabled?.Value != true)
                    state.text = I18n.Text("DialogueManager.EffectsOff", "字幕特效总开关已关闭") + "   /   " + state.text;
                save.interactable = dirty && valid;
                discard.interactable = dirty;
                if (count == 0 && dirty) saveLabel.text = I18n.Text("Studio.Clear", "清除全部");
                replay.interactable = plan != null;
                if (painted) playAt = Time.unscaledTime + (typing ? .25f : .04f);
            }
            void Bind()
            {
                binding = true;
                var rule = Current();
                modeRow.gameObject.SetActive(selected < 2);
                amountRow.gameObject.SetActive(selected != 3);
                rateRow.gameObject.SetActive(selected < 2 || rule.Kind >= DialogueEffectKind.Wave);
                fontRow.gameObject.SetActive(selected == 3);
                tintRow.gameObject.SetActive(selected == 3);
                amount.maxValue = rule.MaxAmount;
                rate.maxValue = rule.MaxRate;
                amount.value = rule.Amount;
                rate.value = rule.Rate;
                amountName.text = selected == 1 ? I18n.Text("Studio.Ratio", "乱码比例") :
                    rule.Kind == DialogueEffectKind.Wave ? I18n.Text("Studio.Height", "波浪振幅") :
                    rule.Kind == DialogueEffectKind.Pulse ? I18n.Text("Studio.Scale", "放大幅度") :
                    rule.Kind == DialogueEffectKind.Breathe ? I18n.Text("Studio.Fade", "淡化幅度") :
                    selected == 2 ? I18n.Text("Studio.Radius", "模糊半径") : I18n.Text("Studio.Strength", "颤抖强度");
                rateName.text = rule.SlowCycle ? I18n.Text("Studio.Cycles", "循环频率") : selected == 1 ? I18n.Text("Studio.Refresh", "刷新频率") : I18n.Text("Studio.Speed", "颤抖频率");
                word.SetTextWithoutNotify(rule.Match ?? "");
                binding = false;
                Refresh();
                LayoutRebuilder.ForceRebuildLayoutImmediate(content);
                scroll.StopMovement();
                scroll.verticalNormalizedPosition = 1;
            }
            void Reset()
            {
                custom.Reset();
                for (int i = 0; i < slots; i++)
                {
                    draft[i] = saved[i]?.Copy() ?? new DialogueEffect((DialogueEffectKind)(i + 1))
                        { Continuous = i == 1, Bold = i == 3 };
                    enabled[i] = saved[i] != null;
                    partial[i] = !string.IsNullOrEmpty(draft[i].Match);
                }
                Bind();
            }
            void Change(Action<DialogueEffect> change, bool typing = false)
            {
                if (binding) return;
                enabled[selected] = true;
                change(Current());
                Refresh(typing);
            }

            for (int i = 0; i < slots; i++)
            {
                int slot = i;
                void SelectEffect(bool toggle)
                {
                    bool changed = selected != slot;
                    selected = slot;
                    if (toggle) enabled[slot] = !enabled[slot];
                    Bind();
                    if (extensionsHost.gameObject.activeSelf) ShowExtensions(false);
                    else if (changed) FadePage(content);
                }

                titles[i].onClick.AddManagedListener(() => SelectEffect(false));
                toggles[i].onClick.AddManagedListener(() => SelectEffect(true));
            }
            for (int i = 0; i < tints.Length; i++)
            {
                int tint = i;
                tints[i].onClick.AddManagedListener(() => Change(r => r.Tint = tint));
            }
            variant = Stepper(variantRow, delta =>
            {
                index = (index + delta + variants) % variants;
                ShowLine();
                Refresh();
            });
            occurrence = Stepper(occurrenceRow, delta => Change(r =>
                r.Occurrence = r.Occurrence > maximum ? 0 : (r.Occurrence + delta + maximum + 1) % (maximum + 1)));
            whole.onClick.AddManagedListener(() =>
            {
                partial[selected] = false;
                Change(r => { r.Match = ""; r.Occurrence = 0; });
                word.SetTextWithoutNotify("");
            });
            phrase.onClick.AddManagedListener(() => { partial[selected] = true; enabled[selected] = true; Refresh(); });
            word.onValueChanged.AddManagedListener(text => Change(r => { r.Match = text; r.Occurrence = 0; }, true));
            use.onClick.AddManagedListener(() =>
            {
                if (to <= from) return;
                string match = source.text.Substring(from, to - from);
                int count = SubtitleEffectText.CountMatches(plain[index], match, from, out int position);
                word.SetTextWithoutNotify(match);
                Change(r => { r.Match = match; r.Occurrence = count > 1 ? position : 0; });
            });
            once.onClick.AddManagedListener(() => Change(r => r.Continuous = false));
            continuous.onClick.AddManagedListener(() => Change(r => r.Continuous = true));
            bold.onClick.AddManagedListener(() => Change(r => r.Bold = !r.Bold));
            italic.onClick.AddManagedListener(() => Change(r => r.Italic = !r.Italic));
            amount.onValueChanged.AddManagedListener(delegate(float v) { Change(r => r.Amount = Mathf.RoundToInt(v)); });
            rate.onValueChanged.AddManagedListener(delegate(float v) { Change(r => r.Rate = Mathf.RoundToInt(v)); });
            replay.onClick.AddManagedListener(Play);
            loop.onClick.AddManagedListener(() =>
            {
                looping = !looping;
                LoopState();
                if (looping) Play();
                else if (started < 0) playAt = -1;
            });
            discard.onClick.AddManagedListener(Reset);
            save.onClick.AddManagedListener(() =>
            {
                if (!Dirty() || !valid) return;
                var list = new System.Collections.Generic.List<DialogueEffect>();
                for (int i = 0; i < slots; i++) if (enabled[i]) list.Add(draft[i].Copy());
                if (!custom.Read(list)) return;
                if (list.Count == 0 && clearUntil < Time.unscaledTime)
                {
                    clearUntil = Time.unscaledTime + 4;
                    saveLabel.text = I18n.Text("DialogueEffect.Confirm", "确认清除");
                    UiWidgets.SetDialogueRowColor(save, new Color(.48f, .22f, .16f, 1));
                    return;
                }
                if (!SubtitleEffectRules.SaveLayers(voice, trigger, id, language, list))
                {
                    feedback.text = I18n.Text("PhraseFilter.SaveFailed", "保存失败，请查看日志。");
                    return;
                }
                for (int i = 0; i < slots; i++) saved[i] = enabled[i] ? draft[i].Copy() : null;
                custom.Save(list);
                Refresh();
                feedback.text = I18n.Text("PhraseFilter.Saved", "修改已保存。");
                _refreshPersonalRules?.Invoke();
            });
            share.onClick.AddManagedListener(() =>
            {
                if (BlockExit()) return;
                try
                {
                    string title = voice + " " + trigger + " " + id;
                    string path = SubtitleEffectRules.Export(title, PhraseSubtitle.ExportEditedLines(), language, voice, trigger, id);
                    feedback.text = path == null ? I18n.Text("PresetShare.Empty", "没有已保存的台词或特效可分享。")
                        : I18n.Format("Toast.PresetSaved", "已保存预设：{0}", path);
                }
                catch (Exception error)
                {
                    Plugin.Log?.LogWarning("[Presets] Could not export dialogue: " + error.Message);
                    feedback.text = I18n.Text("PresetShare.Error", "预设操作失败，请查看日志。");
                }
            });
            back.onClick.AddManagedListener(() => { if (!BlockExit()) close(); });
            _stopEffects = Stop;
            _tickEffects = () =>
            {
                float now = Time.unscaledTime;
                if (clearUntil >= 0 && now > clearUntil)
                {
                    CancelClear();
                    saveLabel.text = I18n.Text("Studio.Clear", "清除全部");
                }
                if (partial[selected] && source.isFocused)
                {
                    int a = source.selectionAnchorPosition, b = source.selectionFocusPosition;
                    int first = Mathf.Clamp(Math.Min(a, b), 0, source.text.Length);
                    int last = Mathf.Clamp(Math.Max(a, b), first, source.text.Length);
                    if (from != first || to != last)
                    {
                        from = first;
                        to = last;
                        string text = source.text.Substring(from, to - from);
                        use.interactable = !string.IsNullOrWhiteSpace(text) && !text.Contains("\n") && !text.Contains("\r");
                    }
                }
                if (playAt >= 0 && now >= playAt) Play();
                else if (started >= 0 && now - started >= 2.4f)
                {
                    Stop();
                    if (looping) playAt = now + .35f;
                }
                else if (started >= 0) renderer.UpdatePreview(started, now);
            };
            refreshExtensions = Refresh;
            ShowLine();
            LoopState();
            Reset();
            return BlockExit;
        }
    }
}
