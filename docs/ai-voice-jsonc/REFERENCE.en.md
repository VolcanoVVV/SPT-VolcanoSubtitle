# Audio exports and voice JSONC reference for AI

[简体中文](REFERENCE.md) · **English**

This reference covers audio transcription and voice-keyed JSONC. For a specific actor reusing a shared voice bank, use the [character dialogue AI guide](../ai-character-dialogue/GUIDE.en.md).

## Inputs

Ask for the F8 export folder, any existing TXT/SRT/JSONC, the intended source and output languages, and the output path. Preserve the original WAV filenames. Use game logs or registration metadata when the bank name is ambiguous. Player names, folder names, displayed roles, and registered voice keys can differ.

## F8 export layout

The game writes recordings to `BepInEx/plugins/subtitle/VoiceExports/<voice folder>/` and provides `VoiceExportReport.txt`. Typical WAV names are `<VoiceKey>_<Trigger>_<NetId>.wav`. Both the voice and trigger can contain underscores. Resolve the bank prefix first and read the final numeric suffix as the clip ID. Retain `0` as a valid ID. A failure entry has no usable WAV unless a later attempt successfully wrote one.

## Output contract

Place UTF-8 files at `BepInEx/plugins/subtitle/locales/<lang>/voices/<VoiceKey>.jsonc`. Common locale folders are `ch`, `en`, and `ru`.

```jsonc
{
  "Roger": {
    "0": "Roger.",
    "1": "I hear you.",
    "General": ["Understood."]
  }
}
```

Use one object per trigger. Each numeric NetId is a string key and its caption is a string or string array. `General` is an optional fallback for that trigger. Keep doubtful clips, file errors, and coverage counts in a review report. Quote JSON strings correctly and use a JSONC-aware parser for comments. Merge by trigger and ID and preserve unrelated confirmed translations.

## Evidence and acceptance

Transcribe what the recording says. Keep negation, directions, call signs, and numbers intact. Use the source game or mod's terminology where it clarifies a name. Use F8 to replay questionable recordings. When the user gives an authorized test install, reload localization resources with F9 and verify a confirmed clip using an actual actor or **Play as Bot**. Cite the event's bank, trigger, ID, and match status in your report. Document static checks separately from client testing.

[Workflow with a copyable task brief](WORKFLOW.en.md)
