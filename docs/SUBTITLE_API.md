# 字幕特效与第三方台词接口 v1

普通字幕默认启用台词特效。Tagilla（含 `bossTagillaAgro`）和所有角色 ID 以 `infected` 开头的感染 AI 的台词正文短时抖动，邪教徒约有 18% 的台词短暂乱码。四个可见字以内可能整句乱码，较长台词选取一到三个字。本地玩家的手抖、眩晕、脑震荡和耳鸣特效可在 F9 的字幕通用面板分别控制。手抖读取实时手部偏移并在状态结束后短暂衰减。眩晕重影在最后约三秒减弱。脑震荡和耳鸣会让画面下方的字幕轻微摇晃、模糊、重影和扭曲。开发者模式在字幕通用面板提供手抖幅度、重影晃动、脑震荡摇晃和扭曲的调节项。

在「台词过滤面板」切换到字幕频道，找到声线、触发器和 NetId，对应行的「特效」按钮可以为当前语言保存并预览一条规则。目标文字留空会应用于整句。出现次数从 1 开始，留空或 0 会匹配每次出现。编辑器写入 BepInEx 的 config/Volcano.Subtitle.Effects.Editor.json。

## 手动规则

创建 BepInEx 的 config/Volcano.Subtitle.Effects.jsonc。支持整句、关键词或某次出现的文字。role 是游戏角色类型，如 bossTagilla，voiceKey、trigger 和 netId 可以逐级缩小范围。language 可限定界面语言。手动规则按文件顺序应用，面板保存的规则及第三方事件直接附带的规则会随后应用。

```jsonc
[
  { "role": "bossTagilla", "effect": "Shake", "language": "ch", "match": "过来" },
  { "voiceKey": "BossTagilla", "trigger": "OnFight", "netId": "123", "effect": "Blur", "language": "ch", "match": "名字", "occurrence": 1 },
  { "sourceModId": "author.story", "lineId": "intro.contact", "effect": "Blur", "match": "北门" }
]
```

示例中的台词键和文字需要替换为对应资源。使用测试板块的「重新加载本地化资源」重读文件。

## 在剧情或脚本对话中显示字幕

BepInEx 插件 GUID 为 Volcano.Subtitle。可以用软依赖声明加载顺序，并对照运行环境引用字幕 DLL。v1 的公开入口使用普通 .NET 参数，与 EFT 玩家对象、Unity 位置和 Mono/IL2CPP 包装类型无关。

```csharp
using Subtitle.Api;

bool shown = SubtitleApi.TryShowDialogue(
    "author.story",
    "intro.contact",
    "电台指挥官",
    "接头地点是北门，听到请回应。",
    4f,
    new DialogueEffect(DialogueEffectKind.Blur, "北门"));
```

使用 Unity 主线程，在开始播放语音或推进剧情时投递。字幕界面尚未就绪、字幕已关闭或容量限制拒绝时返回 false。接口只在本机显示普通字幕，调用方负责翻译、语音播放及向联机客户端发送剧情事件。SourceModId 与 LineId 要保持稳定，便于用户写匹配规则。需要让信息完全无法读出时，请在传入的台词里直接用占位符替代该信息。

现有的 PhraseSubtitle.GetSubtitleForChannel 可查询内置语音表。SubtitleManager、World3D、弹幕及调试类的公开成员属于运行期实现，第三方统一调用入口是 SubtitleApi。注册角色名称、声线表、Boss 分类以及提供世界锚点可以后续逐项扩充。
