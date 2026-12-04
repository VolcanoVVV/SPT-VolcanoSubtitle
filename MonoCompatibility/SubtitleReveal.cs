using System;

namespace Subtitle.MonoCompatibility
{
    internal struct SubtitleReveal
    {
        private string _cue;
        private double _characters;
        private float _updatedAt;
        private bool _shownInFull;

        internal int Update(string cue, bool enabled, float charactersPerSecond, float now)
        {
            if (!string.Equals(_cue, cue, StringComparison.Ordinal))
            {
                _cue = cue;
                _characters = 1;
                _updatedAt = now;
                _shownInFull = false;
            }

            // Enabling the effect midway through a cue must not hide text the player already saw.
            if (!enabled) _shownInFull = true;
            if (_shownInFull) return int.MaxValue;

            _characters += Math.Max(0f, now - _updatedAt) * charactersPerSecond;
            _updatedAt = now;
            return (int)Math.Min(int.MaxValue, _characters);
        }
    }
}
