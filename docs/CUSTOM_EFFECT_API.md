# 自定义字幕特效 · Custom subtitle effects

[简体中文](#简体中文) · [English](#english)

## 简体中文

2.4.0 允许其他 BepInEx 插件给普通字幕、弹幕和 TMP 头顶气泡添加自己的文字特效。玩家在 F9 的台词特效编辑器里可以选中一句话或一个词来使用。

1. 引用目标 SPT 版本的 `Subtitle.dll`，声明依赖 `com.volcano.subtitle`。
2. 继承 `CustomSubtitleEffect`，在 Mono 的 `Awake` 或 IL2CPP 的 `Load` 调用 `SubtitleEffects.Register`，给效果分配一个带命名空间的稳定 ID。
3. 安装扩展 DLL，在 F9 → 台词管理 → 特效 → 扩展特效选择刚注册的效果、调整参数并预览。

从 [墨滴示例](../examples/CustomEffect/InkDrop.cs) 开始。完整回调、参数格式和注意事项见 [AI 技术参考](ai-integration/CUSTOM_EFFECTS.md)。

## English

Starting in 2.4.0, BepInEx plugins can add effects to on-screen subtitles, scrolling captions, and TMP overhead bubbles. Players can preview an effect and apply it to a whole line or selected words in F9.

1. Reference `Subtitle.dll` for your target SPT build and declare a dependency on `com.volcano.subtitle`.
2. Extend `CustomSubtitleEffect` and call `SubtitleEffects.Register` with a stable namespaced ID from `Awake` on Mono or `Load` on IL2CPP.
3. Install the extension DLL and open **F9 → Dialogue Manager → Effects → Extension Effects** to select, configure, and preview the effect.

Start with the [Ink Drop example](../examples/CustomEffect/InkDrop.cs). See the [AI technical reference](ai-integration/CUSTOM_EFFECTS.md) for callbacks, parameter formats, and pitfalls.
