# Turn recordings into voice JSONC · AI guide

[简体中文](WORKFLOW.md) · **English**

Give this guide to an AI along with an intact F8 export folder or ZIP, any matching TXT/SRT, and an existing JSONC if one exists. This workflow applies captions to a shared bank. For a custom Boss reusing stock audio, use the [character dialogue AI guide](../ai-character-dialogue/GUIDE.en.md).

## Copyable task brief

```text
Use this guide to create or complete Volcano Subtitle voice-keyed JSONC.
Character or VoiceKey:
SPT and subtitle versions:
Spoken and target subtitle languages:
WAV folder, matching TXT/SRT, or F8 export:
Existing JSONC and terminology:
Output directory or authorized game installation:

Verify the voice key, trigger, and NetId before writing. Preserve reviewed lines.
Record missing, unclear, or conflicting entries in a review table. Use local tools
by default. Deliver JSONC, the review table, and separate file and in-game results.
```

## 1. Export and identify each clip

1. Enable Developer Mode in F9 and developer tools under Test/Debug. In the hideout or a raid, press F8, select a bank, and use **Export Voice**. Let real-time capture finish.
2. Under `BepInEx/plugins/subtitle/VoiceExports/<voice folder>/`, keep the original WAV filenames and `VoiceExportReport.txt`. Exports skip existing WAVs. Back up corrupt files before retrying. Newer reports can list failed triggers, NetIds, and reasons, with `?` for unknown values. Check `[VoiceExport]` in `BepInEx/LogOutput.log` and the F8 listing for additional evidence.
3. Verify the actual playback `VoiceKey` in the live event report. To parse a WAV name, remove the confirmed filename prefix and its delimiter, then split at the final underscore for NetId. Bank and trigger names can contain underscores. Export prefixes can be sanitized for filenames. Keep zero, negative IDs, and gaps. Use screenshots or listings as an index and obtain audio or verified transcripts for transcription.

## 2. Transcribe and review

Prefer user-reviewed transcripts. Use the [repository converter](../../Subtitle/examples/VoiceExport-ToJsonc/convert_voice_export.py) with local Whisper or matching UTF-8 TXT/SRT. Both paths use the WAV directory and a fresh output filename. Choose one command:

```powershell
$voiceDir = 'D:\SPT\BepInEx\plugins\subtitle\VoiceExports\MyVoice'
$script = '.\examples\VoiceExport-ToJsonc\convert_voice_export.py'
python $script $voiceDir --language en --model small --output '.\draft\MyVoice.jsonc'
python $script $voiceDir --transcripts $voiceDir --output '.\draft\MyVoice.jsonc'
```

- `--language` is the spoken language, such as `zh` for Chinese. Use `--prefix` after renaming the export folder, or `--device cpu` for a CPU-only run. For Chinese translation, retain the source text and use `--translate-zh` when Argos language packages are installed. See the [manual tutorial](../VOICE_PACK_TUTORIAL.en.md#1-export-and-transcribe) for setup and Subtitle Edit.
- Recheck names, negation, directions, call signs, and numbers. Put uncertain, missing, sound-only, or corrupt clips in the review list. Keep each verified clip ID even when multiple clips share the same text. Request authorization before sending audio to a remote service.
- A partial converter result can still contain usable JSONC and a `.review.tsv`. If you have only transcripts and a reliable clip index, build the same structure directly.

## 3. Generate, validate, and deploy JSONC

Save UTF-8 at `BepInEx/plugins/subtitle/locales/<lang>/voices/<VoiceKey>.jsonc`. The common locale codes are `ch` for Simplified Chinese, `en`, and `ru`. Place the file directly under `voices/`.

```jsonc
{
  "Roger": {
    "0": "Roger.",
    "1": "I hear you.",
    "General": ["Understood.", "Copy."]
  }
}
```

Use actual trigger names, clip IDs as string keys, and optional event-wide `General` candidates. Use a JSONC-aware parser to check escaping, duplicate keys, and the corresponding clip evidence for each new exact ID. During merges preserve reviewed entries, existing `General`, and unrelated text. Record conflicts separately. Use a single table file per bank and locale.

Deliver an install-ready folder first. Back up an existing file before merging into an authorized test install. Set the locale and reload resources in F9. Audition in F8, then trigger a verified clip using the player voice menu or F8 **Play as Bot**. In the live event report, `VOICE` means an exact bank match, `VOICE GENERAL` or `DEFAULT` are fallbacks, and `CUSTOM` is a personal text override. Check channel, distance, and filters if the source matches but the caption does not appear. [Diagnostics](../DIAGNOSTICS.en.md)

## 4. Deliver

Provide the JSONC and installation paths, the review table, and the validation results. Include WAV, trigger, NetId, transcript, caption, and status in the review table. Count the clips covered, existing entries preserved, new entries, and failures or uncertain items. Specify static validation and actual in-game playback separately.
