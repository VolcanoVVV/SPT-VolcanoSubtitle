// 隔离游戏依赖；测试链接真实解析/缓存/广播源文件，替身只记录输入输出。
namespace UnityEngine
{
    public class Component { public Transform transform; public int GetInstanceID() => 1; }
    public class Transform { public string name; public Transform parent; }
    public class AudioClip { public string name; public float length = 1; }
    public struct Color { public float a; public static Color white => new Color(); }
    public static class ColorUtility { public static string ToHtmlStringRGB(Color c) => "FFFFFF"; }
    public static class Random
    {
        public static int Calls;
        public static int Range(int min, int max) => min + Calls++ % (max - min);
    }
    public static class Debug
    {
        public static void Log(object s) { }
        public static void LogWarning(object s) { }
        public static void LogError(object s) { }
    }
}
public class QueuePlayer : UnityEngine.Component { public void OnItemAdded(UnityEngine.AudioClip clip) { } }
namespace Subtitle.Patch
{
    internal static class NativeBroadcastDedup
    {
        internal static void Submit(UnityEngine.AudioClip clip, System.Action show) => show();
    }
}
namespace HarmonyLib
{
    public class HarmonyPatch : System.Attribute
    {
        public HarmonyPatch() { }
        public HarmonyPatch(System.Type type, string name, System.Type[] args) { }
    }
    public class HarmonyPostfix : System.Attribute { }
}
namespace BepInEx.Logging
{
    public class ManualLogSource
    {
        public void LogInfo(object s) { }
        public void LogError(object s) { }
        public void LogWarning(object s) { }
    }
    public static class Logger { public static ManualLogSource CreateLogSource(string s) => new ManualLogSource(); }
}
namespace BepInEx
{
    public static class Paths { public static string ConfigPath; public static string GameRootPath; public static string PluginPath; public static string BepInExRootPath; }
}
namespace Subtitle
{
    internal static class Plugin
    {
        internal static BepInEx.Logging.ManualLogSource Log { get; } = new BepInEx.Logging.ManualLogSource();
    }
}
namespace Subtitle.Config
{
    public class Entry<T> { public T Value; public Entry(T value) { Value = value; } }
    public static class Settings
    {
        public enum RoleKind { Unknown }
        public enum Channel { Subtitle, Danmaku, World3D }
        public static Entry<bool> EnableWorld3D = new Entry<bool>(true);
        public static System.Func<Channel, string> ChineseSelection;
        public static string GetChannelChineseFont(Channel channel) => ChineseSelection == null ? "east" : ChineseSelection(channel);
        public static string RussianSelection;
        public static string GetChannelRussianFont(Channel channel) => RussianSelection;
        public static string GetChannelWesternFont(Channel channel) => "west";
        public static SubtitleSystem.FontSpec GetLegacyChannelFontSpec(Channel channel) => null;
        public static Entry<bool> EnableSubtitle = new Entry<bool>(true), EnableDanmaku = new Entry<bool>(true),
            EnableMapBroadcastSubtitle = new Entry<bool>(true), EnableMapBroadcastDanmaku = new Entry<bool>(true),
            MapBroadcastDebug = new Entry<bool>(false), SubtitleShowRoleTag = new Entry<bool>(false),
            DanmakuShowRoleTag = new Entry<bool>(false);
        public static Entry<UnityEngine.Color> SubRole_LabAnnouncer, SubText_LabAnnouncer,
            DmRole_LabAnnouncer, DmText_LabAnnouncer;
        public static Entry<bool> SubtitleEffectsEnabled = new Entry<bool>(true);
        public static Entry<bool> StreamerModeEnabled = new Entry<bool>(false);
        public static Entry<Utils.StreamerMaskStyle> StreamerMaskStyle =
            new Entry<Utils.StreamerMaskStyle>(Utils.StreamerMaskStyle.Asterisks);
        public static Entry<Utils.BilingualMode> BilingualSubtitleMode = new Entry<Utils.BilingualMode>(Utils.BilingualMode.Off);
        public static Entry<Utils.BilingualMode> BilingualDanmakuMode = new Entry<Utils.BilingualMode>(Utils.BilingualMode.Off);
        public static Entry<Utils.BilingualMode> BilingualWorld3DMode = new Entry<Utils.BilingualMode>(Utils.BilingualMode.Off);
        public static string GetRoleLabel(string key, string fallback) => fallback;
    }
    public static class PhraseFilterManager
    {
        public static string Root;
        public static int VoiceResolutions;
        public static string LocaleRootDir => Root;
        private static string CurrentLocaleDir => System.IO.Path.Combine(Root, Utils.I18n.CurrentLanguage ?? Utils.I18n.DefaultLanguage);
        public static string ResolveCurrentLocaleFile(string name) => System.IO.Path.Combine(CurrentLocaleDir, name);
        public static string ResolveLocaleFile(string name)
        {
            string current = ResolveCurrentLocaleFile(name);
            return System.IO.File.Exists(current) ? current :
                System.IO.Path.Combine(Root, Utils.I18n.DefaultLanguage, name);
        }
        public static string ResolveCurrentLocaleVoiceFile(string voice)
        {
            VoiceResolutions++;
            return System.IO.Path.Combine(CurrentLocaleDir, "voices", voice + ".jsonc");
        }
        public static System.Func<string, string, (bool Net, bool General)> Filter;
        public static void GetAllowFlags(string channel, string voice, string phrase, string id,
            out bool net, out bool general) { (net, general) = Filter?.Invoke(channel, voice) ?? (true, true); }
    }
}
namespace SubtitleSystem
{
    public partial class SubtitleManager
    {
        public static SubtitleManager Instance = new SubtitleManager();
        public bool isActiveAndEnabled = true;
        public readonly System.Collections.Generic.List<string> Subtitles = new System.Collections.Generic.List<string>();
        public readonly System.Collections.Generic.List<string> Danmaku = new System.Collections.Generic.List<string>();
        public void AddSubtitle(string text, UnityEngine.Color color, float duration) => Subtitles.Add(text);
        public void AddDanmaku(string text, UnityEngine.Color color) => Danmaku.Add(text);
        internal Subtitle.Utils.SubtitleEffectPlan SubtitlePlan, DanmakuPlan;
        internal bool TryAddSubtitle(string text, UnityEngine.Color color, float duration, Subtitle.Config.Settings.RoleKind kind,
            Subtitle.Utils.SubtitleEffectPlan effects = null, float voiceDurationSec = 0f)
        { SubtitlePlan = effects; AddSubtitle(text, color, duration); return true; }
        internal bool TryAddDanmaku(string text, UnityEngine.Color color, Subtitle.Utils.SubtitleEffectPlan effects = null)
        { DanmakuPlan = effects; AddDanmaku(text, color); return true; }
    }
}
