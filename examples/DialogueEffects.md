# 关键词特效 / Keyword effects

**中文**　给[电台示例](ScriptedDialogue.md)里的 “north gate” 加模糊效果。在 `BepInEx/subtitle/Volcano.Subtitle.Effects.jsonc` 中保存以下数组。已有文件时，将规则追加到现有数组。

**English**　To blur “north gate” in the [radio example](ScriptedDialogue.md), save the array below in `BepInEx/subtitle/Volcano.Subtitle.Effects.jsonc`. If the file exists, append the rule to its array.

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

也可以在 F9 台词过滤面板的普通字幕频道选具体录音，点「特效」预览。手写规则按文件顺序应用，然后应用面板规则和调用方附带的特效。

To preview a clip rule, open the phrase filter panel, select the subtitle channel and clip, and choose **Effect**. Manual rules apply in file order, followed by editor rules and effects passed with the cue.

[接口总览](../docs/SUBTITLE_API.md) · [API overview](../docs/SUBTITLE_API.en.md)
