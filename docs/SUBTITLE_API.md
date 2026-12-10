# 第三方字幕接口与示例

**简体中文** · [English](SUBTITLE_API.en.md) · [项目首页](../README.md)

先看**谁在播放这句语音**。角色通过游戏语音系统说话，字幕会自动查表。剧情脚本自行播放音频，由脚本在音频开始时投递字幕。下表按当前源码列出支持范围，使用发布包时请核对该版 DLL 是否包含所需接口。

| 你的场景 | 接入方式 | SPT 范围 | 独立示例 |
| --- | --- | --- | --- |
| 一套新声线，所有使用者说同样的台词 | `voices/<VoiceKey>.jsonc`，按事件和录音编号匹配 | 3.11、4.0、4.1、5.0 BE | [维尔薇声线包与录音索引](../examples/HeadVoiceSelector-VillV/README.md) |
| 自制 Boss 借用原版声线，需要专属台词 | `characters/<modId>/<characterId>.jsonc`。纯服务端用客户端可见的类型或类型＋固定昵称，双端还可按 `ProfileId` 注册 | 同上 | [BlackGoons 两个角色](../examples/BlackGoons-CharacterDialogue/README.md) · [字段与实例注册](CHARACTER_DIALOGUE.md) |
| 动画、电台或剧情脚本主动播放对白 | 在 Unity 主线程调用 `SubtitleApi.TryShowDialogue`，显示在本机普通字幕频道 | 同上 | [播放一句剧情对白](../examples/ScriptedDialogue.md) |
| 自己的界面只想查某条录音的台词 | `PhraseSubtitle.GetSubtitleForChannel` 返回文本，沿用频道过滤和声线回退 | 同上 | [按编号查询台词](../examples/VoiceLookup.md) |
| 给整句或关键词加抖动、乱码或模糊 | 普通字幕读取特效规则，也可随剧情调用传入 `DialogueEffect` | 同上 | [给关键词加特效](../examples/DialogueEffects.md) |
| 内容包已通过 VisitAPI 显示对白 | 使用内置 VisitAPI 联动，在 F9 开启接管 | 4.1，需 VisitAPI | [验证 VisitAPI 联动](../examples/VisitAPI.md) |
| 自己的商人或剧情窗口需要接收原生字幕 | `DialogueCaptionSession` v5 将主文本和可选原文交给窗口绘制 | 仅 5.0 BE | [窗口接收与释放字幕](../examples/NativeCaptionPresenter.md) |

**安装与验证。** 两种台词表都放在客户端的 `BepInEx/plugins/subtitle/locales/<语言>/` 下（中文 `ch`、英文 `en`、俄文 `ru`）。保存后在 F9 选对应语言、重载本地化资源，再让实际角色发声。诊断里看到 `VOICE` 表示命中声线的精确录音，`CHARACTER` 表示命中角色专属表。[从 F8 导出或手写台词](VOICE_PACK_TUTORIAL.md) · [诊断与回退](DIAGNOSTICS.md)

**C# 与联机。** 插件 GUID 为 `com.volcano.subtitle`，引用目标构建的 `Subtitle.dll`。语音表可以供三个频道使用。Fika 中，接收端需要安装相应资源。脚本对白须在每个需要显示的客户端调用，显式角色绑定也须在各接收端注册。
