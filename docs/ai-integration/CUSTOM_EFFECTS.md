# 自定义台词特效接口

字幕模组提供版本化 C# 接口 `Subtitle.Api.SubtitleEffects`。开发者编译自己的 BepInEx 插件，将 DLL 放入 `BepInEx/plugins/`。声明对 `com.volcano.subtitle` 的硬依赖，并在 Mono 的 `Awake` 或 IL2CPP 的 `Load` 里注册。SPT 3.11、4.0、4.1 使用对应的 Mono 依赖，5.0 BE 使用 IL2CPP 互操作程序集和 .NET 10。

## 注册及使用

```csharp
SubtitleEffects.Register(
    "author.my-mod.ink",
    json => new MyEffect(json),
    new Dictionary<string, string> { ["ch"] = "墨滴", ["en"] = "Ink drop" },
    "{\"period\":0.8}");
```

使用自己命名空间下的稳定 ID。注册失败会返回 `false`，例如 ID 重复或默认参数不是 JSON 对象。每条台词、每个频道及每次预览都会创建自己的特效实例。构造函数接收参数 JSON，扩展负责读取参数和设定默认值。参数值最多 8192 个字符。

在 F9 选择台词，打开「特效 → 扩展特效」，选择已注册的效果，开启开关并编辑参数。目标词句留空时匹配整句。匹配序号为 0 时命中所有匹配项。右侧会用当前候选台词预览。保存和导出会在现有 JSON 规则中保留效果 ID、参数和目标范围。

```json
{
  "language": "ch",
  "voiceKey": "ExampleVoice",
  "trigger": "OnFight",
  "netId": "General",
  "effect": "author.my-mod.ink",
  "parameters": { "period": 0.8 },
  "match": "示例",
  "occurrence": 0
}
```

向其他人分享台词规则时可独立分发插件。缺少该插件的玩家仍能加载台词和其它效果，编辑器会标出缺少的扩展并保留其参数。若另一个 Mod 通过 `SubtitleApi.TryShowDialogue` 发送自己的台词，可以直接传入 `new DialogueEffect("author.my-mod.ink", "{\"period\":0.8}", "示例")`。

## 渲染回调

| 回调 | 用途 |
| --- | --- |
| `Start(context)` | 获取当前频道、是否预览、正文，以及随此行销毁的 Unity `RectTransform` 绘制层。可以在层内创建 UI、TMP、网格和材质。 |
| `RewritesGlyphs` 和 `RewriteGlyph` | 需要改字时将属性设为 `true`。每次返回一个文本元素，约 30 Hz 更新。改字可能改变排版宽度。 |
| `ModifyGlyph(frame, ref glyph)` | 分别修改字形四角的顶点和颜色。例如将透明度设为 0 可以隐藏字形并保留它的排版空间。回调发生在 TMP 构建网格时，在这里避免创建和重排 Unity 对象。 |
| `Draw(frame, glyphs)` | 使用最近一次网格生成得到的目标字形，更新自己的绘制层。适合做液滴、粒子或拖影。 |
| `Dispose()` | 释放自行分配的资源。字幕系统会销毁绘制层，并在回调异常时停止该实例。 |

顶点坐标相对于该行绘制层，依次为左下、左上、右上、右下。字序按正文中的可见文本元素计数，跳过角色名前缀和空格。使用 `frame.Elapsed` 和 `frame.Seed` 做可复现的动画。首帧的字形列表可以为空，每次绘制只读取传入列表。将子图形设为不接受射线。普通字幕、弹幕和使用 TMP 的 3D 气泡都走同一套扩展接口。

## 示例工程

[墨滴示例源码](../../examples/CustomEffect/InkDrop.cs)同时修改字形下缘颜色，并在独立绘制层中生成下落的墨滴。可在扩展特效页手动开启。

```powershell
dotnet build examples/CustomEffect/InkDrop.csproj
dotnet build examples/CustomEffect/InkDrop.csproj -p:UseIl2Cpp=true -p:BaseIntermediateOutputPath=obj/IL2CPP/
```

可通过 `GamePath` 和 `SubtitleBuild` 指定对应测试游戏和已编译的字幕 DLL。只安装与目标游戏运行时匹配的示例 DLL。
