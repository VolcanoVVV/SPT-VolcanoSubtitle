# 火山字幕扩展教程

**简体中文** · [English](VOICE_PACK_TUTORIAL.en.md)

把已能在游戏里播放的声线做成字幕，可以从 F8 导出的 WAV 开始。每句靠 **声线键（VoiceKey）＋触发器（Trigger）＋录音编号（NetId）** 匹配。自己编排的剧情、动画或电台对话，可以在播放时直接调用字幕接口。

要让 AI 帮你从录音制作台词 JSONC，可以把 [音频与台词 JSONC 说明书](ai-voice-jsonc/REFERENCE.md) 和 [AI 操作指南](ai-voice-jsonc/WORKFLOW.md) 一起交给它。

自制 Boss 复用原版声线时，使用[角色专属 JSONC](CHARACTER_DIALOGUE.md)。也可以把[角色台词 AI 说明书](ai-character-dialogue/GUIDE.md)连同项目资料交给 AI，直接生成并验证可安装的台词表。

## 1. 用 F8 导出录音，批量生成台词初稿

1. 在 **F9 → 界面** 打开「开发者模式」，在 **测试/调试** 打开「启用开发者工具」。
2. 进入藏身处或战局，按 **F8** 打开「语音浏览与导出」。在左侧选中想做的声线，点「导出声线」。遇到流式录音时，等实时捕获结束再离开场景。
3. 在游戏目录下的 `BepInEx/plugins/subtitle/VoiceExports/<声线目录>/` 找 WAV 和 `VoiceExportReport.txt`。报告列出导出、跳过和失败数量，已有的 WAV 会被跳过。保留原始文件名，例如 `维尔薇_Roger_0.wav`。

下文的 PowerShell 命令在仓库根目录运行，使用这里的 [批处理脚本](../examples/VoiceExport-ToJsonc/convert_voice_export.py)。先把 `D:\SPT` 换成你的游戏目录，把 `维尔薇` 换成你导出的声线目录名。每次处理一条声线。

```powershell
$voiceDir = 'D:\SPT\BepInEx\plugins\subtitle\VoiceExports\维尔薇'
$scriptPath = '.\examples\VoiceExport-ToJsonc\convert_voice_export.py'
```

### 方法 A · 本地 Whisper

