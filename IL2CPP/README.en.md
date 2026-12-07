# SPT 5.0 BE (IL2CPP) development build

[简体中文](README.md) · **English**

The current project references EFT `1.3.5.1-48982-6fb17acb`, Unity `6000.5.7f1`, BepInXDX `6.0.0-be.59`, and .NET 10.

## Build and dependencies

Use a BE installation that has already generated `BepInEx/interop`. Pass `-p:SptGamePath=<game directory>` if your installation differs from the project default. The project references SPTushonka Reflection and a managed Newtonsoft.Json 13.x assembly. At build time it defaults to `BepInEx/plugins/Newtonsoft.Json.dll`; `ManagedJsonPath` can select another compatible managed DLL. At runtime the loader must resolve a compatible managed assembly. The same name under `BepInEx/interop` refers to the game interop assembly.

```powershell
dotnet build IL2CPP/Subtitle.IL2CPP.csproj -c Release
dotnet build IL2CPP/Subtitle.IL2CPP.csproj -c Release -t:Package
```

Merge the `BepInEx` tree under `ReleasePackages/Release-5.0-IL2CPP` into the test installation. Preserve user locale files, presets, and filter rules when updating.

## Verify in game

1. In `BepInEx/LogOutput.log`, check that Volcano Subtitle loads and installs voice, broadcast, and battle UI patches.
2. Test the F9 preview, then trigger an AI line in the hideout and in a raid. Check subtitles, scrolling comments, and 3D bubbles, and repeat entry and exit.
3. Test announcements, preset changes, F8 export/audition, and the native subtitle takeover. That feature follows the game's locale and timing for story, trader, and recording cues.
4. In a supported Fika setup, check host and peer `PlayDirect` captions and deduplication.

Runtime support should be reported for the tested build. See the [release notes](../docs/RELEASE_NOTES_2.2.1.md) and [third-party API](../docs/SUBTITLE_API.en.md).
