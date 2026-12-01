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
        private List<KeyValuePair<int, TextMeshProUGUI>> _warpLayers;
        private bool _warping;
        private float _nextWarpUpdate;
        private TextMeshProUGUI[] _dialogueBlur;
        private TextMeshProUGUI[] _statusBlur;
        private RectTransform _motionRoot;
        private SubtitleEffectPlan _plan;
        private TextMeshProUGUI _stable, _shake, _garble, _ghostLeft, _ghostRight;
        private string _paintedSource;
        private bool _shownShake, _shownGarble, _shownStatusBlur, _shownGhost;
        private bool _containsShake, _containsGarble, _containsBlur, _visible;
        private float _start;
        private int _seed;

        internal SubtitleEffectRenderer(TextMeshProUGUI source)
        {
            _source = source;
        }

        internal void SetPlan(SubtitleEffectPlan plan, float now, int seed)
        {
            Clear();
            _plan = plan;
            _start = now;
            _seed = seed;
            _containsShake = plan != null && Array.IndexOf(plan.Glyphs, DialogueEffectKind.Shake) >= 0;
            _containsGarble = plan != null && Array.IndexOf(plan.Glyphs, DialogueEffectKind.Garble) >= 0;
            _containsBlur = plan != null && Array.IndexOf(plan.Glyphs, DialogueEffectKind.Blur) >= 0;
        }

        internal void InvalidateStyle() => _paintedSource = null;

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
            if (!_source) return;

            float elapsed = now - _start;
            bool shake = _containsShake && elapsed < .68f;
            bool garble = _containsGarble && elapsed < .52f;
            if (!enabled || (!shake && !garble && !_containsBlur && !status.HasEffect))
            {
                if (_visible) RestoreBase();
                return;
            }

            bool statusBlur = status.Blur > .002f;
            bool ghost = status.Ghost > .002f;
            bool repaint = !_visible || _paintedSource != _source.text || shake != _shownShake ||
                garble != _shownGarble || statusBlur != _shownStatusBlur || ghost != _shownGhost;
            if (repaint) Repaint(shake, garble, statusBlur, ghost);

            float textScale = Mathf.Clamp(_source.fontSize / 32f, .75f, 1.35f);
            _motionRoot.anchoredPosition = status.Motion * textScale;
            float coreOpacity = 1f - .85f * status.Blur;
            SetOpacity(_stable, coreOpacity);

            if (shake)
            {
                float strength = 2.8f * Mathf.Clamp01(1f - elapsed / .68f);
                _shake.rectTransform.anchoredPosition = new Vector2(
                    Mathf.Sin(elapsed * 93f) * strength, Mathf.Sin(elapsed * 131f) * strength * .65f);
                SetOpacity(_shake, coreOpacity);
            }
            if (garble) SetOpacity(_garble, coreOpacity);

            if (statusBlur)
            {
                float radius = Mathf.Lerp(.75f, 3.8f, status.Blur) * textScale;
                // A separable three-tap binomial kernel [1, 2, 1] on each axis.
                for (int i = 0; i < _statusBlur.Length; i++)
                {
                    float weight = i == 0 ? .25f : i <= 4 ? .125f : .0625f;
                    _statusBlur[i].rectTransform.anchoredPosition = BlurOffsets[i] * radius;
                    SetOpacity(_statusBlur[i], weight * status.Blur);
                }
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
            UpdateWarp(now, status.WarpAmplitude * textScale, status.WarpPhase, repaint);
        }

        private void UpdateWarp(float now, float amplitude, float phase, bool repaint)
        {
            if (!(amplitude > .005f))
            {
                ClearWarp();
                return;
            }
            // The slow wave does not need a text geometry rebuild on every rendered frame.
            if (_warping && !repaint && now < _nextWarpUpdate) return;
            _nextWarpUpdate = now + 1f / 30f;
            _warping = true;
            foreach (var layer in _warpLayers)
            {
                if (layer.Value != null && layer.Value.gameObject.activeSelf)
                    SubtitleTextWarpPatch.Request(layer.Key, layer.Value, amplitude, phase);
                else
                    SubtitleTextWarpPatch.Forget(layer.Key);
            }
        }

        internal void ClearWarp()
        {
            if (!_warping) return;
            _warping = false;
            foreach (var layer in _warpLayers)
            {
                SubtitleTextWarpPatch.Forget(layer.Key);
                if (layer.Value != null && layer.Value.gameObject.activeSelf)
                    layer.Value.SetVerticesDirty();
            }
        }

        private void Repaint(bool shake, bool garble, bool statusBlur, bool ghost)
        {
            string source = _source.text;
            bool splitDialogue = shake || garble || _containsBlur;
            string stable = splitDialogue
                ? SubtitleEffectText.Paint(source, _plan, 0, shake, garble, _seed)
                : source;
            SetLayer(ref _stable, stable, true, 1f);
            SetLayer(ref _shake, shake ? SubtitleEffectText.Paint(source, _plan, DialogueEffectKind.Shake, shake, garble, _seed) : null, shake, 1f);
            SetLayer(ref _garble, garble ? SubtitleEffectText.Paint(source, _plan, DialogueEffectKind.Garble, shake, garble, _seed) : null, garble, 1f);

            if (_containsBlur)
            {
                string blurred = SubtitleEffectText.Paint(source, _plan, DialogueEffectKind.Blur, shake, garble, _seed);
                if (_dialogueBlur == null) _dialogueBlur = new TextMeshProUGUI[BlurOffsets.Length];
                for (int i = 0; i < _dialogueBlur.Length; i++)
                {
                    SetLayer(ref _dialogueBlur[i], blurred, true, i == 0 ? .24f : i <= 4 ? .15f : .09f);
                    _dialogueBlur[i].rectTransform.anchoredPosition = BlurOffsets[i] * (i <= 4 ? 6f : 4.2f);
                }
            }
            else if (_dialogueBlur != null)
            {
                foreach (var layer in _dialogueBlur)
                    if (layer) layer.gameObject.SetActive(false);
            }

            string statusText = null;
            if (statusBlur || ghost)
                statusText = _containsBlur || garble
                    ? SubtitleEffectText.Paint(source, _plan, 0, shake, garble, _seed, mergeVisibleLayers: true)
                    : source;

            if (statusBlur && _statusBlur == null) _statusBlur = new TextMeshProUGUI[BlurOffsets.Length];
            if (_statusBlur != null)
                for (int i = 0; i < _statusBlur.Length; i++)
                    SetLayer(ref _statusBlur[i], statusText, statusBlur, 0f);

            SetLayer(ref _ghostLeft, statusText, ghost, 0f);
            SetLayer(ref _ghostRight, statusText, ghost, 0f);
            _shownShake = shake;
            _shownGarble = garble;
            _shownStatusBlur = statusBlur;
            _shownGhost = ghost;
            _paintedSource = source;
            _visible = true;
            _motionRoot.gameObject.SetActive(true);
            SetOpacity(_source, 0f);
        }

        private void SetLayer(ref TextMeshProUGUI layer, string text, bool active, float opacity)
        {
            if (!active)
            {
                if (layer) layer.gameObject.SetActive(false);
                return;
            }
            if (!layer)
            {
                if (!_motionRoot)
                    _motionRoot = CreateLayerRect("SubtitleEffects", _source.transform);
                var rt = CreateLayerRect("SubtitleEffectLayer", _motionRoot, typeof(TextMeshProUGUI));
                layer = rt.GetComponent<TextMeshProUGUI>();
                SubtitleTextWarpPatch.Attach(layer);
                layer.raycastTarget = false;
                if (_warpLayers == null) _warpLayers = new List<KeyValuePair<int, TextMeshProUGUI>>();
                _warpLayers.Add(new KeyValuePair<int, TextMeshProUGUI>(layer.GetInstanceID(), layer));
            }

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

            layer.fontSharedMaterial = opacity >= 1f ? _source.fontSharedMaterial : _source.font.material;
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
            _plan = null;
            _containsShake = _containsGarble = _containsBlur = false;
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
