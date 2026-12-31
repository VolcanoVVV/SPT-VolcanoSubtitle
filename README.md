# 火山家的实时字幕 · Volcano Subtitle

**简体中文** · [English](README.en.md)

<p align="center">
  <img src="docs/assets/volcano-subtitle-avatar.png" alt="火山、声波与双行字幕" width="192">
</p>

在 SPT 中，把玩家、AI 和实验室广播的语音显示为字幕。角色说话时，模组按实际播放的录音查找本地台词，可显示为屏幕字幕、弹幕或头顶 3D 气泡。界面支持中、英、俄三种语言，逐句翻译的覆盖度随声线和语言而异。

## [2.4.4 · SPT 4.1.x 专用适配](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/tag/2.4.4-spt-4.1.x)

[下载字幕本体 2.4.4](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/download/2.4.4-spt-4.1.x/VolcanoSubtitle-2.4.4-SPT-4.1.x.zip) · [下载可选 Fika 扩展 1.0.0](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/download/2.4.4-spt-4.1.x/VolcanoSubtitle-Fika-Addons-1.0.0-SPT-4.1.x.zip) · [SPT 5.0 下载页](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/tag/2.4.4)

本次更新仅适用于 **SPT 4.1.x**（EFT 0.16.9.40743，Mono），本机验证基准为 SPT 4.1.7。新安装默认英文，按 F9 可切换。

**单机只装本体。** 使用 Fika 2.4.x 的玩家可以在本体上加装 [Volcano's subtitle fika addons 1.0.0](docs/FIKA.md)。扩展区分 Boss 随从与玩家 Scav，观战时支持按摄像机距离过滤。安装 4.1 对应的两个包即可，5.0 的 DLL 无法混用。

中、英、俄台词按 4.1 的录音编号补齐。每种语言核对了 16,107 个编号，新增文本尚未逐句听译校对。切换为俄语后，可为三个显示频道分别设置俄文字体。留空时沿用西文字体。

## 安装与第一次使用

1. 退出游戏，从发布页下载与 SPT 对应的包。3.11、4.0、4.1 使用各自的 Mono 包。5.0 正式版请选用对应的 IL2CPP 包，保留 `subtitle` 目录内的 `Subtitle.dll` 和 `Volcano.Subtitle.Json.dll`。[下载与版本说明](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases)
2. 将包内的 `BepInEx` 合并到游戏根目录，确认存在 `BepInEx/plugins/subtitle/Subtitle.dll`。更新前备份自定义台词、预设、过滤规则、`BepInEx/config/com.volcano.subtitle.cfg` 和 `BepInEx/plugins/subtitle/user/`。
3. 启动游戏按 **F9**，在右下角 **Language** 旁直接点击语言名。新配置默认使用「塔科夫战术」，开启普通字幕、3D 气泡和动态听力，弹幕可在 F9 单独开启。

从 5.0 BE 升级时，请勿把旧包的 `BepInEx/plugins/Newtonsoft.Json.dll` 带入正式版。若已安装，确认它来自旧字幕包且没有其他模组依赖后，备份到游戏目录外并移出插件目录。保留游戏生成的 `BepInEx/interop` 文件。

如果字幕设置或调试窗口遮挡画面，按 **Ctrl + Shift + F9** 可收起本模组的窗口并释放输入。这个组合键固定生效，无需开启调试。详见[界面恢复与诊断](docs/DIAGNOSTICS.md)。

个人数据存放在 BepInEx/plugins/subtitle/user/，其中 dialogue 保存自定义台词，effects 保存手写和编辑器特效规则。首次启动会先迁移 BepInEx/subtitle/ 中的旧数据，再迁移 config 中的旧版字幕 JSON。目标文件已存在时，旧副本归入 user/archive/，不会覆盖当前文件。主配置仍在 BepInEx/config/。

FontReplace 是可选字体包。卸载前请备份插件目录中的个人数据、预设和修改过的资源，再移除 BepInEx/plugins/subtitle/。源码与发布包的功能差异可对照[更新记录](CHANGELOG.md)。

## 常用操作

| 我想做什么 | 在哪里操作 |
| --- | --- |
| 调整样式或战斗时的显示 | F9 → 常规 → 快速设置可改字号、位置和频道开关。右侧场景同步预览，顶栏「应用」保存当前配置。「常规」集中管理听力、战斗显示、双语和主播模式。「显示样式」按频道调整排版、动效与角色颜色。双语副行需要对应录音的原文。 |
| 自由视角下查看字幕 | F9 → 常规 → 听力与距离 → 距离计算基准。默认自动识别。若自由视角未被识别，可选「当前摄像机」。摄像机模式沿用各频道固定距离，暂不应用动态听力。隐藏游戏 HUD 时需要保留字幕，请关闭「跟随战局 HUD 隐藏」。 |
| 查看台词特效 | F9 → 特效 → 特效试映可对比三种频道。台词管理中的单句特效会跟随实际选中的文本，作用于普通字幕、弹幕和 3D 气泡。玩家状态特效仅作用于普通字幕。 |
| 改一句台词 | F9 → 台词管理 → 全部台词。按关键词跨声线搜索，或从「最近出现」选择本次游戏中的可编辑台词。个人覆盖按语言保存，可在「我的修改」中恢复。标有「随机 × N」的通用台词每次抽取一条。点击编号只预览，保存自定义文本会用一条固定字幕替代整组，换行仍属于同一条。 |
| 保存或载入分享预设 | F9 → 预设。可以分享样式、台词与特效包或三频道显示规则。[目录与文件格式](docs/PRESET_SHARING.md) |
| 排查字幕出现时的卡顿 | 在 **F9 → 系统 → 界面与操作** 开启开发者模式，进入 **测试/调试 → 性能诊断** 采样并导出 JSON。[性能诊断指南](docs/DIAGNOSTICS.md#性能诊断) |
| 试听、导出或排查缺字幕 | 开启开发者模式和「测试/调试 → 启用开发者工具」，进藏身处或战局按 **F8**。战局内可用「让 Bot 播放」，再到 F9 查看「实时事件与资源诊断」。[排查指南](docs/DIAGNOSTICS.md) |

## 制作与开发

- [自定义特效接口与示例](docs/CUSTOM_EFFECT_API.md)
- **给自己的 Mod 接字幕** — 先选接入方式，再打开对应示例。涵盖独立声线、共享声线的 Boss、剧情、特效和商人窗口。[第三方接口与示例](docs/SUBTITLE_API.md)
- **把录音或角色资料交给 AI 做台词** — 按任务准备材料，复制委托模板即可开始。[AI 使用指南](docs/AI_GUIDE.md)
- **维护字幕项目** — [构建与测试](BUILDING.md) · [界面翻译](docs/LOCALIZATION.md) · [更新记录](CHANGELOG.md) · [许可证](LICENSE.txt)
