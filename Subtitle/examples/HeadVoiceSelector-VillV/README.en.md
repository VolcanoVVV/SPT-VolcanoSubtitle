# Vill-V custom voice example

[简体中文](README.md) · **English**

This example adds test captions to an existing Vill-V voice installed with its dependencies on SPT 4.0 or 4.1. The WTT registration name is `维尔薇`, the selector's English label is `Vill-V`, and the bundle asset is `VillV`. Use the voice bank reported at playback as the subtitle filename.

1. Select the installed voice in HeadVoiceSelector. Merge [维尔薇.jsonc](locales/ch/voices/维尔薇.jsonc) into `BepInEx/plugins/subtitle/locales/ch/voices/`, preserving existing lines.
2. In F9 select Chinese, enable subtitles, and reload localization resources. Play **Roger** from the in-game voice menu.
3. Look for the matching test marker and check the voice key, trigger, and NetId in the live event report. Replace the markers with verified dialogue. Install the pack on each Fika client that should show it.

The [clip index](VillV-VoiceIndex.csv) lists 609 event/ID pairs across 76 events. Use the game's event names. For example, the bank's `Attention` group maps to `Look`, and `Roger / 0` identifies `VillV_roger_01`.

[Voice pack tutorial](../../../docs/VOICE_PACK_TUTORIAL.en.md) · [API overview](../../../docs/SUBTITLE_API.en.md)
