using System;
using System.Collections.Generic;
using EFT;
using EFT.AnimationSequencePlayer;
using EFT.UI;
using HarmonyLib;
using Subtitle.Config;
using Subtitle.Utils;
using SubtitleSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Subtitle.MonoCompatibility
{
    internal static class NativeSubtitleCompatibility
    {
        private const float StackGap = 12f;
        private static readonly List<Surface> Surfaces = new List<Surface>();
        private static bool s_Rendering;
        private static bool s_StackReserved;
        private static readonly System.Reflection.FieldInfo ActiveLines = AccessTools.DeclaredField(typeof(SubtitlesView), "_activeLines");

        internal static void Install(Harmony harmony)
        {
            Patch(harmony, typeof(SubtitlesView), nameof(SubtitlesView.Show), nameof(ObserveNativeView));
            Patch(harmony, typeof(SubtitlesView), nameof(SubtitlesView.CompileText), nameof(ObserveCompiledView));
            Patch(harmony, typeof(TraderDialogScreen), nameof(TraderDialogScreen.Show), nameof(ObserveDialogueScreen),
                new[] { typeof(TraderDialogScreen.TraderDialogScreenController) });
            Patch(harmony, typeof(SubtitleHandler), nameof(SubtitleHandler.SequencePlayerOnOnSubtitleChanged), nameof(ObserveSequence));
            VisitApiSubtitles.Install(harmony);
            Canvas.preWillRenderCanvases += Render;
        }

        private static void Patch(Harmony harmony, Type type, string method, string postfix, Type[] parameters = null)
        {
            try
            {
                var target = AccessTools.DeclaredMethod(type, method, parameters);
                if (target == null) throw new MissingMethodException(type.FullName, method);
                harmony.Patch(target, postfix: new HarmonyMethod(typeof(NativeSubtitleCompatibility), postfix));
            }
            catch (Exception error)
            {
                Plugin.Log?.LogWarning($"[Native subtitles] Could not hook {type.Name}.{method}: {error.Message}");
            }
        }

        private static void ObserveNativeView(SubtitlesView __instance)
        {
            if (__instance != null)
            {
                var surface = Observe(__instance._textField, __instance.transform);
                surface?.SetCueKeys(null);
            }
        }

        private static void ObserveCompiledView(SubtitlesView __instance)
        {
            if (__instance == null) return;
            var surface = Observe(__instance._textField, __instance.transform);
            if (surface == null) return;
            var keys = new List<string>();
            if (ActiveLines?.GetValue(__instance) is IEnumerable<EFT.Subtitles.ActiveCCLine> lines)
                foreach (var line in lines)
                    if (!string.IsNullOrEmpty(line?.Line?.Key) && !keys.Contains(line.Line.Key)) keys.Add(line.Line.Key);
            surface.SetCueKeys(keys);
        }

        // VisitAPI writes script narration directly into the native view, including before the first compiled cue.
        private static void ObserveDialogueScreen(TraderDialogScreen __instance)
        {
            if (__instance != null) ObserveNativeView(__instance._subtitlesView);
        }

        private static void ObserveSequence(SubtitleHandler __instance)
        {
            if (__instance != null) Observe(__instance._subtitle, __instance._layoutRoot);
        }

        internal static void ObserveRaid(TMP_Text source, Transform root) => Observe(source, root, reserveStack: true);

        private static Surface Observe(TMP_Text source, Transform root, bool reserveStack = false)
        {
            if (!(source is TextMeshProUGUI text) || text == null || root == null) return null;
            foreach (var surface in Surfaces)
                if (surface.Source == text) return surface;
            var created = new Surface(text, root, reserveStack);
            Surfaces.Add(created);
            return created;
        }

        internal static void InvalidateStyle()
        {
            foreach (var surface in Surfaces) surface.InvalidateStyle();
        }

        internal static void Shutdown()
        {
            Canvas.preWillRenderCanvases -= Render;
            foreach (var surface in Surfaces) surface.Dispose();
            Surfaces.Clear();
            UpdateStackReservation();
        }

        private static void Render()
        {
            if (s_Rendering || Surfaces.Count == 0) return;
            s_Rendering = true;
            try
            {
                bool enabled = Settings.ReplaceNativeSubtitles?.Value == true;
                for (int i = Surfaces.Count - 1; i >= 0; i--)
                {
                    var surface = Surfaces[i];
                    if (!surface.IsAlive)
                    {
                        surface.Dispose();
                        Surfaces.RemoveAt(i);
                        continue;
                    }
                    try
                    {
                        if (!enabled || !surface.Present()) surface.Restore();
                    }
                    catch (Exception error)
                    {
                        surface.Restore();
                        if (LogThrottle.Allow("mono.native.subtitle.render", 30))
                            Plugin.Log?.LogWarning("[Native subtitles] " + error);
                    }
                }
                UpdateStackReservation();
            }
            finally
            {
                s_Rendering = false;
            }
        }

        private static void UpdateStackReservation()
        {
            float bottom = float.PositiveInfinity;
            float top = float.NegativeInfinity;
            foreach (var surface in Surfaces)
            {
                if (!surface.ReserveStack || !surface.Caption.TryGetScreenBounds(out float low, out float high)) continue;
                bottom = Mathf.Min(bottom, low);
                top = Mathf.Max(top, high);
            }
            bool reserve = top > bottom;
            if (reserve || s_StackReserved)
                SubtitleManager.Instance?.ReserveNativeNarrationSpace(reserve ? bottom - StackGap : 0f, reserve ? top + StackGap : 0f);
            s_StackReserved = reserve;
        }

        private sealed class Surface
        {
            internal readonly TextMeshProUGUI Source;
            internal readonly NativeCaptionView Caption;
            internal readonly bool ReserveStack;
            private readonly Transform _root;
            private Graphic[] _graphics;
            private readonly List<Graphic> _masked = new List<Graphic>();
            private int? _characterLimit;
            private string _raw;
            private string _formatted;
            private bool _showRole;
            private SubtitleReveal _reveal;
            private string _compiled;
            private List<string> _cueKeys;

            internal void SetCueKeys(List<string> keys)
            {
                _cueKeys = keys;
                _compiled = keys != null ? Source.text : null;
            }

            internal bool IsAlive => Source != null && _root != null;

            internal Surface(TextMeshProUGUI source, Transform root, bool reserveStack)
            {
                Source = source;
                _root = root;
                ReserveStack = reserveStack;
                Caption = new NativeCaptionView(UpdateStackReservation);
            }

            internal void InvalidateStyle()
            {
                _raw = null;
                Caption.Invalidate();
            }

            internal bool Present()
            {
                if (!Source.isActiveAndEnabled || !_root.gameObject.activeInHierarchy || Source.canvas == null ||
                    Source.color.a <= .001f || Source.canvasRenderer.GetInheritedAlpha() <= .001f) return false;

                string raw = Source.text;
                if (string.IsNullOrWhiteSpace(raw)) return false;
                bool showRole = Settings.SubtitleShowRoleTag?.Value != false;
                if (_raw != raw || _showRole != showRole)
                {
                    var label = Settings.SubRole_NativeStory?.Value ?? Color.white;
                    var body = Settings.SubText_Narrator?.Value ?? Color.white;
                    _formatted = NativeNarrationText.Format(raw.Trim(), showRole,
                        ColorUtility.ToHtmlStringRGBA(label), ColorUtility.ToHtmlStringRGBA(body));
                    _raw = raw;
                    _showRole = showRole;
                }

                string original = _cueKeys != null && raw == _compiled
                    ? MerchantOriginals.Find(_cueKeys, LocalizationManager.Instance?.Culture, raw) : null;
                if (!Caption.Present(Source, null, NativeNarrationText.AddOriginal(_formatted, original)) || !Caption.HasGlyphs) return false;
                int visibleCharacters = _reveal.Update(raw, Settings.IntegrationTypewriter?.Value == true,
                    Settings.IntegrationCharactersPerSecond?.Value ?? 35f, Time.unscaledTime);
                Caption.SetVisibleCharacters(visibleCharacters);

                if (Source.maxVisibleCharacters != 0)
                {
                    _characterLimit = Source.maxVisibleCharacters;
                    Source.maxVisibleCharacters = 0;
                }
                if (_graphics == null) _graphics = _root.GetComponentsInChildren<Graphic>(true);
                foreach (var graphic in _graphics)
                {
                    if (graphic == null || !graphic.enabled || !(graphic is Image || graphic is RawImage) ||
                        Caption.Contains(graphic.transform)) continue;
                    graphic.enabled = false;
                    _masked.Add(graphic);
                }
                return true;
            }

            internal void Restore()
            {
                _reveal = default;
                Caption.Hide();
                if (_characterLimit.HasValue && Source != null && Source.maxVisibleCharacters == 0)
                    Source.maxVisibleCharacters = _characterLimit.Value;
                _characterLimit = null;
                foreach (var graphic in _masked)
                    if (graphic != null) graphic.enabled = true;
                _masked.Clear();
            }

            internal void Dispose()
            {
                Restore();
                Caption.Dispose();
            }
        }
    }
}
