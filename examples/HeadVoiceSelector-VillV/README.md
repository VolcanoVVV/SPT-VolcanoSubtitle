# HeadVoiceSelector 自定义声线字幕示范

适用于已能在 SPT 4.0 或 4.1 正常播放的 VillV 声线。这个示范只提供火山字幕侧的文本和索引。

| 标识 | 这份语音包的值 |
| --- | --- |
| SPT 外观模板 ID | `67a1c4f2e8b3d5a09f12c7b4` |
| WTT 声线注册名，预期运行时 `VoiceKey` | `维尔薇` |
| 英文选择器显示名 | `Vill-V` |
| bundle 内部 `Voice` 资产名 | `VillV` |
| WTT bundle 路径 | `voices/VillV/villv_voice.bundle` |

HeadVoiceSelector 的客户端列出游戏已注册的可选声线，选中后把模板 ID 交给服务端保存。WTT CommonLib 读取角色模组的声线配置，使用 `name` 建立游戏的声线资源映射。火山字幕从正常播放事件读取 `Speaker.PlayerVoice`、事件和 `TaggedClip.NetId`。核对了本机 4.0 和 4.1 的 WTT CommonLib 与游戏程序集。运行时的实际值可用火山字幕诊断确认。 [HeadVoiceSelector 客户端](https://github.com/sgtlaggy/spt-HeadVoiceSelector/blob/spt4/Core/UI/NewHeadVoiceDrawer.cs) · [HeadVoiceSelector 服务端](https://github.com/sgtlaggy/spt-HeadVoiceSelector-server/blob/master/Mod.cs) · [WTT 声线注册](https://github.com/WelcomeToThursday/WTT-CommonLib#customvoiceservice)

## 用语音包自动触发字幕

1. 让角色模组与其对应版本的依赖正常安装，在 HeadVoiceSelector 里选中 VillV 声线。
2. 把 [维尔薇.jsonc](locales/ch/voices/维尔薇.jsonc) 放到游戏的 `BepInEx/plugins/subtitle/locales/ch/voices/`。如果已有同名表，按事件和 NetId 合并需要的条目。
3. 火山字幕界面语言选中文，开启要测试的频道并重新加载本地化资源。进入战局，用游戏的语音菜单播放「收到 / Roger」。示范覆盖该事件的七个录音，字幕会显示对应的测试标记。开启开发者模式里的「实时事件与资源诊断」可核对实际收到的三个键。
4. 用确认过的台词替换演示文字。其他语言使用各自的 `locales/<语言>/voices/维尔薇.jsonc`。要为整类无法逐句匹配的台词提供通用翻译，可在事件内另外写 `"General": ["通用译文"]`。

[VillV-VoiceIndex.csv](VillV-VoiceIndex.csv) 列出这个版本语音包的 **76 个事件、609 个确切的事件和 NetId 组合**，可作为录音与台词的对照表。事件名使用本机 4.0 和 4.1 的 `EPhraseTrigger`。例如包内名为 `Attention` 的语音组，应写作 `Look`。NetId 是包里序列化的值，例如 `Roger / 0` 对应 `VillV_roger_01`。

字幕、弹幕和 3D 气泡仍按火山字幕各频道的开关与过滤设置显示。3D 气泡需要已解析到说话者的位置。Fika 每个客户端都应有对应声线与字幕资源。这份 VillV 配置只声明可供玩家选择，AI 的声线分配由角色模组另行配置。

如需设置双语，在「台词自定义修改界面」给 `维尔薇` 标记实际原声语言。WTT 的 `locales.en` 是界面名称翻译。当前双语模式需要有可匹配的英语或俄语原声文本。

## 在脚本自己播放录音时显示字幕

若剧情脚本自行播放音频，可在 Unity 主线程使用当前的 `SubtitleApi` v1。调用方提供文本和时长，接口在本机投递普通字幕。

```csharp
using Subtitle.Api;

bool shown = SubtitleApi.TryShowDialogue(
    "yourmod.villv",
    "demo.roger.0",
    "维尔薇",
    "【演示】Roger / 0",
    0.695f);
```

这里的 `sourceModId` 和 `lineId` 由作者定义。已通过游戏正常语音事件播放、并由 JSONC 自动匹配的录音，使用一条字幕入口即可。 [SubtitleApi 使用说明](../../docs/SUBTITLE_API.md)
