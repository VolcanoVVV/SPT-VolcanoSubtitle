# Volcano Subtitle · Fika Addons

**1.0.0 · SPT 5.0 IL2CPP**　[安装与验证](../docs/FIKA.md) · [开发手册](../BUILDING.md) · [字幕本体](../Subtitle/)

这里独立维护 Fika 客户端扩展。它读取 Fika 提供的玩家事件、AI 标记、同步角色和观战状态，向本体提供信息。字幕渲染、台词和设置由 [Subtitle](../Subtitle/) 维护。扩展无需服务端组件，不打包 Fika 或字幕本体。

| 组件 | 正式版范围 |
| --- | --- |
| 字幕本体 | `>=2.4.4 <2.5.0` |
| Fika 客户端 | `>=3.0.0 <4.0.0` |

提交适配时请使用 Fika 公开接口。Fika 修复版本通常无需同步发布 Addons。若公开事件、方法签名或同步语义变化，请先复核本目录中的角色与事件测试。扩展单独维护版本号。

从仓库根目录运行下列命令。默认引用本体工程，也可指定 `-p:SubtitleCorePath=...` 使用已发布的 Subtitle.dll。扩展包只包含 `BepInEx/plugins/subtitle/Volcano.Subtitle.Fika.dll`。

```powershell
dotnet build FikaAddons/Subtitle.Fika.csproj -c Release -t:Package "-p:SptGamePath=D:\Games\SPT 5.0" "-p:FikaCorePath=D:\Fika\BepInEx\plugins\Fika\Fika.Core.dll"
dotnet run --project FikaAddons/Tests/Coop.csproj -c Release
```

## English

This independently versioned client add-on reads public Fika player events, replicated roles and camera state. The [core](../Subtitle/) owns rendering and dialogue. Keep Fika API changes and tests here. The add-on archive contains one DLL and requires the core and Fika to be installed separately.

Run the commands above from the repository root. You can pin a released core with `-p:SubtitleCorePath=...`. Stable Fika 3.x bug-fix releases usually need no add-on update when the public interfaces stay compatible. Review changed event signatures or replication behavior before widening the version ranges. See [testing and limitations](../docs/FIKA.md) and the [build guide](../BUILDING.en.md).
