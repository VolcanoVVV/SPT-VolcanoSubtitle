# Subtitle effects and third-party API

[简体中文](SUBTITLE_API.md) · **English**

| Use case | Entry point |
| --- | --- |
| A custom AI uses stock voice audio and needs its own captions | [Character JSONC and instance registration](#match-dialogue-to-a-third-party-ai) |
| A character has a separately registered voice bank | [Custom game voices](#custom-game-voices) |
| A script, timeline, or animation starts a dialogue line | [TryShowDialogue](#display-scripted-dialogue) |
| A 5.0 BE UI needs trader or story captions | [Native dialogue presentation v5](#50-be-native-dialogue-presentation-v5) |

## Match dialogue to a third-party AI

Install each pack at `BepInEx/plugins/subtitle/locales/<lang>/characters/<modId>/<characterId>.jsonc`. A server-only mod can declare a unique AI role or pair a stock role with a reserved profile nickname. A client-and-server mod can also explicitly bind an actor's current `ProfileId`.

```csharp
using Subtitle.Api;

bool registered = SubtitleApi.TryRegisterCharacter(bot.ProfileId, "author.bossmod", "iron-hound");
// To release the binding early, call this later with the same parameters.
bool removed = SubtitleApi.TryUnregisterCharacter(bot.ProfileId, "author.bossmod", "iron-hound");
```

Call registration and removal from the Unity main thread. `CharacterDialogueApiVersion` is `1`. Registration confirms the raid-scoped association. Check the live event report to verify a text match. Explicit bindings in Fika must be made on each receiving client using the profile ID that client sees. The existing `ApiVersion` and `TryShowDialogue` entry point remain available.

[Full character JSONC specification and BlackGoons example](CHARACTER_DIALOGUE.en.md) · [AI handoff guide](ai-character-dialogue/GUIDE.en.md)

## Display scripted dialogue

The BepInEx plugin GUID is `Volcano.Subtitle`. Reference the DLL built for the target SPT version and declare the dependency or soft dependency appropriate to your mod.

```csharp
using Subtitle.Api;

bool shown = SubtitleApi.TryShowDialogue(
    "author.story", "intro.contact", "Radio operator",
    "Meet at the north gate. Acknowledge.", 4f,
    new DialogueEffect(DialogueEffectKind.Blur, "north gate"));
```

Call once on the Unity main thread when the audio or dialogue cue starts. This API displays a local subtitle and returns `false` if the view cannot accept it. The calling mod owns playback, translation, and any multiplayer cue delivery. Use stable source mod and line IDs so users can target effects. `PhraseSubtitle.GetSubtitleForChannel` queries the voice table. Use the documented APIs for custom integrations.

## Dialogue effects

Ordinary subtitles can use `Shake`, `Garble`, and `Blur`. To author a rule in game, open the phrase filter panel, select the subtitle channel, find the relevant voice/trigger/NetId, then open **Effect**. An empty target applies the effect to the whole line. Occurrence numbering starts at 1. Leave it empty or use 0 for every occurrence. The editor writes to `BepInEx/config/Volcano.Subtitle.Effects.Editor.json`.

For distributable rules, use `BepInEx/config/Volcano.Subtitle.Effects.jsonc` and reload localization resources.

```jsonc
[
  { "role": "bossTagilla", "effect": "Shake", "language": "en", "match": "Come here" },
  { "voiceKey": "BossTagilla", "trigger": "OnFight", "netId": "123", "effect": "Blur", "match": "name", "occurrence": 1 },
  { "sourceModId": "author.story", "lineId": "intro.contact", "effect": "Blur", "match": "north gate" }
]
```

The keys and text above are illustrative. Manual rules run in file order, followed by editor rules and effects supplied on the event. F9 also controls the built-in player status effects for tremor, vertigo, concussion, and tinnitus.

## 5.0 BE native dialogue presentation v5

Use `DialogueCaptionSession.CreateCaptionPresenter(Func<DialogueCaption, bool>, Action, bool)` to create a presenter for a dialogue view. Use `SetLine(speaker, fallbackText, nativeCueKeys)` to supply fallback text and native cue keys. Dispose the session when the view closes. Use `RegisterTraderCaptionPresenter(Func<DialogueCaption, bool>, Action)` for trader cues outside the dialogue view, and dispose that registration when finished.

- The caption exposes `Body`, optional `Original`, and available `Speaker`, `TraderId`, and `Source` information.
- The primary and original lines use their respective streamer-mode filters. Legacy string callbacks continue to receive the primary line.
- Call on the Unity main thread. Return `true` when your presenter has drawn the caption; returning `false` or throwing leaves presentation to the native or built-in view.

## Custom game voices

An independently registered voice can use `locales/<lang>/voices/<VoiceKey>.jsonc`. Use the bank name from `Speaker.PlayerVoice` and the keyword/clip pair from the voice event and `TaggedClip.NetId`. See the [voice pack tutorial](VOICE_PACK_TUTORIAL.en.md) and the [VillV registration example](../examples/HeadVoiceSelector-VillV/README.md).
