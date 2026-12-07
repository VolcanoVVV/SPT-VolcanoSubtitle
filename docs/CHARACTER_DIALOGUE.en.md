# Third-party AI character dialogue

[简体中文](CHARACTER_DIALOGUE.md) · **English**

A custom Boss can reuse stock voice audio and provide its own caption text for in-game AI speech. The same selection feeds subtitles, scrolling comments, and 3D bubbles. For a separate scripted cue, use [TryShowDialogue](SUBTITLE_API.en.md#display-scripted-dialogue). To delegate authoring and deployment, give an AI the [standalone guide](ai-character-dialogue/GUIDE.en.md).

## JSONC format

Install UTF-8 files at `BepInEx/plugins/subtitle/locales/<lang>/characters/<modId>/<characterId>.jsonc`. The `modId` and `characterId` fields must match the directory and filename stem. Each ID allows up to 100 ASCII letters, digits, hyphens, underscores, or dots. A dot cannot start or end an ID. Use `ch`, `en`, or `ru` for the corresponding locale, with one file per character and language.

```jsonc
{
  "modId": "author.bossmod",
  "characterId": "iron-hound",
  "match": { "role": "bossKnight", "nickname": "author.bossmod.IronHound" },
  "voices": {
    "BossKnight": {
      "OnFight": { "0": "Iron Hound, seal the exit!" }
    },
    "Usec_1": {
      "OnFight": { "General": ["Hold your position!", "Incoming! Take cover!"] }
    }
  }
}
```

- Use the actual `VoiceKey`, then `Trigger`, then the string form of the clip's `NetId`. Different voice banks can reuse the same event and number. For a Rogue pool, check each loaded bank, which can include `Usec_1`, `Usec_2`, and `Usec_3`.
- A line can be a string or an array of strings. An exact ID uses the first valid string. `General` can select among candidates for the same bank and trigger. The lookup tries the exact character line, then its `General`, then falls back to the existing voice lookup. Existing filters and streamer mode still apply.
- The selected locale controls which character pack is read. A missing pack uses the regular voice path. The bilingual secondary line still comes from the recording's original-language subtitle table.
- `match` supports `role` (string), `roleId` (integer), and `nickname` (string). Supply at least a role name or ID when declaring a selector. All supplied fields must match, with case-insensitive string comparisons. Ambiguous automatic matches log a warning and fall back.

## Server-only integration

1. Identify a stable field in the generated bot profile that reaches the client. For a unique custom type, use the exact client role name or a numeric selector such as `"match": { "roleId": 13947 }`.
2. For a reused stock role, give the generated bot a reserved fixed profile nickname and match both fields. The client checks the actual profile nickname, so use the raw value rather than a localized display label. If the client sees identical type and nickname for the custom and stock bots, a JSONC selector cannot distinguish them.
3. Ship the file as a client resource. Players install it alongside Volcano Subtitle.

## Client-and-server integration

A unique client-visible role can use the same JSONC selector. For explicit instance binding, pass your stable character identity with the spawned actor's profile ID and register on the Unity main thread before its first voice event.

```csharp
using Subtitle.Api;

bool registered = SubtitleApi.TryRegisterCharacter(bot.ProfileId, "author.bossmod", "iron-hound");
```

An explicitly registered pack can omit `match`. The binding takes priority over selectors. Registering the same binding again succeeds, while trying to assign a different identity to an already-bound profile returns `false`. Use `TryUnregisterCharacter` with the same arguments to release it early. Raid cleanup clears instance bindings. For Fika, deliver the character identity and register the actor on each client that needs this caption.

## Verify with BlackGoons

The [example pack](../examples/BlackGoons-CharacterDialogue/BepInEx) targets BlackGoons 1.0.0 with MoreBotsAPI on SPT 4.1. It covers Black Knight (`13947`, `BossKnight`, `OnFight / 0`) and the Black Rogue leader (`13950`, `Usec_1/2/3`, `OnFight / General`). Merge the example's `BepInEx` into the game root and choose Chinese. The example phrases are for verification.

After changing a file, reload localization resources in F9. Use **F8 → Play as Bot** or a natural in-game voice event, then check the live event report for `CHARACTER: modId/characterId / VoiceKey / Trigger / #NetId` or `General`. Play the same line on a stock actor to verify separation.

All four client builds and 177 regression checks passed during development. An isolated 4.1.6 client loaded BlackGoons AI and MoreBotsAPI and verified JSONC matching, fallback, registration, and removal with controlled inputs. The full raid check was blocked by a server dependency mismatch. The supplied MoreBotsAPI required SAIN server `~4.5.1`, while the local installation had `4.5.0`. Full raid and Fika peer checks remain outstanding.
