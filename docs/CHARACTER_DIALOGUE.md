# 第三方 AI 角色台词接入

**简体中文** · [English](CHARACTER_DIALOGUE.en.md)

第三方 Boss 可以复用游戏现有的语音包，为自己的角色提供独立字幕。这个接口跟随游戏的语音事件，适用于普通字幕、弹幕和 3D 气泡。脚本主动播放的演出对白可继续使用 [TryShowDialogue](SUBTITLE_API.md)。

要让 AI 直接生成、校验并部署角色台词，将[独立说明书](ai-character-dialogue/GUIDE.md)与模组资料一起交给它。

## JSONC 写法

把文件放到 `BepInEx/plugins/subtitle/locales/<语言>/characters/<modId>/<characterId>.jsonc`。例如中文包可以放在 `locales/ch/characters/author.bossmod/iron-hound.jsonc`。文件中的 `modId` 和 `characterId` 须分别与目录和文件名一致。标识可用 ASCII 字母、数字、短横线、下划线和点。英文和俄文分别放在 `en` 和 `ru`，字幕从当前语言取专属台词。

```jsonc
{
  "modId": "author.bossmod",
  "characterId": "iron-hound",
  "match": { "role": "bossKnight", "nickname": "author.bossmod.IronHound" },
  "voices": {
    "BossKnight": {
      "OnFight": { "0": "铁犬小队，堵住出口！" }
    },
    "Usec_1": {
      "OnFight": { "General": ["守住阵地！", "他们来了，找掩体！"] }
    }
  }
}
```

- `voices` 下先写实际播放的 `VoiceKey`，下一级是 `Trigger`，再下一级是字符串形式的 `NetId`，例如 `"0"`。用 F8 试听或打开语音事件调试日志核对这三个字段。一个角色可以有多个声线，随机选用 Rogue 声线时通常要分别填写 `Usec_1`、`Usec_2` 和 `Usec_3`。
- 指定编号的台词优先，其次是本角色、同声线、同事件的 `General`，最后沿用原有的声线字幕查找。三种频道共享同一次选句，原有频道开关、主播模式和过滤规则仍适用。双语副行继续显示实际录音的原文，因此自定义意译与原文可能不同。
- 修改文件后使用 F9 的「重新加载本地化资源」。实际 Bot 发声时，诊断中命中的专属台词会显示 `CHARACTER: modId/characterId / VoiceKey / Trigger / NetId`。F8 声线列表里的通用试听仍按声线浏览。

`modId` 和 `characterId` 最长各 100 个字符，首尾不可用点。JSONC 支持注释，台词值可用单个字符串或字符串数组。精确编号使用首个有效文本，`General` 可从多条候选中选一条。建议以 UTF-8 保存，合并时每级对象使用唯一的字段名。匹配字段使用 `role`（字符串）、`roleId`（整数）和 `nickname`（字符串），其中至少要有 `role` 或 `roleId`。仅靠客户端注册的包可以省略整段 `match`。

## 纯服务端 Mod

1. 先确定生成后的 Bot Profile 里有哪些字段能到客户端。独有的自定义 AI 类型可用 `"match": { "roleId": 13947 }`，也可填写客户端识别到的精确类型名 `role`。
2. 复用原版 AI 类型时，在生成的 Profile 里设置自己保留的固定昵称。JSONC 同时匹配 `role` 或 `roleId` 和 `nickname`，避免把字幕用到其他共享这个类型的 Bot。昵称读取的是客户端 Profile 里的值。所有填写的条件都必须满足，字符串比较忽略大小写。多个包同时符合时回退到原有字幕并记日志。
3. 将 JSONC 作为客户端资源随安装包分发。玩家仍需在客户端安装 Volcano Subtitle。只有服务端自己能看到的模板 ID、自定义字段或配置名需要通过客户端可读的标识传递。若角色与原版在客户端可见的类型和昵称都相同，纯 JSONC 无法将它们分开。

## 客户端＋服务端 Mod

已有唯一的客户端角色类型时，可以直接用上一节的 JSONC 匹配。BlackGoons 就属于这种情况。

也可以让生成端把自己的稳定角色 ID 与本局 Bot Profile ID 一起交给客户端。客户端在 Unity 主线程拿到实际 `ProfileId` 后，尽量在首次发声前调用：

```csharp
using Subtitle.Api;

bool registered = SubtitleApi.TryRegisterCharacter(bot.ProfileId, "author.bossmod", "iron-hound");
```

这种写法的 JSONC 可以省略 `match`。实例绑定优先。同一身份可重复注册，已有其他身份的 Profile ID 会返回 `false`。需要主动解绑时，用同样的三个参数调用 `TryUnregisterCharacter`。本地对局结束会清除绑定。Fika 如果走显式注册，模组需要把身份送给会显示字幕的各客户端，再按该客户端所见的 Profile ID 注册。

## BlackGoons 验证样例

BlackGoons 1.0.0 与 MoreBotsAPI 的 4.1 安装中，黑 Knight 的类型编号是 `13947`，声线是 `BossKnight`。黑 Rogue 队长的编号是 `13950`，声线池包含 `Usec_1/2/3`。本次附带这两个角色的[示范包](../examples/BlackGoons-CharacterDialogue/BepInEx/plugins/subtitle/locales/ch/characters/drmei.blackgoons)，将其中 `BepInEx` 合并到游戏根目录即可试用。

示例覆盖黑 Knight 的 `OnFight / 0`，以及黑 Rogue 队长三套声线的 `OnFight / General`。原版 Knight 和普通 Rogue 保持各自的字幕表现。示例文本用于验证匹配，作者可替换为自己的台词。

### 本次验证

| 项目 | 结果 |
| --- | --- |
| SPT 3.11、4.0、4.1、5.0 BE | 四版构建通过，测试目录中的 DLL 已逐一核对 SHA-256。 |
| 回归测试 | 177 项通过，覆盖原版回退、同声线角色隔离、三频道过滤、纯服务端的类型与昵称组合、当前语言缺少专属台词和注册生命周期。 |
| 4.1.6 客户端 | 在独立客户端加载实际的 BlackGoons AI 1.0.0、MoreBotsAPI 2.1.1 和本次字幕 DLL。受控调用验证了两个样例选择器、黑 Rogue 队长的三个语音键、原版 Knight 回退及公开接口的注册和解除。 |
| BlackGoons 整局 | 本地 SAIN 服务端为 4.5.0，这份 MoreBotsAPI 要求 ~4.5.1，服务端拒绝加载模组组合。未执行整局刷怪发声或 Fika 多机验证。 |
