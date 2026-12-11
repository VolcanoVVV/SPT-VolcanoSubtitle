# 交给 AI 的角色 JSONC 制作与部署说明书

**简体中文** · [English](GUIDE.en.md)

## 给第一次使用 AI 的用户

把本页和现有资料一起交给能读取项目文件的 AI。优先提供 Mod 压缩包或源码、目标 SPT 版本、需要显示的语言、角色想说的话、F8 事件日志或 `VoiceExports`。想直接装进测试游戏时，一并提供游戏路径并让 AI 确认目标目录。以下任务说明可以直接复制，未知的项目留空。

```text
请按这份说明为我的第三方 AI 制作 Volcano Subtitle 角色台词 JSONC。
目标 SPT 版本：
Mod 源码、安装目录或压缩包：
角色和期望台词：
目标语言：
F8 日志、导出报告或现有台词表：
输出目录或获准部署的游戏根目录：
请先核对角色在客户端上的实际身份和实际播放的声线，再生成并验证文件。
保留已有资源。若证据不足，列出还缺哪些字段，先交付能确定的部分。
```

## AI 执行顺序

1. **确定接口。** 普通 AI 自己发声且需要角色专属文本时用本指南的 `characters/` 格式。已注册独立音频包且字幕适用于该声线的所有使用者时，用 `voices/<VoiceKey>.jsonc`。脚本自己推进对白时用 `SubtitleApi.TryShowDialogue`。如果任务是把 WAV 转成真实原文，配合[音频转写指南](../ai-voice-jsonc/WORKFLOW.md)。
2. **查明角色身份。** 从生成 Bot 的代码、MoreBots 配置或客户端事件里确认运行时 `WildSpawnType` 名或数字编号。复用普通 AI 类型时核对生成 Profile 的固定昵称，用类型和昵称一起匹配。服务端数据库模板 ID、昵称本地化标签、声线名和每局生成的 `ProfileId` 有不同用途。不要把它们猜成角色类型。如果模组在客户端有稳定的实例绑定，确认它在主线程、首次发声前调用 `SubtitleApi.TryRegisterCharacter(bot.ProfileId, modId, characterId)`，这时可以省略整个 `match`。同一文件也可以保留有效选择器供未显式注册的实例使用。
3. **建立录音映射。** 首选 F8 的实际 Bot 发声日志或已验证的声线表确认 `VoiceKey → Trigger → NetId`。服务端声线字段有时是自定义资源 ID，需要查对应的 `customization.json` 或语音注册配置取得实际键。导出文件名保留原样，按已确认的声线前缀解析，声线名可能包含下划线。分别确认不同声线和难度变体。只为用户明确想覆盖整个事件的情况写 `General`。不确定某条的 NetId 或听不清原文时，记录待确认项并保留原回退。
4. **制作文件。** 每个角色在每种目标语言使用一个 UTF-8 JSONC。文件位置是 `BepInEx/plugins/subtitle/locales/<lang>/characters/<modId>/<characterId>.jsonc`。如果用户只要安装包，在输出根目录中建立同样的 `BepInEx/` 树。生成前读取已有文件，按 `VoiceKey/Trigger/NetId` 合并已获准修改的条目。已有同键内容冲突时保留原值并报告，除非用户明确授权替换。
5. **校验与部署。** 用支持 JSONC 的解析器检查根对象、重复键、字段类型、路径和标识是否一致。检查每个精确编号都有对应录音证据。已有文件需合并时先备份，校验完再写入。只改授权路径内本次的角色 JSONC。在目标客户端按 F9 重载资源，选对应语言，通过 F8「让 Bot 播放」触发已核对的条目。诊断出现 `CHARACTER: modId/characterId / VoiceKey / Trigger / #NetId` 或末尾 `General` 即为命中。再用原版同声线角色和一个未覆盖的编号检查回退。环境无法运行游戏时，把静态校验和实测结果分别记录。

## 自包含格式示例

```jsonc
{
  "modId": "author.bossmod",
  "characterId": "iron-hound",
  "match": { "role": "bossKnight", "nickname": "author.bossmod.IronHound" },
  "voices": {
    "BossKnight": {
      "OnFight": { "0": "铁犬小队，封住出口！" }
    },
    "Usec_1": {
      "OnFight": { "General": ["守住阵地！", "他们来了，找掩体！"] }
    }
  }
}
```

- `modId` 与父目录一致，`characterId` 与文件名一致。两者最多 100 个字符，只用 ASCII 字母、数字、短横线、下划线和点，点不能位于首尾。语言目录例如 `ch`、`en`、`ru`。不要把 `zh` 当成项目的中文目录名。
- `match` 只允许 `role`（字符串）、`roleId`（整数）和 `nickname`（字符串），至少有类型名或编号。也可只写独有编号，如 `"match": { "roleId": 13947 }`。填写多个字段时必须同时匹配。多个文件同时命中会回退并记警告。只有显式绑定的包可省略 `match`。
- `voices` 是实际声线键到事件对象的映射。每个剪辑 ID 要用字符串键，保留 `"0"`。值为非空字符串或字符串数组。精确条目取首个有效文本，`General` 可随机选择。查找顺序为角色精确编号、角色同声线同事件的 `General`、普通声线字幕。
- 使用 `//` 或 `/* */` 注释。不要把校对状态、失败 ID 或说明塞进字幕正文。角色 JSONC 只提供文本，双语副行仍按录音查原文。示例里的 ID 和台词仅展示结构，实际制作必须换成项目证据支持的内容。

## 交付时给用户什么

给出实际输出或安装路径、每个角色的匹配条件及来源、已覆盖的语言和声线、精确和 `General` 条目数、未确认项与验证结果。说明是否真的进了游戏，是否看到 `CHARACTER` 命中，以及缺少的依赖或文件。给出可复现的一条正例和一条回退检查。只有用户授权了部署才写入游戏目录，其他情况交付可直接合并的目录。

[第三方开发者接口](../CHARACTER_DIALOGUE.md) · [BlackGoons 样例](../../examples/BlackGoons-CharacterDialogue/BepInEx)

[完整格式与匹配规则](REFERENCE.md)
