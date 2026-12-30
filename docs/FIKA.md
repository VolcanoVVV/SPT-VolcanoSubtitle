# Volcano's subtitle fika addons 1.0.0 · SPT 5.0

## 安装

需要联机字幕的玩家，包括在本机游玩的房主，先安装 [Fika](https://github.com/project-fika/Fika-Plugin/releases) 和 [字幕本体 2.4.4](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/download/2.4.4/VolcanoSubtitle-2.4.4-SPT-5.0.zip)，再安装 [Volcano's subtitle fika addons 1.0.0](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/download/2.4.4/VolcanoSubtitle-Fika-Addons-1.0.0-SPT-5.0.zip)。单机玩家只需本体。SPT 服务端和没有画面的专用主机无需安装字幕。请遵守服务器的模组校验规则。

1. 退出游戏，备份配置、`user/`、预设和直接改过的语言文件。分别将两个压缩包的 `BepInEx` 合并到游戏根目录。
2. 确认 `BepInEx/plugins/subtitle/` 下有本体的 `Subtitle.dll`、`Volcano.Subtitle.Json.dll` 和扩展的 `Volcano.Subtitle.Fika.dll`。扩展包只提供最后一个文件。
3. 启动后在 BepInEx 日志中查找 `Fika client enabled`。如出现 `Fika detected without an active`，本次使用游戏原有的角色信息。请核对两份插件的版本和安装位置。
4. 切回单机时，退出游戏，将 `Volcano.Subtitle.Fika.dll` 移出插件目录。保留本体、语言文件和玩家数据。

## 兼容范围

| 依赖 | Addons 1.0.0 接受的正式版 | 离线验证 |
| --- | --- | --- |
| Volcano Subtitle | `>=2.4.4 <2.5.0` | 2.4.4 |
| Fika 客户端 | `>=3.0.0 <4.0.0` | 官方 3.0.0 |
| SPT | 5.0 IL2CPP | 5.0.0，EFT 48982 |

普通修复更新只要保留所用公开接口，通常无需更新 Addons。若 Fika 删除事件、修改方法签名或改变角色同步方式，扩展可能需要调整。版本号符合范围只能通过加载器的版本检查。对 3.0.1 和 3.1.0 的验证使用了与 3.0.0 接口相同、仅版本元数据不同的本地副本，未使用未发布版本的真实代码。

## 识别和边界

房主使用 FikaBot 识别本地 AI。加入端用 ObservedPlayer 的 IsObservedAI 区分 AI 和真人，再读取同步的 Profile.Info.Settings.Role。三个字幕频道和调试列表使用同一分类。自定义 RoleType.jsonc 的 Kind 优先，Big Pipe 与 Birdeye 保持 Goons 分类，真人 Scav 不受 AI 开关影响。角色资料缺失时暂显 AI，下一句会重读。没有发声者实体时不能定位头顶气泡。上游已把角色写成 assault 时，客户端无法可靠还原随从身份。

自动距离模式使用 Fika 的观察者和自由视角状态。手动指定玩家或相机时保留原设置。只能为本机实际播放的游戏语音生成字幕。扩展不发送网络消息，不转写 VOIP，也无法恢复未发到本机的语音。

离线测试覆盖角色分类、角色重建、连接清理、语音接收和相机选择，尚未实测多人战局。若需现场排查，打开 F9 调试工具的语音事件日志，查看 `[SubtitleNet]` 中的 `actor=ObservedBot`、`aiType=followerBully` 和 `kind=BossFollower`。公开日志前请遮盖昵称等个人信息。详见[开发手册](../BUILDING.md)。

## English

Install [Fika](https://github.com/project-fika/Fika-Plugin/releases) separately. Each player who wants co-op integration, including a playing host, installs [Volcano Subtitle 2.4.4](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/download/2.4.4/VolcanoSubtitle-2.4.4-SPT-5.0.zip) first and [Volcano's subtitle fika addons 1.0.0](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/download/2.4.4/VolcanoSubtitle-Fika-Addons-1.0.0-SPT-5.0.zip) second. Back up edited resources and user data before merging the two `BepInEx` folders into the game directory. Solo players need only the core. The SPT server and headless host need no subtitle files. Respect server mod validation rules.

The add-on supplies only `BepInEx/plugins/subtitle/Volcano.Subtitle.Fika.dll`. Place it beside `Subtitle.dll` and `Volcano.Subtitle.Json.dll`. Look for `Fika client enabled` in the client log. To return to solo play, close the game and move only the add-on DLL outside the plugins directory.

Addons 1.0.0 accepts stable Fika `>=3.0.0 <4.0.0` and subtitle core `>=2.4.4 <2.5.0` on SPT 5.0. Patch releases normally need no new add-on if the public APIs and behavior remain compatible. Offline validation used official Fika 3.0.0. The 3.0.1 and 3.1.0 checks used copies with version metadata changed and identical APIs. They test version binding only. Live co-op raids have not been tested.

The add-on reads Fika’s observed AI flag and replicated role for all three caption channels and the debug list. Player Scavs stay human. Big Pipe and Birdeye remain Goons. Automatic distance mode recognizes spectator and free camera states. A missing actor cannot anchor a 3D bubble. A role transmitted as assault cannot reliably be recovered as a follower. The add-on uses local game phrase playback, sends no packets and cannot transcribe VOIP or recover missing audio. See the [build guide](../BUILDING.en.md) for tests.

## Source references

- The [client player list](https://github.com/project-fika/Fika-Plugin/blob/0f60ec2abd12c6a6e80fe1903b3bf04e96ee50a4/Fika.Core/UI/Custom/ListPlayer.cs#L84-L94) distinguishes observed AI from host AI. [ObservedPlayer](https://github.com/project-fika/Fika-Plugin/blob/0f60ec2abd12c6a6e80fe1903b3bf04e96ee50a4/Fika.Core/Main/Players/ObservedPlayer.cs#L357) receives the observed AI flag.
- The [profile serializer](https://github.com/project-fika/Fika-Plugin/blob/0f60ec2abd12c6a6e80fe1903b3bf04e96ee50a4/Fika.Core/Networking/EFTSerializationExtensions.cs#L3767-L3791) transmits the role. The [phrase receiver](https://github.com/project-fika/Fika-Plugin/blob/0f60ec2abd12c6a6e80fe1903b3bf04e96ee50a4/Fika.Core/Networking/Packets/Player/Common/SubPackets/PhrasePacket.cs#L24-L29) invokes EFT playback for active, living actors.
- The inspected [Fika server raid setup](https://github.com/project-fika/Fika-Server-CSharp/blob/deed9fea05c032d30a0720296d757035b9f13f98/FikaServer/Overrides/Services/StartLocalRaidOverride.cs#L210-L222) adjusts bot hostility. No server code is included in this package.
