# Development handbook

[简体中文](BUILDING.md) · **English**

The `main` branch targets SPT 5.0 IL2CPP. Use [4.1-legacy](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/tree/4.1-legacy) for maintenance of earlier Mono builds.

## Build 5.0

Build baseline includes SPT `5.0.0-RELEASE`, EFT `1.3.5.48982`, Unity `6000.5.7f1`, BepInXDX `6.0.0-be.94`, Il2CppInterop `1.6.26`, and .NET 10. For a fresh install, run the game once through the SPT launcher. Wait for the loader to generate `BepInEx/interop`, exit the game, then build with the .NET 10 SDK. Do not reuse interop assemblies from an older BE install.

```powershell
dotnet build Subtitle/IL2CPP/Subtitle.IL2CPP.csproj -c Release
```

Pass `"-p:SptGamePath=D:\Games\SPT 5.0"` to use another install. The project requires SPTushonka Reflection. NuGet restores Newtonsoft.Json 13.0.3 on first build. The default is the managed netstandard2.0 assembly. Use `ManagedJsonPath` to select another compatible signed 13.x assembly. The build rejects the game interop DLL under `BepInEx/interop`.

The 5.0 loader searches plugins before interop. At build time Mono.Cecil creates a private `Volcano.Subtitle.Json.dll` from the verified managed input, leaving the NuGet original intact. The `Package` target puts the private library, `Newtonsoft.Json.LICENSE.txt`, and `Subtitle.dll` together under `subtitle`. Use a fresh package directory to avoid shadowing the game's interop types with the old shared library.

Merge the generated package's `BepInEx` into the matching test game, preserving personal resources and settings. See the [2.4.4 release notes](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/tag/2.4.4) for the tested scope.

### Building Volcano's subtitle fika addons separately

The solution builds the subtitle core by default. The `Subtitle/` and `FikaAddons/` projects package to separate roots. The add-on normally references the core project. Pass `-p:SubtitleCorePath=...` to build against a released Subtitle.dll. When publishing the add-on, compile against the minimum supported core and official Fika.Core.dll. Validate API compatibility separately from the declared version ranges. See [installation and limitations](docs/FIKA.md).

```powershell
$fika = "D:\Fika\BepInEx\plugins\Fika\Fika.Core.dll"
$game = "D:\Games\SPT 5.0"
dotnet build Subtitle/IL2CPP/Subtitle.IL2CPP.csproj -c Release -t:Package "-p:SptGamePath=$game"
dotnet build FikaAddons/Subtitle.Fika.csproj -c Release -t:Package "-p:SptGamePath=$game" "-p:FikaCorePath=$fika"
dotnet run --project FikaAddons/Tests/Coop.csproj -c Release
# Optional upstream integration, using a local Fika-Plugin v3.0.0 or dev-5.0 checkout
dotnet run --project FikaAddons/Tests/Coop.csproj -c Release "-p:FikaSource=D:\Source\Fika-Plugin"
dotnet run --file Subtitle/Tests/CheckIl2CppPackage.cs -- "$game" "ReleasePackages/Release-5.0-IL2CPP" "ReleasePackages/Release-5.0-FikaAddons" "$fika"
```

## Automated regression

Package the core first. From the repository root, run the regression suite against the packaged JSON library.

```powershell
dotnet run --project Subtitle/Tests/Regression.csproj "-p:SubtitleJsonPath=$PWD/ReleasePackages/Release-5.0-IL2CPP/BepInEx/plugins/subtitle/Volcano.Subtitle.Json.dll"

# After packaging 5.0, check game and plugin types, JSON isolation and all three locales with the .NET 10 SDK
dotnet run --file Subtitle/Tests/CheckIl2CppPackage.cs -- "D:\Games\SPT 5.0" "ReleasePackages/Release-5.0-IL2CPP"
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
dotnet build Subtitle/IL2CPP/Subtitle.IL2CPP.csproj -c Release -t:Package
```

Pass `-p:SubtitleInitialLanguage=ch` to build a Chinese-default package. Standard builds start in English and existing installs keep the saved language.

`build-all.bat` packages the core. When the `FikaCorePath` environment variable is set, it also produces `ReleasePackages/Release-5.0-FikaAddons/` separately. The script does not deploy to the game.

1. Align plugin metadata, the home page, the change log, and the Git tag. Run the regression suite and build each target separately.
2. Verify the core DLLs, licenses, locales, presets and filters. The add-on archive must contain only `BepInEx/plugins/subtitle/Volcano.Subtitle.Fika.dll`. Check both hashes.
3. Record tested SPT, EFT, and Fika builds and the scenarios covered. Use a clean SPT 5.0 installation to check dependencies and real dialogue playback.
4. Zip each target's own `BepInEx` tree, for example `VolcanoSubtitle-<version>-SPT-<target>.zip`. Check the archive contents and hashes. Keep private settings, logs, WAV exports, and debug output out of the package.
5. Write the GitHub Release notes with changes, install and backup instructions, and verification scope. Store the release artifacts and link the release from the [change log](CHANGELOG.md).
