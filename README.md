# Volcano Subtitle / 火山家的实时字幕

**简体中文** · [English](README.en.md)

<p align="center">
  <img src="docs/assets/volcano-subtitle-avatar.png" alt="Volcano Subtitle 头像，橙色火山、声波与双行字幕" width="256">
</p>

为 SPT 游戏内角色语音显示字幕，提供普通字幕、弹幕和头顶 3D 气泡，以及实验室广播字幕。文本通过语音事件、声线和剪辑编号匹配本地资源；本项目不包含语音识别或在线机器翻译。

当前源码版本为 **2.2.1**。更新内容见 [更新记录](CHANGELOG.md)，安装包见 [GitHub Releases](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases)。

## 版本与依赖

| 项目 | 说明 |
| --- | --- |
| SPT | Mono 构建支持 3.11、4.0、4.1。另有 [5.0 BE（IL2CPP）实验构建](IL2CPP/README.md)。请选择与本机版本对应的包 |
| BepInEx、SPT 客户端依赖 | 使用对应 SPT 安装自带版本 |
| FontReplace | 可选，字幕可读取其字体资源包；不使用字体包时可用系统/游戏字体回退 |
| Fika | 已有远端语音播放适配；仍需在实际主机、客户端环境验证 |
| 界面语言 | `ch` 中文、`en` 英文、`ru` 俄文；角色台词完整度因语言而异 |

实际适用范围以发布说明里的实测版本为准。

## 安装、更新与卸载

1. 退出游戏，选择匹配 SPT 版本的 Release 包，例如 `Release-4.1`。
2. 将包中的 `BepInEx` 目录合并到游戏根目录。
3. 确认文件位于 `BepInEx/plugins/subtitle/Subtitle.dll`，同目录应有 `locales/`、`presets/` 和 `PhraseFilter.jsonc`。
4. 启动游戏。日志应出现 Volcano-Subtitle 的加载信息。

更新前备份 `BepInEx/config/Volcano.Subtitle.cfg`，以及自行修改的 `locales/`、`presets/`、`PhraseFilter.jsonc`。新包会覆盖同名资源文件；不要同时安装多个版本的 `Subtitle.dll`。

卸载时移除 `BepInEx/plugins/subtitle`。配置文件可以保留，重新安装后继续使用。用户另行安装的 FontReplace 由用户单独管理。

## 使用

- **F9**：打开/关闭图形设置窗口；热键可配置。
- 在设置中分别启用字幕、弹幕、3D 气泡，调整角色、距离、字体、颜色、背景、位置和显示数量。
- 预设需要点击“应用”；保存预设时同名文件会覆盖。
- 台词过滤面板按频道、声线、事件和 NetId 控制显示规则。
- 「F9 → 通用 → 台词自定义修改界面」可选择台词语言，按声线查找，再展开语音事件选择台词。也可搜索触发器、NetId 或正文，编辑后预览、保存或恢复原文。保存 `General` 会替换该声线在此触发器下的通用候选。
- 自定义台词按语言保存为 `BepInEx/config/Volcano.Subtitle.Dialogue.<语言代码>.json`，已有中文修改继续使用 `Volcano.Subtitle.Dialogue.ch.json`。编辑器的语言选择只决定编辑和保存的语言。游戏内台词继续跟随「通用 → 语言」。
- 字幕、弹幕和 3D 气泡共用一次选出的文本，各频道照常执行自己的过滤规则。
- 「F9 → 通用 → 双语字幕（WIP）」分别设置字幕、弹幕和 3D 气泡的双语模式。角色按实际声线、事件和 NetId 查找原文，随包目前仅部分英语角色有对应台词。4.1 的 VisitAPI 和 5.0 BE 的原生商人对白从游戏数据读取原文，沿用普通字幕的双语设置。
- 单语和双语长句的横向滚动会跟随语音时长。双语两行共用播放进度，各自按超出窗口的距离滚动。无语音时长的字幕继续使用手动速度。
- 在「台词自定义修改界面」选中声线后可调整「原声语言」。输入自定义 `VoiceKey` 并点击搜索框旁的 `+` 可添加第三方声线。标记保存在自动生成的 `BepInEx/plugins/subtitle/VoiceLanguages.jsonc`。旧路径的文件会迁移，并保存原始备份。商人标记由其中的 `Traders` 按商人 ID 管理。
- 新配置默认启用字幕和 3D 气泡，关闭弹幕。「F9 → 通用 → 开火/开镜隐藏字幕」可分别配置三个频道，默认淡出隐藏弹幕和 3D 气泡。
- 开启开发者工具并进入藏身处/战局后，可用 **F8** 打开语音浏览面板。也可通过设置里的按钮打开语音浏览、导出和诊断工具。
- 随机字幕与弹幕测试可在菜单使用；3D 测试需要藏身处或战局。

