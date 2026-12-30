using System;
using System.Collections.Generic;
using System.Linq;
using Subtitle.Api;
using Subtitle.Config;
using Subtitle.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace Subtitle.SettingsUI
{
    public partial class SettingsWindow
    {
        private sealed class ExtensionSettings
        {
            internal bool Enabled;
            internal string Parameters = "{}";
            internal string Match = "";
            internal string Occurrence = "0";

            internal bool TryGet(string id, out DialogueEffect effect)
            {
                effect = null;
                if (!Enabled) return true;
                if (!SubtitleEffects.IsParameterObject(Parameters) || !int.TryParse(Occurrence, out int occurrence) || occurrence < 0)
                    return false;
                effect = new DialogueEffect(id, Parameters, Match.Trim(), occurrence);
                return true;
            }
        }

        private sealed class ExtensionEditor
        {
            private readonly Dictionary<string, ExtensionSettings> _draft =
                new Dictionary<string, ExtensionSettings>(StringComparer.OrdinalIgnoreCase);
            private List<DialogueEffect> _saved;
            internal Action Bind;
            internal int Count => _draft.Values.Count(value => value.Enabled);

            internal ExtensionEditor(IEnumerable<DialogueEffect> saved)
            {
                _saved = saved.ToList();
            }

            internal ExtensionSettings Get(string id)
            {
                if (_draft.TryGetValue(id, out var setting)) return setting;
                var item = _saved.Find(choice => string.Equals(choice.EffectId, id, StringComparison.OrdinalIgnoreCase));
                setting = new ExtensionSettings { Enabled = item != null };
                if (item != null)
                {
                    setting.Parameters = item.ParametersJson;
                    setting.Match = item.Match ?? "";
                    setting.Occurrence = item.Occurrence.ToString();
                }
                else if (SubtitleEffects.TryGet(id, out var registration))
                    setting.Parameters = registration.Defaults;
                _draft.Add(id, setting);
                return setting;
            }

            internal void Reset()
            {
                foreach (string id in _draft.Keys.ToArray())
                {
                    _draft.Remove(id);
                    Get(id);
                }
                Bind?.Invoke();
            }

            internal bool Read(List<DialogueEffect> effects)
            {
                foreach (var entry in _draft.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
                {
                    if (!entry.Value.TryGet(entry.Key, out var effect)) return false;
                    if (effect != null) effects.Add(effect);
                }
                return true;
            }

            internal bool Dirty()
            {
                if (Count != _saved.Count) return true;
                var choices = new List<DialogueEffect>();
                return !Read(choices) || choices.Any(effect => !_saved.Exists(effect.SameAs));
            }

            internal void Save(IEnumerable<DialogueEffect> choices) => _saved = choices.Where(effect => effect.IsCustom).ToList();
        }

        private ExtensionEditor BuildCustomEffectEditor(RectTransform host, List<DialogueEffect> saved, Action<bool> refresh)
        {
            var ids = SubtitleEffects.RegisteredIds().Union(saved.Select(effect => effect.EffectId), StringComparer.OrdinalIgnoreCase)
                .OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToArray();
            var draft = new ExtensionEditor(saved);
            if (ids.Length == 0)
            {
                var empty = DialogueLabel(host, "Empty", I18n.Text("Studio.ExtensionEmpty", "尚未安装任何特效扩展。"),
                    16, new Vector2(15, 15), new Vector2(-15, -15));
                empty.color = Muted;
                return draft;
            }

            UiWidgets.MakeScrollWithContent(host, out _, out var rows, true);
            RectTransform Row(string label, float height)
            {
                var row = UiWidgets.CreateRect(rows, "ExtensionOption", Vector2.zero, Vector2.right, Vector2.zero, Vector2.zero);
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
                if (!string.IsNullOrEmpty(label))
                {
                    var name = DialogueLabel(row, "Label", label, 15, new Vector2(8, 0), Vector2.zero);
                    name.rectTransform.anchorMax = new Vector2(.36f, 1);
                    Fit(name, 15);
                }
                return row;
            }

            Caption(rows, I18n.Text("Studio.Extensions", "扩展特效"));
            var selection = Row(I18n.Text("Studio.Extension", "选择扩展"), 42);
            var picker = SettingControlFactory.CreatePicker(UiWidgets.CreateRect(selection, "Picker", new Vector2(.37f, 0),
                Vector2.one, new Vector2(0, 3), new Vector2(-5, -3)));
            foreach (string id in ids)
                picker.options.Add(new Dropdown.OptionData(SubtitleEffects.DisplayName(id, I18n.CurrentLanguage)));
            picker.RefreshShownValue();

            var enableRow = Row(null, 41);
            var key = DialogueLabel(enableRow, "EffectId", "", 14, new Vector2(8, 0), new Vector2(-114, 0));
            key.color = Muted;
            Fit(key, 14);
            var toggle = DialogueButton(enableRow, "Enable", "", Vector2.right, Vector2.one, new Vector2(-103, 4), new Vector2(-5, -4));
            var setEnabled = SettingControlFactory.BuildSwitchVisual(toggle, false);

            var target = DialogueField(Row(I18n.Text("DialogueEffect.Phrase", "指定词句"), 43), "Target",
                I18n.Text("Studio.ExtensionMatch", "留空时作用于整句"), new Vector2(.37f, 0), Vector2.one,
                new Vector2(0, 3), new Vector2(-5, -3));
            var occurrence = DialogueField(Row(I18n.Text("Studio.ExtensionOccurrence", "匹配序号"), 42), "Occurrence",
                I18n.Text("Studio.ExtensionAll", "0 表示全部匹配"), new Vector2(.37f, 0), Vector2.one,
                new Vector2(0, 3), new Vector2(-5, -3));
            occurrence.characterLimit = 6;
            Caption(rows, I18n.Text("Studio.ExtensionJson", "参数 JSON"));
            var parameters = DialogueField(Row(null, 120), "Json", "{}", Vector2.zero, Vector2.one,
                new Vector2(5, 3), new Vector2(-5, -3), true);
            parameters.characterLimit = 8192;
            var status = DialogueLabel(Row(null, 65), "Status", "", 14, new Vector2(8, 3), new Vector2(-8, -3));
            status.color = Muted;
            Fit(status, 14);
            string Selected() => ids[Math.Max(0, Math.Min(picker.value, ids.Length - 1))];

            void ShowStatus()
            {
                string id = Selected();
                var setting = draft.Get(id);
                status.text = !SubtitleEffects.TryGet(id, out _) ? I18n.Text("Studio.ExtensionMissing", "未安装此扩展。可以保留或移除它的设置。") :
                    setting.TryGet(id, out _) ? I18n.Text("Studio.ExtensionHelp", "参数由扩展定义。开启后可在右侧预览。") :
                    I18n.Text("Studio.ExtensionInvalid", "参数必须为 JSON 对象，匹配序号必须为非负整数。");
            }

            void Bind()
            {
                string id = Selected();
                var setting = draft.Get(id);
                key.text = id;
                parameters.SetTextWithoutNotify(setting.Parameters);
                target.SetTextWithoutNotify(setting.Match);
                occurrence.SetTextWithoutNotify(setting.Occurrence);
                setEnabled(setting.Enabled, true);
                ShowStatus();
            }

            void Change(Action<ExtensionSettings> update)
            {
                update(draft.Get(Selected()));
                ShowStatus();
                refresh(true);
            }

            picker.onValueChanged.AddManagedListener<int>(_ => Bind());
            toggle.onClick.AddManagedListener(() =>
            {
                var setting = draft.Get(Selected());
                setting.Enabled = !setting.Enabled;
                setEnabled(setting.Enabled, true);
                ShowStatus();
                refresh(false);
            });
            parameters.onValueChanged.AddManagedListener(value => Change(setting => setting.Parameters = value));
            target.onValueChanged.AddManagedListener(value => Change(setting => setting.Match = value));
            occurrence.onValueChanged.AddManagedListener(value => Change(setting => setting.Occurrence = value));
            foreach (string id in ids) draft.Get(id);
            draft.Bind = Bind;
            draft.Reset();
            return draft;
        }
    }
}
