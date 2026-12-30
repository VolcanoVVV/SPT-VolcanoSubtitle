# Character-specific dialogue

[简体中文](CHARACTER_DIALOGUE.md) · **English**

A custom boss or bot can play existing voice recordings and display its own dialogue. The same selected line feeds subtitles, scrolling captions, and overhead bubbles.

1. Install a client-side table at `BepInEx/plugins/subtitle/locales/<language>/characters/<modId>/<characterId>.jsonc`. The IDs must match the folder and filename.
2. Match the role visible to the client. Add a reserved nickname if the role is shared, or bind the actor for this raid with `SubtitleApi.TryRegisterCharacter` once your client plugin has its `ProfileId`.
3. Fill in the lines by `VoiceKey → Trigger → NetId`. Reload localization in F9 and use **Play as Bot** in F8 during a raid. A `CHARACTER` result confirms the match.

Start with the [BlackGoons example](../Subtitle/examples/BlackGoons-CharacterDialogue/README.en.md). The [AI workflow](ai-character-dialogue/GUIDE.en.md) and [detailed reference](ai-character-dialogue/REFERENCE.en.md) cover file format, fallback rules, and actor binding.
