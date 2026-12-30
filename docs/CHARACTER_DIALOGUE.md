# 角色专属台词

**简体中文** · [English](CHARACTER_DIALOGUE.en.md)

自定义 Boss 或 Bot 可以继续播放原有录音，同时显示自己的一套台词。普通字幕、弹幕和 3D 气泡共享选中的文本。

1. 在客户端的 `BepInEx/plugins/subtitle/locales/<语言>/characters/<modId>/<characterId>.jsonc` 放入台词表。`modId` 和 `characterId` 要与目录和文件名对应。
2. 用客户端可见的角色类型匹配角色。如果它和其他 Bot 共用类型，就再加上固定昵称。客户端插件也可在知道 `ProfileId` 后调用 `SubtitleApi.TryRegisterCharacter` 绑定本场实例。
3. 按 `VoiceKey → Trigger → NetId` 填台词。F9 重载语言资源后，进战局用 F8「让 Bot 播放」。诊断里出现 `CHARACTER` 表示命中专属表。

可以先运行 [BlackGoons 示例](../Subtitle/examples/BlackGoons-CharacterDialogue/README.md)，再换成自己的角色。给 AI 的 [制作流程](ai-character-dialogue/GUIDE.md) 和 [格式、回退与实例绑定参考](ai-character-dialogue/REFERENCE.md) 保留了完整细节。
