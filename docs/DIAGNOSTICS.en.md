# Diagnostics and logging

[简体中文](DIAGNOSTICS.md) · **English**

Enable developer tools or live voice event logging to keep the last 200 events. Open the diagnostics panel in F9 to check the selected resource and the status of each channel.

| Status | Meaning |
| --- | --- |
| `ACCEPTED` | The subtitle or bubble was created. Priority and scene changes can still remove it. |
| `QUEUED` | A scrolling comment is waiting for a lane. |
| `FILTER` | A channel, distance check, phrase filter, cooldown, or deduplication blocked it. |
| `DROP` | The view, speaker, anchor, queue, or capacity could not accept it. |
| `ERROR` | The attempt threw an exception. Check the client log. |

A character override is reported as `CHARACTER: modId/characterId / VoiceKey / Trigger / #NetId`, or ends with `General`. To verify one, enable **Play as Bot** in F8 during a raid, select the target actor, and choose its trigger and clip ID. The plain F8 audition view browses voices by bank. Use F9 to reload localization resources after editing a text file.

Common debug logs are rate-limited. The event panel provides recent results even when detailed console output is disabled. When reporting an issue, include the SPT, subtitle, and Fika versions, the locale and host/peer role, how to reproduce the problem, the event report, and relevant lines from `BepInEx/LogOutput.log`. Review copied logs for player names and local paths before sharing.
