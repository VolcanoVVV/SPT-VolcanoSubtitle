**Volcano Subtitle 2.4.4 adds an optional Fika add-on for SPT 5.0.**

If you play solo, download [**Volcano Subtitle**](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/download/2.4.4/VolcanoSubtitle-2.4.4-SPT-5.0.zip) only. If you play with Fika, install the same core package first, then add [**Volcano's subtitle fika addons 1.0.0**](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/download/2.4.4/VolcanoSubtitle-Fika-Addons-1.0.0-SPT-5.0.zip) on each game client that needs subtitles. Playing hosts should do the same. No extra server mod is required.

### Changes

- **Boss guards in Fika.** Fixed a case where a joining player saw a boss guard labeled as a regular Scav. Subtitles, scrolling captions and 3D bubbles now use the same role information. Player Scavs still count as players.
- **Spectating and free camera.** Automatic distance mode follows the Fika camera when spectating. Your manual distance setting takes priority.
- **“Enemy spotted.”** Fixed a case where turning off generic lines could show a missing translation instead of hiding the line. Added the missing Tagilla and infected Tagilla lines.
- Fixed two English subtitles that read “TOGETHER!” when Tagilla shouted “TAGILLA!” Thanks to **CafeinSquirrel** for spotting the mistranslation.
- **Dialogue.** Filled 2,407 missing entries across Chinese, English and Russian, added Scourge’s own voice bank and completed the fallback text for all 112 voice events.

**A note from me.** I’ve filled in the missing lines, but I haven’t checked them all against the original audio yet. Some translations may be wrong. If you spot one, please send me a screenshot from the F9 dialogue editor with your language, voice, event and line ID.

I develop this mod on my own and haven’t tested a live multiplayer raid. I checked the add-on offline with Fika 3.0.0. Fika 3.x bug-fix releases should work without an add-on update as long as the public APIs it uses stay compatible.

---

## 简体中文

**火山家的实时字幕 2.4.4 为 SPT 5.0 新增了可选的 Fika 联机扩展。**

单机玩家只需要下载[**字幕本体**](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/download/2.4.4/VolcanoSubtitle-2.4.4-SPT-5.0.zip)。Fika 玩家先安装同一份本体，再安装 [**Volcano's subtitle fika addons 1.0.0**](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/releases/download/2.4.4/VolcanoSubtitle-Fika-Addons-1.0.0-SPT-5.0.zip)。需要看字幕的玩家各自在客户端安装，自己也下场游玩的房主同样如此。服务端无需额外安装字幕模组。

### 更新

- **Fika 联机角色识别。** 修复了加入房间后，字幕可能将 Boss 随从标成普通 Scav 的问题。现在普通字幕、弹幕和 3D 气泡共用同一套角色判断，玩家扮演的 Scav 仍按玩家处理。
- **适配观战和自由视角。** 使用自动距离模式时，观战会跟随 Fika 相机计算距离。手动指定的距离计算方式仍然优先。
- **修复“发现敌人”提示未找到对应台词的问题。** 补齐了 Tagilla 和感染者 Tagilla 缺少的台词。关闭通用台词后，被过滤的内容会按设置隐藏。
- 将 Tagilla 喊出自己名字时的两处英文字幕从“TOGETHER!”改为“TAGILLA!”。感谢 **CafeinSquirrel** 指出这处误译。
- **补齐台词。** 中英俄三种语言合计补入 2,407 条文本，为 Scourge 添加了独立声线台词，并补全了全部 112 个语音事件的默认文本。

**关于台词，我想特别说明一下。** 这次主要是把缺失的台词补上了，还没有逐条对照原声校对，可能会有听错或翻译错误的地方。如果发现问题，麻烦在 F9 台词管理里截张图给我，最好带上语言、声线、事件和台词编号。

我一个人开发，暂时没法实测多人战局。目前用 Fika 3.0.0 做了离线验证。只要扩展用到的公开接口保持兼容，Fika 3.x 的小版本修复一般不需要同步更新 Addons。
