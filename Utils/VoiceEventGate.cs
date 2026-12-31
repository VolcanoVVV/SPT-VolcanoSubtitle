using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Subtitle.Utils
{
    // Mono speakers have stable object identity. Two replicas can reuse the same
    // numeric id, and different phrase banks reuse the same clip numbers.
    internal sealed class VoiceEventGate
    {
        private readonly struct Key : IEquatable<Key>
        {
            private readonly object _speaker;
            private readonly int _trigger;
            private readonly int _clip;

            internal Key(object speaker, int trigger, int clip)
            {
                _speaker = speaker;
                _trigger = trigger;
                _clip = clip;
            }

            public bool Equals(Key other) => ReferenceEquals(_speaker, other._speaker) &&
                _trigger == other._trigger && _clip == other._clip;
            public override bool Equals(object other) => other is Key key && Equals(key);
            public override int GetHashCode() =>
                unchecked((RuntimeHelpers.GetHashCode(_speaker) * 397 ^ _trigger) * 397 ^ _clip);
        }

        private readonly Dictionary<Key, float> _times = new Dictionary<Key, float>(64);
        private readonly List<Key> _expired = new List<Key>();
        private float _nextSweep;

        internal void Prepare()
        {
            var dummy = new Key(this, 0, 0);
            _times[dummy] = 0;
            _times.Remove(dummy);
        }

        internal bool Suppress(object instance, int trigger, int clip, float now, float window)
        {
            if (instance == null || window <= 0) return false;
            var key = new Key(instance, trigger, clip);
            if (_times.TryGetValue(key, out var last) && now >= last && now - last < window)
                return true;
            if (now >= _nextSweep)
            {
                _nextSweep = now + 1;
                // The setting is capped at one second. Release stale object keys
                // even in quiet raids with very few distinct speakers.
                foreach (var entry in _times)
                    if (now - entry.Value >= 1 || now < entry.Value) _expired.Add(entry.Key);
                foreach (var old in _expired) _times.Remove(old);
                _expired.Clear();
            }
            _times[key] = now;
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
