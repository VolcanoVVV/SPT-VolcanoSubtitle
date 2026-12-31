# Volcano's subtitle fika addons

<p align="center">
  <img src="../docs/assets/volcano-subtitle-fika-addons.png" alt="Volcano's subtitle fika addons" width="192">
</p>

<p align="center"><strong>Tell a boss guard from a Scav, even while spectating.</strong></p>

**1.0.0 · SPT 4.1.x · EFT 0.16.9.40743 · Fika 2.4.x · BepInEx 5 (Mono)**

[SPT 4.1.x core / 字幕本体](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/download/2.4.4-spt-4.1.x/VolcanoSubtitle-2.4.4-SPT-4.1.x.zip) · [Fika Addons / 联机扩展](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/download/2.4.4-spt-4.1.x/VolcanoSubtitle-Fika-Addons-1.0.0-SPT-4.1.x.zip) · [Release notes / 更新说明](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/tag/2.4.4-spt-4.1.x)

[English](#english) · [简体中文](#简体中文) · [Compatibility and tests / 兼容性与测试](../docs/FIKA.md)

## English

This optional client add-on for [Volcano's Subtitle](../README.en.md) reads Fika's public player data to identify replicated AI, boss guards, player Scavs and teammates. Subtitles, scrolling comments and 3D bubbles share one role decision per line. In automatic distance mode, the camera becomes the listening position while spectating.

Install the **SPT 4.1** builds of [Fika 2.4.x](https://github.com/project-fika/Fika-Plugin/releases/tag/v2.4.7) and **Volcano's Subtitle 2.4.4** first. Merge the add-on ZIP's `BepInEx` folder into the game root. Each player who wants this feature installs it locally, including a host who plays. The subtitle add-on requires no server component. Follow your server's mod rules.

The client displays scripted lines it actually plays. Live VOIP is outside its scope. To go back to the standalone subtitles, remove only `BepInEx/plugins/subtitle/Volcano.Subtitle.Fika.dll` with the game closed.

## 简体中文

这是[火山家的实时字幕](../README.md)的可选客户端扩展。它通过 Fika 公开接口区分同步过来的 AI、Boss 随从、玩家 Scav 和队友。普通字幕、弹幕和 3D 气泡对同一句话使用相同的角色判断。距离基准设为「自动」时，观战期间按摄像机位置计算听力距离。

请先安装 **SPT 4.1** 对应的 [Fika 2.4.x](https://github.com/project-fika/Fika-Plugin/releases/tag/v2.4.7) 和 **字幕本体 2.4.4**，再将扩展压缩包里的 `BepInEx` 合并到游戏根目录。需要字幕的玩家各自在客户端安装，参与游戏的房主也一样。服务器端无需安装字幕组件，请遵守房主的模组规则。

只显示客户端实际播放的游戏内置语音，不转写玩家麦克风通话。切回单机版时，退出游戏后仅移除 `BepInEx/plugins/subtitle/Volcano.Subtitle.Fika.dll`。

## Development / 开发

[Build and verify](../BUILDING.en.md#fika-for-spt-41) · [构建与验证](../BUILDING.md#spt-41-的-fika-扩展)

`FikaAddons/` contains the optional integration and its tests. The standalone project at the repository root builds without Fika. The SPT 5.0 IL2CPP implementation lives on [main](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/tree/main/FikaAddons).

`FikaAddons/` 单独维护可选扩展与测试。仓库根目录的字幕本体可独立构建。SPT 5.0 的 IL2CPP 扩展在 [main 分支](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/tree/main/FikaAddons) 维护，两套 DLL 不可混用。
