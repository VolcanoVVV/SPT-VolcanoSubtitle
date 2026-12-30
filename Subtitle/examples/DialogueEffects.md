# 关键词特效 / Keyword effects

**中文**　给[电台示例](ScriptedDialogue.md)里的 “north gate” 加模糊效果。在 `BepInEx/plugins/subtitle/user/effects/Volcano.Subtitle.Effects.jsonc` 中保存以下数组。已有文件时，将规则追加到现有数组。

**English**　To blur “north gate” in the [radio example](ScriptedDialogue.md), save the array below in `BepInEx/plugins/subtitle/user/effects/Volcano.Subtitle.Effects.jsonc`. If the file exists, append the rule to its array.

```jsonc
[
  {
    "sourceModId": "author.story",
    "lineId": "intro.contact",
    "effect": "Blur",
    "match": "north gate",
    "occurrence": 1
  }
]
```

**验证 / Verify**　在 F9 启用普通字幕和台词特效，重新加载本地化资源，然后播放电台示例。只有第一次出现的 “north gate” 应变模糊。

Enable subtitles and dialogue effects, reload localization resources in F9, and play the radio example. Only the first “north gate” should blur.

| 按需调整 / Options | 写法 / Value |
| --- | --- |
| 效果 / Effect | `Shake`、`Garble`、`Blur` |
| 应用于整句 / Whole line | 省略 / omit `match` |
| 匹配所有出现位置 / All occurrences | `occurrence: 0` |
| 匹配游戏语音 / Target a game clip | 用 / use `voiceKey`, `trigger`, `netId` in place of `sourceModId`, `lineId` |
| 限制语言或角色 / Restrict by locale or role | `language` (e.g. `en`), `role` (e.g. `bossTagilla`) |

在 F9 的「台词管理」选择「特效」，用左侧的开关启用特效。颤抖、乱码、模糊、文字样式、波浪、逐字抖动、脉冲缩放和呼吸淡化各有一个独立作用范围，可以叠加。选择「指定词句」后拖选文字，点击「使用选中」，也可以直接输入。颤抖和乱码支持短暂播放或持续至台词结束。关闭循环后，预览结束时会用金色标出所选目标。通用台词可逐条预览，规则跟随实际选用的文本，同时适用于普通字幕、弹幕和 3D 气泡。关闭某项并保存会移除对应规则。

In F9, select a line in **Dialogue Manager**, open **Effects** and turn on an effect in the list. Shake, glitch, blur, text style, wave, letter jitter, pulse and breathing fade each have an independent target and can be combined. Choose **Word or phrase**, then drag over the text and click **Use selection**, or type a phrase. Shake and glitch can run briefly or until the line ends. Turn looping off to see the selected target in gold after playback. Shared rules follow the chosen entry in subtitles, scrolling comments and 3D bubbles. Turning off an effect and saving removes its rule.

[接口总览](../../docs/SUBTITLE_API.md) · [API overview](../../docs/SUBTITLE_API.en.md)
