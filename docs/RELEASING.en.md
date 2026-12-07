# Release checklist

[简体中文](RELEASING.md) · **English**

1. Confirm the release version in plugin metadata, the README, change log, and Git tag.
2. Run the automated suite and build each enabled Mono and BE configuration. Follow the [build guide](../BUILDING.en.md).
3. Check each package DLL against the matching configuration and ensure the package contains locales, presets, filters, and the license. Keep private settings, recordings, logs, and local paths out of packages.
4. Run [in-game regression checks](../Tests/README.en.md). Record the exact EFT and SPT builds and which Fika roles were tested.
5. Zip each target's own `BepInEx` tree. Use a name such as `VolcanoSubtitle-<version>-SPT-<target>.zip` and verify its contents and hashes against the build.
6. Publish notes describing the changes, upgrade steps, and validation limits. Keep each target's backup and release artifact with its source tag.
