using System;
using System.Collections.Generic;
using Subtitle.Patch;
using Subtitle.Api;
using Subtitle.Utils;
using UnityEngine;
using TMPro;

namespace SubtitleSystem
{
    internal sealed class SubtitleEffectRenderer
    {
        private static readonly Vector2[] BlurOffsets =
        {
            Vector2.zero, Vector2.right, Vector2.left, Vector2.up, Vector2.down,
            new Vector2(1f, 1f), new Vector2(-1f, 1f), new Vector2(1f, -1f), new Vector2(-1f, -1f)
        };

        private readonly TextMeshProUGUI _source;
        private readonly SubtitleEffectChannel _channel;
        private readonly bool _preview;
        private CustomEffectPlayback _extensions;
        private SubtitleTextWarpPatch.GlyphProcessor _processGlyph;
        private Action _beginGeometry;
        private int _rewriteFrame = -1;
        private List<KeyValuePair<int, TextMeshProUGUI>> _warpLayers;
        private bool _warping;
        private float _nextWarpUpdate;
        private TextMeshProUGUI _dialogueBlur, _movingBlur;
        private int _frame = -1;
        private TextMeshProUGUI _statusBlur;
        private float _statusRadius;
        private RectTransform _motionRoot;
        private SubtitleEffectPlan _plan;
        private TextMeshProUGUI _stable, _shake, _garble, _ghostLeft, _ghostRight;
        private string _paintedSource;
        private bool _shownShake, _shownGarble, _shownStatusBlur, _shownGhost;
        private bool _containsShake, _containsGarble, _containsBlur, _staticBlur, _visible;
        private float _start;
        private int _seed;

        internal SubtitleEffectRenderer(TextMeshProUGUI source, SubtitleEffectChannel channel = SubtitleEffectChannel.Subtitle, bool preview = false)
        {
            _source = source;
            _channel = channel;
            _preview = preview;
        }

        internal void SetPlan(SubtitleEffectPlan plan, float now, int seed)
        {
            Clear();
            _plan = plan;
            _start = now;
            _seed = seed;
            _frame = -1;
            _containsShake = plan?.NeedsLayer(DialogueEffectKind.Shake) == true;
            _containsGarble = plan?.NeedsLayer(DialogueEffectKind.Garble) == true;
            _containsBlur = plan?.NeedsLayer(DialogueEffectKind.Blur) == true;
            _staticBlur = _containsBlur && plan.NeedsLayer(DialogueEffectKind.Blur, moving: true);
        }

        internal void InvalidateStyle() => _paintedSource = null;

        internal void UpdateDialogue(float now)
        {
            if (_plan != null)
                Update(now, default, Subtitle.Config.Settings.SubtitleEffectsEnabled?.Value == true);
        }

        internal bool UpdatePreview(float started, float now)
        {
            if (_start != started || _plan == null) return false;
            Update(now, default, true);
            return true;
        }

        internal void EndPreview(float started)
        {
            if (_start == started) Clear();
        }

        internal void Update(float now, SubtitleStatusVisual status, bool enabled)
        {
            // A recycled row can still own the renderer from its previous
            // occupant. Neutral frames need no effect scope or Unity calls.
            if (_plan == null && !_visible && !status.HasEffect) return;
            using (_preview ? default : SubtitlePerformance.Measure(PerfPart.Effects))
                RenderEffects(now, status, enabled);
        }

