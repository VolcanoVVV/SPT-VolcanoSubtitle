# Build, deploy, and package

[简体中文](BUILDING.md) · **English**

Mono and IL2CPP use the same repository and share caption, UI, and rendering source. Each build references assemblies from its target game installation.

## Mono (SPT 3.11, 4.0, 4.1)

The Mono project uses .NET Framework 4.7.1 reference assemblies. Check the game paths in `Subtitle.csproj` before building.

```powershell
dotnet build Subtitle.csproj -c Release-4.1 -p:DeployToGame=false
dotnet msbuild Subtitle.csproj -t:Package -p:Configuration=Release-4.1 -p:DeployToGame=false
```

Use the matching `Debug-*` or `Release-*` suffix for each SPT version. Plain `Debug` and `Release` refer to 4.1. Omitting `DeployToGame=false` on a build writes the DLL to the configured test installation and fills in missing resource files. Packaging writes into `ReleasePackages/<configuration>/BepInEx/plugins/subtitle` and leaves compression to the release process.

## IL2CPP (SPT 5.0 BE)

```powershell
dotnet build IL2CPP/Subtitle.IL2CPP.csproj -c Release
dotnet build IL2CPP/Subtitle.IL2CPP.csproj -c Release -t:Package
```

Use the .NET 10 SDK and a matching BE installation. Set `SptGamePath` when needed. Output goes to `ReleasePackages/Release-5.0-IL2CPP`. See [IL2CPP setup](IL2CPP/README.en.md) for dependencies and [regression checks](Tests/README.en.md) for validation.