准备 Python 3.10 或 3.11、能在终端调用的 FFmpeg，再安装 `openai-whisper`。首次运行会下载模型，缓存后即可离线转写。有可用的 CUDA 版 PyTorch 时脚本会自动使用 GPU，也可加 `--device cpu`。 [Whisper 安装说明](https://github.com/openai/whisper#setup)

```powershell
python -m pip install -U openai-whisper
ffmpeg -version
python $scriptPath $voiceDir --language zh --model small --output '.\draft\维尔薇.jsonc'
```

`--language` 填**录音实际使用的语言**，中文用 `zh`、英语用 `en`、俄语用 `ru`。中文配音转写后就得到中文字幕初稿。英语或俄语配音先得到原文，要批量汉化可以再接本地 Argos Translate。Whisper 自带的翻译模式输出英语。 [Whisper 说明](https://github.com/openai/whisper#available-models-and-languages) · [Argos Translate 安装说明](https://github.com/argosopentech/argos-translate#installation)

以下用 `MyVoice` 作英文声线示例。需要处理俄语时，再安装 `translate-ru_en`，把语言参数改成 `ru`，让 Argos 经英语转成中文。首次准备离线环境时，先联网安装语言包并试译一句。 [Argos 语言包索引](https://www.argosopentech.com/argospm/index/) · [离线准备说明](https://argos-translate.readthedocs.io/en/latest/source/troubleshooting.html)

```powershell
python -m pip install argostranslate
$env:ARGOS_CHUNK_TYPE = 'MINISBD'
argospm update
argospm install translate-en_zh
argos-translate --from-lang en --to-lang zh 'Radio check.'
python $scriptPath 'D:\SPT\BepInEx\plugins\subtitle\VoiceExports\MyVoice' --language en --translate-zh --output '.\draft\ch\MyVoice.jsonc'
```

### 方法 B · 用 Subtitle Edit 批量转写

1. 打开 **Video → Speech to text**（部分版本叫 **Audio to text**），选 **Batch mode**，加入该声线目录里的 WAV。
2. 选择本地识别引擎，例如 Whisper CPP，再选择录音语言和模型。导出 UTF-8 的 SRT，保留和 WAV 相同的主文件名。若启用了在输出文件名后加语言代码，先关闭它。 [Subtitle Edit 批量转写说明](https://subtitleedit.github.io/subtitleedit/features/speech-to-text.html#batch-mode)
3. 把 SRT 整理成台词表。下面假设 SRT 和 WAV 位于同一目录。也可以把同名 UTF-8 TXT 或 SRT 放到单独目录，再传给 `--transcripts`。同一个录音同时拥有 TXT 和 SRT 时优先读 TXT。这个入口也可配合 `--language en --translate-zh` 使用。

```powershell
python $scriptPath $voiceDir --transcripts $voiceDir --output '.\draft\维尔薇.jsonc'
```

两种方法都会生成 `<VoiceKey>.jsonc` 和同名的 `.review.tsv`。一段 WAV 对应一条台词，SRT 的多个字幕片段会合并，游戏按录音实际播放触发显示。检查 TSV 中的原文、字幕和状态，补听空白、失败或漏转的录音，再把确认过的 JSONC 装进游戏。脚本要求输出文件是新文件。如果你重命名过导出目录，可用 `--prefix` 指定 WAV 原有的声线前缀。

## 2. 用 F8 和开发者工具校对

1. **先听原声。** 在 F8 的二维试听里展开触发器，点具体 NetId，对照 TSV 或 JSONC。短句重点核对否定词、数字、方向、人名和呼号。喘息、笑声或杂音按语境决定是否需要字幕。
2. **再装进游戏检查命中。** 按下一节放置 JSONC，界面语言设为对应语言。在 **F9 → 测试/调试** 点「重新加载本地化资源」，打开「实时事件与资源诊断」。先看「资源检查」有没有解析错误，再切到「实时事件」。
3. **触发一次实际语音。** 玩家声线可通过游戏语音菜单触发。AI 声线可在战局中打开 F8 →「让 Bot 播放」，选用该声线的 Bot，再选触发器和 NetId。按「重播上句」可复听；若这次被去重，等上一条结束后再试。二维试听用于听录音，实际语音用于验证完整的字幕流程。
4. **对照诊断结果。** `VOICE` 表示命中该声线的具体录音，`VOICE GENERAL` 表示命中该声线的通用台词，`DEFAULT` 表示回退到了公共台词表，`CUSTOM` 表示玩家的自定义覆盖生效。命中了正确的文字却没有上屏，再检查要测试的频道开关、距离、过滤和队列状态。 [诊断状态和 Bot 播放说明](DIAGNOSTICS.md)

只想快速试改一句，可以用 **F9 → 通用 → 台词自定义修改界面**。这里保存的是个人覆盖，文件是 `BepInEx/config/Volcano.Subtitle.Dialogue.<语言代码>.json`。制作可分享的声线包时，把确认过的修改同步到声线 JSONC 中。

## 3. 为自制角色手写 JSONC

**文件名用实际播放事件里的 VoiceKey。** 在 F8 查看声线，再用「实时事件」确认 VoiceKey、Trigger 和 NetId。以 HeadVoiceSelector 的维尔薇示例为例，注册声线名是 `维尔薇`，因此中文表叫 `维尔薇.jsonc`。 [完整声线注册与索引示例](../examples/HeadVoiceSelector-VillV/README.md)

将文件直接放在 `BepInEx/plugins/subtitle/locales/ch/voices/维尔薇.jsonc`。`voices` 下可以放多个声线文件，加载器在该层查找各声线自己的文件。如果已有同名文件，按触发器和 NetId 合并。英文、俄文表用相同文件名，分别放到 `locales/en/voices/`、`locales/ru/voices/`。

```jsonc
{
  // 以下文本仅用于展示写法，实作时替换为听过的台词。
  "Roger": {
    "0": "收到。",
    "1": "好，听清楚了。",
    "General": ["明白。", "收到。"]
  }
}
```

- 第一层是游戏的 Trigger，例如 `Roger`。第二层是该 Trigger 的 NetId，数字也要用双引号包起来。
- 写了具体 NetId 就能逐句匹配。`General` 是同一触发器的可选通用候选列表。找不到精确条目时会尝试通用候选，再尝试公共台词表，实际还受频道过滤规则影响。
- 用 UTF-8 保存。每个 Trigger 写一次，同一个 Trigger 中每个 NetId 写一次。正文里的英文双引号用 `\"` 转义，换行用 `\n`。
- 如果是自己制作音频包，升级时尽量保留已发布录音的 Trigger 和 NetId，方便沿用已有字幕。用于联机时，在需要看到字幕的客户端也安装同一份台词资源。

## 4. 在剧情脚本和动画里显示字幕

游戏正常播放已注册的角色语音时，使用上一节的 JSONC 自动匹配即可。若由你自己的脚本、动画事件或时间轴播放音频，在同一时间点调用 `SubtitleApi.TryShowDialogue`。

在插件项目中引用与目标 SPT 构建对应的 `Subtitle.dll`。如果你的剧情 Mod 依赖字幕来展示对话，可在自己已有的插件类上声明 `[BepInDependency("Volcano.Subtitle")]`。可选联动的加载与回退见 [字幕 API 文档](SUBTITLE_API.md)。

```csharp
using Subtitle.Api;
using UnityEngine;

// 在 Unity 主线程的动画事件或剧情回调中调用。
// 这里假设 clip 已加载，AudioSource 使用正常播放速度。
static bool PlayIntroLine(AudioSource voice, AudioClip clip)
{
    voice.PlayOneShot(clip);

    return SubtitleApi.TryShowDialogue(
        "yourmod.story",            // 你的 Mod ID
        "intro.radio.north_gate",   // 这句对白的稳定 ID
        "电台联络员",
        "接头地点在北门，听到请回应。",
        clip.length);
}
```

每句对白在开始时调用一次。使用时间轴自身播放音频时，保留时间轴的音轨，在对白开始的回调里投递字幕即可。接口向**本机普通字幕**投递，返回 `false` 时可由脚本决定是否在自己的对话窗口显示文本。配音、翻译、剧情同步由调用方负责。联机时，由剧情事件在每个应显示字幕的客户端触发调用。

## 5. 给台词加抖动、乱码或模糊

**游戏语音。** 打开「台词过滤面板」，切到普通字幕频道，找到声线、Trigger 和 NetId，点该行的「特效」。填入词句就只作用于对应片段，留空作用于整句。出现次数填 `2` 表示只作用于第 2 次出现，留空或填 `0` 表示匹配每次出现。保存后可以在面板预览，再用 F8 的 Bot 实播验证。

**剧情字幕。** 在上面的调用中，给 `clip.length` 后面加一项 `new DialogueEffect(DialogueEffectKind.Blur, "北门")`。可在一次调用中传多个效果。当前类型为 `Shake`（抖动）、`Garble`（乱码）、`Blur`（模糊）。

**把效果随台词包一起分享。** 在 `BepInEx/config/Volcano.Subtitle.Effects.jsonc` 里按声线录音或剧情 ID 写规则。有同名文件时合并数组中的规则。下面两条分别匹配普通游戏语音和上面的剧情事件。保存后重新加载本地化资源。 [规则字段与优先级](SUBTITLE_API.md#手动规则)

```jsonc
[
  {
    "voiceKey": "维尔薇", "trigger": "Roger", "netId": "0", "language": "ch",
    "effect": "Shake", "match": "收到"
  },
  {
    "sourceModId": "yourmod.story", "lineId": "intro.radio.north_gate",
    "effect": "Blur", "match": "北门"
  }
]
```

## 6. 后续可以单独写的教程

- **双语和主播模式。** 给声线标记原声语言，按相同的 Trigger 和 NetId 提供原文表，并验证两种语言的主播词表。说明当前「双语字幕（WIP）」支持的原声语言和台词覆盖情况。
- **发布语音字幕包。** 提供可直接合并的目录结构、游戏版本及依赖、VoiceKey 和已覆盖的 Trigger。说明同名资源的合并方式，以及单机和 Fika 的验证步骤。
- **商人和剧情窗口。** 分别演示 4.1 VisitAPI 联动与 5.0 BE 的原生对话呈现接口，介绍已有对话窗口如何接收主文本、原文和发言者。 [5.0 BE 接口说明](SUBTITLE_API.md#50-be-原生对话呈现-v5)
- **分享视觉设定。** 打包字幕样式预设和 F9 布局模板，介绍两份文件各自的用途、导入位置和相应设置。 [F9 自定义选项布局](../README.md#自定义选项布局)
