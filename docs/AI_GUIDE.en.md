# Make subtitle JSONC with an AI

[简体中文](AI_GUIDE.md) · **English** · [Project home](../README.en.md)

Choose the job below and give this page and the listed inputs to an AI that can read the attachments. Include your current JSONC if it already contains reviewed lines.

| Job | Give the AI | Expected output |
| --- | --- | --- |
| Transcribe or translate recordings for everyone using a voice bank | F8 WAV folder, export report, spoken and target languages, and any matching TXT/SRT | One `voices/<VoiceKey>.jsonc` per language and a clip review table. [Audio workflow](ai-voice-jsonc/WORKFLOW.en.md) |
| Give a custom boss its own lines while reusing stock audio | Actor mod source or config, client-visible role and any reserved nickname, playback evidence, and the lines you want | One `characters/<modId>/<characterId>.jsonc` per actor and language, with actor-match and stock-fallback checks. [Character workflow](ai-character-dialogue/GUIDE.en.md) |

**Need recordings?** Enable Developer Mode in F9 → Interface and developer tools under Test/Debug. In the hideout or a raid, press F8, select a voice and export it. When finished, share the entire `BepInEx/plugins/subtitle/VoiceExports/<voice folder>/` directory with original filenames.

For an existing mod integration, give the AI the [technical reference](ai-integration/REFERENCE.md) and the target build. It covers Fika, VisitAPI, scripted cues, native presenters, and custom effects.

## Copy this brief

```text
Create subtitle JSONC for Volcano Subtitle.
Job (transcribe/translate a voice bank OR write character-specific boss dialogue):
Target SPT and subtitle versions:
Spoken language → target subtitle language:
Voice or actor name and source files:
Existing captions and terminology:
Output folder (supply a game root only if you want deployment to a test game):

1. Verify the actual VoiceKey, Trigger, and NetId from the inputs. For a character
   pack, also verify a unique client-visible role, role plus reserved nickname,
   or an instance identity registered by the client mod.
2. Write UTF-8 JSONC with actual event names and string clip IDs. Preserve zero,
   existing captions, and unrelated keys. Transcribe from audio or use my custom
   dialogue as requested. List missing evidence, conflicts, and unclear clips.
3. Deliver a merge-ready BepInEx/plugins/subtitle/locales/<lang>/ tree. Use ch
   for Chinese, en for English, and ru for Russian. Check syntax and duplicate
   keys with a JSONC-aware parser.
4. Report paths, coverage, and clips that need review. List actual in-game checks separately.
```

**Verify a known clip.** Select the locale and reload resources in F9. Trigger it via the player voice menu or **F8 → Play as Bot** in a raid. In the live report, `VOICE` means an exact voice line and `CHARACTER` an actor-specific match. For a boss pack, also trigger the same bank on a stock actor and confirm its usual text. [Diagnostic statuses](DIAGNOSTICS.en.md)
