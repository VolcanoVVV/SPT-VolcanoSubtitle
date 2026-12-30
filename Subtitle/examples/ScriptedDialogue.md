# 剧情对白 / Scripted dialogue

**中文**　在插件项目中引用对应版本的 `Subtitle.dll`。在 Unity 主线程的动画事件或电台回调中调用下面的方法，传入已加载的音频。每句使用稳定的 Mod ID 和台词 ID，方便添加特效。

**English**　Reference the target build's `Subtitle.dll`. Call the method on the Unity main thread when the animation or radio cue begins, passing the loaded clip. Keep the mod and line IDs stable so authors can target the cue with effects.

```csharp
using Subtitle.Api;
using UnityEngine;

static class RadioDialogue
{
    public static bool PlayIntro(AudioSource radio, AudioClip clip)
    {
        radio.PlayOneShot(clip);
        return SubtitleApi.TryShowDialogue(
            "author.story", "intro.contact", "Radio",
            "Meet at the north gate.", clip.length);
    }
}
```

**验证 / Verify**　开启普通字幕并触发该事件一次，应在语音开始时看到 “Meet at the north gate.”。返回 `false` 表示字幕未被接收，剧情可使用自己的文本回退。若时间轴已经播放音频，只调用字幕接口。

Enable ordinary subtitles and trigger the cue once. The line should appear as playback starts. A `false` result lets your script use its own text fallback. If the timeline already plays the audio, call only the subtitle API.

[接口总览](../../docs/SUBTITLE_API.md) · [API overview](../../docs/SUBTITLE_API.en.md)
