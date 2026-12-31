# 更新记录

## [2.4.4 · SPT 4.1.x 专用适配 / SPT 4.1.x only](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/tag/2.4.4-spt-4.1.x)

- 增加可选的 [Volcano's subtitle fika addons 1.0.0](docs/FIKA.md)，使用 Fika 2.4.x 公开接口区分 AI、Boss 随从、队友与玩家 Scav。支持观战视角与重连后的发声者更新。单机本体保持独立。
- 普通字幕、弹幕和 3D 气泡共用发声者判断。去重时核对发声对象、语音事件和录音编号，避免同编号的不同角色互相吞掉台词。
- 按 4.1 录音核对中、英、俄声线，补入 575 条、修正 83 条，完善 110 个语音事件的默认文本和 7 个声线别名。文本数量按语言分别计算，尚未逐句听译校对。
- 感谢 **CafeinSquirrel** 指出 Tagilla 喊自己名字时英文字幕误显为 “TOGETHER!” 的问题，已改为 “TAGILLA!”。
- 俄语界面支持为三个显示频道分别选择俄文字体，未选择时沿用西文字体。

### English

- [Volcano's subtitle fika addons 1.0.0](docs/FIKA.md) is an optional client download for Fika 2.4.x. It uses public player data for AI, guards, teammates and player Scavs, follows spectator mode and updates speaker bindings on reconnect.
- All three channels share one speaker identity. Duplicate detection includes the speaker, trigger and clip so that two actors can say the same line.
- Added 575 lines and corrected 83 across Chinese, English and Russian. Covered 110 fallback events and seven voice aliases using the 4.1 recording inventory. The new text still needs a line-by-line review against the original audio.
- Thanks to **CafeinSquirrel** for reporting that Tagilla's shout was captioned “TOGETHER!” in English. It now reads “TAGILLA!”.
- Each channel can use its own Russian font when Russian is selected. Leaving it blank keeps your Western font.

## 2.4.3 · SPT 4.1.7

- 维护 SPT 4.1.7 的 Mono 版本。5.0.0 使用单独的 IL2CPP 安装包。
- 在菜单分批预编译语音解析、三频道投递与特效方法，减少首句集中初始化的工作。
- 在持续 15–25 FPS 且没有字幕播放时分批推进准备工作，并跳过未启用的频道和特效。避免字体查找失败后每隔约十秒重复扫描。
- 加强界面关闭和对象回收时的状态恢复。调试工具可为三个频道随机套用特效，并在性能报告中检查首次投递前的准备进度。

## 2.4.2

- 针对首次显示字幕和多人同时说话时的卡顿，减少重复的语音解析、字体查找、文字测量和特效更新。普通字幕、弹幕与 3D 气泡共用批量补字逻辑。
- 在菜单空闲时分批准备常用字形，预读角色分类、已有过滤规则和玩家修改的台词。进入战局后分帧准备字幕行和气泡，减少首次显示时集中创建对象的开销。
- 新增默认关闭的性能诊断。可在 F9「测试/调试」采样并手动导出本地 JSON，分别查看语音回调、频道接收、文字排版和游戏更新间隔。[诊断指南](docs/DIAGNOSTICS.md#性能诊断)
- F9「应用」按钮增加动画与结果提示，支持简体中文、英文和俄文。
- SPT 5.0 BE 安装包随附托管版 `BepInEx/plugins/Newtonsoft.Json.dll` 和许可证。其他三个版本的依赖保持不变。

[GitHub 中英文发布说明](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/tag/2.4.2)

## 2.4.1

- 修复自由视角模组关闭战局 HUD 画布时普通字幕和弹幕一起消失的问题。默认独立显示，可在 F9「兼容与联动」开启「跟随战局 HUD 隐藏」，同时隐藏三个频道。
- 在「常规 → 听力与距离」新增「距离计算基准」。自动模式识别自由视角和观战，支持手动选择玩家角色或当前摄像机。摄像机模式沿用各频道固定范围，暂停动态听力。
- 统一语音过滤、距离数字和 3D 气泡可见性使用的观察位置。增加 CineKit 和 Fika 的状态识别，并处理观战时战局界面整体停用的情况。
- 减少密集对话时的渲染开销。移除每行字幕触发的全局画布刷新，合并布局更新，减少弹幕排队、气泡测量与字体查找的重复工作。启动和切换语言时在后台预读当前语言的台词。

[GitHub 发布说明](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/tag/2.4.1)

## 2.4.0

- 重做 F9 设置界面。分区管理常规、显示样式、台词、动效与预设，并提供场景预览、HUD 定位及应用设置。
- 台词管理支持跨声线搜索、最近出现、个人修改和通用候选预览。语音触发器可在保留单条过滤规则的情况下切换为只显示通用台词。
- 普通字幕、弹幕和 TMP 3D 气泡支持逐句、逐词特效。新增可预览的内置动效和 C# 自定义特效注册接口，附墨滴示例。
- F9 可分享与载入样式、台词与特效包、三频道过滤规则。个人数据迁入 `BepInEx/plugins/subtitle/user/`，冲突的旧副本归档。
- 更新中英俄界面资源。精简开发者接入文档，详细格式和排查步骤移至 AI 指南。

[GitHub 发布说明](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/tag/2.4.0)

## 2.3.0

- 字幕、弹幕和 3D 气泡分别增加可折叠的 AI 角色开关。普通 Scav、Boss 小弟等类型可单独隐藏。
- 第三方 AI 可复用原版音频并显示专属台词。支持 JSONC 类型／昵称匹配及客户端 Profile ID 注册。提供 BlackGoons、维尔薇和脚本对白等示例。
- 字体选择兼容 Custom UI Fonts、Volcano Font Replacer 和字幕本地字体。默认使用「塔科夫战术」预设，启用动态听力、字幕和 3D 气泡，关闭弹幕、双语和距离标签。
- 更新中英俄台词资源。角色台词缺失时只查当前语言的通用表。F8 导出报告逐项列出失败的 Trigger 和 NetId。
- 插件 GUID 改为 `com.volcano.subtitle`，保留旧依赖入口。玩家台词覆盖、布局和特效规则迁往 `BepInEx/subtitle/`。F12 仅在中文界面语言下显示中文。
- GitHub 安装包以英文为新配置默认语言，保留中英俄切换。首页、开发者接入和 AI 使用文档提供中英两版。

[英文发布说明](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/tag/v2.3.0)

## 2.2.1

- 修复单行字幕已经超出屏幕、却低于超长台词字数阈值时没有滚动的问题。关闭自动换行且开启「超长滚动显示」时，台词长度上限设为 0 也会按排版宽度判断是否滚动。滚动继续跟随语音时长。
- 修复打开背包或 ESC 后返回战局时正在显示的普通字幕丢失的问题。界面重建后从原播放进度接续，已播完的字幕会跳过，离开战局时清空记录。
- 新增火山字幕扩展教程、音频与台词 JSONC 的 AI 说明书和操作指南，以及将 F8 导出 WAV 或同名 TXT/SRT 整理成台词 JSONC 和校对表的脚本。

[完整发布说明](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/tag/2.2.1)

## 2.2.0

- 5.0 BE 接管开局视频、剧情、录音、商人及实验室原生字幕，保留游戏时间轴，并让普通字幕按需避让。4.1 Mono 新增 VisitAPI 联动，可独立调整字体、背景、偏移和逐字显示。
- 字幕、弹幕和 3D 气泡新增独立的「双语字幕（WIP）」设置，按实际声线、事件和 NetId 查找原文。随包目前仅部分英语角色有对应台词，商人原文独立读取。可在台词编辑器管理原声语言。
- 新增开火／开镜隐藏或降低不透明度，三个频道可独立选择。新配置默认启用字幕和 3D 气泡，关闭弹幕。
- F9 数字框支持直接输入。布局编辑器支持板块与选项折叠分组、拖拽、改名、可见级别及 JSON 模板。
- 单语和双语长句按语音时长同步滚动，重排字幕后保留播放进度。5.0 BE 修正高清气泡头部跟随和升采样投影。
- 5.0 BE 新增对话接口 v5，可分别交付主字幕与原文，保留旧回调方式。

[完整发布说明](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/tag/2.2.0)

## 2.1.0

- 新增按耳机、听力和状态调整接收范围。三个频道可独立选择动态或固定距离。
- 新增高清 3D 气泡、短淡入淡出、近距离隐藏和远距离缩放。
- 普通字幕支持台词片段特效和手抖、眩晕、脑震荡、耳鸣状态效果。开放本机第三方台词 API。
- 新增 F8 Bot 语音播放、窗口拖拽与缩放、Alt 调试光标，以及 F9 的进阶和开发者开关。
- 普通字幕、弹幕和 3D 气泡支持独立选择中文和西文字体，可直接读取 TTF 和 OTF。
- 修复 F9 切换字体时预览区可能出现字幕和弹幕重叠的问题。
- F9 的可折叠设置默认收起，色板保留在标题行，展开后可调整 RGBA 分量。
- F9 新增台词自定义修改界面，按语音事件折叠条目，支持搜索、预览、新增、覆盖和恢复原文。可编辑不同语言的台词并分别保存，沿用已有中文修改。
- 台词控制与台词自定义修改界面统一折叠按钮、列表层级和选中样式。
- 同一声语音的三个显示渠道共用选词结果。修正预览中的 PMC 与 Scav 名称开关，并隐藏不适用的阴影与广播色彩选项。
- 5.0 BE 实验包更新到 EFT `1.3.5.1-48982-6fb17acb` 与 .NET 10 环境。

[完整发布说明](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/tag/2.1.0)

## 2.0.2

本节以 GitHub 上一次正式发布 2.0.0 为对比基准。

### 本地化与台词资源

- 新增并同步中英俄界面语言表，支持设置、预览和调试工具即时刷新。
- 补充缺漏的 AI 角色标识，更新部分声线文本和语言资源。逐句翻译覆盖因语言和声线而异。

### 修复

- 退局补丁跳过空玩家，场景清理沿用共享字幕管理器逻辑。
- 弹幕待发队列最多保留 32 条。积压时优先保留新的台词，单条生成失败时记录日志并继续处理。

- 实验室广播同时遵守频道总开关与广播开关。
- 统一预览和战斗 UI 的字幕管理器引用与复用；立即释放退休单例，防止旧界面关闭时误删已迁移的字幕。
- 缺失/损坏声线缓存加载失败结果，语言切换或手动重载后重新尝试。
- 广播改用 JSON 解析，支持转义文本和字段顺序变化，重载/清理时重置组合序列。
- JSONC 处理连续反斜杠、注释间隔及未结束的块注释。

### 界面与诊断

- 扩展语音浏览、试听、声线导出与导出报告，新增实时事件和语言资源诊断。

- 本地化预设操作提示、默认预设显示名、测试占位文本、导出错误与导出报告。
- 补齐中文语言表原先依赖代码默认文本的键，同步维护中英俄界面键和占位符。
- 诊断状态在实际投递后记录，区分已接收、已排队、过滤、丢弃及异常；各频道分别处理投递异常。
- 增加字幕行、弹幕队列、3D 角色数量和日志抑制计数。
- 默认关闭逐语音距离日志，对详细日志及重复异常限频。
- 诊断事件页最多每 0.25 秒刷新一次；资源页不再随语音事件反复读盘，语言切换后刷新面板文本。

### 构建与资料

- Mono 与 5.0 BE IL2CPP 由同一份主线源码构建并分别打包。
- Mono 六种配置分别打包，支持显式关闭本机部署。
- 添加独立回归工具、README、构建说明、本地化说明、诊断说明和发布步骤。
- 5.0 BE 提供 IL2CPP 实验包。实机加载、字幕显示和 Fika 验证按目标版本进行。

## 2.0.0 发布后的历史源码记录

以下为提交日期。

- 2026-09-24：声线文本修复更新（`8b6aa6f`）。
- 2026-08-14：多语言本地化与 Debug 板块拓展（`4cf6a29`）。
- 2026-08-11：GUI 预览本地化热生效修复、英文设置界面及 AI 类型补充。

更早版本的发布记录尚未整理，不将无法核实的发布日期补写为历史事实。
