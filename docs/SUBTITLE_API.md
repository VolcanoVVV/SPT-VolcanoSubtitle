# 第三方字幕接入

**简体中文** · [English](SUBTITLE_API.en.md)

| 想实现什么 | 从哪里开始 |
| --- | --- |
| 给自制声线添加字幕 | 用 `voices/<VoiceKey>.jsonc` 按语音事件和录音编号填台词。[制作教程](VOICE_PACK_TUTORIAL.md) |
| 让自制 Boss 复用现有录音，显示自己的字幕 | 添加角色专属 JSONC，按角色类型、昵称或实例匹配。[角色台词](CHARACTER_DIALOGUE.md) |
| 给电台、剧情或动画配字幕 | 播放音频时调用 `SubtitleApi.TryShowDialogue`。[电台示例](../Subtitle/examples/ScriptedDialogue.md) |
| 在自己的界面显示现有录音的字幕 | 用 `PhraseSubtitle.GetSubtitleForChannel` 查文字。[查询示例](../Subtitle/examples/VoiceLookup.md) |
| 给一句话或一个词加特效 | 用内置效果规则，或注册自己的 C# 效果。[规则示例](../Subtitle/examples/DialogueEffects.md) · [自定义特效](CUSTOM_EFFECT_API.md) |
| 给 5.0 的商人或剧情窗口接入原生对白字幕 | 用 `DialogueCaptionSession` 接收主字幕和有数据时的原文。[窗口示例](../Subtitle/examples/NativeCaptionPresenter.md) |

JSONC 放在客户端的 `BepInEx/plugins/subtitle/locales/<语言>/`。添加后在 F9 重载本地化资源。写 C# 插件时引用目标 SPT 构建的 `Subtitle.dll`，依赖 GUID 为 `com.volcano.subtitle`。在 Fika 中，想显示字幕的客户端需要装对应资源，脚本对白也由各客户端接收事件并调用接口。

兼容性、匹配顺序和排查步骤，见 [AI 接入指南](AI_GUIDE.md) · [技术参考](ai-integration/REFERENCE.md)。
