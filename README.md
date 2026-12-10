# 火山家的实时字幕 · Volcano Subtitle

**简体中文** · [English](README.en.md)

<p align="center">
  <img src="docs/assets/volcano-subtitle-avatar.png" alt="火山、声波与双行字幕" width="192">
</p>

在 SPT 中，把玩家、AI 和实验室广播的语音显示为字幕。角色说话时，模组按实际播放的录音查找本地台词，可显示为屏幕字幕、弹幕或头顶 3D 气泡。界面支持中、英、俄三种语言，逐句翻译的覆盖度随声线和语言而异。

当前版本为 **2.3.0**。GitHub 安装包的新配置默认使用英文，可在 F9 切换语言。

## 安装与第一次使用

1. 退出游戏，从发布页下载与 SPT 对应的包。3.11、4.0、4.1 使用各自的 Mono 包。5.0 BE 使用实验版 IL2CPP 包，并需要可加载的托管 Newtonsoft.Json 13.x。[下载与版本说明](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases)
2. 将包内的 `BepInEx` 合并到游戏根目录，确认存在 `BepInEx/plugins/subtitle/Subtitle.dll`。更新前备份自定义台词、预设、过滤规则、`BepInEx/config/com.volcano.subtitle.cfg` 和 `BepInEx/subtitle/`。
3. 启动游戏按 **F9**，选择语言。新配置默认使用「塔科夫战术」，开启普通字幕、3D 气泡和动态听力，弹幕可在 F9 单独开启。

FontReplace 是可选字体包。卸载时移除 `BepInEx/plugins/subtitle/` 即可，个人配置可保留。源码与发布包的功能差异可对照[更新记录](CHANGELOG.md)。

## 常用操作

| 我想做什么 | 在哪里操作 |
| --- | --- |
| 调整样式或战斗时的显示 | F9 分频道设字体、颜色、位置。「通用」里可设置开火/开镜时隐藏或淡化，以及双语字幕。双语副行需要对应录音的原文。 |
| 改一句台词 | F9 → 通用 → 台词自定义修改界面。按声线和事件找到台词，保存为当前所选编辑语言的个人覆盖。 |
| 重排设置项 | F9 → 界面 → 开发者模式 → 编辑选项布局。拖动 ≡ 排序或移入分组，保存并应用。导出的模板在 `BepInEx/subtitle/Volcano.Subtitle.Layouts/`。 |
| 试听、导出或排查缺字幕 | 开启开发者模式和「测试/调试 → 启用开发者工具」，进藏身处或战局按 **F8**。战局内可用「让 Bot 播放」，再到 F9 查看「实时事件与资源诊断」。[排查指南](docs/DIAGNOSTICS.md) |

## 制作与开发

- **给自己的 Mod 接字幕** — 先选接入方式，再打开对应示例。涵盖独立声线、共享声线的 Boss、剧情、特效和商人窗口。[第三方接口与示例](docs/SUBTITLE_API.md)
- **把录音或角色资料交给 AI 做台词** — 按任务准备材料，复制委托模板即可开始。[AI 使用指南](docs/AI_GUIDE.md)
- **维护字幕项目** — [构建与测试](BUILDING.md) · [界面翻译](docs/LOCALIZATION.md) · [更新记录](CHANGELOG.md) · [许可证](LICENSE.txt)
