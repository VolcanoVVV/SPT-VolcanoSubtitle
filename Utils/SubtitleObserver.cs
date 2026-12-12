using System;
using Comfort.Common;
using EFT;
using Subtitle.Config;
using SubtitleSystem;
using UnityEngine;
#if !GAME_IL2CPP
using BepInEx.Bootstrap;
using System.Reflection;
#endif

namespace Subtitle.Utils
{
    // One sample for the speech hooks, debug panel and all active bubbles in this frame.
    internal readonly struct SubtitleObserver
    {
        internal readonly Vector3? Position;
        internal readonly bool UsesCamera;
        internal readonly bool Spectating;
        internal bool UseDynamicHearing => !UsesCamera && Settings.DynamicHearingRangeEnabled?.Value == true;

        private SubtitleObserver(Vector3? position, bool camera, bool spectating)
        {
            Position = position;
            UsesCamera = camera;
            Spectating = spectating;
        }

        internal float? DistanceTo(Vector3 source)
        {
            if (!Position.HasValue) return null;
            float d = Vector3.Distance(source, Position.Value);
            return float.IsInfinity(d) || float.IsNaN(d) ? (float?)null : d;
        }

        internal float? DistanceTo(IPlayer speaker)
        {
            var position = PositionOf(speaker);
            return position.HasValue ? DistanceTo(position.Value) : null;
        }

        private static Vector3? PositionOf(IPlayer player)
        {
            if (player == null) return null;
            try { return player.Position; }
            catch
            {
                try { return player.Transform?.position; }
                catch { return null; }
            }
        }

        private static GameWorld _world;
        private static Camera _view;
        private static int _frame = -1;
        private static DistanceOriginMode _mode;
        private static DistanceOriginTracker _tracker;
        private static SubtitleObserver _sample;

        internal static void Reset()
        {
            _frame = -1;
            _world = null;
            _view = null;
            _tracker = default;
            _sample = default;
#if !GAME_IL2CPP
            _fikaController = null;
            _fikaActive = null;
            _findFikaAfter = 0f;
#endif
        }

        internal static SubtitleObserver Read()
        {
            var world = Singleton<GameWorld>.Instance;
            if (!UnityCompat.SameObject(_world, world))
            {
                Reset();
                _world = world;
            }
            if (world == null) return default;
            var mode = Settings.DistanceOrigin?.Value ?? DistanceOriginMode.Auto;
            int frame = Time.frameCount;
            if (frame == _frame && mode == _mode) return _sample;
            _frame = frame;
            _mode = mode;

            var player = world.MainPlayer;
            var body = PositionOf(player as IPlayer);
            Camera camera;
            try { camera = SubtitleManager.GetGameplayCamera(); }
            catch { camera = null; } // CameraManager can disappear before the world during teardown.
            if (_view != camera)
            {
                _tracker = default;
                _view = camera;
            }
            Vector3? eye = camera != null ? (Vector3?)camera.transform.position : null;
            bool spectator = false;
#if !GAME_IL2CPP
            try { spectator = ReadOptionalControllers(world, ref eye); }
            catch (Exception error)
            {
                if (LogThrottle.Allow("observer.controller", 30))
                    Subtitle.Plugin.Log?.LogDebug("Free camera state unavailable: " + error.Message);
            }
#endif
            if (eye.HasValue && !Finite(eye.Value)) eye = null;
            float separation = 0f;
            if (!spectator && eye.HasValue && player != null)
            {
                try
                {
                    spectator = player.PointOfView == EPointOfView.FreeCamera ||
                        player.PlayerBody?.PointOfView.Value == EPointOfView.FreeCamera;
                    if (!spectator)
                    {
                        var head = player.PlayerBones?.Head;
                        if (head != null && (head.UseImitation || head.Original != null))
                            separation = (eye.Value - head.position).sqrMagnitude;
                        else if (body.HasValue)
                            separation = (eye.Value - body.Value).sqrMagnitude;
                    }
                }
                catch { /* Bones may be unavailable during spawn or teardown. */ }
            }

            spectator = _tracker.Observe(Time.unscaledTime, separation, spectator);
            bool useCamera = DistanceOriginTracker.UseCamera(mode, spectator, eye.HasValue);
            return _sample = new SubtitleObserver(useCamera ? eye : body, useCamera, spectator);
        }

        private static bool Finite(Vector3 point)
        {
            float square = point.sqrMagnitude;
            return !float.IsNaN(square) && !float.IsInfinity(square);
        }

#if !GAME_IL2CPP
        // Resolve optional Mono integrations once. Neither assembly is a dependency.
        private static bool _resolved;
        private static Component _cineKit, _fikaController;
        private static Func<bool> _cineActive, _fikaActive;
        private static Func<Vector3> _cineEye;
        private static Type _fikaType;
        private static float _findFikaAfter;

        private static Func<T> Getter<T>(Component owner, string key)
        {
            var method = owner.GetType().GetProperty(key, BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic)?.GetGetMethod(true);
            return method == null ? null : Delegate.CreateDelegate(typeof(Func<T>), owner, method, false) as Func<T>;
        }

        private static bool ReadOptionalControllers(GameWorld world, ref Vector3? eye)
        {
            if (!_resolved)
            {
                _resolved = true;
                if (Chainloader.PluginInfos.TryGetValue("com.fika.core", out var fika) && fika.Instance != null)
                    _fikaType = fika.Instance.GetType().Assembly.GetType("Fika.Core.Main.FreeCamera.FreeCameraController");
                if (Chainloader.PluginInfos.TryGetValue("com.hysocs.cinekit", out var plugin) && plugin.Instance != null)
                {
                    _cineKit = plugin.Instance;
                    _cineActive = Getter<bool>(_cineKit, "IsFreecamActive");
                    _cineEye = Getter<Vector3>(_cineKit, "CurrentCameraPosition");
                }
            }
            try
            {
                if (_cineKit != null && _cineActive?.Invoke() == true)
                {
                    // EFT can temporarily write the player pose before CineKit's pre-cull callback.
                    if (eye.HasValue && _cineEye != null)
                    {
                        var pose = _cineEye();
                        if (Finite(pose)) eye = pose;
                    }
                    return true;
                }
            }
            catch { _cineActive = null; }
            if (_fikaType == null) return false;
            try
            {
                if (_fikaController == null && Time.unscaledTime >= _findFikaAfter)
                {
                    _findFikaAfter = Time.unscaledTime + .5f;
                    _fikaController = world.GetComponent(_fikaType);
                    if (_fikaController != null) _fikaActive = Getter<bool>(_fikaController, "IsScriptActive");
                }
                return _fikaController != null && _fikaActive?.Invoke() == true;
            }
            catch { _fikaActive = null; return false; }
        }
#endif
    }
}
