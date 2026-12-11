# AI integration reference · 第三方接入技术参考

Give this page, the target SPT build, and the calling mod’s relevant code or data to the AI. Ask it to identify the playback source, choose one integration, and record what was verified in the game. Start with the [short integration guide](../SUBTITLE_API.en.md) or [中文接入速查](../SUBTITLE_API.md).

## Select the integration

- For in-game speech, inspect the actual client event and keep the `VoiceKey`, `Trigger`, and string `NetId` exactly as observed. A recording numbered `0` is valid. Never infer IDs from filenames supplied by a different build. [Voice transcription workflow](../ai-voice-jsonc/WORKFLOW.en.md)
- Use a bank table for captions shared by all actors with that bank. Use character data for actor-specific matches. Check the target actor and one stock actor using the same bank. [Character matching and fallback](../ai-character-dialogue/REFERENCE.en.md)
- For scripted audio, call `SubtitleApi.TryShowDialogue` on the Unity main thread when the cue starts. Use stable source and line IDs for rule matching. It writes to the local ordinary subtitle channel. A false result can mean the channel is disabled, the manager is unavailable, or the subtitle was rejected. In Fika, deliver the cue to the intended clients and invoke the API there. [Scripted example](../../examples/ScriptedDialogue.md)
- For an existing clip lookup, pass the channel whose filters you want applied. `null` can mean the text is filtered, and a missing clip ID can return a fallback. The bank lookup has no actor identity. To exercise actor-specific matching, trigger the actor’s speech. [Lookup example](../../examples/VoiceLookup.md)
- For a VisitAPI pack on SPT 4.1, enable the VisitAPI subtitle integration in F9 and test a cue that the pack sends through VisitAPI’s subtitle UI. Verify the text advances and clears with the original scene. The source controls timing and language. A pack with a separate text widget needs a different integration.
- The native dialogue presenter is available in the 5.0 BE IL2CPP build. Keep the game’s actual cue keys, return `true` only when the view has drawn the text, and dispose the presenter when the window closes. [Presenter example](../../examples/NativeCaptionPresenter.md)
- For effects, prefer an existing keyword rule when it fits. A C# extension registers a factory on each installation, and a shared JSON rule only carries the ID, parameters, and target. [Effect callbacks and JSON format](CUSTOM_EFFECTS.md)

## Verify and hand off

Reference the DLL from the exact target build. Install resources on the receiving client. Use F9 to select the target language and reload resources, then trigger the source event. Record the channel and resource match from F9 diagnostics, and use F8’s in-raid **Play as Bot** for an actor test. A plain voice preview tests the bank lookup. If the first attempt fails, check `FILTER` and `DROP` before changing the table. [Diagnostics and log meanings](../DIAGNOSTICS.en.md)

Report target builds, the files to install, the activation steps, and the game checks actually run. If a client does not have the optional effect DLL, confirm it can still import and display the dialogue. Keep unresolved clip IDs and environment-dependent results in the handoff.
