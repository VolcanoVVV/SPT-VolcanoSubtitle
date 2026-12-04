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

现有的 PhraseSubtitle.GetSubtitleForChannel 可查询内置语音表。SubtitleManager、World3D、弹幕及调试类的公开成员属于运行期实现。脚本台词使用 SubtitleApi，5.0 BE 对话窗口可使用下方的对话呈现接口。

## 5.0 BE 原生对话呈现 v5

`DialogueCaptionSession.CreateCaptionPresenter(Func<DialogueCaption, bool>, Action, bool)` 为一个对话窗口创建会话。沿用 `SetLine(speaker, fallbackText, nativeCueKeys)` 提供文本回退与原生台词键，关闭窗口时调用 `Dispose()`。`RegisterTraderCaptionPresenter(Func<DialogueCaption, bool>, Action)` 则注册窗口之外的商人字幕呈现器，注册结果同样需要释放。

- `DialogueCaption.Body` 是主文本，`Original` 是可选的原声文本。两者分别应用对应语言的主播词表。没有原文时 `Original` 为 null，文本回退也沿用这个规则。
- `Speaker`、`TraderId` 与 `Source` 按可用信息提供。呈现器自行决定副行样式和布局。返回 true 代表已成功显示，可以遮蔽原生字幕。返回 false 或出现回调异常时，原生或模组内置字幕继续接手。
- 接口在 Unity 主线程调用。现有字符串回调继续接收原来的主文本，升级外部呈现器时可用 v5 接口独立读取副行。

## 游戏自定义声线

HeadVoiceSelector 等模组注册的声线，在游戏正常播放时可通过各语言的 `locales/<语言>/voices/<VoiceKey>.jsonc` 匹配字幕。声线键以游戏播放事件传出的 `Speaker.PlayerVoice` 为准。每个语音事件内用 `TaggedClip.NetId` 区分录音。可用 [VillV 声线示范](../examples/HeadVoiceSelector-VillV/README.md) 对照注册配置、音频包索引和字幕表。
