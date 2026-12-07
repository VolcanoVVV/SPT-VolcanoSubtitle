# Volcano Subtitle

[简体中文](README.md) · **English**

<p align="center">
  <img src="docs/assets/volcano-subtitle-avatar.png" alt="Volcano Subtitle avatar with a volcano, a waveform, and two caption lines" width="256">
</p>

Volcano Subtitle displays in-game voices as subtitles, scrolling comments, or overhead 3D bubbles. It also supports Lab announcements. It matches the voice bank, phrase trigger, and clip ID against local subtitle files.

The current source version is **2.2.1**. See the [change log](CHANGELOG.md) and [GitHub Releases](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases) for downloads and tested versions.

## Compatibility

| Item | Details |
| --- | --- |
| SPT | Mono packages for 3.11, 4.0, and 4.1, plus an experimental [5.0 BE IL2CPP build](IL2CPP/README.en.md). |
| Client and loader | Use the BepInEx and SPT dependencies that match the target build. The BE package also requires a compatible managed Newtonsoft.Json 13.x assembly. |
| Fonts | FontReplace is optional. The plugin can also use system and game fonts. |
| Fika | The plugin handles replicated voice playback. Verify host and peer behavior on the setup you intend to use. |
| Languages | The interface supports Simplified Chinese, English, and Russian. Dialogue coverage varies by voice bank and language. |

## Install or update

1. Close the game and download the package for your SPT version.
2. Merge its `BepInEx` folder into the game root. Check that `Subtitle.dll`, `locales/`, `presets/`, and `PhraseFilter.jsonc` are under `BepInEx/plugins/subtitle/`.
3. Start the client and look for Volcano-Subtitle in `BepInEx/LogOutput.log`.

Before updating, back up `BepInEx/config/Volcano.Subtitle.cfg` and any edited locale, preset, or filter files. Install one version of the DLL at a time. To uninstall, remove `BepInEx/plugins/subtitle`. You can keep your configuration for a later reinstall.

## Use in game

- **F9** opens the settings window. Configure subtitles, scrolling comments, and 3D bubbles separately. The window includes presets, filters, display controls, and a dialogue editor.
- The dialogue editor saves personal edits by language under `BepInEx/config/Volcano.Subtitle.Dialogue.<lang>.json`. The **Language** setting controls the locale used in combat.
- **Bilingual Subtitles (WIP)** looks up the original text by the voice that actually played. Coverage varies by voice bank. Merchant dialogue uses its own game data in 4.1 with VisitAPI and in 5.0 BE.
- Long one- and two-line captions scroll in time with the voice when a duration is available.
- **Hide when aiming/firing** has separate controls for each display channel.
- Enable developer tools and press **F8** in the hideout or a raid to browse, audition, and export voices. Use the in-raid **Play as Bot** control to verify a caption against an actual actor.
- To rearrange settings, enable **Developer Mode** in F9 and open **Edit Options Layout**. Saved layouts live under `BepInEx/config/`. Share exported templates from `Volcano.Subtitle.Layouts/`.

If a caption is missing, check the channel toggle, distance, phrase filters, and display capacity. After editing resources, use **Reload Localization Resources**. The [diagnostics guide](docs/DIAGNOSTICS.en.md) explains the event report and what to attach when reporting a problem.

## Developer documentation

| Topic | English | 简体中文 |
| --- | --- | --- |
| Third-party API, script cues, and effects | [API reference](docs/SUBTITLE_API.en.md) | [API 文档](docs/SUBTITLE_API.md) |
| Give a custom Boss its own lines while reusing voice audio | [Character dialogue packs](docs/CHARACTER_DIALOGUE.en.md) | [角色 JSONC 接入](docs/CHARACTER_DIALOGUE.md) |
| Hand character-dialogue authoring and deployment to an AI | [AI handoff guide](docs/ai-character-dialogue/GUIDE.en.md) | [AI 说明书](docs/ai-character-dialogue/GUIDE.md) |
| Export F8 audio and create a voice pack | [Voice pack tutorial](docs/VOICE_PACK_TUTORIAL.en.md) | [制作教程](docs/VOICE_PACK_TUTORIAL.md) |
| Use an AI to turn recordings into voice-keyed JSONC | [Reference](docs/ai-voice-jsonc/REFERENCE.en.md) · [Workflow](docs/ai-voice-jsonc/WORKFLOW.en.md) | [格式参考](docs/ai-voice-jsonc/REFERENCE.md) · [执行指南](docs/ai-voice-jsonc/WORKFLOW.md) |
| Build, IL2CPP, testing, and release | [Development and maintenance](docs/DEVELOPING.en.md) | [开发与维护](docs/DEVELOPING.md) |

See [LICENSE.txt](LICENSE.txt) for license terms.
