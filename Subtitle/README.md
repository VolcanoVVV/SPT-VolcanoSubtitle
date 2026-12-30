# Volcano Subtitle · 字幕本体

**2.4.4 · SPT 5.0 IL2CPP**　[安装](../README.md) · [开发](../BUILDING.md) · [Fika 扩展](../FikaAddons/)

这里维护普通字幕、弹幕、3D 气泡、台词管理和字幕 API。本体不引用 Fika.Core.dll，单机玩家只安装本体。修改语音分类时请保留未安装扩展的处理路径。涉及 Fika 客户端类型的代码放在相邻的 FikaAddons 项目中。

| 目录 | 范围 |
| --- | --- |
| `IL2CPP/`、`Patch/`、`Utils/` | 游戏事件、本地语音、角色信息和通用接口 |
| `SettingsUI/`、`SubtitleUI/`、`World3D/` | F9、字幕、弹幕和头顶气泡 |
| `locales/`、`presets/` | 三语语言文件、按声线划分的台词、默认表和样式 |
| `Tests/`、`examples/` | 回归测试、5.0 语音清单和第三方接入示例 |

以下命令从仓库根目录执行。`Tests/VoiceCoverage.48982.json` 记录本版本实际挂接的语音编号。整数代表从零起连续编号的数量，数组代表非连续编号。更新游戏资源时需重新核对清单和三语默认表。

```powershell
dotnet build Subtitle/IL2CPP/Subtitle.IL2CPP.csproj -c Release -t:Package "-p:SptGamePath=D:\Games\SPT 5.0"
```

## English

The core project owns caption rendering, F9, voice matching, translations and the public subtitle API. It builds without Fika. Keep Fika-specific types and events in [FikaAddons](../FikaAddons/), which has its own release cycle. Run the command above from the repository root. See the [build guide](../BUILDING.en.md) and [integration examples](examples/).

The recording inventory in `Tests/VoiceCoverage.48982.json` records the actual voice-bank keys. An integer is a count of consecutive IDs starting at zero. Arrays list sparse IDs. Recheck the inventory and all three fallback tables after a game data update.
