using System;
using System.Collections.Generic;
using System.Globalization;
using Subtitle.Utils;
using Subtitle.Api;
using TMPro;
using UnityEngine;

namespace Subtitle.Patch
{
    internal static class SubtitleTextWarpPatch
    {
        internal delegate void GlyphProcessor(ref SubtitleEffectGlyph glyph, float elapsed, bool capture);

        private readonly struct WarpFrame
        {
            internal readonly float Pixels;
            internal readonly float Phase;
            internal readonly float Em;
            internal readonly SubtitleEffectPlan Plan;
            internal readonly float Elapsed;
            internal readonly GlyphProcessor ProcessGlyph;
            internal readonly Action BeginGeometry;
            internal readonly bool Capture;

            internal WarpFrame(float pixels, float phase, float em, SubtitleEffectPlan plan, float elapsed,
                GlyphProcessor processor, Action beginGeometry, bool capture)
            {
                Pixels = pixels;
                Phase = phase;
                Em = em;
                Plan = plan;
                Elapsed = elapsed;
                ProcessGlyph = processor;
                BeginGeometry = beginGeometry;
                Capture = capture;
            }
        }

        private static readonly Dictionary<int, WarpFrame> Active = new Dictionary<int, WarpFrame>(8);

        // The first vertex animation otherwise pays for closed generic dictionary
        // operations inside the playback callback. Zero is never a live instance.
        internal static void PrepareRegistry()
        {
            if (Active.Count != 0) return;
            Active[0] = default;
            Active.Remove(0);
            _ = Active.TryGetValue(0, out _);
        }

        internal static void Attach(TextMeshProUGUI text, bool preview = false)
        {
            int id = text.GetInstanceID();
            Action<TMP_TextInfo> callback = info => Apply(id, info, preview);
            text.OnPreRenderText += callback;
        }

        internal static void Request(int id, TextMeshProUGUI target, float pixels, float phase, SubtitleEffectPlan plan, float elapsed,
            GlyphProcessor processor = null, Action beginGeometry = null, bool capture = false)
        {
            Active[id] = new WarpFrame(pixels, phase, Mathf.Max(12f, target.fontSize), plan, elapsed, processor, beginGeometry, capture);
            Rebuild(target);
        }

        // SetVerticesDirty alone only schedules a canvas pass. TMP skips GenerateTextMesh
        // and OnPreRenderText when neither text properties nor layout changed.
        internal static void Rebuild(TextMeshProUGUI target)
        {
            target.havePropertiesChanged = true;
            target.SetVerticesDirty();
        }

        internal static void Forget(int id) => Active.Remove(id);

        private static void Apply(int id, TMP_TextInfo info, bool preview)
        {
            if (info == null || !Active.TryGetValue(id, out var frame)) return;
            using (preview ? default : SubtitlePerformance.Measure(PerfPart.Effects))
                ApplyGeometry(info, frame);
        }

        private static void ApplyGeometry(TMP_TextInfo info, WarpFrame frame)
        {
            var meshes = info.meshInfo;
            if (frame.Capture) frame.BeginGeometry?.Invoke();
            if (frame.Plan?.HasVertexEffects == true || frame.ProcessGlyph != null)
            {
                int glyph = -frame.Plan.PrefixLength;
                var chars = info.characterInfo;
                for (int n = 0; n < info.characterCount; n++)
                {
                    var character = chars[n];
                    char ch = (char)character.character;
                    if (char.IsWhiteSpace(ch) || ch == '\u200b' || ch == '\u200d' ||
                        CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
                    int at = glyph++;
                    if (!character.isVisible || at < 0 || at >= frame.Plan.Glyphs.Length || ch == '…' && n == info.characterCount - 1 &&
                        at + 1 < frame.Plan.Glyphs.Length) continue;
                    int material = character.materialReferenceIndex;
                    if (material < 0 || material >= info.materialCount) continue;
                    var mesh = meshes[material];
                    int first = character.vertexIndex;
                    if (first < 0 || first + 3 >= mesh.vertexCount) continue;
                    frame.Plan.Animate(at, frame.Elapsed, out float x, out float y, out float scale, out float alpha);
                    if (frame.ProcessGlyph == null && x == 0 && y == 0 && scale == 1 && alpha == 1) continue;
                    var vertices = mesh.vertices;
                    var center = (vertices[first] + vertices[first + 2]) * .5f;
                    var offset = new Vector3(x, y, 0);
                    var colors = mesh.colors32;
                    for (int j = first; j < first + 4; j++)
                    {
                        vertices[j] = center + (vertices[j] - center) * scale + offset;
                        if (alpha >= 1f) continue;
                        var color = colors[j];
                        color.a = (byte)(color.a * alpha);
                        colors[j] = color;
                    }
                    if (frame.ProcessGlyph == null) continue;
                    var quad = new SubtitleEffectGlyph
                    {
                        Index = at, CodePoint = (uint)character.character,
                        BottomLeft = vertices[first], TopLeft = vertices[first + 1],
                        TopRight = vertices[first + 2], BottomRight = vertices[first + 3],
                        BottomLeftColor = colors[first], TopLeftColor = colors[first + 1],
                        TopRightColor = colors[first + 2], BottomRightColor = colors[first + 3]
                    };
                    frame.ProcessGlyph(ref quad, frame.Elapsed, frame.Capture);
                    vertices[first] = quad.BottomLeft;
                    vertices[first + 1] = quad.TopLeft;
                    vertices[first + 2] = quad.TopRight;
                    vertices[first + 3] = quad.BottomRight;
                    colors[first] = quad.BottomLeftColor;
                    colors[first + 1] = quad.TopLeftColor;
                    colors[first + 2] = quad.TopRightColor;
                    colors[first + 3] = quad.BottomRightColor;
                }
            }
            if (frame.Pixels <= .005f) return;
            for (int m = 0; m < info.materialCount; m++)
            {
                var mesh = meshes[m];
                var vertices = mesh.vertices;
                int count = mesh.vertexCount;
                for (int i = 0; i < count; i++)
                {
                    var position = vertices[i];
                    SubtitleStatusAnimation.Warp(position.x, position.y, frame.Pixels, frame.Phase, frame.Em,
                        out float dx, out float dy);
                    vertices[i] = new Vector3(position.x + dx, position.y + dy, position.z);
                }
            }
        }
    }
}
