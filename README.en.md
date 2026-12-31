# Volcano Subtitle

[简体中文](README.md) · **English**

<p align="center">
  <img src="docs/assets/volcano-subtitle-avatar.png" alt="Volcano, waveform, and two caption lines" width="192">
</p>

Read player speech, AI dialogue, and Lab announcements in SPT. The mod matches each voice clip to a local dialogue table. Character lines can appear as screen subtitles, scrolling comments, or overhead 3D bubbles. The UI supports Chinese, English, and Russian. Dialogue coverage varies by language and voice bank.

## [2.4.4 · SPT 4.1.x only](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/tag/2.4.4-spt-4.1.x)

[Download the core 2.4.4](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/download/2.4.4-spt-4.1.x/VolcanoSubtitle-2.4.4-SPT-4.1.x.zip) · [Download the optional Fika add-on 1.0.0](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/download/2.4.4-spt-4.1.x/VolcanoSubtitle-Fika-Addons-1.0.0-SPT-4.1.x.zip) · [SPT 5.0 downloads](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/tag/2.4.4)

This update is for **SPT 4.1.x only** (EFT 0.16.9.40743, Mono). The local reference build is SPT 4.1.7. A fresh installation starts in English. Press F9 to switch languages.

**Solo players only need the core.** Players on Fika 2.4.x can also install [Volcano's subtitle fika addons 1.0.0](docs/FIKA.md) to distinguish boss guards from player Scavs and follow the spectator camera. Use the 4.1 builds of both packages. The 5.0 DLLs are incompatible.

Chinese, English and Russian captions were checked against 16,107 recording IDs per language. New lines still need a human review against the audio. With Russian selected, each channel has a separate Cyrillic font option. Leaving it blank keeps the Western font.

## Install and start

1. Close the game and download the package for your SPT build. Versions 3.11, 4.0, and 4.1 have separate Mono packages. For SPT 5.0, use the IL2CPP package for the stable release. Keep `Subtitle.dll` and `Volcano.Subtitle.Json.dll` together in the `subtitle` directory. [Downloads and tested versions](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases)
2. Merge the package's `BepInEx` folder into the game root. Check for `BepInEx/plugins/subtitle/Subtitle.dll`. Before updating, back up edited lines, presets, filters, `BepInEx/config/com.volcano.subtitle.cfg`, and `BepInEx/plugins/subtitle/user/`.
3. Start the game and press **F9** and use **Language** at the bottom right. A fresh configuration uses the Tarkov Tactical preset with subtitles, 3D bubbles, and dynamic hearing enabled. You can turn on scrolling comments separately.

When upgrading from 5.0 BE, leave the old package’s `BepInEx/plugins/Newtonsoft.Json.dll` behind. If already installed, confirm it came from the old subtitle package and no other mod needs it before moving it outside the game folder as a backup. Keep the game-generated files in `BepInEx/interop`.

If a settings or debug panel blocks your view, press **Ctrl + Shift + F9** to hide the mod’s panels and release input. This fixed shortcut works with debug tools off. See [UI recovery and diagnostics](docs/DIAGNOSTICS.en.md).

Personal data lives in BepInEx/plugins/subtitle/user/. The dialogue and effects folders store custom lines and effect rules. On first launch, known files are migrated from BepInEx/subtitle/ and then from config. Existing files take priority. Conflicting copies go to user/archive/. The main CFG stays in BepInEx/config/.

FontReplace provides optional fonts. Back up your user folder, presets and modified resources before removing BepInEx/plugins/subtitle/. See the [change log](CHANGELOG.md) for release history.

## Common tasks

| Task | Where to go |
| --- | --- |
| Style captions or reduce them in combat | Open F9 → General → Quick setup for size, position and channels. The scene updates live. Apply saves the current settings. General includes hearing, combat visibility, languages and streamer mode. Display contains channel styles and role colors. A secondary line requires original text for that clip. |
| Use a free camera | Open F9 → General → Hearing & range → Measure distance from. If Automatic misses your free camera, choose Current camera. Camera mode uses each channel’s fixed range and pauses dynamic hearing. Leave Hide with raid HUD off to keep captions visible when the HUD is hidden. |
| Preview dialogue effects | Open F9 → Effects → Effect preview to compare all three channels. Dialogue Manager rules follow the chosen line in subtitles, scrolling comments and 3D bubbles. Player status effects apply to subtitles only. |
| Edit a line | Open F9 → Dialogue Manager. Search All lines across voices or choose Recent lines from this session. Restore personal overrides in My changes. |
| Investigate stutter when captions appear | Enable **Developer mode** in **F9 → System → Interface & controls**, then open **Testing / Debug → Performance diagnostics** to record and export a JSON report. [Performance guide](docs/DIAGNOSTICS.en.md#performance-diagnostics) |
| Audition, export, or troubleshoot | Enable Developer Mode and developer tools under Test/Debug. Press **F8** in the hideout or a raid. Use **Play as Bot** in a raid and inspect the live event report in F9. [Diagnostics](docs/DIAGNOSTICS.en.md) |
| Share a preset | Use F9 → Presets to save or load text styles, dialogue and effects, or channel filters. [Folders and file formats](docs/PRESET_SHARING.md) |

## Make a pack or integration

- [Custom effect API and example](docs/CUSTOM_EFFECT_API.md)
- **Add captions to your mod.** Choose an integration and open its example, from independent voice banks and custom bosses to story cues, effects, and trader views. [Third-party interfaces and examples](docs/SUBTITLE_API.en.md)
- **Give an AI your recordings or actor data.** Pick the task, attach the inputs, and copy the brief. [AI guide](docs/AI_GUIDE.en.md)
- **Maintain the project.** [Build and test](BUILDING.en.md) · [Translate the UI](docs/LOCALIZATION.en.md) · [Change log](CHANGELOG.md) · [License](LICENSE.txt)
