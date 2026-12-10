# Volcano Subtitle

[简体中文](README.md) · **English**

<p align="center">
  <img src="docs/assets/volcano-subtitle-avatar.png" alt="Volcano, waveform, and two caption lines" width="192">
</p>

Read player speech, AI dialogue, and Lab announcements in SPT. The mod matches each voice clip to a local dialogue table. Character lines can appear as screen subtitles, scrolling comments, or overhead 3D bubbles. The UI supports Chinese, English, and Russian. Dialogue coverage varies by language and voice bank.

Version **2.3.0** starts in English on a fresh installation. Change the language in F9.

## Install and start

1. Close the game and download the package for your SPT build. Versions 3.11, 4.0, and 4.1 have separate Mono packages. The experimental 5.0 BE IL2CPP package requires a loadable managed Newtonsoft.Json 13.x assembly. [Downloads and tested versions](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases)
2. Merge the package's `BepInEx` folder into the game root. Check for `BepInEx/plugins/subtitle/Subtitle.dll`. Before updating, back up edited lines, presets, filters, `BepInEx/config/com.volcano.subtitle.cfg`, and `BepInEx/subtitle/`.
3. Start the game and press **F9** to choose your language. A fresh configuration uses the Tarkov Tactical preset with subtitles, 3D bubbles, and dynamic hearing enabled. You can turn on scrolling comments separately.

FontReplace provides optional fonts. To uninstall, remove `BepInEx/plugins/subtitle/`. You can keep your personal configuration. See the [change log](CHANGELOG.md) for release history.

## Common tasks

| Task | Where to go |
| --- | --- |
| Style captions or reduce them in combat | Set fonts, colors, and position per channel in F9. Under General, configure hiding or fading when aiming/firing and Bilingual Subtitles. A secondary line requires original text for that clip. |
| Edit a line | In F9 → General, open the dialogue editor. Find the bank and event, then save a personal override for the selected editing language. |
| Rearrange settings | Enable Developer Mode under F9 → Interface, then open Edit Options Layout. Drag ≡ to reorder or group items, then save and apply. Exported templates live in `BepInEx/subtitle/Volcano.Subtitle.Layouts/`. |
| Audition, export, or troubleshoot | Enable Developer Mode and developer tools under Test/Debug. Press **F8** in the hideout or a raid. Use **Play as Bot** in a raid and inspect the live event report in F9. [Diagnostics](docs/DIAGNOSTICS.en.md) |

## Make a pack or integration

- **Add captions to your mod.** Choose an integration and open its example, from independent voice banks and custom bosses to story cues, effects, and trader views. [Third-party interfaces and examples](docs/SUBTITLE_API.en.md)
- **Give an AI your recordings or actor data.** Pick the task, attach the inputs, and copy the brief. [AI guide](docs/AI_GUIDE.en.md)
- **Maintain the project.** [Build and test](BUILDING.en.md) · [Translate the UI](docs/LOCALIZATION.en.md) · [Change log](CHANGELOG.md) · [License](LICENSE.txt)
