# 5.0 BE 对话窗口 / Native caption presenter

**中文**　引用 5.0 BE 的 `Subtitle.dll`。以下成员放在已有的窗口组件中。在 Unity 主线程打开窗口时传入文本控件，切换台词时调用 `ShowLine`，关闭时调用 `CloseCaptions`。传入游戏实际提供的原生台词键，缺少原文时只显示主行。

**English**　Reference the 5.0 BE `Subtitle.dll`. Put these members in your window component. On the Unity main thread, pass the text widget when opening the window, call `ShowLine` on each cue, and call `CloseCaptions` when the window closes. Pass the cue keys supplied by the game. The view displays a single line when original text is unavailable.

```csharp
// Imports: Subtitle.Api, TMPro
private DialogueCaptionSession session;

void OpenCaptions(TMP_Text label)
{
    session = DialogueCaptionSession.CreateCaptionPresenter(caption =>
    {
        if (label == null || !label.isActiveAndEnabled) return false;
        label.text = string.IsNullOrEmpty(caption.Original)
            ? caption.Body
            : caption.Body + "\n" + caption.Original;
        return true;
    }, () => { if (label != null) label.text = string.Empty; });
}

void ShowLine(string speaker, string fallbackText, string[] nativeCueKeys)
{
    session.SetLine(speaker, fallbackText, nativeCueKeys);
}

void CloseCaptions()
{
    session?.Dispose();
    session = null;
}
```

**验证 / Verify**　用已知台词打开窗口，确认会显示主文本、更换台词时刷新、关闭时清空。返回 `true` 代表窗口已显示文本；返回 `false` 时保留原生或内置呈现。商人字幕需要在窗口之外显示时，可用同类回调调用 `DialogueCaptionSession.RegisterTraderCaptionPresenter(present, clear)`，结束时释放返回的注册对象。

Open a known line, change cues, and close the view. Check that the primary text appears, updates, and clears. Return `true` after drawing the caption. Returning `false` allows the native or built-in view to handle it. For trader captions outside a dialogue window, use `DialogueCaptionSession.RegisterTraderCaptionPresenter(present, clear)` with the same callback types and dispose the registration when finished.

[接口总览](../docs/SUBTITLE_API.md) · [API overview](../docs/SUBTITLE_API.en.md)