安装了兼容的 ConfigurationManager 时，也可通过其配置界面进入图形设置；该工具的默认热键通常为 F12，以实际配置为准。

### 自定义选项布局

1. 在 **F9 → 界面** 开启「开发者模式」，点击标题栏的「编辑选项布局」。
2. 拖动行首 **≡** 调整板块或选项顺序。拖到左侧板块可跨板块移动；拖到分组中央可加入该折叠组。选中板块、分组或选项后可改名，选项还可指定普通、进阶或开发者级别。清空名称会恢复本地化名称。
3. 「保存并应用」会保存到 `BepInEx/config/Volcano.Subtitle.Layout.json`。输入模板名并点击「导出」，即可在 `BepInEx/config/Volcano.Subtitle.Layouts/` 找到可分享的 JSON。其他玩家将文件放入同一目录，导入后再保存应用。
4. 要随模组发布默认布局，将导出的 JSON 命名为 `SettingsLayout.default.json` 并放在项目根目录。打包会把它放在 `Subtitle.dll` 旁。有个人布局的玩家会继续使用自己的模板。

布局只保存板块、分组、顺序、显示名和可见级别。字幕配置值、样式预设与自定义台词分别保存。「显示进阶选项」和「开发者模式」本身保持普通级别，以便随时切换可见范围。

## 语言与字体

制作声线字幕包、批量转写 F8 导出的录音，或给自制剧情接入字幕，可从 [火山字幕扩展教程](docs/VOICE_PACK_TUTORIAL.md) 开始。

界面语言设置会同时切换界面、角色名、台词、广播和主播词表，并重载缓存。缺失角色文件优先使用当前语言的 `Default_Voice.jsonc`，必要时最终回退中文通用台词。

界面语言可用不代表每个角色都已有逐句翻译。当前中文角色资源较多，英文不完整，俄文主要使用通用台词；本轮更新不补全台词翻译。

出现方框或缺字时，先检查所选字体是否包含对应语言字形，再检查字体包路径与回退字体。配置键、声线名、事件名、文件名及自定义预设名保留原始标识，避免破坏已有配置。翻译人员说明见 [docs/LOCALIZATION.md](docs/LOCALIZATION.md)。

## 排错与反馈

字幕不显示时先检查频道总开关、距离、台词过滤、角色优先级和显示数量。实验室广播还需要开启对应的广播开关。

在图形设置的测试/调试分类打开“实时事件与资源诊断”：

- “实时事件”列出最近 200 条事件、匹配资源及频道处理结果。
- “资源检查”检查当前语言文件；点击该按钮可重新扫描。
- “复制”复制当前报告，便于提交问题。
- 修改资源后，点击“重新加载本地化资源”，包括此前缺失或损坏的文件。

日志策略、诊断状态及反馈所需信息见 [docs/DIAGNOSTICS.md](docs/DIAGNOSTICS.md)。构建方式见 [BUILDING.md](BUILDING.md)，开发回归方式见 [Tests/README.md](Tests/README.md)。

## 开发者文档

| 主题 | 简体中文 | English |
| --- | --- | --- |
| 第三方字幕 API、脚本对白与特效 | [API 文档](docs/SUBTITLE_API.md) | [API reference](docs/SUBTITLE_API.en.md) |
| 自制 Boss 复用原版音频并添加专属台词 | [角色 JSONC 接入](docs/CHARACTER_DIALOGUE.md) | [Character dialogue packs](docs/CHARACTER_DIALOGUE.en.md) |
| 交给 AI 生成、校对和部署角色 JSONC | [AI 说明书](docs/ai-character-dialogue/GUIDE.md) | [AI handoff guide](docs/ai-character-dialogue/GUIDE.en.md) |
| F8 音频导出、转写与声线字幕包 | [制作教程](docs/VOICE_PACK_TUTORIAL.md) | [Voice pack tutorial](docs/VOICE_PACK_TUTORIAL.en.md) |
| 用 AI 将录音整理成声线台词 JSONC | [格式参考](docs/ai-voice-jsonc/REFERENCE.md) · [执行指南](docs/ai-voice-jsonc/WORKFLOW.md) | [Reference](docs/ai-voice-jsonc/REFERENCE.en.md) · [Workflow](docs/ai-voice-jsonc/WORKFLOW.en.md) |
| 构建、IL2CPP、测试与发布 | [开发与维护](docs/DEVELOPING.md) | [Development and maintenance](docs/DEVELOPING.en.md) |

## 发布状态与许可

打包流程保留原目录结构，按版本和构建配置分别输出；发布流程见 [docs/RELEASING.md](docs/RELEASING.md)。Unity 场景切换、长时间运行及 Fika 主客机行为仍需实机回归，不应只凭编译结果宣布兼容。

许可证见 [LICENSE.txt](LICENSE.txt)。
