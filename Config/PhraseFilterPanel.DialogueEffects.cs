using TMPro;
using System;
using System.Collections;
using Subtitle.Api;
using Subtitle.Utils;
using SubtitleSystem;
using UnityEngine;
using UnityEngine.UI;
#if GAME_IL2CPP
using BepInEx.Unity.IL2CPP.Utils;
#endif

namespace Subtitle.Config
{
    public partial class PhraseFilterPanel
    {
        private GameObject _effectEditor;

        private void CloseEffectEditor()
        {
            if (_effectEditor == null) return;
            _effectEditor.SetActive(false);
            Destroy(_effectEditor);
            _effectEditor = null;
        }

        private void OpenEffectEditor(string voice, string trigger, string netId)
        {
            CloseEffectEditor();
            HideTooltip();
            var shield = UiWidgets.CreateRect(_panelBg.transform, "DialogueEffectEditor", Vector2.zero,
                Vector2.one, Vector2.zero, Vector2.zero);
            _effectEditor = shield.gameObject;
            shield.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, .64f);
            var center = new Vector2(.5f, .5f);
            var box = UiWidgets.CreateRect(shield, "Dialog", center, center,
                new Vector2(-340f, -165f), new Vector2(340f, 165f));
            box.gameObject.AddComponent<Image>().color = WindowBg;

            var heading = UiWidgets.CreateRect(box, "Header", Vector2.up, Vector2.one,
                new Vector2(14f, -56f), new Vector2(-14f, -8f));
            UiWidgets.CreateText(heading, "Title", I18n.Text("DialogueEffect.Editor", "台词特效") + " · " + voice + " / " + netId,
                16, TextAnchor.MiddleLeft, Vector2.zero, Vector2.zero);
            var close = CreateRightAnchoredButton(heading, "Close", I18n.Text("Close", "关闭"), -84f, 0f, ButtonNormal, 13);
            close.onClick.AddManagedListener(CloseEffectEditor);

            string line = PhraseSubtitle.GetExactLineForEditor(voice, trigger, netId);
            var exampleRect = UiWidgets.CreateRect(box, "Line", Vector2.zero, Vector2.one,
                new Vector2(20f, 164f), new Vector2(-20f, -62f));
            var example = exampleRect.gameObject.AddComponent<TextMeshProUGUI>();
            Settings.ApplySubtitleTextOverrides(example);
            example.fontSize = 17;
            example.alignment = TextAlignmentOptions.Left;
            SubtitleChannelFonts.SetText(example, line ?? I18n.Text("DialogueEffect.NoLine", "当前语言没有这条台词"),
                Settings.Channel.Subtitle);
            var sampleEffects = new SubtitleEffectRenderer(example);
            var saved = SubtitleEffectRules.GetEditable(voice, trigger, netId);
            var kindRow = UiWidgets.CreateRect(box, "EffectType", Vector2.zero, Vector2.right,
                new Vector2(20f, 122f), new Vector2(-20f, 158f));
            var typeButton = CreateFixedButton(kindRow, "Kind", "", 0f, 140f, ButtonNormal, 13);
            var typeLabel = typeButton.GetComponentInChildren<Text>(true);
            var kind = saved?.Kind ?? DialogueEffectKind.Shake;
            Action refreshKind = () => typeLabel.text = DescribeEffect(kind);
            refreshKind();
            typeButton.onClick.AddManagedListener(() =>
            {
                kind = kind == DialogueEffectKind.Blur ? DialogueEffectKind.Shake : kind + 1;
                refreshKind();
            });

            var word = CreateSearchInput(box, new Vector2(20f, 82f), new Vector2(-154f, 117f),
                I18n.Text("DialogueEffect.Match", "填写目标词句，留空作用于整句"));
            word.SetTextWithoutNotify(saved?.Match ?? "");
            var occurrence = CreateSearchInput(box, new Vector2(536f, 82f), new Vector2(-20f, 117f),
                I18n.Text("DialogueEffect.Occurrence", "第几次出现"));
            occurrence.contentType = InputField.ContentType.IntegerNumber;
            occurrence.characterLimit = 3;
            occurrence.SetTextWithoutNotify(saved?.Occurrence > 0 ? saved.Occurrence.ToString() : "");

            var status = UiWidgets.CreateText(box, "Status", I18n.Text("DialogueEffect.Hint", "出现次数留空或填 0 表示每次命中。"),
                12, TextAnchor.MiddleLeft, new Vector2(20f, 48f), new Vector2(-20f, -253f));
            Func<DialogueEffect> readEffect = () => new DialogueEffect(kind, word.text,
                int.TryParse(occurrence.text, out int n) ? Math.Max(0, n) : 0);
            var controls = UiWidgets.CreateRect(box, "Buttons", Vector2.zero, Vector2.right,
                new Vector2(20f, 10f), new Vector2(-20f, 45f));
            var preview = CreateFixedButton(controls, "Preview", I18n.Text("PreviewTitle", "预览"), 0f, 100f, ButtonNormal, 13);
            preview.interactable = !string.IsNullOrEmpty(line);
            preview.onClick.AddManagedListener(() =>
            {
                string plain = SubtitleEffectText.VisibleText(line);
                var starts = SubtitleEffectText.VisibleGlyphs(plain);
                var glyphs = new DialogueEffectKind[starts.Count];
                if (!SubtitleEffectText.Apply(glyphs, plain, starts, readEffect()))
                {
                    status.text = I18n.Text("DialogueEffect.NoMatch", "当前台词中找不到此文字片段。");
                    return;
                }
                float started = Time.unscaledTime;
                sampleEffects.SetPlan(new SubtitleEffectPlan(0, glyphs), started, 17);
                this.StartCoroutine(PreviewEffect(box, sampleEffects, started));
            });
            var remove = CreateRightAnchoredButton(controls, "Remove", I18n.Text("DialogueEffect.Remove", "清除规则"), -204f, -100f, ButtonNormal, 13);
            remove.interactable = saved != null;
            remove.onClick.AddManagedListener(() => SaveEffectEditor(voice, trigger, netId, null, status));
            var save = CreateRightAnchoredButton(controls, "Save", I18n.Text("PhraseFilter.Save", "保存"), -94f, 0f, ButtonNormal, 13);
            save.onClick.AddManagedListener(() => SaveEffectEditor(voice, trigger, netId, readEffect(), status));
        }

        private static IEnumerator PreviewEffect(RectTransform box, SubtitleEffectRenderer renderer, float started)
        {
            while (box != null && box.gameObject.activeInHierarchy && Time.unscaledTime - started < 1.6f)
            {
                if (!renderer.UpdatePreview(started, Time.unscaledTime)) yield break;
                yield return null;
            }
            renderer.EndPreview(started);
        }

        private void SaveEffectEditor(string voice, string trigger, string netId, DialogueEffect effect, Text status)
        {
            if (SubtitleEffectRules.SaveEditable(voice, trigger, netId, effect))
            {
                CloseEffectEditor();
                SetTemporaryStatus(I18n.Text("PhraseFilter.Saved", "修改已保存。"), 2f);
            }
            else
            {
                status.text = I18n.Text("PhraseFilter.SaveFailed", "保存失败，请查看日志。");
            }
        }

        private static string DescribeEffect(DialogueEffectKind kind)
        {
            switch (kind)
            {
                case DialogueEffectKind.Garble: return I18n.Text("DialogueEffect.Garble", "乱码");
                case DialogueEffectKind.Blur: return I18n.Text("DialogueEffect.Blur", "模糊");
                default: return I18n.Text("DialogueEffect.Shake", "颤抖");
            }
        }
    }
}
