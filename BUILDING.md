# 开发手册

**简体中文** · [English](BUILDING.en.md)

[Mono 构建与部署](#mono-构建与部署) · [5.0 构建与依赖](#50-构建与依赖) · [自动回归](#自动回归) · [游戏内验证](#游戏内验证) · [打包与发布](#打包与发布)

本分支维护 3.11、4.0 和 4.1 的 Mono 本体。`FikaAddons/` 仅适配 SPT 4.1。当前 5.0 维护工作在 [main 分支](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/tree/main)，下方 5.0 章节为历史构建说明。

## Mono 构建与部署

支持 SPT 3.11、4.0 和 4.1，使用 .NET Framework 4.7.1 引用程序集。游戏目录在 `Subtitle.csproj` 配置。各版本使用相应的 `Debug-3.11`、`Debug-4.0`、`Debug-4.1` 或 `Release-*`。普通 `Debug`、`Release` 使用 4.1 引用。

```powershell
# 仅构建
dotnet build Subtitle.csproj -c Release-4.1 -p:DeployToGame=false

# 构建并部署到配置的本机测试目录
dotnet build Subtitle.csproj -c Debug-4.1
```

部署更新 `BepInEx/plugins/subtitle/Subtitle.dll`，语言资源、预设和过滤表只在目标缺失时补齐。对需要手动更新的资源，先备份本地修改，再从对应构建的包中合并。

## SPT 4.1 的 Fika 扩展

默认解决方案只构建本体。扩展需要 BepInEx 5、SPT 4.1 的游戏引用和官方 Fika 2.4.x 的 `Fika.Core.dll`。推荐用 2.4.0 编译，再用其他小版本逐个核对。可以直接指定解压后的文件，不必修改游戏环境。`SubtitleCorePath` 可指定已构建的 4.1 本体，不传则自动构建本分支的 Release-4.1，禁止自动部署。两个包请使用不同的空输出目录。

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

`Coop` 和 `ApiCheck` 使用 .NET 8。可选参数 `FikaSource` 指向官方源码根目录，直接编译其事件分发和语音包代码，游戏对象与网络边界由测试替身提供。`ApiCheck` 使用本机 BepInEx 读取插件元数据，检查实际引用的 Fika 公开成员、EFT 补丁签名与扩展方法加载。不同版本请在独立进程中分别运行。发布扩展时只打包扩展输出中的 `BepInEx` 目录，不分发游戏或 Fika 的程序集。[安装与联机验证](docs/FIKA.md)

## 5.0 构建与依赖

本次构建使用 SPT `5.0.0-RELEASE`、EFT `1.3.5.48982`、Unity `6000.5.7f1`、BepInXDX `6.0.0-be.94`、Il2CppInterop `1.6.26` 和 .NET 10。新安装请先通过 SPT 启动器启动一次游戏，等加载器生成 `BepInEx/interop` 后退出游戏，再用 .NET 10 SDK 构建。请勿沿用旧 BE 安装的互操作程序集。

```powershell
dotnet build IL2CPP/Subtitle.IL2CPP.csproj -c Release
```

本机目录不同时传入 `"-p:SptGamePath=D:\Games\SPT 5.0"`。工程还引用 SPTushonka Reflection。首次构建会通过 NuGet 还原 Newtonsoft.Json 13.0.3，默认使用 netstandard2.0 托管版。可通过 `ManagedJsonPath` 指定兼容的已签名 13.x 程序集。构建会拒绝游戏 `BepInEx/interop` 下的同名互操作 DLL。

5.0 加载器优先在插件目录解析同名程序集。构建时用 Mono.Cecil 将已校验的托管库生成为独立的 `Volcano.Subtitle.Json.dll`。NuGet 原件保持不变。`Package` 将专属库、`Newtonsoft.Json.LICENSE.txt` 和 `Subtitle.dll` 放在同一个 `subtitle` 目录。请使用空的打包目录，避免旧版公共库覆盖游戏的互操作类型。

5.0 打包后将包内 `BepInEx` 合并到测试游戏目录，保留已有语言资源、预设及过滤规则。2.2.1 实测范围见 [发布说明](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/tag/2.2.1)。

## 自动回归

在源码根目录使用 .NET 8 或更新的 SDK：

```powershell
dotnet run --project Tests/Regression.csproj

# 5.0 打包后检查游戏及字幕类型、依赖隔离和三种语言，使用 .NET 10 SDK
dotnet run --file Tests/CheckIl2CppPackage.cs -- "D:\Games\SPT 5.0" "ReleasePackages/Release-5.0-IL2CPP"
```

测试复用实际 JSONC、广播、声线、角色身份、过滤、界面本地化和日志代码，在临时环境中检查解析、去重与选句、缓存重载、翻译占位符、角色注册及回退。Unity 场景、实际画面和 Fika 联机在游戏内另外验证。

## 游戏内验证

1. 在 `BepInEx/LogOutput.log` 确认插件加载及补丁初始化。检查 F9 预览，从藏身处进入战局，覆盖普通字幕、弹幕和 3D 气泡。
2. 连续进出两场战局，打开背包和 ESC 后回到战斗界面，观察长台词是否按原进度恢复，以及管理器是否重复。
3. 验证广播和频道总开关。切换语言，重载新建或修复的声线文件，检查语言、预设、广播序列、导出及诊断文本。
4. 用共用声线的第三方 Bot 与原版 Bot 各触发一次，检查角色专属台词、原版回退、实例解绑和退局清理。
5. 在高密度语音及低显示容量下核对过滤、排队和拒绝状态。打开详细日志时检查限频。Fika 主机与队友客户端分别测试自己、队友和 AI 的远端语音与去重。
6. 5.0 在 F9 切换「接管游戏原生字幕」，检查开局视频、旁白、商人和录音的开关、语言、说话者与时间轴，以及关闭界面时的清理。

排查步骤见 [诊断与日志](docs/DIAGNOSTICS.md)。改界面文字见 [本地化维护](docs/LOCALIZATION.md)。第三方接入见 [字幕 API](docs/SUBTITLE_API.md)。

## 打包与发布

```powershell
dotnet msbuild Subtitle.csproj -t:Package -p:Configuration=Release-4.1 -p:DeployToGame=false
dotnet build IL2CPP/Subtitle.IL2CPP.csproj -c Release -t:Package
```

需要中文默认版时，在打包命令追加 `-p:SubtitleInitialLanguage=ch`。默认构建使用英文，已有安装继续读取玩家选定的语言。

Mono 输出到 `ReleasePackages/<配置>/`，IL2CPP 输出到 `ReleasePackages/Release-5.0-IL2CPP/`。各自的插件树始于 `BepInEx/plugins/subtitle/`。打包只生成目录。`build-all.bat` 打包六种 Mono 配置，再按 FontReplace 自己的工程配置构建该项目。

1. 同步插件版本声明、首页、更新记录和 Git 标签。运行回归并分别构建目标版本。
2. 核对每个包中的 DLL 哈希、许可证、语言、预设和台词过滤表。用独立打包目录避免旧产物混入。
3. 记录实际验证的 SPT、EFT 和 Fika 构建，以及完成的场景。5.0 用干净安装验证依赖加载和真实台词。
4. 分目标压缩各自的 `BepInEx` 树，例如 `VolcanoSubtitle-<版本>-SPT-<目标>.zip`。检查 ZIP 内容及哈希，避免加入个人配置、日志、导出音频或 Debug 文件。
5. 在 GitHub Release 正文写清变更、安装、备份方法和实测范围。保留所发布产物，并在 [更新记录](CHANGELOG.md) 链接该版本说明。
