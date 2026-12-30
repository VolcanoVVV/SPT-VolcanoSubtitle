using System;

namespace Subtitle.Utils
{
    internal enum CombatSubtitleMode
    {
        Off,
        Hide,
        Dim
    }

    internal sealed class CombatSubtitleVisibility
    {
        // Allow brief gaps between actual shots, including rapid semi-automatic fire.
        private const float MaxShotGap = 0.35f;
        private float _firstShot;
        private float _lastShot = float.NegativeInfinity;
        private Fade _stack = new Fade(1f);
        private Fade _danmaku = new Fade(1f);
        private Fade _world3D = new Fade(1f);

        internal float StackOpacity => _stack.Opacity;
        internal float DanmakuOpacity => _danmaku.Opacity;
        internal float World3DOpacity => _world3D.Opacity;

        internal void RecordShot(float now)
        {
            if (now - _lastShot > MaxShotGap) _firstShot = now;
            _lastShot = now;
        }

        internal bool IsSustainedFire(float now, float threshold) =>
            now - _lastShot <= MaxShotGap && _lastShot - _firstShot >= threshold;

        internal void ResetFire() => _lastShot = float.NegativeInfinity;

        internal void Reset()
        {
            ResetFire();
            _stack = new Fade(1f);
            _danmaku = new Fade(1f);
            _world3D = new Fade(1f);
        }

        internal void Update(float now, bool active, CombatSubtitleMode stack, CombatSubtitleMode danmaku,
            CombatSubtitleMode world3D, float dimOpacity, float fadeOut, float fadeIn)
        {
            if (float.IsNaN(dimOpacity)) dimOpacity = 1f;
            dimOpacity = Math.Max(0f, Math.Min(1f, dimOpacity));
            _stack.Update(now, Target(active, stack, dimOpacity), fadeOut, fadeIn);
            _danmaku.Update(now, Target(active, danmaku, dimOpacity), fadeOut, fadeIn);
            _world3D.Update(now, Target(active, world3D, dimOpacity), fadeOut, fadeIn);
        }

        private static float Target(bool active, CombatSubtitleMode mode, float dimOpacity)
        {
            if (!active) return 1f;
            return mode == CombatSubtitleMode.Hide ? 0f : mode == CombatSubtitleMode.Dim ? dimOpacity : 1f;
        }

        private struct Fade
        {
            internal float Opacity { get; private set; }
            private float _from, _target, _start, _duration;

            internal Fade(float opacity)
            {
                Opacity = _from = _target = opacity;
                _start = _duration = 0f;
            }

            internal void Update(float now, float target, float fadeOut, float fadeIn)
            {
                // Sample the existing transition before reversing it or changing its target.
                float progress = _duration <= 0f || now < _start ? 1f : Math.Min(1f, (now - _start) / _duration);
                Opacity = progress >= 1f ? _target : _from + (_target - _from) * progress;
                if (_target == target) return;

                _from = Opacity;
                _target = target;
                _start = now;
                _duration = target < _from ? fadeOut : fadeIn;
                if (!(_duration > 0f) || float.IsInfinity(_duration))
                {
                    _duration = 0f;
                    Opacity = target;
                }
            }
        }
    }
}
