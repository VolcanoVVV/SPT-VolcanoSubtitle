# Integrate Volcano Subtitle

[简体中文](SUBTITLE_API.md) · **English**

| What do you want to do? | Start here |
| --- | --- |
| Add captions to a custom voice bank | Put event and clip IDs in `voices/<VoiceKey>.jsonc`. [Voice pack guide](VOICE_PACK_TUTORIAL.en.md) |
| Give a custom boss its own captions for existing audio | Match a role, nickname, or specific actor in a character JSONC pack. [Character dialogue](CHARACTER_DIALOGUE.en.md) |
| Caption a radio line, story cue, or animation | Call `SubtitleApi.TryShowDialogue` when the audio starts. [Radio example](../Subtitle/examples/ScriptedDialogue.md) |
| Look up caption text for your own UI | Call `PhraseSubtitle.GetSubtitleForChannel`. [Lookup example](../Subtitle/examples/VoiceLookup.md) |
| Add an effect to a line or word | Use a built-in rule or register a C# effect. [Rule example](../Subtitle/examples/DialogueEffects.md) · [Custom effects](CUSTOM_EFFECT_API.md#english) |
| Caption native dialogue in a trader or story window on 5.0 | Use `DialogueCaptionSession` to receive the main caption and any available original text. [Window example](../Subtitle/examples/NativeCaptionPresenter.md) |

Install JSONC files under `BepInEx/plugins/subtitle/locales/<language>/` on the client and reload localization in F9. C# plugins reference `Subtitle.dll` for their target SPT build and use the dependency GUID `com.volcano.subtitle`. In Fika, each client displaying captions needs the matching resources. Deliver scripted cues to every client that should display them.

For compatibility, matching rules, and troubleshooting, see the [AI integration guide](AI_GUIDE.en.md) and [technical reference](ai-integration/REFERENCE.md).
