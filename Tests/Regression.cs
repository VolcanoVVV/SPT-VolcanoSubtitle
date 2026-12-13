using System;
using System.IO;
using System.Globalization;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Subtitle;
using Subtitle.Config;
using Subtitle.MonoCompatibility;
using Subtitle.SettingsUI;
using Subtitle.Api;
using Subtitle.Patch;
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

    private static void CheckSharedLineRules()
    {
        var ids = new[] { "General", "1", "2" };
        var rule = new TriggerFilter { DefaultAllow = true };
        rule.NetIds["General"] = false;
        rule.NetIds["1"] = false;
        rule.SetGeneralOnly(true, ids);
        Check(rule.Allows("General", false) && !rule.Allows("1", true) && !rule.Allows("2", true),
            "shared-only mode allows shared lines and suppresses exact recordings");
        rule.SetGeneralOnly(false, ids);
        Check(!rule.Allows("General", true) && !rule.Allows("1", true) && rule.Allows("2", true),
            "leaving shared-only mode preserves individual choices and inheritance");
        rule.SetLine("General", true, ids);
        Check(rule.Allows("General", false) && !rule.Allows("1", true) && rule.Allows("2", true),
            "enabling a fallback does not change recording rules");
        rule.GeneralOnly = true;
        rule.NetIds["General"] = rule.NetIds["2"] = false;
        rule.NetIdsBackup = new Dictionary<string, bool> { ["1"] = true };
        rule.SetGeneralOnly(false, ids);
        Check(rule.NetIds["1"] && !rule.NetIds.ContainsKey("2") && rule.NetIdsBackup == null,
            "legacy shared-only backups restore per-recording rules");
    }

    private static void CheckEffectMesh()
    {
        var target = new TMPro.TextMeshProUGUI();
        SubtitleTextWarpPatch.Attach(target);
        int id = target.GetInstanceID();
        foreach (DialogueEffectKind kind in Enum.GetValues(typeof(DialogueEffectKind)))
        {
            var demo = SubtitleEffectPlan.Demo(kind, "台词", "<b>A：</b>");
            Check(demo.PrefixLength == 2 && demo.Has(0, kind) && demo.Has(1, kind),
                "preview targets the body of " + kind);
        }
        var body = new SubtitleEffectPlan(0, new DialogueEffectKind[2]);
        foreach (var kind in new[] { DialogueEffectKind.Wave, DialogueEffectKind.Jitter, DialogueEffectKind.Pulse, DialogueEffectKind.Breathe })
            body.Add("原文", SubtitleEffectText.VisibleGlyphs("原文"), new DialogueEffect(kind, "文"));
        foreach (var channel in new[] { Settings.Channel.Subtitle, Settings.Channel.Danmaku, Settings.Channel.World3D })
        {
            string prefix = channel == Settings.Channel.Subtitle ? "PMC：" : channel == Settings.Channel.Danmaku ? "" : "A：";
            var plan = body.WithPrefix("<color=#ffffff>" + prefix + "</color>");
            string text = prefix + "原\n文 42m\nOriginal";
            int at = text.IndexOf('文') * 4;
            TMPro.TMP_TextInfo Frame(float time)
            {
                var info = new TMPro.TMP_TextInfo(text);
                SubtitleTextWarpPatch.Request(id, target, 0, 0, plan, time);
                target.Render(info);
                return info;
            }
            var a = Frame(0).meshInfo[1];
            var b = Frame(.36f).meshInfo[1];
            Check(plan.PrefixLength == prefix.Length && body.PrefixLength == 0 &&
                b.vertices[at].y != a.vertices[at].y && b.vertices[at+2].x - b.vertices[at].x > 2 &&
                b.colors32[at].a < a.colors32[at].a, channel + " regenerates moving fallback-font glyphs on unchanged text");
            Check(b.colors32[at-8].a == 200 && b.vertices[at-8].x == -1 &&
                b.colors32.Take(at).Concat(b.colors32.Skip(at+4)).All(c => c.a == 0 || c.a == 200) &&
                Frame(.4f).meshInfo[0].colors32.All(c => c.a == 0 || c.a == 200),
                channel + " leaves names, unselected words, distance and translation alone");
            SubtitleTextWarpPatch.Forget(id);
            SubtitleTextWarpPatch.Rebuild(target);
            var recycled = new TMPro.TMP_TextInfo(text);
            target.Render(recycled);
            Check(recycled.meshInfo[1].colors32[at].a == 200 && recycled.meshInfo[1].vertices[at].y == -1,
                channel + " clears the previous effect before reuse");
        }
    }

    private static void CheckPreviewGeometry()
    {
        Check(PreviewGeometry.Position(1000, 400, 14, 0, 5) == -281 &&
            PreviewGeometry.Position(1000, 400, 14, 1, -5) == 281,
            "edge anchors apply small inward offsets immediately");
        Check(PreviewGeometry.Position(1000, 400, 14, .5f, 20) == 20 &&
            PreviewGeometry.Position(1000, 400, 14, .5f, -2000) == -286,
            "center offsets and extreme positions respect the scene margin");
        Check(PreviewGeometry.Position(300, 400, 14, 1, 20) == 0,
            "oversized sample stays centered for clipping");
        foreach (float aspect in new[] { 4f / 3, 16f / 9, 21f / 9, 32f / 9 })
        {
            var (w, h) = PreviewGeometry.Crop(900 * aspect, 900, 1586, 992);
            Check(w > 0 && h > 0 && w <= 1 && h <= 1 && (w == 1 || h == 1) &&
                Math.Abs(w * 1586 / (h * 992) - aspect) < .0001f,
                "scene crop fills without stretching at aspect " + aspect);
        }
    }

    private sealed class TestExtension : CustomSubtitleEffect { }

    private static void CheckCustomEffects(string root)
    {
        const string id = "example.test-effect";
        const string missing = "example.not-installed";
        Check(SubtitleEffects.Register(id, _ => new TestExtension(),
                new Dictionary<string, string> { ["en"] = "Example", ["ch"] = "示例" }, "{\"speed\":2}") &&
            !SubtitleEffects.Register("EXAMPLE.TEST-EFFECT", _ => new TestExtension()) &&
            !SubtitleEffects.Register("bad id", _ => new TestExtension()) &&
            SubtitleEffects.DisplayName(id, "ch") == "示例",
            "custom effects register by namespace, reject duplicate IDs and localize");
        var plan = new SubtitleEffectPlan(0, new DialogueEffectKind[3]);
        var selection = new DialogueEffect(id, "{\"speed\":2}", "字", 2);
        Check(plan.Add("字中字", SubtitleEffectText.VisibleGlyphs("字中字"), selection) &&
            plan.Custom.Count == 1 && plan.Custom[0].Mask[0] == 0 && plan.Custom[0].Mask[2] != 0,
            "custom targets use the same occurrence selection as built-in effects");

        var prefixed = plan.WithPrefix("<b>A：</b>");
        string original = "<b>A：</b>字中<u>字</u> 42m\nTranslation";
        string changed = SubtitleEffectText.RewriteGlyphs(original, prefixed,
            (at, glyph) => prefixed.Custom[0].Mask[at] == 0 ? glyph : "※");
        Check(changed == "<b>A：</b>字中<u>※</u> 42m\nTranslation" &&
            SubtitleEffectText.RewriteGlyphs(original, prefixed, (_, glyph) => "<b>") == original,
            "extension glyph rewriting preserves speaker, rich tags, translation and distance");

        var target = new TMPro.TextMeshProUGUI();
        SubtitleTextWarpPatch.Attach(target);
        var mesh = new TMPro.TMP_TextInfo("A：字中字");
        int frames = 0, modified = 0;
        void Transform(ref SubtitleEffectGlyph glyph, float elapsed, bool capture)
        {
            if (prefixed.Custom[0].Mask[glyph.Index] == 0) return;
            glyph.BottomLeft += new UnityEngine.Vector3(0, elapsed, 0);
            glyph.BottomLeftColor.a = 40;
            if (capture) modified++;
        }
        SubtitleTextWarpPatch.Request(target.GetInstanceID(), target, 0, 0, prefixed, .5f, Transform, () => frames++, true);
        target.Render(mesh);
        Check(frames == 1 && modified == 1 && mesh.meshInfo[1].vertices[16].y == -.5f &&
            mesh.meshInfo[1].colors32[16].a == 40 && mesh.meshInfo[1].colors32[8].a == 200,
            "registered effects can modify one TMP glyph and capture it for overlay drawing");
        SubtitleTextWarpPatch.Forget(target.GetInstanceID());

        var previous = BepInEx.Paths.PluginPath;
        BepInEx.Paths.PluginPath = Path.Combine(root, "extension-share");
        SubtitleEffectRules.Invalidate();
        try
        {
            var unavailable = new DialogueEffect(missing, "{\"amount\":3}");
            Check(SubtitleEffectRules.SaveLayers("voice", "OnFight", "1", "ch", new[] { selection, unavailable }),
                "effects can be saved even if the receiving installation lacks their registration");
            var restored = SubtitleEffectRules.GetLayers("voice", "OnFight", "1", "ch");
            Check(restored.Count == 2 && restored[0].SameAs(selection) && restored[1].SameAs(unavailable),
                "extension IDs, targets and JSON parameters round trip without turning into built-in effects");
        }
        finally
        {
            BepInEx.Paths.PluginPath = previous;
            SubtitleEffectRules.Invalidate();
        }
    }

    private static void CheckPresetSharing(string root)
    {
        var names = PresetFiles.Document(PresetFiles.DialogueFormat, "中文", "ch");
        names["name"]["en"] = "English";
        names["name"]["ru"] = "Русский";
        Check(PresetFiles.Title(names, "RU", "file") == "Русский" &&
            PresetFiles.Title(names, "fr", "file") == "English" &&
            PresetFiles.Title(new JObject(), "ch", "legacy-file") == "legacy-file",
            "preset names localize independently of the filename and keep legacy fallback");

        var data = Path.Combine(root, "preset-sharing");
        var previous = BepInEx.Paths.PluginPath;
        BepInEx.Paths.PluginPath = Path.Combine(data, "author");
        try
        {
            string active = Path.Combine(SubtitleUserFiles.EffectsDirectory, SubtitleUserFiles.EditorEffectsName);
            Directory.CreateDirectory(Path.GetDirectoryName(active));
            File.WriteAllText(active, "[{\"language\":\"ch\",\"voiceKey\":\"test\",\"trigger\":\"OnFight\",\"netId\":\"1\",\"effect\":\"Wave\"}]");
            var current = SubtitleEffectRules.GetLayers("test", "OnFight", "1", "ch");
            Check(current.Count == 1 && current[0].Kind == DialogueEffectKind.Wave &&
                SubtitleEffectRules.SaveLayers("test", "OnFight", "1", "ch", current) &&
                (string)((JObject)PresetFiles.Read(active))["format"] == PresetFiles.DialogueFormat,
                "legacy editor arrays load and save as versioned shareable JSON");
            var local = new[] { SubtitleEffectRules.Line("ch", "test", "OnFight", "1", "我的台词") };
            string file = SubtitleEffectRules.Export("Shared", local, "ch", "test", "OnFight", "1");
            string secondExport = SubtitleEffectRules.Export("Shared", local, "ch", "test", "OnFight", "1");
            Check(File.Exists(file) && File.Exists(secondExport) && file != secondExport, "duplicate exports keep both files");
            BepInEx.Paths.PluginPath = Path.Combine(data, "receiver");
            SubtitleEffectRules.Invalidate();
            var imported = SubtitleEffectRules.Import(file, Array.Empty<JObject>());
            Check(imported.Added == 1 && imported.Skipped == 0 &&
                PhraseSubtitle.GetEditorText("ch", "test", "OnFight", "1").Edited == "我的台词" &&
                SubtitleEffectRules.GetLayers("test", "OnFight", "1", "ch")[0].Kind == DialogueEffectKind.Wave,
                "shared JSON installs the custom line and effect together");
            Check(SubtitleEffectRules.Import(file, Array.Empty<JObject>()) == (0, 1),
                "loading the same dialogue file twice is idempotent");
            string installed = Path.Combine(SubtitleUserFiles.EffectsDirectory, SubtitleUserFiles.EditorEffectsName);
            string before = File.ReadAllText(installed);
            var malformed = (JObject)PresetFiles.Read(file);
            malformed["version"] = 99;
            string bad = Path.Combine(data, "bad.json");
            PresetFiles.Write(bad, malformed);
            bool rejected = false;
            try { SubtitleEffectRules.Import(bad, Array.Empty<JObject>()); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected && File.ReadAllText(installed) == before, "unsupported shares leave active data untouched");

            BepInEx.Paths.PluginPath = Path.Combine(data, "other");
            SubtitleEffectRules.Invalidate();
            Check(SubtitleEffectRules.Import(file,
                new[] { SubtitleEffectRules.Line("ch", "test", "OnFight", "1", "本地内容优先") }) == (0, 1) &&
                SubtitleEffectRules.SharedText("ch", "test", "OnFight", "1") == null,
                "import preserves an existing custom text and does not attach mismatched effects");
        }
        finally
        {
            BepInEx.Paths.PluginPath = previous;
            SubtitleEffectRules.Invalidate();
        }
    }

    private static void CheckPerformanceCapture()
    {
        Check(!SubtitlePerformance.Enabled && !SubtitlePerformance.HasData, "diagnostics are initially disabled");
        using (SubtitlePerformance.Measure(PerfPart.Voice)) SubtitlePerformance.Cache(true);
        SubtitlePerformance.Tick();
        Check(SubtitlePerformance.Events == 0 && SubtitlePerformance.Hits == 0, "disabled scopes ignore events");
        SubtitlePerformance.Start();
        using (SubtitlePerformance.Measure(PerfPart.Voice))
        using (SubtitlePerformance.Measure(PerfPart.Stack))
        using (SubtitlePerformance.Measure(PerfPart.Stack))
        using (SubtitlePerformance.Measure(PerfPart.PrepareGlyphs))
        using (SubtitlePerformance.Measure(PerfPart.GlyphBatch))
        {
            SubtitlePerformance.AcceptVoice();
            SubtitlePerformance.AcceptVoice();
            System.Threading.Thread.SpinWait(10000);
        }
        SubtitlePerformance.Pool(false, true);
        SubtitlePerformance.Pool(true, false);
        SubtitlePerformance.Measurement(true);
        SubtitlePerformance.Measurement(false);
        SubtitlePerformance.BypassVoice();
        SubtitlePerformance.NoteMenuGlyphs(8);
        var counters = SubtitlePerformance.Report("test", "4.1");
        Check((int)counters["menuGlyphsAddedDuringCapture"] == 8 &&
            (int)counters["menuGlyphsAddedAtStart"] == SubtitlePerformance.MenuGlyphsAdded - 8,
            "distinguish menu glyphs prepared before and during the recording");
        Check((int)counters["pool"]["rowsReused"] == 1 && (int)counters["pool"]["bubblesCreated"] == 1 &&
            (int)counters["measureHits"] == 1 && (int)counters["measureMisses"] == 1 &&
            (int)counters["bypassedVoiceEvents"] == 1 && (int)counters["calls"]["Stack"] == 1,
            "report records pool, measurement, voice bypass and nested span counters");
        Check((int)counters["schema"] == 4 && (int)counters["calls"]["GlyphBatch"] == 1 &&
            (int)counters["calls"]["PrepareGlyphs"] == 1 && (int)counters["calls"]["Hearing"] == 0 &&
            (int)counters["calls"]["ResolveText"] == 0 && (int)counters["calls"]["VoiceHistory"] == 0 &&
            (int)counters["calls"]["EffectPlan"] == 0, "schema 4 reports font and voice stages separately");
        Check((int)counters["calls"]["AcceptedVoice"] == 1 &&
            (double)counters["rolling"]["AcceptedVoice"]["max"] == (double)counters["rolling"]["Voice"]["max"],
            "more than one channel accepting a line only counts one voice callback");
        Check(SubtitlePerformance.AllocAvailable, "CLR allocation counter observes a known allocation");
        SubtitlePerformance.Cache(true);
        SubtitlePerformance.Cache(false);
        SubtitlePerformance.Tick();
        var total = SubtitlePerformance.Stats(PerfPart.Total);
        var stack = SubtitlePerformance.Stats(PerfPart.Stack);
        Check(total.Count == 1 && stack.Peak > 0 && stack.Peak <= total.Peak &&
            total.Peak == SubtitlePerformance.Stats(PerfPart.Voice).Peak,
            "nested channel timings never double-count the measured total");
        var worker = new System.Threading.Thread(() =>
        {
            using (SubtitlePerformance.Measure(PerfPart.Voice)) SubtitlePerformance.Cache(false);
        });
        worker.Start();
        worker.Join();
        Check(SubtitlePerformance.Events == 1 && SubtitlePerformance.Misses == 1, "workers cannot pollute game-thread capture");
        for (int i = 0; i < SubtitlePerformance.Window; i++) SubtitlePerformance.Tick();
        SubtitlePerformance.Stop();
        var report = JObject.Parse(SubtitlePerformance.Report("test", "4.1").ToString());
        Check(((JArray)report["longestUpdateIntervalsMs"]).Count == 8 &&
            (double)report["rolling"]["UpdateInterval"]["max"] > 0,
            "long game update intervals are tracked separately from subtitle timing");
        Check((int)report["rolling"]["Total"]["n"] == SubtitlePerformance.Window &&
            (double)report["rolling"]["Total"]["max"] == 0 &&
            (double)report["slowestFramesMs"][0]["Total"] == total.Peak &&
            (int)report["tableHits"] == 1 && (int)report["rolling"]["Voice"]["n"] == 1,
            "voice samples and slowest frames survive rolling frame expiration");
        SubtitlePerformance.Tick();
        Check(SubtitlePerformance.Frames == SubtitlePerformance.Window + 1, "stopping freezes data for export");
        SubtitlePerformance.Start();
        using (SubtitlePerformance.Measure(PerfPart.Voice)) { }
        Check(SubtitlePerformance.Stats(PerfPart.AcceptedVoice).Count == 0, "filtered callback excluded from accepted sample");
        SubtitlePerformance.Reset();
        Check(SubtitlePerformance.Enabled && SubtitlePerformance.Events == 0, "reset keeps an active capture running");
        SubtitlePerformance.Stop();
        SubtitlePerformance.Reset();
        Check(!SubtitlePerformance.HasData && !SubtitlePerformance.Enabled, "reset while stopped stays disabled");
    }

    public static void Main(string[] args)
    {
        string root = args.Length == 0 ? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../")) : args[0];
        string temp = Path.Combine(Path.GetTempPath(), "SubtitleRegression-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        PhraseFilterManager.Root = temp;
        BepInEx.Paths.ConfigPath = temp;
        BepInEx.Paths.BepInExRootPath = temp;
        BepInEx.Paths.GameRootPath = temp;
        BepInEx.Paths.PluginPath = Path.Combine(temp, "plugins");
        I18n.Reload("ch");
        try
        {
            CheckPerformanceCapture();
            CheckSharedLineRules();
        CheckPreviewGeometry();
        CheckEffectMesh();
            string fontPlugins = Path.Combine(temp, "font-plugins");
            string subtitleFonts = Path.Combine(fontPlugins, "subtitle", "Fonts");
            string replacerFonts = Path.Combine(fontPlugins, "FontReplace", "Font");
            string customFonts = Path.Combine(fontPlugins, "nested", "renamed-custom-fonts", "Fonts");
            foreach (var directory in new[] { subtitleFonts, replacerFonts, customFonts }) Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(subtitleFonts, "Shared.bundle"), "");
            File.WriteAllText(Path.Combine(replacerFonts, "Replacer.otf"), "");
            File.WriteAllText(Path.Combine(customFonts, "Shared.bundle"), "");
            File.WriteAllText(Path.Combine(customFonts, "Ignore.ttf"), "");
            File.WriteAllText(Path.Combine(customFonts, "Shared.bundle.manifest"), "");

            Check(SubtitleFontFiles.List(fontPlugins, customFonts, true).OrderBy(n => n, StringComparer.Ordinal)
                    .SequenceEqual(new[] { "CustomUIFonts/Shared.bundle", "Replacer.otf", "Shared.bundle" }) &&
                SubtitleFontFiles.Find(fontPlugins, customFonts, "Shared.bundle", true, out var legacyCustom) ==
                    Path.Combine(subtitleFonts, "Shared.bundle") && !legacyCustom &&
                SubtitleFontFiles.Find(fontPlugins, customFonts, "CustomUIFonts/Shared.bundle", true, out var scopedCustom) ==
                    Path.Combine(customFonts, "Shared.bundle") && scopedCustom,
                "all font sources can coexist and a Custom UI Fonts selection cannot resolve to a local namesake");
            Check(SubtitleFontFiles.Find(fontPlugins, customFonts, "CustomUIFonts/../Shared.bundle", true, out _) == null &&
                SubtitleFontFiles.Find(fontPlugins, customFonts, "Replacer.otf", false, out _) == null &&
                SubtitleFontFiles.List(fontPlugins, null, true).Count() == 2,
                "font source selection rejects nested paths, respects renderer support, and tolerates a missing optional mod");
            var timedMarquee = new SubtitleMarqueeTiming(22f, .15f, 3f);
            Check(timedMarquee.Progress(0f) == 0f && timedMarquee.Progress(11f) == .5f &&
                timedMarquee.Progress(21.9f) < 1f && timedMarquee.Progress(22f) == 1f &&
                !timedMarquee.HasHeldAtEnd(22.9f, 1f) && timedMarquee.HasHeldAtEnd(23f, 1f),
                "marquee reaches the end at the voice duration and holds the last words");
            Check(new SubtitleMarqueeTiming(22f, .15f, 9f).Progress(11f) == timedMarquee.Progress(11f),
                "remasuring a timed marquee keeps its voice progress");
            var fallbackMarquee = new SubtitleMarqueeTiming(float.NaN, .25f, 4f);
            Check(!fallbackMarquee.UsesVoiceDuration && fallbackMarquee.Progress(.25f) == 0f &&
                fallbackMarquee.Progress(2.25f) == .5f && fallbackMarquee.Progress(4.25f) == 1f &&
                !new SubtitleMarqueeTiming(float.PositiveInfinity, 0f, 4f).UsesVoiceDuration,
                "untimed marquee keeps its fade delay and manual scroll speed");
            var combat = new CombatSubtitleVisibility();
            const CombatSubtitleMode hide = CombatSubtitleMode.Hide;
            const CombatSubtitleMode dim = CombatSubtitleMode.Dim;
            const CombatSubtitleMode off = CombatSubtitleMode.Off;
            combat.Update(0f, true, off, hide, dim, 0.30f, 0.25f, 0.25f);
            combat.Update(0.125f, true, off, hide, dim, 0.30f, 0.25f, 0.25f);
            Check(combat.StackOpacity == 1f && combat.DanmakuOpacity == 0.5f && Math.Abs(combat.World3DOpacity - 0.65f) < 0.001f,
                "danmaku and bubbles fade independently over the same duration");
            combat.Update(0.25f, true, off, hide, dim, 0.30f, 0.25f, 0.25f);
            Check(combat.DanmakuOpacity == 0f && combat.World3DOpacity == 0.30f,
                "combat fades reach full hiding and the configured retained opacity");
            combat.Update(0.25f, false, off, hide, dim, 0.30f, 0.25f, 0.25f);
            combat.Update(0.375f, false, off, hide, dim, 0.30f, 0.25f, 0.25f);
            Check(combat.DanmakuOpacity == 0.5f && Math.Abs(combat.World3DOpacity - 0.65f) < 0.001f,
                "releasing aim fades each channel back to its original opacity");
            combat.Update(0.375f, true, off, hide, dim, 0.30f, 0.25f, 0.25f);
            Check(combat.DanmakuOpacity == 0.5f, "re-aiming halfway through a fade does not jump");
            combat.Update(0.4f, true, hide, off, dim, 0.00f, 0f, 0f);
            Check(combat.StackOpacity == 0f && combat.DanmakuOpacity == 1f && combat.World3DOpacity == 0f,
                "channels can opt out independently and zero durations switch instantly");
            combat.Update(0.4f, true, hide, hide, dim, 1f, 0f, 0f);
            Check(combat.DanmakuOpacity == 0f && combat.World3DOpacity == 1f,
                "100 percent retained opacity leaves the dimmed channel fully visible");
            combat.Reset();
            Check(combat.StackOpacity == 1f && combat.DanmakuOpacity == 1f && combat.World3DOpacity == 1f,
                "leaving the local player session restores both channels");
            combat.RecordShot(1f);
            Check(!combat.IsSustainedFire(2.5f, 1.5f), "one actual shot does not trigger simplification");
            for (int shot = 0; shot < 6; shot++) combat.RecordShot(3f + 0.25f * shot);
            Check(!combat.IsSustainedFire(4.5f, 1.5f), "a burst needs actual shots spanning the full delay");
            combat.RecordShot(4.5f);
            Check(combat.IsSustainedFire(4.5f, 1.5f) && !combat.IsSustainedFire(4.86f, 1.5f),
                "continuous shots trigger after 1.5 seconds and fade back after a pause");
            combat.RecordShot(4.9f);
            Check(!combat.IsSustainedFire(4.9f, 1.5f), "starting a new burst resets its delay");
            combat.ResetFire();
            Check(!combat.IsSustainedFire(4.9f, 1.5f), "changing firearms drops the previous firing streak");

            Check(BilingualSubtitles.Options("en").SequenceEqual(new[] { BilingualMode.Off, BilingualMode.Russian }) &&
                BilingualSubtitles.Options("ru").SequenceEqual(new[] { BilingualMode.Off, BilingualMode.English }) &&
                BilingualSubtitles.Options("it").Length == 4,
                "bilingual options exclude the primary language");
            Check(BilingualSubtitles.ShouldShow(BilingualMode.EnglishAndRussian, "ch", "ru") &&
                BilingualSubtitles.ShouldShow(BilingualMode.EnglishAndRussian, "ch", "en") &&
                !BilingualSubtitles.ShouldShow(BilingualMode.EnglishAndRussian, "en", "en") &&
                !BilingualSubtitles.ShouldShow(BilingualMode.EnglishAndRussian, "ch", "unknown"),
                "the secondary row follows the actual original language and never repeats the primary language");
            Check(VoiceLanguages.ForVoice("ThirdParty") == "en" &&
                VoiceLanguages.ForVoice("Bear_1") == "ru" && VoiceLanguages.ForVoice("Bear_1_Eng") == "en" &&
                VoiceLanguages.ForTrader("5935c25fb3acc3127c3d8cd9") == "en" &&
                VoiceLanguages.ForTrader("54cb50c76803fa8b248b4571") == "ru",
                "voice and merchant language defaults are distinct");
            string legacyVoiceMap = Path.Combine(temp, "Volcano.Subtitle.VoiceLanguages.jsonc");
            string voiceMap = Path.Combine(BepInEx.Paths.PluginPath, "subtitle", "VoiceLanguages.jsonc");
            VoiceLanguages.Initialize();
            string[] russianVoicesInImage =
            {
                "Arena_Guard_1", "Arena_Guard_2", "Bear_1", "Bear_2", "Bear_3", "Bear_4", "Boss_Kaban",
                "Boss_Kollontay", "Boss_Partizan", "Boss_Sturman", "BossAgroTagilla", "BossBully", "BossGluhar",
                "BossKilla", "BossSanitar", "BossTagilla", "BossZombieTagilla", "NikitaBear",
                "Scav_1", "Scav_2", "Scav_3", "Scav_4", "Scav_5", "Scav_6", "SectantWarrior"
            };
            Check(File.Exists(voiceMap) && russianVoicesInImage.All(voice => VoiceLanguages.ForVoice(voice) == "ru"),
                "fresh voice maps contain all 25 requested Russian voices");
            string previousMap = File.ReadAllText(voiceMap);
            var legacyMap = JObject.Parse(previousMap);
            legacyMap["Voices"]["MyCustomVoice"] = "it";
            ((JObject)legacyMap["Voices"]).Remove("NikitaBear");
            File.WriteAllText(legacyVoiceMap, "// keep the legacy original\n" + legacyMap.ToString());
            File.Delete(voiceMap);
            VoiceLanguages.Invalidate();
            VoiceLanguages.Initialize();
            Check(File.Exists(voiceMap) && !File.Exists(legacyVoiceMap) &&
                File.ReadAllText(legacyVoiceMap + ".migrated.bak").StartsWith("// keep the legacy original") &&
                VoiceLanguages.ForVoice("MyCustomVoice") == "it" && VoiceLanguages.ForVoice("NikitaBear") == "ru",
                "migration preserves custom marks and adds the new Russian voices");
            Check(VoiceLanguages.SaveVoice("ThirdParty", "it") && VoiceLanguages.ForVoice("thirdparty") == "it" &&
                VoiceLanguages.SaveVoice("ThirdParty", null) && VoiceLanguages.ForVoice("thirdparty") == "en",
                "global voice language overrides support new locales and restoring defaults");
            Check(VoiceLanguages.SaveVoice("Scav_6", null) && VoiceLanguages.ForVoice("Scav_6") == "en",
                "removing a shipped Russian voice from the global map returns it to the English default");
            Check(BilingualSubtitles.Append("primary", "original") == "primary\n<size=82%>original</size>",
                "original subtitles use a smaller row");
            string speakerPrefix = "<color=#fff>Speaker：</color>";
            string bilingual = BilingualSubtitles.Append(speakerPrefix + "translated", "original", speakerPrefix);
            Check(BilingualSubtitles.AlignForTmp(bilingual, prefix => prefix == speakerPrefix ? 72.5f : 0f, 200f) ==
                "<align=left>" + speakerPrefix + "translated\n<indent=72.5><size=82%>original</size></indent></align>",
                "the original starts at the measured end of the speaker label");
            Check(BilingualSubtitles.AlignForTmp(bilingual, _ => 72.5f, 60f) ==
                "<align=left>" + speakerPrefix + "\ntranslated\n<size=82%>original</size></align>",
                "long speaker labels leave both language rows at the same left edge");
            string merchant = NativeNarrationText.AddOriginal("<color=#ffffff><color=#aaaaff>Trader:</color> dialogue</color>", "original");
            Check(BilingualSubtitles.TrySplit(merchant, out _, out _, out string merchantPrefix) &&
                merchantPrefix == "<color=#ffffff><color=#aaaaff>Trader:</color> ",
                "merchant original aligns after the formatted speaker label");
            var nativeDb = Path.Combine(temp, "SPT_Runtime", "SPT_Data", "database", "templates");
            Directory.CreateDirectory(nativeDb);
            File.WriteAllText(Path.Combine(nativeDb, "dialogue.json"), @"{
                'elements': [
                    {'Trader':'54cb50c76803fa8b248b4571','Lines':[{'DialogSide':'Npc','Id':'card','AnimationData':{'subtitles':[{'id':'caption'}]}}, {'DialogSide':'Player','Id':'player'}],
                    'localization':{'ru':{'card':'<i>Русская карточка</i>','caption':'Русский текст','player':'Выбор игрока'},'en':{'caption':'A translation'}}},
                    {'Trader':'5935c25fb3acc3127c3d8cd9','Lines':[{'DialogSide':'Npc','Id':'peacekeeper'}],
                    'localization':{'en':{'peacekeeper':'An English line'},'ru':{'peacekeeper':'Русский перевод'}}}
                ]}");
            Settings.BilingualSubtitleMode.Value = BilingualMode.EnglishAndRussian;
            Check(System.Threading.SpinWait.SpinUntil(() => MerchantOriginals.Find(new[] { "caption" }, "ch") == "Русский текст", 3000) &&
                MerchantOriginals.Find(new[] { "card" }, "ch") == "Русская карточка" &&
                MerchantOriginals.Find(new[] { "peacekeeper" }, "ch") == "An English line",
                "merchant cards and native timed cues use the exact transcript of each original language");
            Check(MerchantOriginals.Find(new[] { "caption" }, "ru") == null &&
                MerchantOriginals.Find(new[] { "player", "missing" }, "ch") == null,
                "merchant subtitles omit primary-language duplicates, player choices, and missing transcripts");
            string russianLocale = Path.Combine(temp, "ru");
            string russianVoices = Path.Combine(russianLocale, "voices");
            Directory.CreateDirectory(russianVoices);
            File.WriteAllText(Path.Combine(russianVoices, "Bear_1.jsonc"), "{\"OnFight\":{\"1\":\"Русский секрет\",\"General\":[\"Fallback\"]}}");
            File.WriteAllText(Path.Combine(russianLocale, "StreamerWords.jsonc"), "[\"секрет\"]");
            Settings.StreamerModeEnabled.Value = true;
            Check(BilingualSubtitles.VoiceOriginal("Bear_1", "OnFight", "1") == "Русский ******" &&
                BilingualSubtitles.VoiceOriginal("Bear_1", "OnFight", "2") == null &&
                BilingualSubtitles.VoiceOriginal("Bear_1", "OnFight", "General") == null,
                "original voice lines use their own language's streamer words and never use generic fallbacks");
            string englishVoices = Path.Combine(temp, "en", "voices");
            Directory.CreateDirectory(englishVoices);
            File.WriteAllText(Path.Combine(englishVoices, "BossKnight.jsonc"), "{\"OnFight\":{\"4\":\"AI original\"}}");
            File.WriteAllText(Path.Combine(englishVoices, "Usec_7.jsonc"), "{\"OnFight\":{\"4\":\"Teammate original\"}}");
            File.WriteAllText(Path.Combine(russianVoices, "Scav_1.jsonc"), "{\"OnFight\":{\"4\":\"Реплика Дикого\"}}");
            Check(BilingualSubtitles.VoiceOriginal("BossKnight", "OnFight", "4") == "AI original" &&
                BilingualSubtitles.VoiceOriginal("Scav_1", "OnFight", "4") == "Реплика Дикого" &&
                BilingualSubtitles.VoiceOriginal(" USEC_7 ", "OnFight", "4") == "Teammate original",
                "the same NetId is resolved separately in English AI, Russian AI, and teammate voice banks");
            Check(BilingualSubtitles.VoiceOriginal("Scav_2", "OnFight", "4") == null &&
                VoiceLanguages.NormalizeVoiceKey(" Default_Voice ") == null &&
                VoiceLanguages.NormalizeVoiceKey("_default") == null,
                "missing bank transcripts and placeholder speakers never borrow another voice's original");
            Settings.BilingualDanmakuMode.Value = BilingualMode.Russian;
            Settings.BilingualWorld3DMode.Value = BilingualMode.English;
            Check(BilingualSubtitles.VoiceOriginal("Bear_1", "OnFight", "1", Settings.Channel.Danmaku) == "Русский ******" &&
                BilingualSubtitles.VoiceOriginal("Bear_1", "OnFight", "1", Settings.Channel.World3D) == null,
                "each channel uses its own bilingual mode and streamer filtering");
            PhraseFilterManager.Filter = (channel, _) => (channel != "Danmaku", true);
            Check(BilingualSubtitles.VoiceOriginal("Bear_1", "OnFight", "1", Settings.Channel.Danmaku) == null &&
                BilingualSubtitles.VoiceOriginal("Bear_1", "OnFight", "1") == "Русский ******",
                "the original line obeys its own channel filter");
            PhraseFilterManager.Filter = null;
            Settings.StreamerModeEnabled.Value = false;
            Settings.BilingualSubtitleMode.Value = BilingualMode.Off;

            // Only danmaku and 3D are bilingual. No lookup should touch disk after warming.
            string ruProbe = Path.Combine(russianVoices, "Scav_4.jsonc");
            string enProbe = Path.Combine(englishVoices, "Usec_8.jsonc");
            File.WriteAllText(ruProbe, "{'Clear':{'0':'Первый'}}");
            File.WriteAllText(enProbe, "{'Clear':{'0':'First'}}");
            PhraseSubtitle.InvalidateCache();
            PhraseSubtitle.WarmCurrentLocaleAsync().GetAwaiter().GetResult();
            File.WriteAllText(ruProbe, "{'Clear':{'0':'Второй'}}");
            File.WriteAllText(enProbe, "{'Clear':{'0':'Second'}}");
            Check(BilingualSubtitles.VoiceOriginal("Scav_4", "Clear", "0", Settings.Channel.Danmaku) == "Первый" &&
                BilingualSubtitles.VoiceOriginal("Usec_8", "Clear", "0", Settings.Channel.World3D) == "First" &&
                BilingualSubtitles.VoiceOriginal("Usec_8", "Clear", "0") == null,
                "secondary voices preload independently of the subtitle channel");
            PhraseSubtitle.InvalidateCache();
            Settings.BilingualWorld3DMode.Value = BilingualMode.Off;
            PhraseSubtitle.WarmCurrentLocaleAsync(originalsOnly: true).GetAwaiter().GetResult();
            File.WriteAllText(enProbe, "{'Clear':{'0':'Third'}}");
            Settings.BilingualWorld3DMode.Value = BilingualMode.English;
            PhraseSubtitle.WarmCurrentLocaleAsync(originalsOnly: true).GetAwaiter().GetResult();
            File.WriteAllText(enProbe, "{'Clear':{'0':'Fourth'}}");
            Check(BilingualSubtitles.VoiceOriginal("Scav_4", "Clear", "0", Settings.Channel.Danmaku) == "Второй" &&
                BilingualSubtitles.VoiceOriginal("Usec_8", "Clear", "0", Settings.Channel.World3D) == "Third",
                "reload drops stale originals and enabling a new language warms only the new tables");
            Check(DynamicHearingRange.InRange(null, 0, 5) && DynamicHearingRange.InRange(5, 30, 5) &&
                DynamicHearingRange.InRange(30, 30, 5) && !DynamicHearingRange.InRange(4, 30, 5) &&
                !DynamicHearingRange.InRange(31, 30, 5), "early rejection preserves unknown distances and inclusive bounds");
            Check(DynamicHearingRange.InRange(40, DynamicHearingRange.ResolveChannelLimit(30, 45, false)) &&
                !DynamicHearingRange.InRange(40, DynamicHearingRange.ResolveChannelLimit(30, 45, true)),
                "dynamic range can extend beyond a fixed channel limit");

            var previousCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
                Check(NumericSettingValue.TryParseInteger("-115", out int offset) && offset == -115 &&
                    !NumericSettingValue.TryParseInteger("12.5", out _) &&
                    !NumericSettingValue.TryParseInteger("2147483648", out _),
                    "numeric fields keep signed integer precision and reject fractions and overflow");
                Check(NumericSettingValue.TryParseFloat("1,234567", out float precise) &&
                    NumericSettingValue.TryParseFloat("1.234567", out float pasted) && precise == pasted &&
                    NumericSettingValue.TryParseFloat(NumericSettingValue.Format(precise), out float roundTrip) && precise == roundTrip,
                    "decimal fields accept local and invariant separators and retain float precision");
                Check(!NumericSettingValue.TryParseFloat("NaN", out _) &&
                    !NumericSettingValue.TryParseFloat("1e99", out _) &&
                    !NumericSettingValue.TryParseFloat("", out _),
                    "numeric fields reject empty and non-finite input");
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }

            var reveal = new SubtitleReveal();
            Check(reveal.Update("first", true, 20f, 10f) == 1 &&
                reveal.Update("first", true, 20f, 10.25f) == 6,
                "integrated subtitles reveal the first character immediately and advance at the selected rate");
            Check(reveal.Update("first", true, 40f, 10.5f) == 16 &&
                reveal.Update("first", true, 40f, 10.5f) == 16,
                "integrated subtitle speed changes preserve progress and repeated render callbacks do not advance it");
            Check(reveal.Update("first", false, 40f, 10.5f) == int.MaxValue &&
                reveal.Update("first", true, 40f, 10.75f) == int.MaxValue &&
                reveal.Update("second", true, 40f, 11f) == 1,
                "integrated subtitle toggle keeps the active cue readable and applies to the next cue");
            reveal = default;
            Check(reveal.Update("second", true, 40f, 20f) == 1,
                "a cue that repeats after the surface was hidden starts revealing from the beginning");

            var tracker = new DistanceOriginTracker();
            Check(!tracker.Observe(1f, 100f, false) && !tracker.Observe(1.2f, 100f, false) &&
                !tracker.Observe(1.3f, 0f, false), "a brief camera jump never selects the observer");
            Check(!tracker.Observe(2f, 25f, false) && tracker.Observe(2.4f, 25f, false) &&
                tracker.Observe(2.5f, 9f, false) && !tracker.Observe(2.6f, 1f, false),
                "sustained freecam separation switches once and returning to the player restores hearing");
            Check(tracker.Observe(3f, 0f, true) && !tracker.Observe(3.1f, 0f, false),
                "explicit freecam takes effect immediately even at the player's head");
            Check(!tracker.Observe(4f, float.NaN, false) && !tracker.Observe(5f, float.PositiveInfinity, false),
                "invalid camera poses do not enable automatic freecam");
            Check(!DistanceOriginTracker.UseCamera(DistanceOriginMode.Auto, false, true) &&
                DistanceOriginTracker.UseCamera(DistanceOriginMode.Auto, true, true) &&
                !DistanceOriginTracker.UseCamera(DistanceOriginMode.Player, true, true) &&
                DistanceOriginTracker.UseCamera(DistanceOriginMode.Camera, false, true),
                "manual origins override automatic spectator detection");
            Check(!DistanceOriginTracker.UseCamera(DistanceOriginMode.Auto, true, false) &&
                !DistanceOriginTracker.UseCamera(DistanceOriginMode.Camera, true, false),
                "camera modes fall back to the player when no gameplay view is available");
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
            Check(World3DBubbleRules.IsScaledInputViewport(0f, 0f, .6667f, .6667f, 2f / 3f) &&
                World3DBubbleRules.IsScaledInputViewport(0f, 0f, .5f, .5f, .5f) &&
                !World3DBubbleRules.IsScaledInputViewport(0f, 0f, .5f, 1f, .5f) &&
                !World3DBubbleRules.IsScaledInputViewport(.25f, .25f, .5f, .5f, .5f) &&
                !World3DBubbleRules.IsScaledInputViewport(0f, 0f, 1f, 1f, 2f) &&
                !World3DBubbleRules.IsScaledInputViewport(0f, 0f, 1f, 1f, 1f),
                "bubble projection expands a scaled SSAA input without expanding native or partial viewports");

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
            Check(SubtitleEffectText.CountMatches(dialogue, "过来", dialogue.LastIndexOf("过来", StringComparison.Ordinal),
                out int selectedMatch) == 2 && selectedMatch == 2, "dragging over the second occurrence targets only that match");
            Check(SubtitleEffectText.CountMatches("Go, go! GO", "go", 4, out int middleMatch) == 3 && middleMatch == 2 &&
                SubtitleEffectText.CountMatches("аааа", "аа", 2, out int lastPair) == 2 && lastPair == 2,
                "match counts ignore case and skip overlapping occurrences");
            Check(SubtitleEffectText.CountMatches("甲 乙", " ", 1, out _) == 0 &&
                SubtitleEffectText.CountMatches(dialogue, "", 0, out _) == 0 &&
                SubtitleEffectText.CountMatches(dialogue, "未找到", -1, out _) == 0,
                "empty, whitespace and absent word targets have no matches");
            Check(!SubtitleEffectText.Apply(new DialogueEffectKind[glyphStarts.Count], dialogue, glyphStarts,
                new DialogueEffect(DialogueEffectKind.Blur, "过来", 3)), "a missing occurrence never falls back to the whole line");
            var alternatives = new[] { "来，来", "来", "走" };
            Check(alternatives.Count(line => SubtitleEffectText.CountMatches(line, "来", -1, out _) >= 2) == 1 &&
                alternatives.Count(line => SubtitleEffectText.CountMatches(line, "来", -1, out _) >= 1) == 2,
                "variant coverage counts each matching line once for the chosen occurrence");
            var painting = new SubtitleEffectPlan(2, glyphEffects);
            string composed = "<color=#FFFF00>头：</color>过来 過來\n过来";
            string highlighted = SubtitleEffectText.HighlightTargets(composed, painting);
            Check(SubtitleEffectText.VisibleText(highlighted) == SubtitleEffectText.VisibleText(composed) &&
                highlighted.StartsWith("<color=#FFFF00>头：</color>过来") && highlighted.EndsWith("<color=#E7C47D>过来</color>"),
                "idle preview marks only the selected occurrence and preserves existing font tags");
            Check(SubtitleEffectText.HighlightTargets("abc", new SubtitleEffectPlan(0,
                    new[] { DialogueEffectKind.Garble, (DialogueEffectKind)0, DialogueEffectKind.Blur })) ==
                "<color=#E7C47D>a</color>b<color=#E7C47D>c</color>",
                "idle targeting keeps garbled and blurred characters readable");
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
            var nativeRadio = NativeNarrationText.Format("<b>小队长：</b>所有 USEC 单位……", true, "FFC040FF", "FFFFFFFF");
            Check(nativeRadio == "<color=#FFFFFFFF><color=#FFC040FF>小队长：</color>所有 USEC 单位……</color>",
                "native tagged speaker uses the configured label color");
            var twoSpeakers = NativeNarrationText.Format("<color=#515352>Engineer:</color> Hold position.\n<b>Командир отряда</b>: Приём.",
                true, "FFC040FF", "FFFFFFFF");
            Check(twoSpeakers.Contains("<color=#FFC040FF>Engineer:</color>") &&
                twoSpeakers.Contains("<color=#FFC040FF>Командир отряда:</color>") && !twoSpeakers.Contains("#515352"),
                "marked speaker names do not require a roster and can have the colon outside the tag");
            var withoutLabels = NativeNarrationText.Format("<b>小队长：</b>\n听我说。\n<color=#515352>USEC 队员:</color> 收到。",
                false, "FFC040FF", "FFFFFFFF");
            Check(withoutLabels == "<color=#FFFFFFFF>听我说。\n收到。</color>", "speaker visibility hides only recognized labels");
            const string plain = "Squad Leader: Move.\n注意：这是一段旁白，时间 12:30。";
            Check(NativeNarrationText.Format(plain, true, "FFC040FF", "FFFFFFFF") == "<color=#FFFFFFFF>" + plain + "</color>",
                "unverified names and ordinary colons stay in the single-color text");
            var mixed = NativeNarrationText.Format("这里很安静。\n<b>技师：</b>过来。\n这是叙述。", true, "FFC040FF", "FFFFFFFF");
            Check(mixed == "<color=#FFFFFFFF>这里很安静。\n<color=#FFC040FF>技师：</color>过来。\n这是叙述。</color>",
                "unlabeled narration and recognized speakers can appear in the same frame");

            Directory.CreateDirectory(Path.Combine(temp, "ch"));
            File.WriteAllText(Path.Combine(temp, "ch", "StreamerWords.jsonc"), "[\"blockedword\",\"italic-font\"]");
            StreamerFilter.InvalidateCache();
            const string sourceCaption = "<b>商人：</b><font=\"italic-font\"><i>blockedword</i></font>";
            Settings.StreamerModeEnabled.Value = true;
            Check(NativeNarrationText.Format(sourceCaption, true, "FFC040FF", "FFFFFFFF") ==
                "<color=#FFFFFFFF><color=#FFC040FF>商人：</color><font=\"italic-font\"><i>***********</i></font></color>",
                "native captions mask dialogue without changing its speaker or rich text tags");
            Settings.StreamerMaskStyle.Value = StreamerMaskStyle.Blocks;
            Check(NativeNarrationText.Format("blocked<i>word</i>", true, "FFC040FF", "FFFFFFFF") ==
                "<color=#FFFFFFFF>■■■■■■■■■■■</color>",
                "native captions mask a word even when rich text tags split it");
            Settings.StreamerModeEnabled.Value = false;
            Check(NativeNarrationText.Format(sourceCaption, true, "FFC040FF", "FFFFFFFF").Contains("<i>blockedword</i>"),
                "native captions retain the original body when streamer mode is off");
            Settings.StreamerMaskStyle.Value = StreamerMaskStyle.Asterisks;

            const string missingColon = "<b>Корнеев</b>Да.";
            const string emphasis = "<b>坚持</b>下去。";
            File.WriteAllText(Path.Combine(temp, "en.json"), new JObject
            {
                ["radio"] = "<b>Korneev:</b> Yes.",
                ["sameDisplay"] = "<b>Other:</b> Proceed."
            }.ToString());
            File.WriteAllText(Path.Combine(temp, "ru.json"), new JObject
            {
                ["radio"] = missingColon,
                ["sameDisplay"] = missingColon
            }.ToString());
            File.WriteAllText(Path.Combine(temp, "ch.json"), new JObject
            {
                ["radio"] = "<b>科尔涅夫：</b> 我在。",
                ["emphasis"] = emphasis
            }.ToString());
            var references = NativeNarrationReferences.Load(temp);
            var repaired = references.Complete(missingColon + "\n" + emphasis, new[] { "radio", "emphasis" });
            Check(repaired == "<b>Корнеев:</b> Да.\n" + emphasis,
                "the same cue in another language confirms a missing colon without replacing the current language name");
            Check(references.Complete(missingColon, new[] { "emphasis" }) == missingColon &&
                references.Complete(emphasis, new[] { "emphasis" }) == emphasis,
                "other keys and standalone emphasis provide no speaker evidence");
            Check(references.Complete(missingColon, new[] { "radio", "sameDisplay" }) == missingColon,
                "identical active cues cannot supply an ambiguous speaker inference");
            Check(references.Complete("科尔涅夫： 我在。", new[] { "radio" }) == "<b>科尔涅夫：</b> 我在。",
                "known single cue restores an exactly matching speaker when the view strips tags");
            Check(NativeNarrationReferences.Load(Path.Combine(temp, "absent")).Complete(missingColon, new[] { "radio" }) == missingColon,
                "caption text survives missing local reference files");

            var database = Path.Combine(temp, "database");
            var global = Path.Combine(database, "locales", "global");
            var templates = Path.Combine(database, "templates");
            Directory.CreateDirectory(global);
            Directory.CreateDirectory(templates);
            File.WriteAllText(Path.Combine(global, "ch.json"), "{\"trader Nickname\":\"新商人\"}");
            File.WriteAllText(Path.Combine(templates, "dialogue.json"),
                "{\"elements\":[{\"Trader\":\"trader\",\"Lines\":[{\"DialogSide\":\"Npc\",\"AnimationData\":{\"subtitles\":[{\"id\":\"npc\"}]}},{\"DialogSide\":\"Player\",\"AnimationData\":{\"subtitles\":[{\"id\":\"player\"}]}}],\"localization\":{\"ch\":{\"npc\":\"进来。\",\"player\":\"好的。\"}}}]}");
            var speakerIndex = NativeNarrationReferences.Load(global);
            Check(speakerIndex.Annotate("npc", new[] { "npc" }, "ch", "玩家", "旁白", "：").Text == "<b>新商人：</b>进来。",
                "merchant id selects the localized name and restores line text if the game returns an id");
            Check(speakerIndex.Annotate("npc", new[] { "npc" }, "en", "Player", "Narrator", ": ").Text == null,
                "untranslated raw dialogue ids never render as dialogue text");
            Check(speakerIndex.Annotate("进来。\n好的。", new[] { "npc", "player" }, "ch", "玩家", "旁白", "：").Text ==
                "<b>新商人：</b>进来。\n<b>玩家：</b>好的。", "concurrent dialog lines get their respective speaker");
            Check(speakerIndex.Annotate("<b>护士：</b>进来。", new[] { "npc" }, "ch", "玩家", "旁白", "：").Text ==
                "<b>护士：</b>进来。", "an explicitly named role has priority over inferred merchant metadata");
            Check(speakerIndex.Annotate("这里很安静。\n钥匙在桌上。", new[] { "intro" }, "ch", "玩家", "旁白", "：").Text ==
                "<b>旁白：</b>这里很安静。\n钥匙在桌上。", "unlabelled native narration receives one header for the whole cue");

            string TestLabelColor(NativeSpeakerGroup group) => group switch
            {
                NativeSpeakerGroup.Narrator => "010203FF",
                NativeSpeakerGroup.Story => "111213FF",
                NativeSpeakerGroup.Merchant => "212223FF",
                NativeSpeakerGroup.Player => "313233FF",
                NativeSpeakerGroup.Laboratory => "414243FF",
                _ => throw new InvalidOperationException()
            };
            var paired = speakerIndex.Annotate("进来。\n好的。", new[] { "npc", "player" }, "ch", "玩家", "旁白", "：");
            Check(NativeNarrationText.Format(paired, true, TestLabelColor, "999999FF") ==
                "<color=#999999FF><color=#212223FF>新商人：</color>进来。\n<color=#313233FF>玩家：</color>好的。</color>",
                "combined speaker labels use distinct groups and one body color");
            Check(NativeNarrationText.Format(paired, false, TestLabelColor, "999999FF") ==
                "<color=#999999FF>进来。\n好的。</color>", "hiding role tags leaves only the shared body color");
            var tagged = speakerIndex.Annotate("<b>应答机：</b>请留言。\n<b>广播系统：</b>请等待。", new[] { "tape", "lab" },
                "ch", "玩家", "旁白", "：");
            var taggedColors = NativeNarrationText.Format(tagged, true, TestLabelColor, "999999FF");
            Check(taggedColors.Contains("#111213FF>应答机：</color>") && taggedColors.Contains("#414243FF>广播系统：</color>"),
                "story and laboratory tags stay distinct in a shared frame");
            var narrated = NativeNarrationText.Describe("这里很安静。", "旁白", "：", NativeSpeakerGroup.Narrator);
            Check(NativeNarrationText.Format(narrated, true, TestLabelColor, "999999FF").Contains("#010203FF>旁白：</color>"),
                "narration uses the dedicated narrator label color");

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

            string voicesDir = Path.Combine(temp, "ch", "voices");
            Directory.CreateDirectory(voicesDir);
            File.WriteAllText(Path.Combine(temp, "ch", "Default_Voice.jsonc"), "{\"OnFight\":{\"General\":[\"fallback\"]}}");
            PhraseSubtitle.InvalidateCache();
            for (int i = 0; i < 3; i++)
                Check(PhraseSubtitle.GetSubtitleForChannel("Subtitle", "missing", "OnFight", "1") == "fallback", "missing voice uses fallback");
            Check(PhraseFilterManager.VoiceResolutions == 1, "missing voice resolved only once across calls");
            File.WriteAllText(Path.Combine(voicesDir, "missing.jsonc"), "{\"OnFight\":{\"1\":[\"restored\"]}}");
            Check(PhraseSubtitle.GetSubtitleForChannel("Danmaku", "missing", "OnFight", "1") == "fallback", "negative cache shared across channels");
            PhraseSubtitle.InvalidateCache();
            Check(PhraseSubtitle.GetSubtitleForChannel("World3D", "missing", "OnFight", "1") == "restored", "reload discovers newly added voice");
            File.WriteAllText(Path.Combine(voicesDir, "broken.jsonc"), "{");
            PhraseSubtitle.GetSubtitleForChannel("Subtitle", "broken", "OnFight", "1");
            File.WriteAllText(Path.Combine(voicesDir, "broken.jsonc"), "{\"OnFight\":{\"1\":[\"repaired\"]}}");
            Check(PhraseSubtitle.GetSubtitleForChannel("Subtitle", "broken", "OnFight", "1") == "fallback", "invalid file cached until reload");
            PhraseSubtitle.InvalidateCache();
            Check(PhraseSubtitle.GetSubtitleForChannel("Subtitle", "broken", "OnFight", "1") == "repaired", "reload recovers repaired file");

            File.WriteAllText(Path.Combine(voicesDir, "warm.jsonc"), "{'OnFight':{'1':['before']}}");
            File.WriteAllText(Path.Combine(voicesDir, "invalid.jsonc"), "{");
            PhraseSubtitle.InvalidateCache();
            PhraseSubtitle.WarmCurrentLocaleAsync().GetAwaiter().GetResult();
            Check(PhraseSubtitle.FrequentGlyphs.Contains("b"), "background preload publishes ranked glyphs");
            var ranked = PhraseSubtitle.RankGlyphs(new[] { PhraseSubtitle.ParseVoiceTable(
                JObject.Parse("{'Event':{'1':'<b>你你 好😀</b>','2':'好啊','General':'qqqq'}}")) });
            Check(ranked == "你好啊", "rank ties deterministically and skip markup, non-BMP, spaces and duplicate General");
            var many = new string(Enumerable.Range(0x4e00, 500).Select(v => (char)v).ToArray());
            Check(PhraseSubtitle.RankGlyphs(new[] { PhraseSubtitle.ParseVoiceTable(
                JObject.Parse("{'Event':{'General':'" + many + "'}}")) }).Length == 320, "glyph ranking is bounded");
            int resolutions = PhraseFilterManager.VoiceResolutions;
            File.WriteAllText(Path.Combine(voicesDir, "warm.jsonc"), "{'OnFight':{'1':['after']}}");
            Check(PhraseSubtitle.GetEventSubtitles("WARM", "OnFight", "1", true, true, true) ==
                ("before", "before", "before") && PhraseFilterManager.VoiceResolutions == resolutions,
                "preloaded voices serve all channels without resolving files on playback");
            File.WriteAllText(Path.Combine(voicesDir, "invalid.jsonc"), "{'OnFight':{'1':['fixed']}}");
            Check(PhraseSubtitle.GetSubtitleForChannel("Subtitle", "invalid", "OnFight", "1") == "fixed",
                "failed prefetch leaves on-demand loading intact");
            var oldWarmup = PhraseSubtitle.WarmCurrentLocaleAsync();
            PhraseSubtitle.InvalidateCache();
            oldWarmup.GetAwaiter().GetResult();
            Check(PhraseSubtitle.FrequentGlyphs == null, "old locale worker cannot publish stale glyphs");
            Check(PhraseSubtitle.GetSubtitleForChannel("Subtitle", "warm", "OnFight", "1") == "after",
                "cache reload discards preloaded voices");

            File.WriteAllText(Path.Combine(voicesDir, "missing.jsonc"),
                "{\"OnFight\":{\"1\":[\"原文\"],\"General\":[\"后撤！\",\"散开！\",\"找掩护！\"]}}");
            PhraseSubtitle.InvalidateCache();
            UnityEngine.Random.Calls = 0;
            var eventLines = PhraseSubtitle.GetEventSubtitles("missing", "OnFight", "2", true, true, true);
            Check(eventLines.Subtitle == "后撤！" && eventLines.Subtitle == eventLines.Danmaku &&
                eventLines.Subtitle == eventLines.World3D && UnityEngine.Random.Calls == 1, "one random General choice for all channels");
            PhraseFilterManager.Filter = (channel, voice) => channel == "Danmaku" ? (false, true) : (true, true);
            var exactAndGeneral = PhraseSubtitle.ResolveEvent("missing", "OnFight", "1", true, true, true, null,
                out _, out var sources);
            int additionalLookups = 0;
            PhraseFilterManager.Filter = (channel, voice) =>
            {
                additionalLookups++;
                return channel == "Danmaku" ? (false, true) : (true, true);
            };
            Check(PhraseSubtitle.DescribeSource(sources.Best, "missing", "OnFight", "1", null)
                    == "VOICE: missing.jsonc / OnFight / #1" &&
                PhraseSubtitle.DescribeRejectedSource(sources.Danmaku) == "FILTER: shared dialogue source" &&
                additionalLookups == 0 && UnityEngine.Random.Calls == 1,
                "diagnostics reuse the chosen source without rule lookup or another random draw");
            Check(PhraseSubtitle.DescribeRejectedSource(PhraseSubtitle.LineSource.Filtered) == "FILTER: PhraseFilter" &&
                PhraseSubtitle.DescribeRejectedSource(PhraseSubtitle.LineSource.DefaultFiltered) == "FILTER: Default_Voice disabled",
                "filter reasons survive source reuse");
            Check(exactAndGeneral.Subtitle == "原文" && exactAndGeneral.World3D == "原文" && exactAndGeneral.Danmaku == null,
                "a channel cannot substitute a different source for the same voice event");
            var onlyGeneral = PhraseSubtitle.GetEventSubtitles("missing", "OnFight", "1", false, true, false);
            Check(onlyGeneral.Subtitle == null && onlyGeneral.Danmaku == "散开！" && onlyGeneral.World3D == null,
                "disabled channels do not choose the shared voice source");
            PhraseFilterManager.Filter = null;

            PhraseSubtitle.ResolveEvent("missing", "OnFight", "1", true, false, false, null, out var exactRecent);
            PhraseSubtitle.Remember(exactRecent);
            PhraseSubtitle.Remember(exactRecent);
            Check(PhraseSubtitle.RecentLines().Length == 1 && exactRecent.Id == "1" && exactRecent.Text == "原文",
                "recent lines deduplicate an accepted exact recording");
            PhraseSubtitle.ResolveEvent("missing", "OnFight", "7", true, false, false, null, out var sharedRecent);
            Check(sharedRecent.Id == "General" && sharedRecent.Voice == "missing", "history edits the resolved general entry");
            PhraseSubtitle.ResolveEvent("no_such_voice", "OnFight", "1", true, false, false, null, out var fallbackRecent);
            Check(fallbackRecent.Voice == "Default_Voice" && fallbackRecent.Speaker == "no_such_voice",
                "fallback history distinguishes speaker from editable source");
            SubtitleEffectPlan PlanFor(PhraseSubtitle.RecentLine line, string clip) =>
                SubtitleEffectRules.Build(null, line.Text, voice: line.Speaker, trigger: line.Trigger, netId: clip,
                    sourceVoice: line.Voice, sourceId: line.Id);
            Check(SubtitleEffectRules.SaveEditable("missing", "OnFight", "General", "ch",
                    new DialogueEffect(DialogueEffectKind.Blur)) &&
                PlanFor(sharedRecent, "7")?.Glyphs.All(g => g == DialogueEffectKind.Blur) == true &&
                PlanFor(exactRecent, "1") == null && PlanFor(fallbackRecent, "1") == null,
                "shared editor effects follow the resolved source and leave other lines untouched");
            Check(SubtitleEffectRules.SaveEditable(fallbackRecent.Voice, fallbackRecent.Trigger, fallbackRecent.Id, "ch",
                    new DialogueEffect(DialogueEffectKind.Garble)) &&
                PlanFor(fallbackRecent, "1")?.Glyphs[0] == DialogueEffectKind.Garble && PlanFor(exactRecent, "1") == null,
                "default voice effects apply to speakers using that fallback");
            Check(SubtitleEffectRules.SaveEditable("missing", "OnFight", "1", "ch",
                    new DialogueEffect(DialogueEffectKind.Shake, "文", 1)) &&
                SubtitleEffectRules.GetEditable("missing", "OnFight", "1", "ch")?.Occurrence == 1 &&
                PlanFor(exactRecent, "1")?.Glyphs[1] == DialogueEffectKind.Shake &&
                SubtitleEffectRules.EditedKeys("ch").Count == 3 && SubtitleEffectRules.EditedKeys("en").Count == 0,
                "recording effects preserve their match and appear only in the edited language");
            Settings.SubtitleEffectsEnabled.Value = false;
            Check(PlanFor(sharedRecent, "7") == null, "global effects switch still suppresses editor rules");
            Settings.SubtitleEffectsEnabled.Value = true;
            Check(SubtitleEffectRules.SaveEditable("missing", "OnFight", "General", "ch", null) &&
                PlanFor(sharedRecent, "7") == null && PlanFor(exactRecent, "1") != null,
                "removing a shared effect does not remove recording rules");
            var studio = new[] {
                new DialogueEffect(DialogueEffectKind.Shake, "文") { Continuous = true, Rate = 22, Amount = 5 },
                new DialogueEffect(DialogueEffectKind.Garble) { Continuous = true, Rate = 28, Amount = 100 },
                new DialogueEffect(DialogueEffectKind.Blur, "文") { Amount = 4 },
                new DialogueEffect(DialogueEffectKind.Style, "原") { Bold = true, Italic = true, Tint = 2 }
            };
            Check(SubtitleEffectRules.SaveLayers("missing", "OnFight", "1", "ch", studio) &&
                SubtitleEffectRules.GetLayers("missing", "OnFight", "1", "ch").Select((r, i) => r.SameAs(studio[i])).Count(x => x) == 4,
                "studio saves independent targets, motion, rate and text styles together");
            var stacked = PlanFor(exactRecent, "1");
            Check(stacked.Overlap && stacked.Shake.Continuous && stacked.Noise.Rate == 28 && stacked.Blur.Amount == 4,
                "studio renderer receives the overlapping motion and blur settings");
            Check(!stacked.NeedsLayer(DialogueEffectKind.Garble) && !stacked.NeedsLayer(DialogueEffectKind.Blur, moving: true)
                && stacked.NeedsLayer(DialogueEffectKind.Blur),
                "studio avoids a redundant garble layer and a second blur stack when all blurred glyphs move");
            string styled = SubtitleEffectText.Decorate("原文", stacked, -1, 3);
            Check(styled == "<b><i><color=#F38778>原</color></i></b>文" && SubtitleEffectText.VisibleText(styled) == "原文",
                "styling is confined to the target and preserves the original text");
            var frames = Enumerable.Range(0, 25).Select(frame =>
                SubtitleEffectText.VisibleText(SubtitleEffectText.Decorate("原文", stacked, frame, 23))).ToArray();
            Check(frames.Distinct().Count() >= 8 && frames.All(f => f.Length == 2),
                "glitch frames vary at runtime while preserving character count");
            Check(SubtitleEffectText.Paint(styled, stacked, SubtitleEffectPlan.MovingBlur, true, false, 0).EndsWith("文") &&
                SubtitleEffectText.Paint(styled, stacked, DialogueEffectKind.Blur, false, false, 0).EndsWith("文"),
                "overlapping blur follows motion and stays visible after a short shake");
            var motion = new[] {
                new DialogueEffect(DialogueEffectKind.Wave, "文") { Amount = 5, Rate = 10 },
                new DialogueEffect(DialogueEffectKind.Jitter, "文") { Amount = 2, Rate = 16 },
                new DialogueEffect(DialogueEffectKind.Pulse, "文") { Amount = 25, Rate = 10 },
                new DialogueEffect(DialogueEffectKind.Breathe, "文") { Amount = 65, Rate = 10 }
            };
            var fullSet = studio.Concat(motion).ToArray();
            Check(SubtitleEffectRules.SaveLayers("missing", "OnFight", "1", "ch", fullSet) &&
                SubtitleEffectRules.GetLayers("missing", "OnFight", "1", "ch")
                    .Select((rule, i) => rule.SameAs(fullSet[i])).Count(ok => ok) == SubtitleEffectPlan.LayerCount,
                "all eight layers and independent targets round-trip through editor JSON");
            var motionPlan = PlanFor(exactRecent, "1");
            motionPlan.Animate(0, .5f, out var untouchedX, out var untouchedY, out var originalScale, out var originalAlpha);
            Check(motionPlan.HasVertexEffects && untouchedX == 0 && untouchedY == 0 && originalScale == 1 && originalAlpha == 1,
                "non-target characters keep their position, size and transparency");
            motionPlan.Animate(1, .5f, out var jitterX, out var waveY, out var enlarged, out var faded);
            Check(Math.Abs(enlarged - 1.25f) < .001f && Math.Abs(faded - .35f) < .001f && Math.Abs(jitterX) <= 2 &&
                Math.Abs(waveY) <= 7 && Math.Abs(waveY) > 1,
                "wave, jitter, pulse and fading combine at the selected frequency without exceeding their bounds");
            motionPlan.Animate(1, 1f, out float nextX, out _, out float resetScale, out float resetAlpha);
            Check(nextX != jitterX && Math.Abs(resetScale - 1) < .001f && Math.Abs(resetAlpha - 1) < .001f,
                "jitter moves independently while a full cycle restores size and opacity");
            var solo = new SubtitleEffectPlan(0, new DialogueEffectKind[2]);
            Check(solo.Add("原文", SubtitleEffectText.VisibleGlyphs("原文"), motion[0]) &&
                SubtitleEffectText.Paint("原文", solo, 0, false, false, 3) == "原文" &&
                SubtitleEffectText.HighlightTargets("原文", solo).EndsWith("<color=#E7C47D>文</color>"),
                "vertex-only effects remain visible alongside split layers and retain the preview selection");
            Check(SubtitleEffectRules.SaveLayers("missing", "OnFight", "1", "ch", Array.Empty<DialogueEffect>()) &&
                PlanFor(exactRecent, "1") == null && PlanFor(fallbackRecent, "1") != null,
                "clearing a stack preserves unrelated editor rules");
            PhraseSubtitle.ResolveEvent("missing", "OnFight", "1", false, false, false, null, out var hiddenRecent);
            PhraseSubtitle.Remember(hiddenRecent);
            Check(PhraseSubtitle.RecentLines().Length == 1, "filtered events do not enter history");
            string characterDir = Path.Combine(temp, "ch", "characters", "drmei.blackgoons");
            Directory.CreateDirectory(characterDir);
            string exampleDir = Path.Combine(root, "examples", "BlackGoons-CharacterDialogue", "BepInEx", "plugins",
                "subtitle", "locales", "ch", "characters", "drmei.blackgoons");
            foreach (var file in Directory.GetFiles(exampleDir, "*.jsonc"))
                File.Copy(file, Path.Combine(characterDir, Path.GetFileName(file)));
            File.WriteAllText(Path.Combine(characterDir, "bound.jsonc"),
                "{\"modId\":\"drmei.blackgoons\",\"characterId\":\"bound\",\"voices\":{\"BossKnight\":{\"OnFight\":{\"0\":\"<bound>\"}}}}");
            File.WriteAllText(Path.Combine(characterDir, "iron-hound.jsonc"),
                "{\"modId\":\"drmei.blackgoons\",\"characterId\":\"iron-hound\",\"match\":{\"role\":\"bossKnight\",\"nickname\":\"author.IronHound\"},\"voices\":{}}");
            PhraseSubtitle.InvalidateCache();
            var blackKnight = CharacterDialogue.Resolve("custom-ai", "bgWildKnight", 13947, "Black-Knight Kiana");
            var stockKnight = CharacterDialogue.Resolve("stock-ai", "bossKnight", 26, "Knight");
            var knightLines = PhraseSubtitle.GetEventSubtitles("BossKnight", "OnFight", "0", true, true, true, blackKnight);
            Check(blackKnight != null && stockKnight == null && knightLines.Subtitle == "黑色小队，堵住出口！" &&
                  knightLines.Subtitle == knightLines.Danmaku && knightLines.Subtitle == knightLines.World3D &&
                  PhraseSubtitle.DescribeResolution("Subtitle", "BossKnight", "OnFight", "0", blackKnight)
                      .StartsWith("CHARACTER: drmei.blackgoons/black-knight"), "BlackGoons role matches across all channels without replacing Knight");
            Check(PhraseSubtitle.GetEventSubtitles("BossKnight", "OnFight", "1", true, false, false, blackKnight) ==
                  PhraseSubtitle.GetEventSubtitles("BossKnight", "OnFight", "1", true, false, false), "missing character line uses stock fallback");
            Check(CharacterDialogue.Resolve("server-ai", "bossKnight", 26, "Author.IronHound")?.Identity == "drmei.blackgoons/iron-hound" &&
                  CharacterDialogue.Resolve("other-ai", "exUsec", 24, "Author.IronHound") == null,
                  "server-only nickname matches only together with the declared role");
            var rogue = CharacterDialogue.Resolve("rogue", "bgWildRogueLead", 13950, "Black-Rogue Durandal");
            Check(rogue != null && new[] { "Usec_1", "Usec_2", "Usec_3" }.All(voice =>
                  PhraseSubtitle.GetEventSubtitles(voice, "OnFight", "0", true, false, false, rogue).Subtitle == "黑色游荡者，守住阵地！"),
                  "BlackGoons Rogue covers all three original voice banks");
            PhraseFilterManager.Filter = (channel, voice) => channel == "Danmaku" ? (false, true) : (true, true);
            Check(PhraseSubtitle.GetEventSubtitles("BossKnight", "OnFight", "0", true, true, true, blackKnight).Danmaku == null,
                "character exact captions respect channel filtering and shared selection");
            PhraseFilterManager.Filter = null;
            Check(CharacterDialogue.Bind("custom-ai", "drmei.blackgoons", "bound") &&
                  !CharacterDialogue.Bind("custom-ai", "drmei.blackgoons", "black-knight") &&
                  !CharacterDialogue.Bind("another", "../escape", "bound"), "explicit character binding rejects conflicts and unsafe IDs");
            PhraseSubtitle.InvalidateCache();
            var bound = CharacterDialogue.Resolve("custom-ai", "bgWildKnight", 13947, "Black-Knight Kiana");
            Check(PhraseSubtitle.GetEventSubtitles("BossKnight", "OnFight", "0", true, false, false, bound).Subtitle == "＜bound＞",
                "binding has priority over selector, survives reload and escapes rich text");
            I18n.Reload("en");
            Check(CharacterDialogue.Resolve("custom-ai", "bgWildKnight", 13947, null) == null,
                "missing character translation uses ordinary locale fallback");
            I18n.Reload("ch");
            Check(!CharacterDialogue.Unbind("custom-ai", "drmei.blackgoons", "black-knight") &&
                  CharacterDialogue.Unbind("custom-ai", "drmei.blackgoons", "bound"), "unregister requires the matching identity");
            File.WriteAllText(Path.Combine(characterDir, "ambiguous.jsonc"),
                "{\"modId\":\"drmei.blackgoons\",\"characterId\":\"ambiguous\",\"match\":{\"roleId\":13947},\"voices\":{}}");
            File.WriteAllText(Path.Combine(characterDir, "malformed.jsonc"), "{");
            PhraseSubtitle.InvalidateCache();
            Check(CharacterDialogue.Resolve("custom-ai", "bgWildKnight", 13947, null) == null &&
                  CharacterDialogue.Resolve("rogue", "bgWildRogueLead", 13950, null) != null,
                  "ambiguous rules fail closed and malformed files leave other rules available");
            CharacterDialogue.Bind("stock-ai", "drmei.blackgoons", "bound");
            CharacterDialogue.ClearBindings();
            Check(CharacterDialogue.Resolve("stock-ai", "bossKnight", 26, null) == null, "raid cleanup removes explicit bindings");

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
            PhraseSubtitle.InvalidateCache();
            PhraseSubtitle.WarmCustomDialogue("ch");
            SubtitleEffectRules.WarmSharedLines();
            PhraseSubtitle.ResolveEvent("missing", "OnFight", "42", true, true, true, null,
                out var warmed, out var editedSources);
            Check(warmed.Text == "新增台词" &&
                PhraseSubtitle.DescribeSource(editedSources.Best, "missing", "OnFight", "42", null).StartsWith("CUSTOM: ch"),
                "preloaded local edits retain priority and their diagnostic source");
            var randomEntry = PhraseSubtitle.GetEditorText("ch", "missing", "OnFight", "General");
            Check(randomEntry.Original.Count == 3 && randomEntry.Edited == "自定义通用",
                "an override preserves all three numbered original choices");
            int choicesBefore = UnityEngine.Random.Calls;
            Check(PhraseSubtitle.SaveEditorText("ch", "missing", "OnFight", "General", "第一行\n第二行") &&
                PhraseSubtitle.GetSubtitleForChannel("Subtitle", "missing", "OnFight", "43") == "第一行\n第二行" &&
                UnityEngine.Random.Calls == choicesBefore, "a multiline override stays one fixed caption");
            Check(PhraseSubtitle.SaveEditorText("ch", "missing", "OnFight", "General", null) &&
                randomEntry.Original.Contains(PhraseSubtitle.GetSubtitleForChannel("Subtitle", "missing", "OnFight", "43")) &&
                UnityEngine.Random.Calls == choicesBefore + 1, "restoring general lines resumes random selection");
            string englishDir = Path.Combine(temp, "en", "voices");
            Directory.CreateDirectory(englishDir);
            File.WriteAllText(Path.Combine(englishDir, "missing.jsonc"), "{\"OnFight\":{\"1\":[\"English original\"]}}");
            Check(PhraseSubtitle.GetEditorLanguages().Contains("en") &&
                PhraseSubtitle.GetEditorText("en", "missing", "OnFight", "1").Original[0] == "English original" &&
                PhraseSubtitle.GetEditorText("ch", "missing", "OnFight", "1").Original[0] == "原文",
                "editor discovers installed languages and reads each language's own original lines");
            Check(PhraseSubtitle.SaveEditorText("en", "missing", "OnFight", "1", "My edited subtitle") &&
                File.Exists(SubtitleUserFiles.DialoguePath("en")) &&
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
            string customPath = SubtitleUserFiles.DialoguePath("ch");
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
            File.WriteAllText(Path.Combine(temp, "ch", "LabBroadcast.jsonc"), mapping.ToString());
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

            manager.Subtitles.Clear();
            manager.Danmaku.Clear();
            I18n.Reload("ru");
            LabRadioPatch.ReloadLocaleResources();
            Broadcast("announcer_single");
            Check(manager.Subtitles.Count == 0 && manager.Danmaku.Count == 0,
                "missing broadcast mapping shows no text from another locale");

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
            var declarations = File.ReadAllText(Path.Combine(root, "Config", "Setting.cs"));
            var settingKeys = Regex.Matches(declarations, @"\b(?:Reg|Config\.Bind)\(\s*(?:\w+|""[^""]+"")\s*,\s*""([^""]+)""")
                .Select(match => match.Groups[1].Value).Distinct();
            var hudSource = File.ReadAllText(Path.Combine(root, "SettingsUI", "SettingsWindow.Hud.cs"));
            var hudKeys = Regex.Matches(hudSource, @"\bHudText\(""([^""]+)""").Select(match => "Hud." + match.Groups[1].Value).Distinct();
            foreach (var table in tables)
            {
                foreach (DistanceOriginMode mode in Enum.GetValues(typeof(DistanceOriginMode)))
                    Check(!string.IsNullOrWhiteSpace((string)table.Value["Common"]["Enum.DistanceOriginMode." + mode]),
                        table.Key + " distance origin localized: " + mode);
                foreach (string key in settingKeys)
                {
                    var setting = table.Value["Settings"][key];
                    if (string.IsNullOrWhiteSpace((string)setting?["Name"]) || string.IsNullOrWhiteSpace((string)setting?["Desc"]))
                        throw new Exception("Missing setting translation: " + table.Key + "/" + key);
                }
                foreach (string key in hudKeys)
                    if (string.IsNullOrWhiteSpace((string)table.Value["Common"][key]))
                        throw new Exception("Missing HUD translation: " + table.Key + "/" + key);
            }
            Check(true, "all declared settings and HUD controls have localized labels and help");

            PhraseFilterManager.Root = Path.Combine(root, "locales");
            foreach (var lang in new[] { "ch", "en", "ru" })
            {
                I18n.Reload(lang);
                Check(I18n.Text("Toast.PresetApplied", "MISSING") != "MISSING", lang + " toast localized");
                Check(DiagnosticText.Localize("QUEUED | VOICE: usec_1.jsonc") != "QUEUED | VOICE: usec_1.jsonc", lang + " diagnostic localized");
                Check(I18n.Format("Toast.PresetApplied", "Applied: {0}", "test").Contains("test"), lang + " translated format accepts arguments");
            }
            I18n.Reload(null);
            Check(I18n.CurrentLanguage == "en" && I18n.ScanLanguages().First() == "en" &&
                I18n.Text("WindowTitle", "MISSING") == "Volcano Subtitle - Settings",
                "fresh language selection defaults to the English settings UI");

            foreach (var (lang, cough) in new[] { ("ru", "(кашель)"), ("en", "(coughing)"), ("ch", "（咳嗽声）"), ("ru", "(кашель)") })
            {
                I18n.Reload(lang);
                PhraseSubtitle.InvalidateCache();
                foreach (string trigger in new[] { "OnCough", "OnTearGasCough" })
                {
                    var lines = PhraseSubtitle.GetEventSubtitles("unknown", trigger, "0", true, true, true);
                    Check(lines == (cough, cough, cough) &&
                        PhraseSubtitle.DescribeResolution("Subtitle", "unknown", trigger, "0")
                            .StartsWith("DEFAULT GENERAL: " + lang + "/Default_Voice.jsonc"),
                        lang + " " + trigger + " uses its own fallback across all three channels");
                }
            }

            foreach (var lang in new[] { "ru", "ch" })
                File.Copy(Path.Combine(root, "locales", lang, "UI.jsonc"), Path.Combine(temp, lang, "UI.jsonc"));
            PhraseFilterManager.Root = temp;
            File.WriteAllText(Path.Combine(temp, "en", "Default_Voice.jsonc"),
                "{\"EnglishOnly\":{\"0\":\"English exact\",\"General\":\"English fallback\"}}");
            foreach (var lang in new[] { "ru", "ch" })
            {
                I18n.Reload(lang);
                PhraseSubtitle.InvalidateCache();
                Check(PhraseSubtitle.GetSubtitleForChannel("Subtitle", "unknown", "EnglishOnly", "0") ==
                    (string)tables[lang]["Common"]["Phrase.MissingText"] &&
                    PhraseSubtitle.DescribeResolution("Subtitle", "unknown", "EnglishOnly", "0") == "MISSING: current locale",
                    lang + " missing event uses the localized placeholder even when the English table has a line");
            }

            var oldConfig = Path.Combine(temp, "config");
            Directory.CreateDirectory(oldConfig);
            BepInEx.Paths.ConfigPath = oldConfig;
            File.WriteAllText(Path.Combine(oldConfig, "Volcano.Subtitle.cfg"), "previous settings");
            var newConfig = Path.Combine(oldConfig, "com.volcano.subtitle.cfg");
            File.WriteAllText(Path.Combine(oldConfig, "Volcano.Subtitle.Dialogue.ru.json"), "{}");
            File.WriteAllText(Path.Combine(oldConfig, SubtitleUserFiles.EffectsName), "[]");
            File.WriteAllText(Path.Combine(oldConfig, "Volcano.Subtitle.Layout.json"), "older layout");
            var installedLayouts = Path.Combine(SubtitleUserFiles.DirectoryPath, "layouts");
            Directory.CreateDirectory(installedLayouts);
            var installedLayout = Path.Combine(installedLayouts, "Volcano.Subtitle.Layout.json");
            File.WriteAllText(installedLayout, "current layout");
            var oldLayouts = Path.Combine(oldConfig, "Volcano.Subtitle.Layouts");
            Directory.CreateDirectory(oldLayouts);
            File.WriteAllText(Path.Combine(oldLayouts, "Shared.json"), "layout template");
            string previous = Path.Combine(temp, "subtitle");
            Directory.CreateDirectory(previous);
            File.WriteAllText(Path.Combine(previous, "Volcano.Subtitle.Dialogue.ru.json"), "previous dialogue");
            File.WriteAllText(Path.Combine(previous, "unrelated.json"), "leave me alone");
            File.WriteAllText(Path.Combine(previous, SubtitleUserFiles.EditorEffectsName), "previous effects");
            string oldArchive = Path.Combine(previous, "legacy-config");
            Directory.CreateDirectory(oldArchive);
            File.WriteAllText(Path.Combine(oldArchive, "Volcano.Subtitle.Layout.json"), "archived layout");
            Check(SubtitleUserFiles.Migrate(newConfig) && File.ReadAllText(newConfig) == "previous settings" &&
                File.Exists(SubtitleUserFiles.DialoguePath("ru")) &&
                File.Exists(Path.Combine(SubtitleUserFiles.EffectsDirectory, SubtitleUserFiles.EffectsName)) &&
                File.ReadAllText(Path.Combine(oldLayouts, "Shared.json")) == "layout template",
                "GUID migration copies old settings and moves subtitle JSON to the new data directory");
            var user = Path.Combine(temp, "plugins", "subtitle", "user");
            Check(File.ReadAllText(Path.Combine(user, "dialogue", "Volcano.Subtitle.Dialogue.ru.json")) == "previous dialogue" &&
                File.ReadAllText(Path.Combine(user, "archive", "config", "dialogue", "Volcano.Subtitle.Dialogue.ru.json")) == "{}" &&
                File.ReadAllText(Path.Combine(user, "archive", "subtitle", "effects", SubtitleUserFiles.EditorEffectsName)) == "previous effects" &&
                File.ReadAllText(Path.Combine(oldArchive, "Volcano.Subtitle.Layout.json")) == "archived layout" &&
                File.ReadAllText(installedLayout) == "current layout" &&
                File.Exists(Path.Combine(previous, "unrelated.json")) && File.Exists(Path.Combine(oldConfig, "Volcano.Subtitle.cfg")),
                "migration groups known data by purpose, preserves collisions, and leaves unrelated files and CFGs intact");
            File.WriteAllText(newConfig, "new settings");
            Check(!SubtitleUserFiles.Migrate(newConfig) && File.ReadAllText(newConfig) == "new settings" &&
                File.ReadAllText(installedLayout) == "current layout" &&
                File.ReadAllText(Path.Combine(oldConfig, "Volcano.Subtitle.Layout.json")) == "older layout",
                "repeated migration preserves new settings and leaves retired layouts in place");
            BepInEx.Paths.ConfigPath = temp;

            Directory.CreateDirectory(Path.Combine(temp, "bad"));
            File.WriteAllText(Path.Combine(temp, "bad", "UI.jsonc"), "{\"Common\":{\"broken\":\"bad {\"}}");
            PhraseFilterManager.Root = temp;
            I18n.Reload("bad");
            Check(I18n.Format("broken", "Fallback {0}", "ok") == "Fallback ok", "malformed translation format falls back safely");
            CheckPresetSharing(temp);
            CheckCustomEffects(temp);
            Console.WriteLine("All " + checks + " regression checks passed; UI keys and format placeholders verified.");
        }
        finally { Directory.Delete(temp, true); }
    }
}
