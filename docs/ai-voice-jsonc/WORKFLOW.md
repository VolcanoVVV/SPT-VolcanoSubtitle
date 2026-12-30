# 从录音制作声线 JSONC · AI 说明书

**简体中文** · [English](WORKFLOW.en.md)

把本页和 F8 导出的完整声线目录、ZIP 或配套 TXT/SRT 一起交给 AI。已有字幕时也附上 JSONC。这个流程给使用同一声线的所有角色提供字幕。自制 Boss 复用原版音频时，使用 [角色台词 AI 指南](../ai-character-dialogue/GUIDE.md)。

## 可直接交给 AI 的任务模板

```text
请按随附指南用录音制作或补全 Volcano Subtitle 声线 JSONC。
目标角色或 VoiceKey：
SPT 和字幕版本：
录音语言及目标字幕语言：
WAV、同名 TXT/SRT 或 F8 导出目录：
现有 JSONC 与术语参考：
输出目录或授权安装的游戏根目录：

先确认声线、触发器和 NetId。已有校对台词请保留，听不清、冲突或缺失的条目列到校对表。
默认使用本地工具。交付 JSONC、逐段校对表和安装路径，分别说明文件校验和游戏实播结果。
```

## 1. 导出并确认录音编号

1. 在 F9 的「界面」开启开发者模式，在「测试/调试」启用开发者工具。进藏身处或战局，按 F8 选中声线，点击「导出声线」。流式录音需要等实时捕获结束。
2. 在 `BepInEx/plugins/subtitle/VoiceExports/<声线目录>/` 找到 WAV 和 `VoiceExportReport.txt`。保留原文件名。已有 WAV 会跳过。备份损坏的 WAV 之后再重试该录音。新报告列出失败的 Trigger、NetId 和原因，未知值用 `?`；旧报告可结合 `BepInEx/LogOutput.log` 中的 `[VoiceExport]` 与 F8 列表排查。
3. 用实时事件日志里的实际 `VoiceKey` 命名字幕文件。解析 WAV 时，先去掉已确认的前缀及其后的下划线，再从最后一个下划线分出 NetId。例如 `维尔薇_Roger_0.wav` 对应 `维尔薇 / Roger / 0`。声线和事件名可能含下划线，前缀也可能因非法文件名字符被替换。数字可不连续，保留 0 和负号。只有目录名或截图时可先整理索引，听写需要录音或可靠文字。

## 2. 转写与校对

优先使用用户已校对的文字。能访问本地录音时，可用 [批处理脚本](../../Subtitle/examples/VoiceExport-ToJsonc/convert_voice_export.py) 调用 Whisper，或导入与 WAV 同名的 UTF-8 TXT/SRT。两种方式都需要 WAV 目录，且输出文件应是新文件。以下命令选一条：

```powershell
$voiceDir = 'D:\SPT\BepInEx\plugins\subtitle\VoiceExports\维尔薇'
$script = '.\examples\VoiceExport-ToJsonc\convert_voice_export.py'
python $script $voiceDir --language zh --model small --output '.\draft\维尔薇.jsonc'
python $script $voiceDir --transcripts $voiceDir --output '.\draft\维尔薇.jsonc'
```

- `--language` 选录音语言，中文转写通常用 `zh`。目录改名时用 `--prefix` 传原始 WAV 前缀。CPU 可加 `--device cpu`。为英文或俄文制作中文字幕时，先保留原文，已配好 Argos 时可加 `--translate-zh`。安装方式和 Subtitle Edit 批量转写见[人工教程](../VOICE_PACK_TUTORIAL.md#1-用-f8-导出录音批量生成台词初稿)。
- 优先复核人名、数字、方向、否定和呼号。听不清、纯音效、静音或文件坏掉时，在校对表记录编号和原因。确认同一段话的多个录音可复用正文，各保留自己的编号。用户明确同意时才把录音传给外部识别服务。
- 脚本返回 1 时，查看输出 JSONC 和 `.review.tsv` 中的空白或失败项。只有转写稿与可靠录音索引时，可按下方结构手工生成。

## 3. 生成、校验和部署 JSONC

文件用 UTF-8，放在 `BepInEx/plugins/subtitle/locales/<lang>/voices/<VoiceKey>.jsonc`。中文目录是 `ch`，英文与俄文用 `en`、`ru`。直接放在 `voices/` 下。

```jsonc
{
  "Roger": {
    "0": "收到。",
    "1": "我听见了。",
    "General": ["明白。", "收到。"]
  }
}
```

第一层是实际 Trigger，第二层是字符串形式的 NetId。`General` 是同事件的可选通用台词。保持各层键唯一。用支持 JSONC 的解析器检查结构、转义和重复键，对照每个新增编号的录音或可靠索引。合并时保留已有字幕、`General` 和未涉及的条目，冲突放在校对表。同一声线避免放置同名的 `.json` 和 `.jsonc` 两个文件。

先交付可安装目录。在已授权的测试环境更新前备份同名文件。用 F9 选对应语言并重载本地化。F8 二维试听用于听原声，实播用玩家语音菜单或战局内「让 Bot 播放」。用「实时事件与资源诊断」比较实际键与来源：

- `VOICE` 命中精确录音，`VOICE GENERAL` 是同声线回退，`DEFAULT` 是公共台词回退。
- `CUSTOM` 是个人台词覆盖。命中正确内容后若仍没显示，检查频道、距离和过滤。 [诊断与日志](../DIAGNOSTICS.md)

## 4. 交付

给出 JSONC 路径、建议安装路径、校对表和验证结果。校对表至少包含 WAV、Trigger、NetId、原文、字幕和状态。简报分别列出录音数、保留数、新增数、失败或待复听数、游戏实播覆盖。无法打开游戏时，记录已做的文件校验与待验证的具体录音。