        private void RenderEffects(float now, SubtitleStatusVisual status, bool enabled)
        {
            if (!_source) return;

            float elapsed = Mathf.Max(0f, now - _start);
            if (enabled && _plan?.Custom != null && _extensions == null)
            {
                if (!_motionRoot) _motionRoot = CreateLayerRect("SubtitleEffects", _source.transform);
                _extensions = new CustomEffectPlayback(_plan, _motionRoot, _channel, _preview, _seed);
                _processGlyph = _extensions.Modify;
                _beginGeometry = _extensions.BeginGeometry;
            }
            bool custom = _extensions?.Active == true;
            var motion = _plan?.Shake;
            var noise = _plan?.Noise;
            bool shake = _containsShake && (motion?.Continuous == true || elapsed < .68f);
            bool garble = _containsGarble && elapsed < .52f;
            int frame = noise != null && (noise.Continuous || elapsed < .52f)
                ? Mathf.FloorToInt(Mathf.Max(0, elapsed) * noise.Rate) : -1;
            if (!enabled || (!shake && !garble && !_containsBlur && !status.HasEffect && frame < 0 && _plan?.Style == null && _plan?.HasVertexEffects != true && !custom))
            {
                if (_visible) RestoreBase();
                if (!enabled) StopCustomEffects();
                return;
            }

            bool statusBlur = status.Blur > .002f;
            bool ghost = status.Ghost > .002f;
            bool repaint = !_visible || _paintedSource != _source.text || shake != _shownShake ||
                garble != _shownGarble || statusBlur != _shownStatusBlur || ghost != _shownGhost;
            repaint |= _frame != frame;
            _frame = frame;
            int rewriteFrame = _extensions?.RewritesGlyphs == true ? Mathf.FloorToInt(elapsed * 30f) : -1;
            repaint |= _rewriteFrame != rewriteFrame;
            _rewriteFrame = rewriteFrame;
            if (repaint) Repaint(shake, garble, statusBlur, ghost, elapsed);

            float textScale = Mathf.Clamp(_source.fontSize / 32f, .75f, 1.35f);
            _motionRoot.anchoredPosition = status.Motion * textScale;
            float coreOpacity = 1f - .85f * status.Blur;
            SetOpacity(_stable, coreOpacity);

            if (shake)
            {
                float strength = (motion?.Amount ?? 2.8f) * (motion?.Continuous == true ? 1f : Mathf.Clamp01(1f - elapsed / .68f));
                float phase = elapsed * (motion?.Rate ?? 15) * 2f * Mathf.PI;
                var offset = new Vector2(Mathf.Sin(phase) * strength, Mathf.Sin(phase * 1.41f) * strength * .65f);
                _shake.rectTransform.anchoredPosition = offset;
                if (_plan.Overlap && _movingBlur != null) _movingBlur.rectTransform.anchoredPosition = offset;
                SetOpacity(_shake, coreOpacity);
            }
            if (garble) SetOpacity(_garble, coreOpacity);

            if (statusBlur)
            {
                float radius = Mathf.Lerp(.75f, 3.8f, status.Blur) * textScale;
                if (Mathf.Abs(radius - _statusRadius) > .025f)
                {
                    _statusRadius = radius;
                    SubtitleTextWarpPatch.Rebuild(_statusBlur);
                }
                SetOpacity(_statusBlur, status.Blur);
            }

            if (ghost)
            {
                float offset = 1f + 7f * status.Ghost;
                float opacity = status.Ghost * (1f - .3f * status.Blur);
                _ghostLeft.rectTransform.anchoredPosition = (new Vector2(-offset, .30f * offset) + status.LeftGhostMotion) * textScale;
                _ghostRight.rectTransform.anchoredPosition = (new Vector2(offset, -.22f * offset) + status.RightGhostMotion) * textScale;
                SetOpacity(_ghostLeft, opacity * .31f);
                SetOpacity(_ghostRight, opacity * .19f);
            }
            _extensions?.Draw(elapsed);
            UpdateWarp(now, status.WarpAmplitude * textScale, status.WarpPhase, repaint);
        }

        private void UpdateWarp(float now, float amplitude, float phase, bool repaint)
        {
            bool custom = _extensions?.Active == true;
            if (!(amplitude > .005f) && _plan?.HasVertexEffects != true && !custom)
            {
                ClearWarp();
                return;
            }
            // The slow wave does not need a text geometry rebuild on every rendered frame.
            if (_warping && !repaint && now < _nextWarpUpdate) return;
            _nextWarpUpdate = now + 1f / 30f;
            _warping = true;
            for (int i = 0; i < _warpLayers.Count; i++)
            {
                var layer = _warpLayers[i];
                if (layer.Value != null && layer.Value.gameObject.activeSelf)
                    SubtitleTextWarpPatch.Request(layer.Key, layer.Value, amplitude, phase, _plan, Mathf.Max(0f, now - _start),
                        custom ? _processGlyph : null, custom ? _beginGeometry : null, custom && layer.Value == _stable);
                else
                    SubtitleTextWarpPatch.Forget(layer.Key);
            }
        }

        internal void ClearWarp()
        {
            if (!_warping) return;
            _warping = false;
            for (int i = 0; i < _warpLayers.Count; i++)
            {
                var layer = _warpLayers[i];
                SubtitleTextWarpPatch.Forget(layer.Key);
                if (layer.Value != null && layer.Value.gameObject.activeSelf)
                    SubtitleTextWarpPatch.Rebuild(layer.Value);
            }
        }

