# SPT 5.0 BE（IL2CPP）开发版

**简体中文** · [English](README.en.md)

本工程使用主线的共享字幕源码。当前编译使用 SPT 5.0.0 BE、EFT 客户端 `1.3.5.1-48982-6fb17acb`、Unity 6000.5.7f1、BepInXDX 6.0.0-be.59 及 .NET 10 的本机程序集。

## 构建和打包

安装 .NET 10 SDK 后，在仓库根目录执行：

```powershell
dotnet build IL2CPP/Subtitle.IL2CPP.csproj -c Release
dotnet build IL2CPP/Subtitle.IL2CPP.csproj -c Release -t:Package
```

用实际安装目录覆盖工程中的本地默认路径。构建时可传入 `"-p:SptGamePath=D:\Games\SPT 5.0"`。先让相应游戏安装生成 `BepInEx/interop`。本工程引用安装中的 SPTushonka Reflection 和托管 Newtonsoft.Json 13.x。默认从 `BepInEx/plugins/Newtonsoft.Json.dll` 读取托管库，也可以传入 `"-p:ManagedJsonPath=完整路径"`。测试安装所用的 BepInEx 也须能加载这份托管库。互操作程序集里的同名 DLL 提供的是 IL2CPP 游戏类型。

打包输出在 `ReleasePackages/Release-5.0-IL2CPP/BepInEx/plugins/subtitle`，包含字幕 DLL、语言、预设和台词过滤文件。构建和打包只读取游戏目录。测试安装时，将打包输出里的 `BepInEx` 复制到目标 5.0 BE 安装，若目标已有自定义语言、预设和过滤文件，复制时保留这些文件。

## 实验包状态

2.2.1 的验证记录见 [发布说明](../docs/RELEASE_NOTES_2.2.1.md)。完整的跨场景长跑和 Fika 主客机仍需实机验证。

## 游戏内验证

开发版可在「F9 → 字幕 - 通用 → 接管游戏原生字幕」切换渲染方式，默认开启。原生剧情、旁白及录音字幕沿用游戏本身的字幕开关、语言和时间轴。接管会抑制原生字幕字形和字幕容器的背景，在原生字幕节点下用一组标准 Unity UI 控件呈现文字与背景。排版时用同一组字形边界计算背景，字幕不可见、切到 ESC 菜单或开局视频结束后整组关闭。普通语音只在可见字幕区域相交时向上避让。

接管时会识别原生字幕开头带冒号及粗体或颜色标签的角色名。游戏提供台词键时，还会用本机 SPT 数据库的中、英、俄本地化文件校对同键台词，例如给保留了角色名标记但缺少冒号的台词补齐分隔符。识别出的角色名使用「旁白 角色颜色」，关闭「显示说话者」可隐藏。没有可识别角色的台词直接用「旁白 文本颜色」显示原文。

1. 查看 `BepInEx/LogOutput.log`，确认加载 `Volcano-Subtitle`，且字幕语音、广播和战斗界面的补丁安装无报错。
2. 在主菜单按 F9 打开设置和字幕预览。进入离线战局，听一条 AI 台词并检查字幕、弹幕和 3D 气泡。验证藏身处以及连续进出两次战局。
3. 分别测试实验室广播、字体和预设切换、F8 调试面板与声线试听。联机环境可用时，再验证 `PlayDirect` 远端语音和去重。

## 共享源码与版本专用代码

字幕、弹幕、3D 气泡、设置和语言数据共用主线源码。5.0 BE 的构建配置、插件初始化和战斗界面补丁位于 `IL2CPP/`。共用功能在主线修改一次，提交前同时构建对应的 Mono 和 IL2CPP 工程。
