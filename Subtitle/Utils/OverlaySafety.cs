using System;
using Newtonsoft.Json.Linq;
using Subtitle.Config;
using Subtitle.DebugTools;
using Subtitle.SettingsUI;
using UnityEngine;
using UnityEngine.UI;

namespace Subtitle.Utils
{
    // Only the four private interface canvases are registered here. Never search
    // for canvases by name or change the game's HUD, cursor flags or camera.
    internal sealed class OverlaySafety
    {
        internal static readonly OverlaySafety SettingsPanel = new OverlaySafety("settings");
        internal static readonly OverlaySafety Filter = new OverlaySafety("filter");
        internal static readonly OverlaySafety Voice = new OverlaySafety("voice");
        internal static readonly OverlaySafety Diagnostics = new OverlaySafety("diagnostics");
        private static readonly OverlaySafety[] All = { SettingsPanel, Filter, Voice, Diagnostics };

        private readonly string _name;
        private Canvas _canvas;
        private GameObject _root;
        private CanvasGroup _group;
        private Image _background;
        private Color _initialTint;
        private bool _open;
        private static float _nextCheck;
        private static bool _recovering;
        private static JObject _lastRecovery;

        private OverlaySafety(string name) { _name = name; }

        internal static float Opacity(float value) => float.IsNaN(value) ? 1f : Mathf.Clamp(value, .2f, 1f);

        internal void Bind(Canvas canvas, GameObject root, CanvasGroup group = null)
        {
            if (_canvas != null && _canvas != canvas) Hide("replace");
            _canvas = canvas;
            _root = root;
            _group = group;
            _background = root.GetComponent<Image>();
            if (_background != null) _initialTint = _background.color;
            Hide("ready");
        }

        internal void Show()
        {
            if (_recovering) throw new InvalidOperationException("Cannot reopen an overlay during recovery");
            if (_canvas == null || _root == null) throw new InvalidOperationException(_name + " UI unavailable");
            if (_background != null) _background.color = _initialTint;
            if (_group != null)
            {
                _group.interactable = true;
                _group.blocksRaycasts = true;
            }
            _root.SetActive(true);
            _canvas.enabled = true;
            _canvas.gameObject.SetActive(true);
            if (!_root.activeInHierarchy) throw new InvalidOperationException(_name + " UI inactive");
            _open = true;
            Record("open");
        }

        // First cut off both drawing and raycasts, including sibling tooltips.
        // Remaining cleanup is allowed to fail without trapping the player.
        internal void Hide(string reason = "close")
        {
            _open = false;
            try
            {
                if (_canvas != null) _canvas.gameObject.SetActive(false);
            }
            finally
            {
                if (_root != null) _root.SetActive(false);
            }
            Record(reason);
        }

        internal void Detach(Canvas owner)
        {
            if (_canvas != owner) return;
            try { Hide("detach"); }
            finally
            {
                _root = null;
                _canvas = null;
                _group = null;
                _background = null;
            }
        }

        internal static void Attempt(string operation, Action action)
        {
            try { action(); }
            catch (Exception error) { Failure(operation, error); }
        }

        internal static void Failure(string operation, Exception error)
        {
            try
            {
                RecordEvent("error", operation, null);
                Plugin.Log?.LogError("[Subtitle UI] " + operation + ": " + error);
            }
            catch (Exception) { /* Logging can be unavailable during shutdown. */ }
        }

        internal static void Recover(string reason)
        {
            if (_recovering) return;
            _recovering = true;
            try
            {
                // Export typically happens after the problem has disappeared. Keep
                // a separate pre-recovery snapshot, even if the event log wraps.
                try
                {
                    var snapshot = Snapshot();
                    snapshot["reason"] = reason;
                    _lastRecovery = snapshot;
                }
                catch (Exception error) { Failure("UI snapshot", error); }
                finally { HideAll(reason); }
            }
            finally { _recovering = false; }
        }

        private static void HideAll(string reason)
        {
            // Hide every registered canvas before invoking any window callbacks.
            foreach (var gate in All)
            {
                try
                {
                    if (gate._canvas == null && gate._root == null) continue;
                    gate.Record(reason);
                    gate.Hide("hidden");
                }
                catch (Exception error) { Failure(gate._name, error); }
            }
            Attempt("release input", SubtitleInterfaceCursor.Release);
            Attempt("pause filter", PhraseFilterPanel.Suspend);
            Attempt("pause editor", SettingsWindow.Suspend);
            Attempt("pause debug", DebugPhrasePanel.Suspend);
        }

