# Third-party subtitle interfaces and examples

[简体中文](SUBTITLE_API.md) · **English** · [Project home](../README.en.md)

Start with the playback source. Speech played by the game's voice system can look up captions automatically. If your script starts the audio, submit the caption at the same cue. This table describes the current source. When targeting a release, check that its DLL includes the interface you need.

| Your use case | Integration | SPT targets | Example |
| --- | --- | --- | --- |
| A new bank has the same lines for every speaker | `voices/<VoiceKey>.jsonc`, keyed by event and clip ID | 3.11, 4.0, 4.1, 5.0 BE | [Vill-V bank and clip index](../examples/HeadVoiceSelector-VillV/README.en.md) |
| A custom boss needs its own lines for stock audio | `characters/<modId>/<characterId>.jsonc`. Match a client-visible role or role plus reserved nickname. Client plugins can also bind a `ProfileId`. | Same four | [Two BlackGoons actors](../examples/BlackGoons-CharacterDialogue/README.en.md) · [Fields and registration](CHARACTER_DIALOGUE.en.md) |
| Your animation, radio, or story script starts a line | Call `SubtitleApi.TryShowDialogue` on the Unity main thread for the local subtitle channel | Same four | [Play a story cue](../examples/ScriptedDialogue.md) |
| Your UI needs the caption text for a known clip | `PhraseSubtitle.GetSubtitleForChannel` returns text using channel filters and bank fallbacks | Same four | [Look up a clip](../examples/VoiceLookup.md) |
| Shake, garble, or blur a line or keyword | Apply a subtitle effect rule, or pass a `DialogueEffect` with a scripted cue | Same four | [Apply a keyword effect](../examples/DialogueEffects.md) |
| A content pack already displays dialogue through VisitAPI | Enable the built-in VisitAPI takeover in F9 | 4.1 with VisitAPI | [Verify the VisitAPI integration](../examples/VisitAPI.md) |
| Your own trader or story window needs native captions | `DialogueCaptionSession` v5 supplies the primary and optional original line to your renderer | 5.0 BE only | [Handle and release captions](../examples/NativeCaptionPresenter.md) |

**Install and verify.** Both table types go under the client's `BepInEx/plugins/subtitle/locales/<lang>/` (`ch`, `en`, or `ru`). Select the locale and reload localization resources in F9, then trigger speech on the actual actor. In the event report, `VOICE` identifies an exact bank match and `CHARACTER` identifies an actor-specific line. [Export or write a voice table](VOICE_PACK_TUTORIAL.en.md) · [Diagnostics and fallbacks](DIAGNOSTICS.en.md)

**C# and multiplayer.** The plugin GUID is `com.volcano.subtitle`. Reference the target build's `Subtitle.dll`. Voice tables can feed all three display channels. In Fika, install the resources on each receiving client. Each client that should display a scripted line must receive the cue and call the API locally. Explicit actor bindings also need registration on each receiving client.
