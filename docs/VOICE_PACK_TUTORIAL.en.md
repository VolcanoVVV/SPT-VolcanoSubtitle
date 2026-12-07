# Export voices and build subtitle packs

[简体中文](VOICE_PACK_TUTORIAL.md) · **English**

Use a standard voice pack when the same subtitles should apply to every speaker using a registered bank. To give one custom actor different captions while it reuses stock audio, see [character dialogue packs](CHARACTER_DIALOGUE.en.md). For an AI-assisted audio workflow, provide the [format reference](ai-voice-jsonc/REFERENCE.en.md) and [workflow](ai-voice-jsonc/WORKFLOW.en.md).

## 1. Export and transcribe

1. In F9 enable Developer Mode and the developer tools under Test/Debug. Enter the hideout or a raid, press **F8**, select a voice, and click **Export Voice**. Wait for any real-time capture to finish.
2. Find the WAV files and `VoiceExportReport.txt` under `BepInEx/plugins/subtitle/VoiceExports/<voice folder>/`. Keep the original filenames. The files encode the bank, trigger, and clip ID.
3. Use the helper in [examples/VoiceExport-ToJsonc](../examples/VoiceExport-ToJsonc/convert_voice_export.py) to produce a UTF-8 dialogue table and a review TSV.

From the repository root, replace the example paths and voice name:

```powershell
$voiceDir = 'D:\SPT\BepInEx\plugins\subtitle\VoiceExports\MyVoice'
$script = '.\examples\VoiceExport-ToJsonc\convert_voice_export.py'
python $script $voiceDir --language en --model small --output '.\draft\MyVoice.jsonc'
```

For local Whisper, install Python, FFmpeg, and `openai-whisper`. Use the spoken audio language (`zh`, `en`, or `ru`) and choose `--device cpu` if needed. Add `--translate-zh` for Chinese translation when the required Argos Translate packages are installed. [Whisper setup](https://github.com/openai/whisper#setup) · [Argos installation](https://github.com/argosopentech/argos-translate#installation)

If you already transcribed the WAVs, give the script a directory of UTF-8 TXT or SRT files with the same filename stems. Subtitle Edit can batch-generate the SRTs. The script combines multiple SRT cues from an individual clip into one line, and uses TXT when both formats exist. [Subtitle Edit batch transcription](https://subtitleedit.github.io/subtitleedit/features/speech-to-text.html#batch-mode)

```powershell
python $script $voiceDir --transcripts $voiceDir --output '.\draft\MyVoice.jsonc'
```

Use a fresh output filename and review the TSV, including failed and uncertain clips. If the export folder was renamed, pass the original WAV bank prefix with `--prefix`.

## 2. Write, install, and verify a voice-keyed table

Use the actual playback bank from `Speaker.PlayerVoice` for the filename. For Chinese, install under `BepInEx/plugins/subtitle/locales/ch/voices/<VoiceKey>.jsonc`. English and Russian use `en` and `ru`.

```jsonc
{
  "Roger": {
    "0": "Roger.",
    "1": "I hear you.",
    "General": ["Understood.", "Copy."]
  }
}
```

Use the event name as the first key and the clip's string `NetId` as the second. `General` is an optional fallback for the event. Save in UTF-8 and merge existing files by event and ID. Keep spoken names, negation, directions, and numbers grounded in the clip. Store review notes outside the captions.

After installing, select the locale and use **Reload Localization Resources** in F9. Audition individual clips in F8 and use **Play as Bot** in a raid to verify matching and filters. Check the event report for `VOICE`, `VOICE GENERAL`, `DEFAULT`, or `CUSTOM`. Personal edits from the dialogue editor live in `BepInEx/config/Volcano.Subtitle.Dialogue.<lang>.json`. [Diagnostics guide](DIAGNOSTICS.en.md)

## 3. Scripted dialogue and effects

For animation, radio, or story cues controlled by your code, call `SubtitleApi.TryShowDialogue` once when starting playback and give it the clip duration. The API displays on the local subtitle channel. Each Fika client that needs the cue must receive it and call the API locally.

Use the phrase filter panel to preview effects for game voice events, or supply `DialogueEffect` arguments on a scripted cue. To distribute a manual rules file, place `Volcano.Subtitle.Effects.jsonc` in `BepInEx/config/` and reload the resource cache. [Script and effect examples](SUBTITLE_API.en.md)
