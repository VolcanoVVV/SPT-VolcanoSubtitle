# AI handoff guide for character dialogue JSONC

[简体中文](GUIDE.md) · **English**

## What to give the AI

Share this file with an AI that can read your workspace. Supply the mod archive or source, target SPT version, character names and intended lines, target locale, and any F8 logs or voice exports. If you want the AI to install the pack, specify the test game's root and authorize that destination.

```text
Use this guide to create Volcano Subtitle character dialogue JSONC for my custom AI.
Target SPT build:
Mod source, install folder, or archive:
Characters and intended captions:
Target languages:
F8 logs, export reports, or existing subtitle tables:
Output directory or game root authorized for deployment:
Verify the client-visible actor identity and actual voice keys first.
Preserve existing resources. If evidence is incomplete, deliver only verified work
and list what is needed to finish.
```

## Workflow for the AI

1. **Choose the entry point.** Use `characters/` when stock game AI events should show dialogue unique to a custom actor. Use `voices/<VoiceKey>.jsonc` when an independently registered voice needs the same text for everyone who uses it. Script-driven dialogue can call `SubtitleApi.TryShowDialogue`. For actual WAV transcription, use the [audio workflow](../ai-voice-jsonc/WORKFLOW.en.md).
2. **Identify the actor.** Inspect the bot generator, MoreBots definitions, or client logs for the actual `WildSpawnType` name or number. A stock role needs a reserved fixed profile nickname combined with that role. A database template ID, localized label, voice key, and per-raid `ProfileId` serve different purposes. Verify the client-visible values. If the mod binds the instance explicitly using `SubtitleApi.TryRegisterCharacter(bot.ProfileId, modId, characterId)`, confirm it happens on the Unity main thread before the first voice cue. An explicitly registered pack may omit `match`.
3. **Map the audio.** Verify the actual `VoiceKey → Trigger → NetId` triples against F8 bot playback, event logs, or an existing validated voice table. Resolve server customization IDs through the game's customization table or the mod's voice registration when needed. Preserve the original export filenames and use the confirmed bank prefix when parsing them. Bank names can contain underscores. Check different bank choices and difficulty variants separately. Use `General` only for a deliberate event-wide fallback. Keep uncertain lines out of the deployable pack and report the evidence gap.
4. **Generate and merge.** Save one UTF-8 JSONC per locale and character under `BepInEx/plugins/subtitle/locales/<lang>/characters/<modId>/<characterId>.jsonc`. For a distributable pack, create this tree inside the output folder. Read any existing file first and merge the approved bank/trigger/ID entries. Preserve conflicting values unless the user has authorized replacement.
5. **Validate and deploy.** Parse with a JSONC-aware parser and verify structure, unique keys, selector field types, path-to-ID consistency, and the clip evidence for exact IDs. Back up any destination file you will merge. Install only into the authorized test root. In F9, select the target language and reload localization resources. In a raid, use F8 **Play as Bot** and look for `CHARACTER: modId/characterId / VoiceKey / Trigger / #NetId` or an entry ending in `General`. Test the same bank on a stock actor and a clip without an override. If you cannot run the game, report what you validated statically and which runtime checks remain.

## Self-contained example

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

- Match `modId` to the parent directory and `characterId` to the filename stem. Each accepts up to 100 ASCII letters, digits, hyphens, underscores, or dots. Dots cannot start or end an ID. Common locale folders are `ch`, `en`, and `ru`; use `ch` for Simplified Chinese.
- In `match`, use `role` as a string, `roleId` as an integer, and `nickname` as a string. Require at least one role field. A unique role can use `"match": { "roleId": 13947 }`. All declared fields must match. Ambiguous automatic matches log a warning and fall back.
- `voices` uses the actual bank name, then the trigger, then a string clip ID such as `"0"`. The value is a nonempty string or an array of strings. An exact entry uses the first valid string. `General` can randomly select a fallback for the same bank and trigger. The ordinary voice lookup handles anything still unresolved.
- JSONC supports `//` and `/* */` comments. Keep review statuses and failed IDs in a separate deliverable. Use real project data in place of the sample values. Captions affect displayed text, and bilingual secondary captions continue to look up the original recording's text.

## What to deliver

Report the output or installation path, each selector and the evidence for it, locales and voice banks covered, counts of exact entries and `General` entries, unresolved items, and the validation results. Give one repeatable match check and one fallback check. Only deploy to a game directory when authorized; otherwise deliver the merge-ready directory structure.

[Developer integration guide](../CHARACTER_DIALOGUE.en.md) · [BlackGoons example](../../examples/BlackGoons-CharacterDialogue/BepInEx)

[Full format and matching rules](REFERENCE.en.md)
