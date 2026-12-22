# Development handbook

[简体中文](BUILDING.md) · **English**

The `main` branch targets SPT 5.0 IL2CPP. Use [4.1-legacy](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/tree/4.1-legacy) for maintenance of earlier Mono builds.

## Build 5.0

Build baseline includes SPT `5.0.0-RELEASE`, EFT `1.3.5.48982`, Unity `6000.5.7f1`, BepInXDX `6.0.0-be.94`, Il2CppInterop `1.6.26`, and .NET 10. For a fresh install, run the game once through the SPT launcher. Wait for the loader to generate `BepInEx/interop`, exit the game, then build with the .NET 10 SDK. Do not reuse interop assemblies from an older BE install.

```powershell
dotnet build IL2CPP/Subtitle.IL2CPP.csproj -c Release
```

Pass `"-p:SptGamePath=D:\Games\SPT 5.0"` to use another install. The project requires SPTushonka Reflection. NuGet restores Newtonsoft.Json 13.0.3 on first build. The default is the managed netstandard2.0 assembly. Use `ManagedJsonPath` to select another compatible signed 13.x assembly. The build rejects the game interop DLL under `BepInEx/interop`.

The 5.0 loader searches plugins before interop. At build time Mono.Cecil creates a private `Volcano.Subtitle.Json.dll` from the verified managed input, leaving the NuGet original intact. The `Package` target puts the private library, `Newtonsoft.Json.LICENSE.txt`, and `Subtitle.dll` together under `subtitle`. Use a fresh package directory to avoid shadowing the game's interop types with the old shared library.

Merge the generated package's `BepInEx` into the matching test game, preserving personal resources and settings. See the [2.2.1 release notes](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/tag/2.2.1) for the tested scope.

## Automated regression

Run from the repository root with .NET SDK 8 or newer:

```powershell
dotnet run --project Tests/Regression.csproj

# After packaging 5.0, check game and plugin types, JSON isolation and all three locales with the .NET 10 SDK
dotnet run --file Tests/CheckIl2CppPackage.cs -- "D:\Games\SPT 5.0" "ReleasePackages/Release-5.0-IL2CPP"
```

The suite uses production JSONC, broadcast, voice, character binding, filtering, UI localization, and logging code with isolated test dependencies. It checks parsing, cache reload, fallback, shared line selection, and UI placeholders. Client verification covers the scenes, rendering, and Fika behavior.

## Client verification

1. Verify plugin and patch startup in `BepInEx/LogOutput.log`. Check F9 previews, the hideout, and all three caption channels in an offline raid.
2. Enter and exit consecutive raids. Open inventory or Escape during a timed caption and confirm it resumes at the correct point without a duplicate view.
3. Check broadcast and channel switches, language changes, presets, and reload of a recently added or repaired resource. Check F8 audition/export and diagnostic messages.
4. Trigger the same voice on a custom actor and its stock counterpart, confirming the override, standard fallback, unregistration, and raid cleanup.
5. Compare the queue and filtering reports under high voice density and low display capacity. Check log throttling when detailed logs are enabled. Verify local, teammate, and AI speech separately on Fika hosts and peers.
6. In 5.0, switch native subtitle takeover in F9. Check intro, narration, trader, and recording captions for the game's language, timing, speaker display, and scene cleanup.
7. Switch between English, Chinese and Russian in F9. Check the font rows for all three channels and verify white narration text in Tarkov Tactical.

See [diagnostics](docs/DIAGNOSTICS.en.md), [UI localization](docs/LOCALIZATION.en.md), and the [third-party API](docs/SUBTITLE_API.en.md).

## Package and release

```powershell
dotnet build IL2CPP/Subtitle.IL2CPP.csproj -c Release -t:Package
```

Pass `-p:SubtitleInitialLanguage=ch` to build a Chinese-default package. Standard builds start in English and existing installs keep the saved language.

Run `build-all.bat` to package the 5.0 Release build in `ReleasePackages/Release-5.0-IL2CPP/`. This does not deploy to a game.

1. Align plugin metadata, the home page, the change log, and the Git tag. Run the regression suite and build each target separately.
2. Verify each packaged DLL hash and confirm the presence of the license, locales, presets, and phrase filters. Use fresh output directories.
3. Record tested SPT, EFT, and Fika builds and the scenarios covered. Use a clean SPT 5.0 installation to check dependencies and real dialogue playback.
4. Zip each target's own `BepInEx` tree, for example `VolcanoSubtitle-<version>-SPT-<target>.zip`. Check the archive contents and hashes. Keep private settings, logs, WAV exports, and debug output out of the package.
5. Write the GitHub Release notes with changes, install and backup instructions, and verification scope. Store the release artifacts and link the release from the [change log](CHANGELOG.md).
