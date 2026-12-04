# 火山家的实时字幕 2.2.1

本版修复普通字幕滚动和战斗界面切换时的字幕丢失，并新增语音听写与台词制作教程。 [对比 2.2.0](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/compare/2.2.0...2.2.1)

## 更新内容

- **超出屏幕的长台词会正常滚动。** 关闭自动换行并开启「超长滚动显示」后，字幕会按排版宽度判断是否需要滚动。台词长度上限设为 0 时同样生效。滚动继续跟随录音时长，播完后会按设置在句尾停留。
- **切回战局时接续当前字幕。** 打开背包或 ESC 后字幕显示组件可以重建，未结束的台词会从原播放时间对应的位置继续显示。已播完的台词会跳过，离开战局时清空记录。
- **新增语音字幕制作资料。** 文档涵盖 F8 导出、离线听写或导入转写稿、按 VoiceKey 和 NetId 制作台词，以及游戏内复核。AI 操作指南附有可复制的委托模板。配套脚本生成 JSONC 和逐句校对表。 [扩展教程](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/blob/2.2.1/docs/VOICE_PACK_TUTORIAL.md) · [AI 说明书](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/blob/2.2.1/docs/ai-voice-jsonc/REFERENCE.md) · [AI 操作指南](https://github.com/VolcanoVVV/SPT-VolcanoSubtitle/blob/2.2.1/docs/ai-voice-jsonc/WORKFLOW.md)

## 下载

| SPT 版本 | 对照客户端 | 安装包 |
| --- | --- | --- |
| 3.11 | Mono，EFT 35392 | `VolcanoSubtitle-2.2.1-SPT-3.11.zip` |
| 4.0 | Mono，EFT 40087 | `VolcanoSubtitle-2.2.1-SPT-4.0.zip` |
| 4.1 | Mono，EFT 40743 | `VolcanoSubtitle-2.2.1-SPT-4.1.zip` |
| 5.0 BE | IL2CPP，EFT `1.3.5.1-48982-6fb17acb` | `VolcanoSubtitle-2.2.1-SPT-5.0-BE-experimental.zip` |

退出游戏后，解压对应版本，将包内 `BepInEx` 合并到游戏目录。升级前备份自行修改的台词、预设、过滤规则和字幕配置。同名的预设及语言资源可按需合并。5.0 BE 为实验包，需要对应客户端和可加载的托管 Newtonsoft.Json 13.x。

## 验证

四套 Release 构建及 ZIP 已核对，166 项自动回归通过。4.0 客户端已验证 72 字的台词在未设置字数上限时能随录音滚动。4.0 和 5.0 BE 的客户端测试模拟了 BattleUI 隐藏、重开和重建，覆盖续播、过期、重复切换和清理。完整战局长时间运行和 Fika 主客机仍待实测。

## SHA-256

| 安装包 | 校验值 |
| --- | --- |
| `VolcanoSubtitle-2.2.1-SPT-3.11.zip` | `a19b2d5d95f6d50d9cbdd19c1b38014fc8cd6478c5ee032cdb504ec1f7fdc293` |
| `VolcanoSubtitle-2.2.1-SPT-4.0.zip` | `66f78314d8eec45de3cc5a313e078486dfa2dd347c1ab2b510525f1bbc38c6ad` |
| `VolcanoSubtitle-2.2.1-SPT-4.1.zip` | `421b45b8b5971b9499e04e5e114e42d0935c696d3fe054435c8ad8298f577b8b` |
| `VolcanoSubtitle-2.2.1-SPT-5.0-BE-experimental.zip` | `8f5a7d827946836827c1a411a20a3a9ba0e1de19bf4b5fce41fc677b5e73fa5e` |
