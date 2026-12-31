# Volcano's subtitle fika addons · SPT 4.1.x

| Package / 安装包 | Target / 使用环境 | Contents / 内容 |
| --- | --- | --- |
| [VolcanoSubtitle-2.4.4-SPT-4.1.x.zip](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/download/2.4.4-spt-4.1.x/VolcanoSubtitle-2.4.4-SPT-4.1.x.zip) | All SPT 4.1 clients / 单机、联机通用 | `Subtitle.dll`, locales, presets and filters / 本体、语言包、预设与过滤表 |
| [VolcanoSubtitle-Fika-Addons-1.0.0-SPT-4.1.x.zip](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/download/2.4.4-spt-4.1.x/VolcanoSubtitle-Fika-Addons-1.0.0-SPT-4.1.x.zip) | Optional for Fika 2.4.x / 联机可选 | `BepInEx/plugins/subtitle/Volcano.Subtitle.Fika.dll` |

## 安装与排查

1. 退出游戏，备份 `BepInEx/plugins/subtitle/user/`、直接改过的台词文件、过滤表、预设和 `BepInEx/config/com.volcano.subtitle.cfg`。先安装 4.1 本体并更新随包的 `locales`，再合并扩展里的 `BepInEx`。单机只装本体。
2. Fika 由玩家按服务器要求另行安装。扩展只装在需要字幕的游戏客户端，房主参与游玩时也按客户端安装。专用服务器和无头主机无需安装。请勿混用 SPT 5.0 / Fika 3.x 的文件。
3. 在 `BepInEx/LogOutput.log` 搜索 `Fika client enabled`。若找不到，检查是否存在两份同名 DLL、缺少 Fika、用了旧字幕本体或混装了 5.0 包。只装本体时仍可按 EFT 原生资料识别角色。
4. F9 → 常规 → 听力与距离 → 距离计算基准选「自动」。观战时按摄像机到说话者的距离和各频道的固定上限过滤。手动选择的基准优先。要在隐藏战局 HUD 时继续显示字幕，请关闭「跟随战局 HUD 隐藏」。
5. 排查误分类时，请提供 SPT、Fika 和字幕版本，说明房主或客户端、地图和角色，并附对应的 `[SubtitleNet]` 或 `[SubtitleDbg]` 日志行。可先隐去昵称。详见[诊断说明](DIAGNOSTICS.md)。

只有本机实际播放的游戏台词能触发字幕。扩展不转写 VOIP，不发送额外数据包，也不修改服务器。没有可靠发声者时不会把气泡挂到同编号的其他玩家头上。卸载扩展只需在游戏关闭时移出 `Volcano.Subtitle.Fika.dll`。

## Installation and troubleshooting

Back up edited files, presets, filters, `user/` and your BepInEx configuration. Close the game and merge the core package's `BepInEx` folder into the game root. Include the updated `locales`. Players using the server's approved Fika 2.4.x client can then merge the add-on in the same way. A playing host installs it locally too. Dedicated servers and headless hosts need no subtitle files. Use only packages for SPT 4.1.

Look for `Fika client enabled` in `BepInEx/LogOutput.log`. If missing, check for duplicate DLLs, missing dependencies, an outdated core or mixed SPT versions. Use automatic distance in F9 to follow the spectator camera with per-channel range limits. An explicit distance setting takes priority. Disable HUD-linked hiding to keep captions visible when the battle UI is hidden.

Only scripted lines played by your game can trigger subtitles. This add-on sends no packets and does not transcribe VOIP. If a role looks wrong, include the SPT, Fika and subtitle versions, whether you hosted, the map and the matching `[SubtitleNet]` or `[SubtitleDbg]` log entry. Redact player names before sharing. [Diagnostics](DIAGNOSTICS.en.md)

## 验证范围 / Verification

- 本机游戏基准为 SPT 4.1.7、EFT 0.16.9.40743、BepInEx 5。扩展按 [Fika 2.4.0](https://github.com/project-fika/Fika-Plugin/releases/tag/v2.4.0) 编译。通过 BepInEx 元数据与公开接口检查，并在独立 Unity 工程中用同一 DLL 逐个测试至 [2.4.7](https://github.com/project-fika/Fika-Plugin/releases/tag/v2.4.7)。场景、角色资料和播放回调为测试输入，未进行双人联网实测。
- The same binary was checked with the eight official Fika 2.4.0–2.4.7 client assemblies against SPT 4.1.7. Offline checks include BepInEx metadata, a simulated follower, three caption channels, duplicate suppression and event cleanup. No live multiplayer session was run. Future patches still need API checks.
- 联机验收建议由两名玩家分别核对房主与队友呼喊、玩家 Scav、Boss 随从、仅关闭某一频道的 Scav、死亡观战以及断线重连。每次发声各频道只显示一次，回到下一局不应出现上一局的角色。
- In a live raid compare host and client callouts, a player Scav and a boss guard. Disable AI Scav captions on one channel only. Check the spectator camera after death and reconnect into another raid. Each enabled channel should show one line per playback with the correct owner.

## Official interfaces / 官方接口

The companion observes [player lifecycle events](https://github.com/project-fika/Fika-Plugin/blob/v2.4.7/Fika.Core/Main/Players/FikaPlayer.cs), [replicated AI state](https://github.com/project-fika/Fika-Plugin/blob/v2.4.7/Fika.Core/Main/Players/ObservedPlayer.cs) and the [public event dispatcher](https://github.com/project-fika/Fika-Plugin/blob/v2.4.0/Fika.Core/Modding/FikaEventDispatcher.cs). The core keeps its normal EFT audio hooks. The [official phrase packet](https://github.com/project-fika/Fika-Plugin/blob/v2.4.7/Fika.Core/Networking/Packets/Player/Common/SubPackets/PhrasePacket.cs) already calls the game's `PlayDirect` method. The companion does not patch Fika or read private Fika fields.
