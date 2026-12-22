# Diagnostics and logging

[简体中文](DIAGNOSTICS.md) · **English**

## UI recovery

Press **Ctrl + Shift + F9** if a panel darkens the screen, input remains blocked after a window disappears, or subtitles stay dim. This shortcut works even if you change the settings hotkey or turn off developer mode. It hides this mod’s settings, batch filter, voice browser and diagnostics panels, releases input and restores the playback layers. Combat and HUD visibility rules still apply. The shortcut leaves the game and other mods’ overlays alone.

Note which panel was open and whether the shortcut helped. If the editor is intact, reopen settings to resume unsaved dialogue or batch edits. Recovery exits the temporary panoramic preview and does not write drafts to disk.

You can start a short capture after recovery and export it during the same game session. `uiAtExport` shows the current panels, playback layers, input status and latest 64 UI events. `lastRecovery` separately retains the state immediately before the latest recovery. Compare `requested` with `canvas` and `visibleRoot` to check whether a panel was supposed to be visible. `groupAlpha` and `imageAlpha` describe the panel group and its background image. The log contains no screenshots and resets on restart.

## Performance diagnostics

Enable **Developer mode** in **F9 → System → Interface & controls**. Go to **Testing / Debug → Performance diagnostics**, select **Start capture**, then close F9 and reproduce the problem. Return to the panel, stop recording and select **Export JSON**. Reports are saved under `BepInEx/plugins/subtitle/user/diagnostics/`. No other debug switch or logging option is required. Capture starts off on every launch. Disabling developer mode stops it. Starting a new capture clears the previous in-memory results and keeps exported files.

**Random effects** starts off. Enable dialogue effects in General, then switch on the test on the performance panel. It works without F8 or an active capture. Each new voice shares one draw across subtitles, danmaku and bubbles. Every six draws for plain lines cover shake, blur, wave, jitter, pulse and breathe in random order. Lines with authored effects keep them and gain one additional vertex animation. Distance, role and channel filters still apply. Dialogue files and presets stay unchanged.

Click again, disable developer mode or dialogue effects, or restart the game to turn the test off. Already accepted lines finish with their assigned effects. For cold comparisons, restart before each run, set the switch and start capture before entering a raid, then export each run separately. Find the first `accepted = 7` event in the `BattlePlaybackBound` segment and read its `frameTotal`. This is the same value as `Total`, retained even outside the peak lists. It includes other work in the frame. Check `frameVoiceEvents` for concurrent voices. The first three-channel acceptance is kept separately if the first accepted event used fewer channels.

- The table shows the mean, 95th percentile and peak in milliseconds over the last 600 frames. Voice processing uses the most recent 600 events.
- The measured total covers instrumented main-thread code. Voice, channel and effect timings overlap. Avoid adding them together. The game update interval also includes waits and other mods. GPU work and deferred Unity rendering or layout outside the probes are excluded from the subtitle total.
- The JSON keeps the eight highest subtitle totals and the eight longest game update intervals for the session. Match frame numbers to compare event counts, table misses, allocations and channel timings. Settings reflect the moment of export. Export before changing settings for a comparison.
- Cache hits cover table lookups. Missing files can cause misses without an actual read. Allocation figures cover managed allocations on the sampled thread, not resident memory. A dash indicates missing or unsupported data.
- Export is local and manual. Reports omit dialogue, player names and save data. When reporting a stutter, attach the JSON and mention whether anyone was speaking and whether tinnitus effects or a free camera were active.

### Investigating spikes when a line appears

Schema 5 adds font resolution and scan timings. Compare measurements for the same frame number. Nested timings overlap.

For periodic stutters, start a capture in a raid and repeat the same line at 15-second intervals. Check `calls.FontScan`. With a western font available, English or Russian text alone should normally produce zero scans. A missing Chinese font can trigger a scan on the first line that needs it. Changing languages, refreshing fonts or starting another raid allows a new search. Use the font selector’s refresh button after adding a font.

