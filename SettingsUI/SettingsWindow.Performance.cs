using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Subtitle.Config;
using Subtitle.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace Subtitle.SettingsUI
{
    public partial class SettingsWindow
    {
        private Action _tickPerformance;
        private static string PerfText(string key) => I18n.Text("Perf." + key, key);

        private void BuildPerformancePanel()
        {
            Caption(_centerContent, PerfText("Title"));
            RectTransform Row(string name, float height, Color color)
            {
                var row = Panel(_centerContent, name, Vector2.zero, Vector2.right, Vector2.zero, Vector2.zero, color);
                var layout = row.gameObject.AddComponent<LayoutElement>();
                layout.minHeight = layout.preferredHeight = height;
                return row;
            }
            Text Cell(RectTransform parent, float left, float right, string title, Color color, int size = 15)
            {
                var t = UiWidgets.CreateText(parent, "Value", title, size,
                    left == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight, new Vector2(12,0), new Vector2(-12,0));
                t.rectTransform.anchorMin = new Vector2(left, 0);
                t.rectTransform.anchorMax = new Vector2(right, 1);
                Fit(t, size);
                t.color = color;
                return t;
            }

            var actions = Row("Capture", 44, ShellBase);
            Button ActionButton(int i, string key)
            {
                var button = DialogueButton(actions, key, PerfText(key), new Vector2(i / 3f, 0),
                    new Vector2((i + 1) / 3f, 1), new Vector2(2, 2), new Vector2(-2, -2));
                Fit(button.GetComponentInChildren<Text>(true), 16);
                return button;
            }
            var record = ActionButton(0, "Start");
            var recordLabel = record.GetComponentInChildren<Text>(true);
            var reset = ActionButton(1, "Reset");
            var export = ActionButton(2, "Export");
            var test = DialogueButton(Row("RandomEffects", 38, ShellBase), "TestEffects", "",
                Vector2.zero, Vector2.one, new Vector2(2, 2), new Vector2(-2, -2));
            var testLabel = test.GetComponentInChildren<Text>(true);
            Fit(testLabel, 15);
            void RefreshTest()
            {
                bool available = Settings.SubtitleEffectsEnabled?.Value == true;
                test.interactable = available;
                testLabel.text = PerfText(!available ? "TestDisabled" : DebugDialogueEffects.Enabled ? "TestOn" : "TestOff");
                UiWidgets.SetDialogueRowColor(test, DebugDialogueEffects.Enabled
                    ? new Color(.45f, .26f, .10f, 1) : ShellPanel);
            }
            test.onClick.AddManagedListener(() =>
            {
                if (Settings.ShowDeveloperOptions?.Value != true || Settings.SubtitleEffectsEnabled?.Value != true) return;
                DebugDialogueEffects.SetEnabled(!DebugDialogueEffects.Enabled);
                RefreshTest();
            });
            var state = Cell(Row("Session", 31, ShellPanel), 0, 1, "", Gold);
            var header = Row("Columns", 28, ShellHeader);
            var bounds = new[] { 0f, .43f, .62f, .81f, 1f };
            string[] columns = { "Metric", "Mean", "P95", "Peak" };
            for (int i = 0; i < columns.Length; i++)
                Cell(header, bounds[i], bounds[i+1], PerfText(columns[i]), Muted);
            var cells = new Text[(int)PerfPart.UpdateInterval + 1,3];
            for (int i = 0; i < (int)PerfPart.UpdateInterval + 1; i++)
            {
                string key = ((PerfPart)i).ToString();
                var row = Row(key, 29, i % 2 == 0 ? ShellPanel : ShellBase);
                Color tint = i == 0 ? Gold : Color.white;
                Cell(row, 0, bounds[1], PerfText(key), tint);
                for (int j = 0; j < 3; j++) cells[i,j] = Cell(row, bounds[j+1], bounds[j+2], "—", tint);
            }
            var counters = Cell(Row("Cache", 32, ShellPanel), 0, 1, "", Muted);
            var message = Cell(Row("ExportResult", 42, ShellBase), 0, 1, "", Gold, 14);
            Caption(_centerContent, PerfText("Help"), 66);

            void Refresh()
            {
                RefreshTest();
                bool active = SubtitlePerformance.Enabled;
                recordLabel.text = PerfText(active ? "Stop" : SubtitlePerformance.HasData ? "Restart" : "Start");
                UiWidgets.SetDialogueRowColor(record, active ? new Color(.42f,.24f,.15f,1) : new Color(.17f,.32f,.21f,1));
                export.interactable = SubtitlePerformance.HasData;
                state.text = I18n.Format("Perf.State", "{0}   {1} / {2}",
                    PerfText(active ? "Live" : SubtitlePerformance.HasData ? "Frozen" : "Off"),
                    SubtitlePerformance.Frames, SubtitlePerformance.Events);
                for (int i = 0; i < (int)PerfPart.UpdateInterval + 1; i++)
                {
                    var value = SubtitlePerformance.Stats((PerfPart)i);
                    cells[i,0].text = value.Count == 0 ? "—" : value.Mean.ToString("F3");
                    cells[i,1].text = value.Count == 0 ? "—" : value.P95.ToString("F3");
                    cells[i,2].text = value.Count == 0 ? "—" : value.Peak.ToString("F3");
                }
                long queries = (long)SubtitlePerformance.Hits + SubtitlePerformance.Misses;
                counters.text = I18n.Format("Perf.Cache", "{0}  {1}  {2}",
                    queries == 0 ? "—" : (100d * SubtitlePerformance.Hits / queries).ToString("F1") + "%",
                    SubtitlePerformance.Misses,
                    SubtitlePerformance.AllocAvailable ? SubtitlePerformance.AllocKiB.ToString("F2") : "—");
                if (string.IsNullOrEmpty(message.text)) message.text = PerfText("Path");
            }
            record.onClick.AddManagedListener(() =>
            {
                if (SubtitlePerformance.Enabled) SubtitlePerformance.Stop();
                else SubtitlePerformance.Start();
                message.text = "";
                Refresh();
            });
            reset.onClick.AddManagedListener(() => { SubtitlePerformance.Reset(); message.text = ""; Refresh(); });
            export.onClick.AddManagedListener(() =>
            {
                try
                {
                    string folder = Path.Combine(SubtitleUserFiles.DirectoryPath, "diagnostics");
                    Directory.CreateDirectory(folder);
                    string name = "performance-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json";
                    var data = SubtitlePerformance.Report(Plugin.PluginVersion, PerfTarget);
                    data["uiAtExport"] = OverlaySafety.Report();
                    data["settings"] = new JObject {
                        ["subtitle"] = Settings.EnableSubtitle.Value,
                        ["danmaku"] = Settings.EnableDanmaku.Value,
                        ["bubble"] = Settings.EnableWorld3D.Value,
                        ["effects"] = Settings.SubtitleEffectsEnabled.Value,
                        ["debugTools"] = Settings.EnableDebugTools?.Value == true,
                        ["voiceLog"] = Settings.VoiceEventDebugLog?.Value == true,
                        ["distanceOrigin"] = Settings.DistanceOrigin.Value.ToString(),
                        ["primaryLanguage"] = BilingualSubtitles.PrimaryLanguage,
                        ["subtitleOriginal"] = Settings.BilingualSubtitleMode.Value.ToString(),
                        ["danmakuOriginal"] = Settings.BilingualDanmakuMode.Value.ToString(),
                        ["bubbleOriginal"] = Settings.BilingualWorld3DMode.Value.ToString()
                    };
                    File.WriteAllText(Path.Combine(folder, name), data.ToString());
                    message.text = PerfText("Saved") + "  user/diagnostics/" + name;
                }
                catch (Exception error)
                {
                    message.text = PerfText("Error");
                    Plugin.Log?.LogWarning("Performance report export failed: " + error.Message);
                }
            });
            float next = 0;
            _tickPerformance = () =>
            {
                if (!state) { _tickPerformance = null; return; }
                if (test.interactable != (Settings.SubtitleEffectsEnabled?.Value == true)) RefreshTest();
                if (!SubtitlePerformance.Enabled || Time.unscaledTime < next) return;
                next = Time.unscaledTime + 1f;
                Refresh();
            };
            Refresh();
        }

#if GAME_IL2CPP
        private const string PerfTarget = "5.0 BE";
#elif GAME_3_11
        private const string PerfTarget = "3.11";
#elif GAME_4_0
        private const string PerfTarget = "4.0";
#else
        private const string PerfTarget = "4.1";
#endif
    }
}