        private void Repaint(bool shake, bool garble, bool statusBlur, bool ghost, float elapsed)
        {
            string source = _plan == null ? _source.text : SubtitleEffectText.Decorate(_source.text, _plan, _frame, _seed);
            if (_rewriteFrame >= 0)
                source = SubtitleEffectText.RewriteGlyphs(source, _plan, (index, glyph) => _extensions.Rewrite(index, glyph, elapsed));
            bool splitDialogue = shake || garble || _containsBlur;
            string stable = splitDialogue
                ? SubtitleEffectText.Paint(source, _plan, 0, shake, garble, _seed)
                : source;
            SetLayer(ref _stable, stable, true, 1f);
            SetLayer(ref _shake, shake ? SubtitleEffectText.Paint(source, _plan, DialogueEffectKind.Shake, shake, garble, _seed) : null, shake, 1f);
            SetLayer(ref _garble, garble ? SubtitleEffectText.Paint(source, _plan, DialogueEffectKind.Garble, shake, garble, _seed) : null, garble, 1f);

            SetBlur(ref _dialogueBlur, shake ? _staticBlur : _containsBlur, source, DialogueEffectKind.Blur, shake, garble);
            SetBlur(ref _movingBlur, shake && _plan.Overlap, source, SubtitleEffectPlan.MovingBlur, shake, garble);

            string statusText = null;
            if (statusBlur || ghost)
                statusText = _containsBlur || garble
                    ? SubtitleEffectText.Paint(source, _plan, 0, shake, garble, _seed, mergeVisibleLayers: true)
                    : source;

            bool createBlur = statusBlur && !_statusBlur;
            SetLayer(ref _statusBlur, statusText, statusBlur, 0f);
            if (createBlur)
            {
                // Attach AFTER the glyph/warp callback: distort the originals only once.
                _statusBlur.vertexBufferAutoSizeReduction = false;
                _statusBlur.OnPreRenderText += ExpandStatusBlur;
            }

            SetLayer(ref _ghostLeft, statusText, ghost, 0f);
            SetLayer(ref _ghostRight, statusText, ghost, 0f);
            _shownShake = shake;
            _shownGarble = garble;
            _shownStatusBlur = statusBlur;
            _shownGhost = ghost;
            _paintedSource = _source.text;
            _visible = true;
            _motionRoot.gameObject.SetActive(true);
            SetOpacity(_source, 0f);
        }

        // Keep TMP's own material, masks and fallback-font submeshes. Duplicate quads
        // in the upload buffer instead of laying out the same string nine times.
        private void ExpandStatusBlur(TMP_TextInfo info)
        {
            using (_preview ? default : SubtitlePerformance.Measure(PerfPart.Effects))
                ExpandSamples(info, _statusRadius, true);
        }

        private void ExpandDialogueBlur(TMP_TextInfo info)
        {
            using (_preview ? default : SubtitlePerformance.Measure(PerfPart.Effects))
                ExpandSamples(info, _plan?.Blur?.Amount ?? 6, false);
        }

        // One layout per moving/static group. Expand AFTER glyph transformations
        // so all nine taps have identical line breaks, UVs, warp and font fallbacks.
        private static void ExpandSamples(TMP_TextInfo info, float radius, bool status)
        {
            var meshes = info.meshInfo;
            for (int m = 0; m < info.materialCount; m++)
            {
                var mesh = meshes[m];
                int count = mesh.vertexCount;
                // TMP UI meshes use 16-bit indices. Preserve symmetry on very long
                // custom lines; if even five taps cannot fit, keep the original.
                if (count == 0 || count > 65532 / 5) continue;
                int taps = count > 65532 / BlurOffsets.Length ? 5 : BlurOffsets.Length;
                int total = count * taps;
                if (mesh.vertices.Length < total) mesh.ResizeMeshInfo((total + 3) / 4);
                var positions = mesh.vertices;
                var colors = mesh.colors32;
                var uv = mesh.uvs0;
                var sdf = mesh.uvs2;
                // Write the center last so every tap uses the unattenuated alpha.
                for (int tap = taps - 1; tap >= 0; tap--)
                {
                    float distance = !status && tap > 4 ? radius * .7f : radius;
                    var delta = (Vector3)(BlurOffsets[tap] * distance);
                    int percent = tap == 0 ? 24 : tap <= 4 ? 15 : 9;
                    int divisor = tap == 0 ? 4 : tap <= 4 ? 8 : 16;
                    int first = tap * count;
                    for (int i = 0; i < count; i++)
                    {
                        int j = first + i;
                        positions[j] = positions[i] + delta;
                        uv[j] = uv[i];
                        sdf[j] = sdf[i];
                        var color = colors[i];
                        if (taps == 5)
                            color.a = (byte)((color.a * (tap == 0 ? 28 : 18) + 50) / 100);
                        else
                            color.a = status ? (byte)((color.a + divisor / 2) / divisor)
                                : (byte)((color.a * percent + 50) / 100);
                        colors[j] = color;
                    }
                }
                mesh.vertexCount = total;
                meshes[m] = mesh;
            }
        }