| Field | Meaning |
| --- | --- |
| `ResolveFont` | Channel font selection and fallback lookup, including any scans |
| `FontScan` | Searching loaded TMP assets for a Chinese fallback or indexing game fonts by name. See `calls.FontScan` for the scan count |
| `buildMvid` | Module identifier of the loaded DLL. Compare captures by build even when the displayed version is unchanged |
| `lifecycle.segments[].voiceSamplesMs` | In each segment the first 128 outer voice callbacks are eligible. Up to ten examples show where an event stopped. A missing part means the checkpoint was never reached |
| `lifecycle.segments[].firstDispatchesMs` | First attempt per channel in each segment. A single event can attempt multiple channels. Acceptance includes queueing and does not confirm a rendered frame. Deferred rendering and movement are outside this span |
| `firstDispatchesMs[].preparation` | Before this attempt, `menuMethods` reports background compilation of managed playback methods (`pending`, `running`, `ready`, `partial`, `skipped` or `unavailable`). `idleStep`/`idleSteps` tracks the view’s idle sequence including skipped steps. `rows`, `danmaku` and `bubbles` are pool sizes before acquisition. A missing manager gives `null`. Pool size alone cannot confirm reuse |
| `randomEffectTest` | `enabledAtStart`, `enabledAtEnd` and `changes` record the switch and changes during capture. Values freeze on stop. `subtitle`, `danmaku` and `bubble` count acceptances by test effect, including queueing. Occlusion, capacity and fallback fonts can affect what is drawn |
| `firstDispatchesMs[].randomEffect` | Selected test effect for this dispatch. A `null` value indicates no test layer, even if the line has authored effects |
| `preparation.gatePrepared`, `preparation.hearingPrepared` | Whether duplicate checks and role lookups were prepared and whether the local hearing query ran. The latter requires a ready listener and relevant settings. Playback reads current hearing again |
| `preparation.effectLayerChannels` | Add 1 for subtitle, 2 for danmaku and 4 for bubble. A value of 7 indicates all three base layers were prepared in this view. The idle sequence has 21 steps including skipped work and the last two spare objects |
| `preparation.listenerProbes` | Local status queries completed in this view before dispatch. Add 1 for tremor, 2 for stun and 4 for contusion and tinnitus. A value of 7 means all three queries ran. Zero can indicate disabled effects, an unavailable player or pending work. This field records no medical state |
| `preparation.overlayPrepared`, `preparation.effectLayerPrepared` | Whether the view read camera projection parameters and prepared the first base effect layer. World-space bubbles skip the overlay step. Disabled effects skip layer preparation |
| `AcceptedVoice` | Full callback time for the last 600 events accepted by at least one channel. Each callback counts once. Queued scrolling captions count as accepted. These events are included in `Voice` |
| `MenuDialogue` | Role mappings, filters, edits, shared lines, character packs, effect rules and existing streamer word lists prepared across menu frames. Excludes background compilation, background parsing and work before capture |
| `NativeCaptions` | Main-thread LateUpdate time for native subtitles and broadcast deduplication. Included in Total even on frames with regular voice events |
| `MenuGlyphs` | Font preparation outside raids and the hideout, including batch atlas updates |
| `menuGlyphsAddedAtStart`, `menuGlyphsAddedDuringCapture` | Glyphs added by menu preparation since launch before capture and during capture, respectively. Counts new entries across fonts |
| `Speaker` | Speaker, voice, role and name lookup |
| `RowAcquire`, `BubbleAcquire` | Fetching or creating a row or bubble during playback |
| `TextStyle`, `Layout`, `MeasureText` | Styling, layout and size queries. Layout includes size queries |
| `PrepareGlyphs`, `GlyphBatch` | Missing glyph checks including time spent in batch atlas updates. Single or unresolved glyphs may still load during measurement or rendering |
| `Hearing`, `ResolveText` | Dynamic hearing calculation and dialogue selection |
| `EffectPlan`, `VoiceHistory` | Matching dialogue effects and recording debug events |
| `Warmup` | Preparing initial objects, fonts, the base effect layer, listener queries, overlay projection and row layout on separate idle frames, followed by spare objects. Measuring rich text on a hidden row counts only toward warmup and leaves playback measurement and cache statistics unchanged. Slow frames and active playback defer preparation |
| `pool`, `calls` | Session object creation, reuse and timing counts. Warmup before capture is excluded |
| `measureHits`, `measureMisses` | Hits and misses for cacheable text sizes, including bilingual prefixes and the danmaku height sample. Auto-sized text and lines longer than 1,024 characters bypass this cache |
| `bypassedVoiceEvents` | Voice callbacks skipped while all channels were off |

With all channels off, automatic speaker resolution and background event recording stop unless the live voice log, event inspector or Bot audition needs the event. Performance recording can run independently. If the runtime counter misses a known allocation, `allocatedBytes` is `null` and the UI shows a dash.

### Playback after a pause and long sessions

- `playback.recent` keeps the latest 128 outer callbacks accepted by at least one channel. `gapMs` measures time between accepted callback starts in one segment. The first value after starting or rebinding a view is null. Rejections do not reset this timer. Queues, occlusion and opacity can affect when a line actually becomes visible.
- `playback.restarts` separately keeps the latest 32 callbacks after gaps of at least five seconds. `after5s` and `after10s` count qualifying callbacks during the whole capture. Keep recording through the pause. Compare `callbackMs` with `frameMs.Total` and `frameMs.FontScan`. Events in one frame share its totals. Omitted timing fields are zero.
- `resources` samples pool counts, active subtitle rows, queued comments, bubble speaker groups, managed heap size and generation-zero collection count about every 30 seconds while a battle view exists. It retains 128 samples. Heap and GC values cover the managed runtime, including the game and other mods. Compare values after collection under similar loads before attributing growth to subtitles.

