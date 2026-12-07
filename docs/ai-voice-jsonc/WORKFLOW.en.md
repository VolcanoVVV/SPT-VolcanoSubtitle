# Handing voice export and transcription work to AI

[简体中文](WORKFLOW.md) · **English**

Share this guide plus the [format reference](REFERENCE.en.md) with the AI. Give it access to an exported voice folder or describe where the F8 export should be saved.

```text
Create a Volcano Subtitle JSONC voice pack using these two guides.
Game and mod version:
Voice export path and expected VoiceKey:
Spoken language and desired caption language:
Existing transcripts or JSONC:
Output location or game root authorized for deployment:
Use the recordings as evidence. Preserve existing confirmed lines. Deliver a
review list for failures or uncertain entries and report any real game tests.
```

1. **Inventory.** Read `VoiceExportReport.txt`, list the WAVs, resolve the bank prefix, and count exact event/clip keys. Preserve the export files. If export is still needed, enable developer tools in F9, enter the hideout or a raid, and export the selected bank through F8.
2. **Transcribe.** Prefer existing matching TXT/SRT or an available local speech-to-text engine. With the repository helper, run `python examples/VoiceExport-ToJsonc/convert_voice_export.py <voice-dir> --language en --model small --output <draft.jsonc>` for local Whisper. Add `--transcripts <directory>` for existing TXT/SRT. The language is the spoken language. Use `--translate-zh` only when Chinese translation is intended and the Argos language packages are installed. Send audio to an external service only with the user's approval.
3. **Review and merge.** Compare the resulting review TSV with the source audio. Put uncertain or missing clips in the report, and keep confirmed existing entries when no replacement was authorized. Validate the result as UTF-8 JSONC, checking duplicate keys, matching paths, and exact ID coverage.
4. **Deploy and verify.** Use the target locale and path from the reference. Back up any destination file you will merge. Reload localization resources in F9 and trigger a verified clip in game. F8 audition checks the recording; **Play as Bot** checks the character event and the caption lookup.
5. **Deliver.** Give the file path, bank, language, processed and uncertain counts, and what was verified in game. If the game was unavailable, provide a ready-to-install folder and describe the remaining playback checks.

[Detailed voice pack tutorial](../VOICE_PACK_TUTORIAL.en.md)
