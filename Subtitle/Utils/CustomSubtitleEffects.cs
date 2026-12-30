using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Subtitle.Api
{
    public enum SubtitleEffectChannel { Subtitle, Danmaku, World3D }

    public readonly struct SubtitleEffectFrame
    {
        public float Elapsed { get; }
        public int Seed { get; }
        public SubtitleEffectChannel Channel { get; }
        public bool IsPreview { get; }

        internal SubtitleEffectFrame(float elapsed, int seed, SubtitleEffectChannel channel, bool preview)
        {
            Elapsed = elapsed;
            Seed = seed;
            Channel = channel;
            IsPreview = preview;
        }
    }

    // TMP quad in overlay-local coordinates. Corner order is bottom left, top left, top right, bottom right.
    public struct SubtitleEffectGlyph
    {
        public int Index { get; internal set; }
        public uint CodePoint { get; internal set; }
        public Vector3 BottomLeft, TopLeft, TopRight, BottomRight;
        public Color32 BottomLeftColor, TopLeftColor, TopRightColor, BottomRightColor;
    }

    public sealed class SubtitleEffectContext
    {
        public RectTransform Overlay { get; }
        public string PlainText { get; }
        public SubtitleEffectChannel Channel { get; }
        public bool IsPreview { get; }

        internal SubtitleEffectContext(RectTransform overlay, string text, SubtitleEffectChannel channel, bool preview)
        {
            Overlay = overlay;
            PlainText = text;
            Channel = channel;
            IsPreview = preview;
        }
    }

    // Each displayed line and channel receives its own instance. All callbacks run on the Unity main thread.
    public abstract class CustomSubtitleEffect : IDisposable
    {
        public virtual void Start(SubtitleEffectContext context) { }
        public virtual bool RewritesGlyphs => false;
        public virtual string RewriteGlyph(SubtitleEffectFrame frame, int index, string original) => original;
        public virtual void ModifyGlyph(SubtitleEffectFrame frame, ref SubtitleEffectGlyph glyph) { }
        public virtual void Draw(SubtitleEffectFrame frame, IReadOnlyList<SubtitleEffectGlyph> glyphs) { }
        public virtual void Dispose() { }
    }

    public static class SubtitleEffects
    {
        public const int ApiVersion = 1;
        private static readonly Regex ValidId = new Regex(@"\A[a-zA-Z0-9][a-zA-Z0-9_-]*(\.[a-zA-Z0-9][a-zA-Z0-9_-]*)+\z");
        private static readonly Dictionary<string, Registration> Registry =
            new Dictionary<string, Registration>(StringComparer.OrdinalIgnoreCase);

        internal sealed class Registration
        {
            internal Func<string, CustomSubtitleEffect> Factory;
            internal Dictionary<string, string> Names;
            internal string Defaults;
        }

        // A BepInEx plugin can register during Awake/Load with a hard dependency on com.volcano.subtitle.
        public static bool Register(string id, Func<string, CustomSubtitleEffect> factory,
            IReadOnlyDictionary<string, string> names = null, string defaultParametersJson = "{}")
        {
            if (!IsEffectId(id) || factory == null || !IsParameterObject(defaultParametersJson)) return false;
            var labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (names != null)
                foreach (var pair in names)
                    if (!string.IsNullOrWhiteSpace(pair.Key) && !string.IsNullOrWhiteSpace(pair.Value))
                        labels[pair.Key] = pair.Value.Trim();
            lock (Registry)
            {
                if (Registry.ContainsKey(id)) return false;
                Registry.Add(id, new Registration { Factory = factory, Names = labels, Defaults = defaultParametersJson });
                return true;
            }
        }

        internal static bool IsEffectId(string id) => id != null && id.Length <= 128 && ValidId.IsMatch(id);

        internal static bool IsParameterObject(string json)
        {
            if (json == null || json.Length > 8192) return false;
            try { JObject.Parse(json); return true; }
            catch (Newtonsoft.Json.JsonException) { return false; }
        }

        internal static bool TryGet(string id, out Registration descriptor)
        {
            lock (Registry) return Registry.TryGetValue(id, out descriptor);
        }

        internal static string[] RegisteredIds()
        {
            lock (Registry) return Registry.Keys.OrderBy(key => key, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        internal static string DisplayName(string id, string language)
        {
            if (!TryGet(id, out var definition)) return id;
            if (definition.Names.TryGetValue(language ?? "en", out var title)) return title;
            if (definition.Names.TryGetValue("en", out title)) return title;
            return definition.Names.Values.FirstOrDefault() ?? id;
        }
    }
}
