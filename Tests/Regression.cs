using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Subtitle;
using Subtitle.Config;
using Subtitle.Api;
using Subtitle.Utils;
using SubtitleSystem;

internal static class Regression
{
    private static int checks;
    private static void Check(bool value, string name)
    {
        if (!value) throw new Exception("FAIL: " + name);
        checks++;
        Console.WriteLine("PASS: " + name);
    }
    private static void Broadcast(string name)
    {
        typeof(LabRadioPatch).GetMethod("QueuePlayer_Play_Postfix", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { new QueuePlayer(), new UnityEngine.AudioClip { name = name } });
    }
    public static void Main(string[] args)
    {
        string temp = Path.Combine(Path.GetTempPath(), "SubtitleRegression-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        PhraseFilterManager.Root = temp;
        BepInEx.Paths.ConfigPath = temp;
        try
        {
            Check(DynamicHearingRange.Calculate(30, 0f, 1f, 0) == 30f,
                "dynamic hearing preserves base falloff at neutral skill and headset");
            Check(DynamicHearingRange.Calculate(40, 0.25f, 1.2f, 5) is float withHeadset &&
                Math.Abs(withHeadset - 65f) < 0.001f,
                "dynamic hearing scales the clip by skill and headset before adding meters");
            Check(DynamicHearingRange.Calculate(20, -0.2f, 1f, -30) == 0f &&
                DynamicHearingRange.Calculate(40, -0.2f, 1f, -100) == 10f &&
                DynamicHearingRange.Calculate(40, 0f, 1f, 200) == 140f,
                "dynamic hearing clamps correction and final distance to their allowed ranges");
            Check(DynamicHearingRange.Calculate(40, float.NaN, 1f, 0) == null &&
                DynamicHearingRange.Calculate(40, 0f, float.PositiveInfinity, 0) == null,
                "invalid hearing data signals fallback to fixed ranges");

            Check(DynamicHearingRange.TinnitusIntensity(20f, 15f) == 1f &&
                DynamicHearingRange.TinnitusIntensity(7.5f, 15f) == 0.5f &&
                DynamicHearingRange.TinnitusIntensity(-0.1f, 15f) == 0f,
                "tinnitus intensity follows the live audio timer and clamps at both ends");
            Check(DynamicHearingRange.InfectionIntensity(5f, 10f) == 0.5f &&
                DynamicHearingRange.InfectionIntensity(15f, 10f) == 1f &&
                DynamicHearingRange.InfectionIntensity(0f, 0f) == 1f,
                "infection builds over the game duration and supports immediate buildup");
            var effects = new HearingEffectState(1f, 1f, 0.2f);
            Check(Math.Abs(effects.GetRangeMultiplier(35, 100) - 0.35f) < 0.001f &&
                Math.Abs(effects.GetRangeMultiplier(100, 100) - 0.8f) < 0.001f &&
                effects.GetRangeMultiplier(100, 0) == 1f &&
                new HearingEffectState(0f, 1f, 0.8f).GetRangeMultiplier(35, 200) == 0f,
                "hearing effects use the stronger penalty and support independently disabling or scaling each effect");
            Check(DynamicHearingRange.Calculate(30, 0f, 1f, 100, 0.35f) is float adjusted &&
                Math.Abs(adjusted - 45.5f) < 0.001f && DynamicHearingRange.Calculate(30, 0f, 1f, 0, float.NaN) == 30f,
                "hearing effects scale distance after manual correction and ignore invalid multipliers");

            Check(DynamicHearingRange.ResolveChannelLimit(30f, 45f, false) == 45f &&
                DynamicHearingRange.ResolveChannelLimit(100f, 45f, true) == 100f &&
                DynamicHearingRange.ResolveChannelLimit(30f, 45f, false) == 45f,
                "subtitle and 3D bubbles can follow dynamic hearing while danmaku keeps its fixed distance");
            Check(DynamicHearingRange.ResolveChannelLimit(30f, 0f, false) == 0f &&
                DynamicHearingRange.ResolveChannelLimit(30f, null, false) == 30f &&
                DynamicHearingRange.ResolveChannelLimit(100f, null, true) == 100f,
                "zero dynamic range is valid and missing dynamic range falls back to each channel's fixed distance");

            Check(World3DBubbleRules.ClampNearDistance(50f, 30f) == 30f &&
                World3DBubbleRules.ClampNearDistance(0f, 30f) == 0f &&
                World3DBubbleRules.ClampNearDistance(float.NaN, 30f) == 0f,
                "bubble near distance stays within the fixed range");
            Check(World3DBubbleRules.IsInRange(5f, 5f, 30f) &&
                World3DBubbleRules.IsInRange(30f, 5f, 30f) &&
                !World3DBubbleRules.IsInRange(3f, 5f, 30f) &&
                !World3DBubbleRules.IsInRange(31f, 5f, 30f) &&
                !World3DBubbleRules.IsInRange(4f, 5f, 3f),
                "bubble range includes its bounds and can be empty under dynamic hearing");
            Check(World3DBubbleRules.DistanceMultiplier(4f, 8f, .5f) == 1f &&
                World3DBubbleRules.DistanceMultiplier(10f, 8f, .5f) == .8f &&
                World3DBubbleRules.DistanceMultiplier(30f, 8f, .5f) == .5f,
                "bubble shrink starts at the threshold and stops at the minimum");
            Check(World3DBubbleRules.SmoothOpacity(-.5f) == 0f &&
                World3DBubbleRules.SmoothOpacity(.25f) < .25f &&
                World3DBubbleRules.SmoothOpacity(1.5f) == 1f,
                "bubble opacity eases into and out of its endpoints");

            Check(SubtitleStatusAnimation.TremorTail(0f) == 1f &&
                Math.Abs(SubtitleStatusAnimation.TremorTail(.24f) - .5f) < .001f &&
                SubtitleStatusAnimation.TremorTail(.5f) == 0f,
                "tremor motion fades continuously after the status ends");
            Check(SubtitleStatusAnimation.StunGhost(.8f, 4f) == .8f &&
                Math.Abs(SubtitleStatusAnimation.StunGhost(.8f, 1.5f) - .4f) < .001f &&
                SubtitleStatusAnimation.StunGhost(.8f, 0f) == 0f &&
                SubtitleStatusAnimation.StunGhost(.8f, float.NaN) == 0f,
                "stun ghost follows live strength and fades through the final three seconds");

            float ghostBoundary = SubtitleStatusAnimation.GhostNoise(7d, 17);
            Check(Math.Abs(SubtitleStatusAnimation.GhostNoise(6.999d, 17) - ghostBoundary) < .0001f &&
                Math.Abs(SubtitleStatusAnimation.GhostNoise(7.001d, 17) - ghostBoundary) < .0001f &&
                SubtitleStatusAnimation.GhostNoise(7d, 113) != ghostBoundary,
                "ghost noise transitions continuously and separates the left and right echoes");
            bool jitterBounded = true;
            for (int i = 0; i < 50; i++)
            {
                float noise = SubtitleStatusAnimation.GhostNoise(i * .37d, 17);
                jitterBounded &= noise >= -1f && noise <= 1f;
            }
            Check(jitterBounded, "ghost jitter stays within the configured amplitude");
            SubtitleStatusAnimation.Warp(4f, 11f, 0f, 1f, 32f, out float flatX, out float flatY);
            SubtitleStatusAnimation.Warp(4f, 11f, 3f, 1f, 32f, out float nearX, out float nearY);
            SubtitleStatusAnimation.Warp(96f, 11f, 3f, 1f, 32f, out float farX, out float farY);
            Check(flatX == 0f && flatY == 0f && Math.Abs(nearX) <= 3f && Math.Abs(nearY) <= 3f &&
                Math.Abs(nearY - farY) > .1f,
                "contusion distortion bends different parts of a line and allows zero amplitude");

            string dialogue = "过来 過來 过来";
            var glyphStarts = SubtitleEffectText.VisibleGlyphs(dialogue);
            var glyphEffects = new DialogueEffectKind[glyphStarts.Count];
            Check(SubtitleEffectText.Apply(glyphEffects, dialogue, glyphStarts,
                    new DialogueEffect(DialogueEffectKind.Shake, "过来", 2)) &&
                glyphEffects[0] == 0 && glyphEffects[3] == 0 && glyphEffects[4] == DialogueEffectKind.Shake,
                "word rules can target one occurrence in a localized line");
            var painting = new SubtitleEffectPlan(2, glyphEffects);
            string composed = "<color=#FFFF00>头：</color>过来 過來\n过来";
            string stableText = SubtitleEffectText.Paint(composed, painting, 0, true, false, 3);
            Check(SubtitleEffectText.VisibleText(stableText) == SubtitleEffectText.VisibleText(composed) &&
                stableText.EndsWith("<color=#00000000>过来</color>"),
                "selective effects keep the speaker prefix, rich text and forced wrapping");
            var obscured = new SubtitleEffectPlan(0, new[] { DialogueEffectKind.Blur, DialogueEffectKind.Garble });
            string echo = SubtitleEffectText.Paint("甲乙", obscured, 0, false, true, 3, mergeVisibleLayers: true);
            Check(echo.Contains("<color=#00000000>甲</color>") && !SubtitleEffectText.VisibleText(echo).EndsWith("乙"),
                "status overlays preserve obscured words and reuse the garbled text");

            var emoji = "a\U0001F600a";
            Check(SubtitleEffectText.VisibleGlyphs(emoji).Count == 3,
                "letter effects count a surrogate pair as one visible glyph");

            int suppressed;
            Check(LogThrottle.AllowAt("test", 5, 0, out suppressed), "first log emitted immediately");
            Check(!LogThrottle.AllowAt("test", 5, 1, out suppressed), "repeated log suppressed");
            Check(LogThrottle.AllowAt("independent", 5, 1, out suppressed), "log categories independent");
            Check(LogThrottle.AllowAt("test", 5, 5, out suppressed) && suppressed == 1,
                "log window reopens and reports suppressed count");
            var pathJson = "{\"path\":\"C:\\\\\",\n// comment\n\"url\":\"https://host/a/*b*/\"}";
            var parsed = JObject.Parse(JsoncUtils.StripJsonComments(pathJson));
            Check((string)parsed["path"] == "C:\\" && (string)parsed["url"] == "https://host/a/*b*/",
                "escaped trailing backslash and comment markers inside strings");
            var quoted = new JObject { ["text"] = "say \"hello\" // text \\" }.ToString();
            Check(JObject.Parse(JsoncUtils.StripJsonComments(quoted)).ToString() == quoted, "escaped quote retained");
            Check(JsoncUtils.StripJsonComments("1/* block\ncomment */2") == "1 \n2", "block comments preserve token separation and lines");
            bool rejected = false;
            try { JsoncUtils.StripJsonComments("{} /* unfinished"); }
            catch (FormatException) { rejected = true; }
            Check(rejected, "unterminated block comment rejected");

            File.WriteAllText(Path.Combine(temp, "Default_Voice.jsonc"), "{\"OnFight\":{\"General\":[\"fallback\"]}}");
            PhraseSubtitle.InvalidateCache();
            for (int i = 0; i < 3; i++)
                Check(PhraseSubtitle.GetSubtitleForChannel("Subtitle", "missing", "OnFight", "1") == "fallback", "missing voice uses fallback");
            Check(PhraseFilterManager.VoiceResolutions == 1, "missing voice resolved only once across calls");
            File.WriteAllText(Path.Combine(temp, "missing.jsonc"), "{\"OnFight\":{\"1\":[\"restored\"]}}");
            Check(PhraseSubtitle.GetSubtitleForChannel("Danmaku", "missing", "OnFight", "1") == "fallback", "negative cache shared across channels");
            PhraseSubtitle.InvalidateCache();
            Check(PhraseSubtitle.GetSubtitleForChannel("World3D", "missing", "OnFight", "1") == "restored", "reload discovers newly added voice");
            File.WriteAllText(Path.Combine(temp, "broken.jsonc"), "{");
            PhraseSubtitle.GetSubtitleForChannel("Subtitle", "broken", "OnFight", "1");
            File.WriteAllText(Path.Combine(temp, "broken.jsonc"), "{\"OnFight\":{\"1\":[\"repaired\"]}}");
            Check(PhraseSubtitle.GetSubtitleForChannel("Subtitle", "broken", "OnFight", "1") == "fallback", "invalid file cached until reload");
            PhraseSubtitle.InvalidateCache();
            Check(PhraseSubtitle.GetSubtitleForChannel("Subtitle", "broken", "OnFight", "1") == "repaired", "reload recovers repaired file");

            File.WriteAllText(Path.Combine(temp, "missing.jsonc"),
                "{\"OnFight\":{\"1\":[\"原文\"],\"General\":[\"后撤！\",\"散开！\",\"找掩护！\"]}}");
            PhraseSubtitle.InvalidateCache();
            UnityEngine.Random.Calls = 0;
            var eventLines = PhraseSubtitle.GetEventSubtitles("missing", "OnFight", "2", true, true, true);
            Check(eventLines.Subtitle == "后撤！" && eventLines.Subtitle == eventLines.Danmaku &&
                eventLines.Subtitle == eventLines.World3D && UnityEngine.Random.Calls == 1, "one random General choice for all channels");
            PhraseFilterManager.Filter = (channel, voice) => channel == "Danmaku" ? (false, true) : (true, true);
            var exactAndGeneral = PhraseSubtitle.GetEventSubtitles("missing", "OnFight", "1", true, true, true);
            Check(exactAndGeneral.Subtitle == "原文" && exactAndGeneral.World3D == "原文" && exactAndGeneral.Danmaku == null,
                "a channel cannot substitute a different source for the same voice event");
            var onlyGeneral = PhraseSubtitle.GetEventSubtitles("missing", "OnFight", "1", false, true, false);
            Check(onlyGeneral.Subtitle == null && onlyGeneral.Danmaku == "散开！" && onlyGeneral.World3D == null,
                "disabled channels do not choose the shared voice source");
            PhraseFilterManager.Filter = null;

            string voicesDir = Path.Combine(temp, "ch", "voices");
            Directory.CreateDirectory(voicesDir);
            File.Copy(Path.Combine(temp, "missing.jsonc"), Path.Combine(voicesDir, "missing.jsonc"));
            var editorOriginal = PhraseSubtitle.GetEditorText("ch", "missing", "OnFight", "1");
            Check(editorOriginal.Original[0] == "原文" && editorOriginal.Edited == null &&
                PhraseSubtitle.GetEditorVoices("ch").Contains("missing"), "editor browses shipped Chinese voice data");
            Check(PhraseSubtitle.SaveEditorText("ch", "Missing", "OnFight", "1", "玩家修改 <tag>") &&
                PhraseSubtitle.SaveEditorText("ch", "missing", "OnFight", "General", "自定义通用") &&
                PhraseSubtitle.SaveEditorText("ch", "missing", "OnFight", "42", "新增台词"),
                "editor saves exact, general, and new Chinese entries");
            var overridden = PhraseSubtitle.GetEventSubtitles("missing", "OnFight", "1", true, true, true);
            Check(overridden.Subtitle == "玩家修改 ＜tag＞" && overridden.Subtitle == overridden.Danmaku &&
                overridden.Subtitle == overridden.World3D &&
                PhraseSubtitle.DescribeResolution("Subtitle", "missing", "OnFight", "1").StartsWith("CUSTOM: ch"),
                "Chinese overrides apply immediately across channels and render as plain text");
            PhraseSubtitle.InvalidateCache();
            Check(PhraseSubtitle.GetEditorIndex("ch", "missing")["OnFight"].Contains("42") &&
                PhraseSubtitle.GetSubtitleForChannel("Subtitle", "missing", "OnFight", "42") == "新增台词" &&
                PhraseSubtitle.GetSubtitleForChannel("Subtitle", "missing", "OnFight", "43") == "自定义通用",
                "Chinese exact and general overrides survive reloading");
            string englishDir = Path.Combine(temp, "en", "voices");
            Directory.CreateDirectory(englishDir);
            File.WriteAllText(Path.Combine(englishDir, "missing.jsonc"), "{\"OnFight\":{\"1\":[\"English original\"]}}");
            Check(PhraseSubtitle.GetEditorLanguages().Contains("en") &&
                PhraseSubtitle.GetEditorText("en", "missing", "OnFight", "1").Original[0] == "English original" &&
                PhraseSubtitle.GetEditorText("ch", "missing", "OnFight", "1").Original[0] == "原文",
                "editor discovers installed languages and reads each language's own original lines");
            Check(PhraseSubtitle.SaveEditorText("en", "missing", "OnFight", "1", "My edited subtitle") &&
                File.Exists(Path.Combine(temp, "Volcano.Subtitle.Dialogue.en.json")) &&
                PhraseSubtitle.GetSubtitleForChannel("Subtitle", "missing", "OnFight", "1") == "玩家修改 ＜tag＞",
                "editing another language stays separate from the active subtitle language");
            I18n.Reload("en");
            PhraseSubtitle.InvalidateCache();
            Check(PhraseSubtitle.GetSubtitleForChannel("Subtitle", "missing", "OnFight", "1") == "My edited subtitle" &&
                PhraseSubtitle.GetEditorText("ch", "missing", "OnFight", "1").Edited == "玩家修改 <tag>",
                "switching the active locale applies only its own edits");
            Check(!PhraseSubtitle.GetEditorVoices("ru").Contains("missing") &&
                PhraseSubtitle.GetEditorText("ru", "missing", "OnFight", "1").Original == null &&
                !PhraseSubtitle.SaveEditorText("../invalid", "missing", "OnFight", "1", "invalid"),
                "missing translations stay empty in the editor and unsafe locale codes are rejected");
            I18n.Reload("ch");
            PhraseSubtitle.InvalidateCache();
            Check(PhraseSubtitle.SaveEditorText("ch", "missing", "OnFight", "1", null) &&
                PhraseSubtitle.GetSubtitleForChannel("Subtitle", "missing", "OnFight", "1") == "原文" &&
                PhraseSubtitle.GetSubtitleForChannel("Subtitle", "missing", "OnFight", "42") == "新增台词",
                "restoring one entry uses the original and preserves the remaining edits");
            string customPath = Path.Combine(temp, "Volcano.Subtitle.Dialogue.ch.json");
            File.WriteAllText(customPath, "{ broken");
            PhraseSubtitle.InvalidateCache();
            Check(!PhraseSubtitle.SaveEditorText("ch", "missing", "OnFight", "1", "新内容") &&
                File.ReadAllText(customPath) == "{ broken" &&
                PhraseSubtitle.GetSubtitleForChannel("Subtitle", "missing", "OnFight", "1") == "原文",
                "malformed override files remain intact and the shipped text stays available");

            string message = "Attention \"staff\"\nC:\\Labs";
            var mapping = new JObject
            {
                ["announcer_single"] = message,
                ["sequences"] = new JArray(new JObject { ["text"] = message,
                    ["clips"] = new JArray("announcer_a", "announcer_b") })
            };
            File.WriteAllText(Path.Combine(temp, "LabBroadcast.jsonc"), mapping.ToString());
            LabRadioPatch.Bootstrap();
            var manager = SubtitleManager.Instance;
            // 总开关 × 广播开关全部组合，字幕和弹幕分别验证。
            for (int mask = 0; mask < 16; mask++)
            {
                Settings.EnableSubtitle.Value = (mask & 1) != 0;
                Settings.EnableMapBroadcastSubtitle.Value = (mask & 2) != 0;
                Settings.EnableDanmaku.Value = (mask & 4) != 0;
                Settings.EnableMapBroadcastDanmaku.Value = (mask & 8) != 0;
                manager.Subtitles.Clear(); manager.Danmaku.Clear();
                Broadcast("announcer_single");
                Check(manager.Subtitles.Count == ((mask & 3) == 3 ? 1 : 0) &&
                    manager.Danmaku.Count == ((mask & 12) == 12 ? 1 : 0), "broadcast switches " + mask);
            }
            Check(manager.Subtitles[0] == message, "broadcast JSON escapes decoded");
            manager.Subtitles.Clear();
            manager.Danmaku.Clear();
            manager.isActiveAndEnabled = false;
            Broadcast("announcer_single");
            Check(manager.Subtitles.Count == 0 && manager.Danmaku.Count == 0, "inactive manager receives no broadcast");
            manager.isActiveAndEnabled = true;
            Broadcast("announcer_a"); Broadcast("announcer_b");
            Check(manager.Subtitles.Count == 1 && manager.Subtitles[0] == message, "sequence supports text before clips");
            manager.Subtitles.Clear();
            Broadcast("announcer_a"); LabRadioPatch.ReloadLocaleResources(); Broadcast("announcer_b");
            Check(manager.Subtitles.Count == 0, "locale reload clears partial sequence");
            Broadcast("announcer_a"); LabRadioPatch.ResetPlaybackState(); Broadcast("announcer_b");
            Check(manager.Subtitles.Count == 0, "session reset clears partial sequence");

            string root = args.Length == 0 ? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../")) : args[0];
            int files = 0;
            foreach (string dir in new[] { "locales", "presets" })
                foreach (string file in Directory.GetFiles(Path.Combine(root, dir), "*.jsonc", SearchOption.AllDirectories))
                {
                    JToken.Parse(JsoncUtils.StripJsonComments(File.ReadAllText(file)));
                    files++;
                }
            Console.WriteLine("Parsed " + files + " repository JSONC files; " + checks + " regression checks passed.");
            var tables = new Dictionary<string, JObject>();
            foreach (var lang in new[] { "ch", "en", "ru" })
                tables[lang] = JObject.Parse(JsoncUtils.StripJsonComments(File.ReadAllText(Path.Combine(root, "locales", lang, "UI.jsonc"))));
            foreach (var lang in new[] { "en", "ru" })
            {
                foreach (var section in new[] { "Common", "Categories", "Settings" })
                    Check(((JObject)tables["ch"][section]).Count == ((JObject)tables[lang][section]).Count &&
                        ((JObject)tables["ch"][section]).Properties().All(p => tables[lang][section][p.Name] != null), lang + " " + section + " keys match");
                foreach (var property in ((JObject)tables["ch"]["Common"]).Properties())
                {
                    var expected = Regex.Matches((string)property.Value, @"\{\d+[^}]*\}").Select(m => m.Value).OrderBy(v => v);
                    var actual = Regex.Matches((string)tables[lang]["Common"][property.Name], @"\{\d+[^}]*\}").Select(m => m.Value).OrderBy(v => v);
                    if (!expected.SequenceEqual(actual)) throw new Exception("Format placeholder mismatch: " + lang + "/" + property.Name);
                }
            }
            foreach (var dir in new[] { "Config", "Debug", "SettingsUI", "Patch", "Utils", "SubtitleUI", "World3D" })
                foreach (var source in Directory.GetFiles(Path.Combine(root, dir), "*.cs"))
                    foreach (Match match in Regex.Matches(File.ReadAllText(source), "I18n\\.(?:Text|Format)\\(\"([^\"\\r\\n]+)\""))
                    {
                        var key = match.Groups[1].Value;
                        if (key.EndsWith(".")) continue; // 动态枚举、预设及诊断前缀。
                        if (tables["ch"]["Common"][key] == null) throw new Exception("Missing UI key: " + source + ": " + key);
                    }
            Check(true, "all literal UI text keys exist");
            PhraseFilterManager.Root = Path.Combine(root, "locales");
            foreach (var lang in new[] { "ch", "en", "ru" })
            {
                I18n.Reload(lang);
                Check(I18n.Text("Toast.PresetApplied", "MISSING") != "MISSING", lang + " toast localized");
                Check(DiagnosticText.Localize("QUEUED | VOICE: usec_1.jsonc") != "QUEUED | VOICE: usec_1.jsonc", lang + " diagnostic localized");
                Check(I18n.Format("Toast.PresetApplied", "Applied: {0}", "test").Contains("test"), lang + " translated format accepts arguments");
            }
            Directory.CreateDirectory(Path.Combine(temp, "bad"));
            File.WriteAllText(Path.Combine(temp, "bad", "UI.jsonc"), "{\"Common\":{\"broken\":\"bad {\"}}");
            PhraseFilterManager.Root = temp;
            I18n.Reload("bad");
            Check(I18n.Format("broken", "Fallback {0}", "ok") == "Fallback ok", "malformed translation format falls back safely");
            Console.WriteLine("All " + checks + " regression checks passed; UI keys and format placeholders verified.");
        }
        finally { Directory.Delete(temp, true); }
    }
}