        internal static void LeaveWorld()
        {
            foreach (var gate in All)
                if (gate._open || (gate._canvas != null && gate._canvas.gameObject.activeSelf))
                {
                    Recover("raid end");
                    return;
                }
            if (SubtitleInterfaceCursor.IsActive || SubtitleInterfaceCursor.BlocksGameplay)
                Attempt("release input", SubtitleInterfaceCursor.Release);
        }

        private bool Inconsistent()
        {
            bool canvas = _canvas != null && _canvas.gameObject.activeSelf;
            bool panel = _root != null && _root.activeSelf;
            if (_open != canvas || _open != panel) return true;
            if (!_open) return false;
            if (!_canvas.enabled || !_root.activeInHierarchy) return true;
            if (this == SettingsPanel && !SettingsWindow.HasVisibleContent) return true;
            if (_background != null && _background.enabled && _background.color.a > _initialTint.a + .001f) return true;
            if (_group == null) return false;
            float opacity = _group.alpha;
            return float.IsNaN(opacity) || opacity <= 0f || opacity > 1f;
        }

        internal static bool Poll()
        {
            if (Input.GetKeyDown(KeyCode.F9) &&
                (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) &&
                (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)))
            {
                Recover("shortcut");
                var manager = SubtitleSystem.SubtitleManager.Instance;
                if (manager != null) Attempt("restore playback", manager.RestorePlaybackVisibility);
                return true;
            }
            if (Time.unscaledTime < _nextCheck) return false;
            _nextCheck = Time.unscaledTime + .5f;
            foreach (var gate in All)
            {
                try { if (!gate.Inconsistent()) continue; }
                catch (Exception error) { Failure(gate._name + " check", error); }
                Recover("visibility mismatch");
                return true;
            }
            return false;
        }

        private struct Entry
        {
            internal string Panel, Action;
            internal float At, Alpha, Background;
            internal bool Open, Canvas, Active;
            internal int Order;
            internal JObject Export() => new JObject {
                ["panel"] = Panel, ["action"] = Action, ["uptimeSeconds"] = At,
                ["requested"] = Open, ["canvas"] = Canvas, ["visibleRoot"] = Active,
                ["groupAlpha"] = Alpha, ["imageAlpha"] = Background, ["order"] = Order
            };
        }

        private static readonly Entry[] History = new Entry[64];
        private static int _next, _count;
        private Entry Read(string label) => new Entry {
            Panel = _name, Action = label, At = Time.realtimeSinceStartup,
            Open = _open, Active = _root != null && _root.activeInHierarchy,
            Canvas = _canvas != null && _canvas.isActiveAndEnabled,
            Order = _canvas != null ? _canvas.sortingOrder : 0,
            Alpha = _group != null ? _group.alpha : 1f,
            Background = _background != null && _background.enabled ? _background.color.a : 0f
        };

        internal void Record(string reason)
        {
            try { RecordEvent(_name, reason, this); }
            catch (Exception error) { Failure(_name + " state", error); }
        }

        private static void RecordEvent(string name, string action, OverlaySafety gate)
        {
            History[_next] = gate == null
                ? new Entry { Panel = name, Action = action, At = Time.realtimeSinceStartup }
                : gate.Read(action);
            _next = (_next + 1) % History.Length;
            if (_count < History.Length) _count++;
        }

        private static JObject Snapshot()
        {
            var panels = new JArray();
            foreach (var gate in All) panels.Add(gate.Read("snapshot").Export());
            var result = new JObject {
                ["panels"] = panels, ["inputBlocked"] = SubtitleInterfaceCursor.BlocksGameplay,
                ["cursor"] = SubtitleInterfaceCursor.IsActive, ["editor"] = SettingsWindow.EditorState()
            };
            var manager = SubtitleSystem.SubtitleManager.Instance;
            if (manager != null) result["playback"] = manager.PlaybackState();
            return result;
        }

        internal static JObject Report()
        {
            var result = Snapshot();
            var history = new JArray();
            for (int i = _count; i > 0; i--)
                history.Add(History[(_next + History.Length - i) % History.Length].Export());
            result["recent"] = history;
            result["lastRecovery"] = _lastRecovery?.DeepClone();
            return result;
        }
    }
}
