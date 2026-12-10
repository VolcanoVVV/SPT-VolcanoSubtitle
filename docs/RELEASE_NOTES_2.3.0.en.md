# Volcano Subtitle 2.3.0

This release adds per-channel AI dialogue filters, improves font compatibility, and expands the English and Russian dialogue tables. The GitHub packages start in English on a fresh installation. Change the language in F9 to switch between the included Chinese, English, and Russian resources.

## Changes since 2.2.1

- **AI dialogue filters.** In F9, expand AI Dialogue Visibility under subtitles, scrolling comments, or 3D bubbles. Each channel has its own switches for Scavs, boss followers, bosses, Goons, Raiders, Rogues, cultists, infected, AI BEAR, and AI USEC. All start enabled.
- **Custom character dialogue.** Third-party mods can give an AI its own lines while reusing existing voice audio. Match a client-visible role and optional nickname in JSONC, or register the actor through the client API.
- **Fonts and presets.** The font picker reads from the subtitle folder, Volcano Font Replacer, and Hj’s Custom UI Fonts. The Tarkov Tactical preset is the default, with dynamic hearing, subtitles, and 3D bubbles enabled. Scrolling comments, bilingual captions, and distance labels start off.
- **Localization.** Updated Chinese, English, and Russian voice tables. Missing voice lines use the selected language’s fallback table. Experimental bilingual coverage still depends on exact original transcripts. F12 labels are Chinese when Chinese is selected. The plugin title is 火山家的实时字幕 in Chinese and Volcano-Subtitle in all other languages.
- **Voice export and documentation.** F8 export reports identify failures by trigger and NetId. The project overview, examples, and AI instructions are available in Chinese and English.

## Install or upgrade

Choose the ZIP for your SPT version, close the game, and merge its `BepInEx` directory into the game folder. Back up your subtitle configuration, presets, filters, and any edited voice tables before replacing the files.

The plugin GUID is now `com.volcano.subtitle`. Existing settings carry forward from `Volcano.Subtitle.cfg`. Personal dialogue, layouts, and effect rules move to `BepInEx/subtitle/`. A compatibility entry keeps the former GUID available for existing integrations.

| Package target | EFT build |
| --- | --- |
| SPT 3.11 | 35392 |
| SPT 4.0 | 40087 |
| SPT 4.1 | 40743 |
| SPT 5.0 BE, experimental | 48982 |

The 5.0 BE package requires a compatible managed Newtonsoft.Json 13.x assembly. All four targets were built and package contents checked. The automated suite passed 193 checks. Full raid and Fika playtesting is pending for this release.
