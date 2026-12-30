using System.Collections.Generic;

namespace Subtitle.Utils
{
    // A trigger selects a bank. Its clip numbers and EFT speaker IDs are not
    // unique across banks or replicas. Play and PlayDirect share this window.
    internal sealed class VoiceEventGate
    {
        private readonly Dictionary<(nint, int, int), float> _times = new(64);
        private readonly List<(nint, int, int)> _expired = new();
        private float _nextSweep;

        internal void Prepare()
        {
            _times.TryAdd(default, 0);
            _times.Remove(default);
        }

        internal bool Suppress(nint instance, int trigger, int clip, float now, float window)
        {
            if (instance == 0 || window <= 0) return false;
            var key = (instance, trigger, clip);
            if (_times.TryGetValue(key, out float last) && now >= last && now - last < window)
                return true;
            _times[key] = now;
            if (_times.Count > 128 && now >= _nextSweep)
            {
                _nextSweep = now + 1;
                // Settings clamp the window to at most one second.
                foreach (var entry in _times)
                    if (now - entry.Value >= 1) _expired.Add(entry.Key);
                foreach (var old in _expired) _times.Remove(old);
                _expired.Clear();
            }
            return false;
        }

        internal void Clear()
        {
            _times.Clear();
            _expired.Clear();
            _nextSweep = 0;
        }
    }
}
