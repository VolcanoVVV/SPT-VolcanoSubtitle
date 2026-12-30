using System;
using System.Collections.Generic;
using Subtitle.Api;
using Subtitle.Config;
using Subtitle.Utils;
using UnityEngine;

namespace SubtitleSystem
{
    internal sealed class CustomEffectPlayback : IDisposable
    {
        private sealed class Layer
        {
            internal string Id;
            internal CustomSubtitleEffect Effect;
            internal RectTransform Overlay;
            internal DialogueEffectKind[] Mask;
            internal bool Rewrites;
            internal readonly List<SubtitleEffectGlyph> Glyphs = new List<SubtitleEffectGlyph>();
        }

        private readonly List<Layer> _layers = new List<Layer>();
        private readonly SubtitleEffectChannel _channel;
        private readonly bool _preview;
        private readonly int _seed;
        internal bool Active => _layers.Count > 0;
        internal bool RewritesGlyphs => _layers.Exists(layer => layer.Rewrites);

        internal CustomEffectPlayback(SubtitleEffectPlan plan, Transform anchor, SubtitleEffectChannel channel, bool preview, int seed)
        {
            _channel = channel;
            _preview = preview;
            _seed = seed;
            foreach (var choice in plan.Custom)
            {
                if (!SubtitleEffects.TryGet(choice.Effect.EffectId, out var registration)) continue;
                var layer = new Layer { Id = choice.Effect.EffectId, Mask = choice.Mask };
                try
                {
                    layer.Effect = registration.Factory(choice.Effect.ParametersJson);
                    if (layer.Effect == null) continue;
                    layer.Overlay = UiWidgets.CreateRect(anchor, "DialogueEffect:" + layer.Id,
                        Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                    var group = layer.Overlay.gameObject.AddComponent<CanvasGroup>();
                    group.blocksRaycasts = group.interactable = false;
                    layer.Rewrites = layer.Effect.RewritesGlyphs;
                    layer.Effect.Start(new SubtitleEffectContext(layer.Overlay, plan.PlainText, channel, preview));
                    _layers.Add(layer);
                }
                catch (Exception error) { Close(layer, error); }
            }
        }

        internal string Rewrite(int index, string text, float elapsed)
        {
            var frame = new SubtitleEffectFrame(elapsed, _seed, _channel, _preview);
            for (int i = 0; i < _layers.Count; i++)
            {
                var layer = _layers[i];
                if (!layer.Rewrites || layer.Mask[index] == 0) continue;
                try { text = layer.Effect.RewriteGlyph(frame, index, text) ?? text; }
                catch (Exception error)
                {
                    _layers.RemoveAt(i--);
                    Close(layer, error);
                }
            }
            return text;
        }

        internal void BeginGeometry()
        {
            foreach (var layer in _layers) layer.Glyphs.Clear();
        }

        internal void Modify(ref SubtitleEffectGlyph glyph, float elapsed, bool capture)
        {
            var frame = new SubtitleEffectFrame(elapsed, _seed, _channel, _preview);
            for (int i = 0; i < _layers.Count; i++)
            {
                var layer = _layers[i];
                if (layer.Mask[glyph.Index] == 0) continue;
                var before = glyph;
                try
                {
                    layer.Effect.ModifyGlyph(frame, ref glyph);
                    if (!Finite(glyph.BottomLeft) || !Finite(glyph.TopLeft) || !Finite(glyph.TopRight) || !Finite(glyph.BottomRight))
                        throw new InvalidOperationException("Effect returned a non-finite vertex.");
                    glyph.Index = before.Index;
                    glyph.CodePoint = before.CodePoint;
                }
                catch (Exception error)
                {
                    glyph = before;
                    _layers.RemoveAt(i--);
                    Close(layer, error);
                }
            }
            if (!capture) return;
            foreach (var layer in _layers)
                if (layer.Mask[glyph.Index] != 0) layer.Glyphs.Add(glyph);
        }

        internal void Draw(float elapsed)
        {
            var frame = new SubtitleEffectFrame(elapsed, _seed, _channel, _preview);
            for (int i = 0; i < _layers.Count; i++)
            {
                var layer = _layers[i];
                try { layer.Effect.Draw(frame, layer.Glyphs); }
                catch (Exception error)
                {
                    _layers.RemoveAt(i--);
                    Close(layer, error);
                }
            }
        }

        private static bool Finite(Vector3 point) =>
            Finite(point.x) && Finite(point.y) && Finite(point.z);

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static void Close(Layer layer, Exception failure = null)
        {
            try { layer.Effect?.Dispose(); }
            catch (Exception error) { if (failure == null) failure = error; }
            finally
            {
                if (layer.Overlay != null)
                {
                    layer.Overlay.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(layer.Overlay.gameObject);
                }
            }
            if (failure != null && LogThrottle.Allow("effect.extension." + layer.Id, 10))
                Subtitle.Plugin.Log?.LogWarning("[Subtitle effects] " + layer.Id + ": " + failure);
        }

        public void Dispose()
        {
            foreach (var layer in _layers) Close(layer);
            _layers.Clear();
        }
    }
}
