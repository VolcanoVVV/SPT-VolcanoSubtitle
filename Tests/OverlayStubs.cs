// Narrow substitutes for exercising the real overlay lifecycle and shortcut
// without a running Unity player. They never touch a game directory.
using System;
using Newtonsoft.Json.Linq;

namespace UnityEngine
{
    public static class Time
    {
        public static float unscaledTime;
        public static float realtimeSinceStartup => unscaledTime;
    }
    public enum KeyCode { F9, LeftControl, RightControl, LeftShift, RightShift }
    public static class Input
    {
        public static KeyCode[] Keys = Array.Empty<KeyCode>();
        public static bool GetKey(KeyCode key) => Array.IndexOf(Keys, key) >= 0;
        public static bool GetKeyDown(KeyCode key) => GetKey(key);
    }
    public class GameObject
    {
        public bool activeSelf = true, FailDisable;
        public GameObject Parent;
        public bool activeInHierarchy => activeSelf && (Parent == null || Parent.activeInHierarchy);
        public readonly UI.Image Image = new UI.Image();
        public T GetComponent<T>() where T : class => Image as T;
        public void SetActive(bool active)
        {
            if (!active && FailDisable) throw new InvalidOperationException("test disable");
            activeSelf = active;
        }
    }
    public class Canvas
    {
        public readonly GameObject gameObject = new GameObject();
        public bool enabled = true;
        public int sortingOrder;
        public bool isActiveAndEnabled => enabled && gameObject.activeInHierarchy;
    }
    public class CanvasGroup
    {
        public bool blocksRaycasts, interactable;
        public float alpha = 1;
    }
    namespace UI
    {
        public class Image
        {
            public bool enabled = true, FailRead;
            private Color _color = new Color { a = .4f };
            public Color color
            {
                get => FailRead ? throw new InvalidOperationException("test read") : _color;
                set => _color = value;
            }
        }
    }
}

namespace Subtitle.Utils
{
    internal static class SubtitleInterfaceCursor
    {
        internal static bool BlocksGameplay, IsActive;
        internal static void Release() => BlocksGameplay = IsActive = false;
    }
}
namespace Subtitle.Config
{
    internal static class PhraseFilterPanel
    {
        internal static Action Cleanup;
        internal static void Suspend() => Cleanup?.Invoke();
    }
}
namespace Subtitle.DebugTools
{
    internal static class DebugPhrasePanel
    {
        internal static int Suspensions;
        internal static void Suspend() => Suspensions++;
    }
}
namespace Subtitle.SettingsUI
{
    internal static class SettingsWindow
    {
        internal static bool HasVisibleContent = true;
        internal static void Suspend() { }
        internal static JObject EditorState() => new JObject();
    }
}
namespace SubtitleSystem
{
    public partial class SubtitleManager
    {
        internal int Restores;
        internal void RestorePlaybackVisibility() => Restores++;
        internal JObject PlaybackState() => new JObject();
    }
}