## Event report

Enable developer tools or the live voice-event log to retain the latest 200 voice events in memory. Open the diagnostics panel from F9 to view or copy the report. The panel is available with detailed console logging turned off.

| Status | Meaning |
| --- | --- |
| `ACCEPTED` | A subtitle line or 3D bubble was created. A higher-priority line or scene cleanup may still remove it. |
| `QUEUED` | A scrolling caption is waiting for a lane. It may not have appeared on screen yet. |
| `FILTER` | A disabled channel, distance limit, phrase rule, infected-speaker setting or cooldown, or voice deduplication filtered the event. |
| `DROP` | The channel could not accept the event because of manager readiness, subtitle capacity or priority, the scrolling-caption layer, speaker availability, or a 3D anchor or count limit. |
| `ERROR` | The channel threw an exception while handling the event. Check the log. The remaining channels still try to handle it. |

The report shows the matched resource, the number of subtitle lines, queued scrolling captions and 3D speakers, and how many log messages were suppressed by rate limits. The log suppression count accumulates for the current game process and survives clearing the event list. Resource entries preserve the original voice key, trigger, NetId, and filename.

A third-party character override appears as `CHARACTER: modId/characterId / VoiceKey / Trigger / #NetId`, or ends in `General`. Use **Play through Bot** in a raid to test both the custom character and a stock character that uses the same voice bank. The regular F8 audition view plays clips by voice bank. [Character dialogue guide](CHARACTER_DIALOGUE.en.md)

The resource checker scans when you open its tab, select **Resource check** again, or change or reload the language. Voice events use the cached resources. A successful parse confirms that the files can be read. Check coverage and accuracy against the audio separately.

## Logging controls

- The live voice-event log, detailed scrolling-caption log, and broadcast debug log are off by default. Each has its own setting.
- With the live voice-event log enabled, event metadata logs at most about once every 0.2 seconds per category. Channel delivery summaries log at most once every 0.5 seconds, and distance-filter messages at most once every 2 seconds.
- Scrolling-caption details and deduplication both log at most about once per second per category. Broadcast details log at most about once every 0.5 seconds per category.
- Missing-line warnings appear at most once every 30 seconds. Common playback and font errors appear at most once every 10 seconds per category. Each category is rate-limited independently, and its first message is logged immediately.
- Voice export keeps an end-of-run summary in the console and rate-limits per-clip messages. `VoiceExportReport.txt` in the export folder lists each failure with its trigger, NetId, and reason. Unknown fields appear as `?`. If the report cannot be written, the full details go to the log.

Use the console log to investigate errors and the diagnostics panel to review recent event outcomes. Technical log prefixes, object names, and stack traces keep their original text. UI labels and report explanations follow the selected language.

The log is usually at `BepInEx/LogOutput.log` in your game folder. When reporting a problem, include your SPT, Volcano Subtitle, and Fika versions, whether you played solo or as host or peer, the steps to reproduce it, the selected language, the diagnostics report, and log lines around the relevant error. Review the report for player names and local paths before sharing.

## Play through Bot

Enable **Developer mode** in F9, then turn on **Enable developer tools** under **Testing / Debug**. In a raid, open **Voice browser and export** with F8 and select **Play through Bot** at the bottom. The left pane lists loaded, living bots with voice components. It shows each bot's name, role, and distance at the last refresh. Use **Refresh** to update the list.

Select a bot, expand a trigger on the right, and click a NetId. The game plays the clip from that bot's own voice bank through `PlayDirect`. **Replay last line** plays the same clip again on the same bot. The game applies its normal audio rules, and subtitles still use distance checks, channel filters, and deduplication. The bottom panel shows the result for each of the three channels and any shake, glitch, or blur rules applied to the on-screen subtitle. An accepted subtitle event can still come from a source you cannot hear from your current position.

The playback window opens on the left by default. Use the opacity buttons at the top, drag the title to move the window, or drag the lower-right corner to resize it. Bot playback and the regular audition view remember their positions and sizes separately for the current session. In click mode the mouse controls the panel, and gameplay input such as movement, looking, and firing is paused. Select **Observe raid** to resume normal controls while keeping your bot and line selected. Press the debug hotkey, F8 by default, to return to click mode.

With **Developer mode** enabled, **Testing / Debug** offers **Hold Alt to show the cursor**, which is off by default. It works in the voice browser, subtitle settings, phrase filter, and diagnostics window. Hold either Alt key to interact with the open window, then release it to return input to the game.
