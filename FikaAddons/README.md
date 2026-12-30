# Volcano's subtitle fika addons

<p align="center">
  <img src="../docs/assets/volcano-subtitle-fika-addons.png" alt="Volcano's subtitle fika addons — Fika coffee cup with a volcano and sound waves" width="192">
</p>

<p align="center">
  <strong>Scav or boss guard? See who's shouting in Fika raids, even while spectating.</strong>
</p>

**1.0.0 · SPT 5.0 IL2CPP** · [Download / 下载扩展](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/download/2.4.4/VolcanoSubtitle-Fika-Addons-1.0.0-SPT-5.0.zip) · [English](#english) · [简体中文](#简体中文) · [Installation / 安装与验证](../docs/FIKA.md)

## English

**Volcano's subtitle fika addons** is a client-side add-on for [Volcano's Subtitle](https://sp-mod.com/mod/3586/volcanos-subtitle). It uses Fika’s role data to help you tell a boss guard from a regular Scav. In automatic distance mode, subtitles follow your camera when you spectate or use freecam.

On **SPT 5.0**, install [Fika 3.x](https://github.com/project-fika/Fika-Plugin/releases) and [Volcano's Subtitle 2.4.4](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/tag/2.4.4) first. Then merge the add-on’s `BepInEx` folder into your game directory. Each player who wants the add-on installs it locally, including the host if they play. No server installation is required.

Only in-game voice lines played on your client get subtitles. **VOIP is not transcribed.**

---

## 简体中文

**Volcano's subtitle fika addons** 是[火山家的实时字幕](https://sp-mod.com/mod/3586/volcanos-subtitle)的 Fika 联机扩展。它会读取 Fika 同步的角色信息，帮你分清喊话的是普通 Scav 还是 Boss 随从。开启自动距离模式后，观战或使用自由视角时，字幕会根据当前相机的位置计算距离。

在 **SPT 5.0** 上，先安装 [Fika 3.x](https://github.com/project-fika/Fika-Plugin/releases) 和[字幕本体 2.4.4](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/tag/2.4.4)，再将扩展包里的 `BepInEx` 文件夹合并到游戏根目录。需要使用扩展的玩家在各自的客户端安装，参与战局的房主也一样。服务端无需安装。

只为本机实际播放的游戏台词显示字幕，**不转写玩家语音聊天（VOIP）**。

---

## Compatibility / 兼容范围

| Component / 组件 | Stable versions / 正式版范围 |
| --- | --- |
| Volcano's Subtitle / 字幕本体 | `>=2.4.4 <2.5.0` |
| Fika client / Fika 客户端 | `>=3.0.0 <4.0.0` |

Tested offline with Fika 3.0.0. Live co-op raids have yet to be tested. Fika patches generally work without an add-on update if the public APIs and role data stay compatible. [Testing and limitations](../docs/FIKA.md#english)

已使用 Fika 3.0.0 进行离线验证，尚未实测多人战局。只要公开接口和角色同步方式保持兼容，Fika 的小版本修复通常无需同步更新扩展。[测试与限制](../docs/FIKA.md#识别和边界)

## Development / 开发

This client add-on has its own version and release cycle. Keep public Fika API integration and tests here. The [core](../Subtitle/) handles subtitle rendering, settings and dialogue. Run the commands below from the repository root. To build against a released `Subtitle.dll`, pass `-p:SubtitleCorePath=...`. [Build guide](../BUILDING.en.md)

扩展独立维护版本号。本目录负责 Fika 公开接口适配与测试，字幕渲染、设置和台词由[本体](../Subtitle/)维护。若事件、方法签名或角色同步方式发生变化，请复核角色与事件测试。从仓库根目录运行以下命令，默认引用本体工程，也可通过 `-p:SubtitleCorePath=...` 指定已发布的 `Subtitle.dll`。[开发手册](../BUILDING.md)

```powershell
dotnet build FikaAddons/Subtitle.Fika.csproj -c Release -t:Package "-p:SptGamePath=D:\Games\SPT 5.0" "-p:FikaCorePath=D:\Fika\BepInEx\plugins\Fika\Fika.Core.dll"
dotnet run --project FikaAddons/Tests/Coop.csproj -c Release
```

**ZIP contents / 扩展包内容**

`BepInEx/plugins/subtitle/Volcano.Subtitle.Fika.dll`
