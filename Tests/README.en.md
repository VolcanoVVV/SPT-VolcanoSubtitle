# Subtitle regression checks

[简体中文](README.md) · **English**

From the repository root, use the .NET 8 SDK or newer.

```powershell
dotnet run --project Tests/Regression.csproj
```

The suite links production code and substitutes Unity, settings, and resource locations. It checks JSONC and UI translation keys, voice fallback and cache invalidation, event selection, filters, previews, and character dialogue selectors and bindings. Its temporary files are independent of your game installation.

Also run these in the relevant game build:

1. Test previews, the hideout, and two consecutive raids. Open and close inventory and Escape while a timed caption is active.
2. Compare broadcast, voice, and channel toggles. Watch for duplicate views, unintended fallback, queue and capacity reporting, and stale caption progress.
3. Switch Chinese, English, and Russian. Reload a changed file and verify the reported source.
4. Use an actual custom bot and a stock bot that share a voice. Test one character override and one missing entry. For explicitly registered characters, verify removal and raid cleanup.
5. Separately test Fika host and peer playback with player, teammate, and AI speakers.

See [diagnostics](../docs/DIAGNOSTICS.en.md) for the report to collect.
