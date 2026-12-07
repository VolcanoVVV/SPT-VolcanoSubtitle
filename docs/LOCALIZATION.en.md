# Maintain UI localization

[简体中文](LOCALIZATION.md) · **English**

Each `locales/<lang>/UI.jsonc` contains `Common`, `Categories`, and `Settings`. Chinese, English, and Russian use the same keys. Copy one directory when adding a language.

- Translate values. Preserve identifiers, config keys, enum names, voice keys, triggers, NetIds, and custom file names.
- Preserve placeholder sets such as `{0}` and `{1}`. Change their order in the sentence when necessary.
- Keep `Enum.*` and `Preset.*` display translations independent of stored values and filenames.
- Use JSON escapes for quotes, backslashes, and newlines. JSONC supports line and block comments.
- Use `I18n.Text` or `I18n.Format` for new interface strings. Run the [regression checks](../BUILDING.en.md#automated-regression) and reload localization resources in game.

Voice text and custom character dialogue have separate formats. See the [voice pack tutorial](VOICE_PACK_TUTORIAL.en.md) and [character pack guide](CHARACTER_DIALOGUE.en.md).
