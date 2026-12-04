using System;

namespace Subtitle.Utils
{
    internal readonly struct SubtitleMarqueeTiming
    {
        internal readonly bool UsesVoiceDuration;
        private readonly float _start;
        private readonly float _duration;

        internal SubtitleMarqueeTiming(float voiceDuration, float fadeIn, float fallbackDuration)
        {
            UsesVoiceDuration = voiceDuration > 0f && !float.IsInfinity(voiceDuration);
            _start = UsesVoiceDuration ? 0f : fadeIn;
            _duration = UsesVoiceDuration ? voiceDuration : Math.Max(0.01f, fallbackDuration);
        }

        internal float Progress(float elapsed) =>
            Math.Max(0f, Math.Min(1f, (elapsed - _start) / _duration));

        internal bool HasHeldAtEnd(float elapsed, float endHold) =>
            elapsed >= EndAfter(endHold);

        internal float EndAfter(float endHold) => _start + _duration + endHold;
    }
}
