using System.Collections.Generic;
using Subtitle.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace SubtitleSystem
{
    // The battle screen controls the session lifetime, never the render hierarchy.
    internal sealed class SubtitleCanvas
    {
        private Canvas _output;
        private Component _screen;
        private Canvas _hudParent;
        private readonly List<Canvas> _hudCanvases = new List<Canvas>();
        private bool _hidden;

        internal bool IsVisible => _output != null && _output.isActiveAndEnabled;

        internal Canvas Create()
        {
            if (_output != null) return _output;
            var root = UnityCompat.CreateGameObject("VolcanoSubtitleCanvas",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            _hidden = false;
            _output = root.GetComponent<Canvas>();
            _output.renderMode = RenderMode.ScreenSpaceOverlay;
            _output.sortingOrder = 10; // Above bubbles, below F9 and debug panels.
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            return _output;
        }

        internal void BindBattleHud(Component screen)
        {
            _screen = screen;
            _hudCanvases.Clear();
            _hudParent = screen != null ? screen.GetComponentInParent<Canvas>() : null;
            if (screen == null) return;
            foreach (var canvas in screen.GetComponentsInChildren<Canvas>(true))
                _hudCanvases.Add(canvas);
        }

        private bool IsHudHidden()
        {
            // A spectator-only connection may have no battle screen at all.
            if (_screen == null || !_screen.gameObject.activeInHierarchy) return true;
            if (_hudParent != null && !_hudParent.enabled) return true;
            bool found = false;
            foreach (var canvas in _hudCanvases)
            {
                if (canvas == null || !canvas.gameObject.activeInHierarchy) continue;
                if (canvas.enabled) return false;
                found = true;
            }
            return found;
        }

        internal bool SyncVisibility(bool followHud)
        {
            bool hidden = followHud && IsHudHidden();
            if (hidden != _hidden && _output != null) _output.enabled = !hidden;
            _hidden = hidden;
            return hidden;
        }

        internal void RestoreVisibility()
        {
            if (_output != null) _output.enabled = !_hidden;
        }

        internal void Release()
        {
            _screen = null;
            _hudParent = null;
            _hudCanvases.Clear();
            _hidden = false;
            if (_output != null) Object.Destroy(_output.gameObject);
            _output = null;
        }
    }
}