        private void SetBlur(ref TextMeshProUGUI layer, bool active, string source,
            DialogueEffectKind kind, bool shake, bool garble)
        {
            if (!active)
            {
                if (layer) layer.gameObject.SetActive(false);
                return;
            }
            bool create = !layer;
            string blurred = SubtitleEffectText.Paint(source, _plan, kind, shake, garble, _seed);
            SetLayer(ref layer, blurred, true, 1f, useFontMaterial: true);
            if (create)
            {
                layer.vertexBufferAutoSizeReduction = false;
                layer.OnPreRenderText += ExpandDialogueBlur;
            }
            layer.rectTransform.anchoredPosition = Vector2.zero;
            // Reused layers may have exactly the same text and a different radius.
            SubtitleTextWarpPatch.Rebuild(layer);
        }

        // Reuse the two layers needed by the most common first motion effect.
        // No plan, geometry callback, random source or custom effect is started.
        internal void PrepareBaseLayer()
        {
            if (!_source || _source.gameObject.activeInHierarchy || _stable || _visible) return;
            _stable = CreateTextLayer();
            _motionRoot.gameObject.SetActive(false);
            if (_source.font != null)
                SetLayer(ref _stable, string.Empty, true, 1f);
            if (!_shake)
            {
                _shake = CreateTextLayer();
                _shake.gameObject.SetActive(false);
            }
        }

        private TextMeshProUGUI CreateTextLayer()
        {
            if (!_motionRoot)
                _motionRoot = CreateLayerRect("SubtitleEffects", _source.transform);
            var rt = CreateLayerRect("SubtitleEffectLayer", _motionRoot, typeof(TextMeshProUGUI));
            var layer = rt.GetComponent<TextMeshProUGUI>();
            SubtitleTextWarpPatch.Attach(layer, _preview);
            layer.raycastTarget = false;
            if (_warpLayers == null) _warpLayers = new List<KeyValuePair<int, TextMeshProUGUI>>();
            _warpLayers.Add(new KeyValuePair<int, TextMeshProUGUI>(layer.GetInstanceID(), layer));
            return layer;
        }

        private void SetLayer(ref TextMeshProUGUI layer, string text, bool active, float opacity, bool useFontMaterial = false)
        {
            if (!active)
            {
                if (layer) layer.gameObject.SetActive(false);
                return;
            }
            if (!layer) layer = CreateTextLayer();

            layer.gameObject.SetActive(true);
            layer.font = _source.font;
            layer.fontSize = _source.fontSize;
            layer.fontStyle = _source.fontStyle;
            layer.lineSpacing = _source.lineSpacing;
            layer.alignment = _source.alignment;
            layer.enableWordWrapping = _source.enableWordWrapping;
            layer.overflowMode = _source.overflowMode;
            layer.enableAutoSizing = false;
            layer.richText = true;
            layer.color = _source.color;
            layer.text = text;
            SetOpacity(layer, opacity);

            layer.fontSharedMaterial = !useFontMaterial && opacity >= 1f ? _source.fontSharedMaterial : _source.font.material;
        }

        private static void SetOpacity(TextMeshProUGUI text, float opacity)
        {
            text.canvasRenderer.SetAlpha(opacity);
            var transform = text.transform;
            for (int i = 0; i < transform.childCount; i++)
            {
                var subMesh = transform.GetChild(i).GetComponent<TMP_SubMeshUI>();
                if (subMesh != null)
                    subMesh.canvasRenderer.SetAlpha(opacity);
            }
        }

        private static RectTransform CreateLayerRect(string name, Transform parent, Type extraComponent = null)
        {
            var go = extraComponent == null
                ? UnityCompat.CreateGameObject(name, typeof(RectTransform))
                : UnityCompat.CreateGameObject(name, typeof(RectTransform), extraComponent);
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return rt;
        }

        internal void Clear()
        {
            if (_visible) RestoreBase();
            StopCustomEffects();
            _plan = null;
            _containsShake = _containsGarble = _containsBlur = false;
        }

        private void StopCustomEffects()
        {
            _extensions?.Dispose();
            _extensions = null;
            _processGlyph = null;
            _beginGeometry = null;
            _rewriteFrame = -1;
        }

        private void RestoreBase()
        {
            ClearWarp();
            if (_source) SetOpacity(_source, 1f);
            if (_motionRoot) _motionRoot.gameObject.SetActive(false);
            _visible = false;
            _paintedSource = null;
        }
    }
}
