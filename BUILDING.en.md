# Development handbook

[简体中文](BUILDING.md) · **English**

[Build and deploy Mono](#build-and-deploy-mono) · [Build 5.0](#build-50) · [Automated regression](#automated-regression) · [Client verification](#client-verification) · [Package and release](#package-and-release)

This branch maintains the Mono core for 3.11, 4.0 and 4.1. `FikaAddons/` targets SPT 4.1 only. Active 5.0 development is on [main](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/tree/main). The 5.0 instructions below are historical.

## Build and deploy Mono

Use .NET Framework 4.7.1 reference assemblies and check the game paths in `Subtitle.csproj`. Use the appropriate `Debug-3.11`, `Debug-4.0`, `Debug-4.1`, or corresponding `Release-*` configuration. Plain `Debug` and `Release` use the 4.1 references.

```powershell
# Build only
dotnet build Subtitle.csproj -c Release-4.1 -p:DeployToGame=false

# Build and deploy to the configured test game
dotnet build Subtitle.csproj -c Debug-4.1
```

Deployment updates `BepInEx/plugins/subtitle/Subtitle.dll` and fills in missing locales, presets, and filters. To refresh existing resource files, back up edits and merge the matching package's resources.

## Fika for SPT 4.1

A normal solution build only builds the core. The companion requires BepInEx 5, the SPT 4.1 game references and the official Fika 2.4.x `Fika.Core.dll`. Build against 2.4.0, then verify the same binary against the other patches. A DLL from an extracted archive works without installing Fika. Omit `SubtitleCorePath` to build the local Release-4.1 core automatically with deployment disabled. Use separate empty package roots.

```powershell
$spt = 'D:\Games\SPT-4.1'
$fika = 'D:\Reference\Fika-2.4.0\BepInEx\plugins\Fika\Fika.Core.dll'
$coreRoot = Join-Path $PWD 'ReleasePackages\core-41'
$addonRoot = Join-Path $PWD 'ReleasePackages\addon-41'
$core = Join-Path $coreRoot 'BepInEx\plugins\subtitle\Subtitle.dll'
$addon = Join-Path $addonRoot 'BepInEx\plugins\subtitle\Volcano.Subtitle.Fika.dll'

dotnet build Subtitle.csproj -c Release-4.1 -t:Package -p:DeployToGame=false "-p:GameVersionPath=$spt" "-p:PackageRoot=$coreRoot"
dotnet build FikaAddons/Subtitle.Fika.csproj -c Release -t:Package "-p:SptGamePath=$spt" "-p:FikaCorePath=$fika" "-p:SubtitleCorePath=$core" "-p:PackageRoot=$addonRoot"

dotnet run --project Tests/Regression.csproj -c Release
dotnet run --project FikaAddons/Tests/Coop.csproj -c Release
dotnet run --project FikaAddons/Tests/Coop.csproj -c Release "-p:FikaSource=D:\Reference\Fika-Plugin-2.4.7"
dotnet run --project FikaAddons/Verification/ApiCheck.csproj -c Release "-p:SptGamePath=$spt" -- "$spt" "$core" "$addon" "$fika"
```

`Coop` and `ApiCheck` use .NET 8. The optional `FikaSource` points to an official source checkout. This compiles the upstream event dispatcher and phrase packet against simulated game and network boundaries. `ApiCheck` uses the local BepInEx metadata API, checks public Fika references and EFT patch signatures, and prepares the extension's methods. Run a separate process per client version. Package only the companion output's `BepInEx` folder. Do not redistribute game or Fika assemblies. [Installation and co-op verification](docs/FIKA.md)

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

See [diagnostics](docs/DIAGNOSTICS.en.md), [UI localization](docs/LOCALIZATION.en.md), and the [third-party API](docs/SUBTITLE_API.en.md).

## Package and release

```powershell
dotnet msbuild Subtitle.csproj -t:Package -p:Configuration=Release-4.1 -p:DeployToGame=false
dotnet build IL2CPP/Subtitle.IL2CPP.csproj -c Release -t:Package
```

Pass `-p:SubtitleInitialLanguage=ch` to build a Chinese-default package. Standard builds start in English and existing installs keep the saved language.

Mono writes to `ReleasePackages/<configuration>/`. IL2CPP writes to `ReleasePackages/Release-5.0-IL2CPP/`. In both cases the plugin is under `BepInEx/plugins/subtitle/`. Packaging writes files to a directory. The `build-all.bat` helper packages the six Mono configurations and then builds FontReplace using that project's own settings.

1. Align plugin metadata, the home page, the change log, and the Git tag. Run the regression suite and build each target separately.
2. Verify each packaged DLL hash and confirm the presence of the license, locales, presets, and phrase filters. Use fresh output directories.
3. Record tested SPT, EFT, and Fika builds and the scenarios covered. Use a clean SPT 5.0 installation to check dependencies and real dialogue playback.
4. Zip each target's own `BepInEx` tree, for example `VolcanoSubtitle-<version>-SPT-<target>.zip`. Check the archive contents and hashes. Keep private settings, logs, WAV exports, and debug output out of the package.
5. Write the GitHub Release notes with changes, install and backup instructions, and verification scope. Store the release artifacts and link the release from the [change log](CHANGELOG.md).
