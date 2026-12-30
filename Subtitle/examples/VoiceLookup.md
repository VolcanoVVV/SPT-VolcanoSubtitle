# 在自己的界面查一句台词 / Look up a line for your own UI

**中文**　如果界面只需要一段文字，在客户端主线程按实际声线、事件和录音编号查表。下面的方法使用普通字幕频道的过滤规则；也可传 `Danmaku` 或 `World3D`。该方法缺少角色实例参数，专属 Boss 匹配应走实际角色的发声事件。

**English**　Call this on the client main thread when your UI needs the text of a known recording. The example uses the subtitle channel's filter rules. Other channel names are `Danmaku` and `World3D`. The lookup takes a bank and clip identity. To resolve actor-specific boss dialogue, use the actual actor's speech event.

```csharp
using SubtitleSystem;

string text = PhraseSubtitle.GetSubtitleForChannel("Subtitle", "维尔薇", "Roger", "0");
```

**验证 / Verify**　安装[维尔薇中文示例表](HeadVoiceSelector-VillV/locales/ch/voices/维尔薇.jsonc)，选择中文并重载资源。在允许该录音且没有个人覆盖时，应返回 `【维尔薇演示】Roger / 0`。由调用方决定如何显示；过滤可能返回 `null`，缺少精确编号时可能返回通用台词。

Install the linked Chinese sample, select Chinese, and reload resources. With the clip allowed and no personal override, expect the exact marker shown above. Your UI controls rendering. A filter can return `null`, and an unmatched ID can return fallback text.

[接口总览](../../docs/SUBTITLE_API.md) · [API overview](../../docs/SUBTITLE_API.en.md)
