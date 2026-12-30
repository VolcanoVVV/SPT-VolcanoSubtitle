namespace Subtitle.Utils
{
    internal enum DistanceOriginMode { Auto, Player, Camera }

    // Unknown controllers must keep the gameplay view away from the player.
    // Hysteresis avoids switching back and forth at the edge of a third-person view.
    internal struct DistanceOriginTracker
    {
        private float? _awaySince;
        private bool _detached;

        internal bool Observe(float now, float separationSquared, bool explicitSpectator)
        {
            if (explicitSpectator)
            {
                this = default;
                return true;
            }
            if (float.IsNaN(separationSquared) || float.IsInfinity(separationSquared) ||
                separationSquared < (_detached ? 2f * 2f : 4f * 4f))
            {
                this = default;
                return false;
            }
            if (!_awaySince.HasValue || now < _awaySince.Value) _awaySince = now;
            _detached = now - _awaySince.Value >= .35f;
            return _detached;
        }

        internal static bool UseCamera(DistanceOriginMode mode, bool spectator, bool hasCamera) =>
            hasCamera && (mode == DistanceOriginMode.Camera || (mode == DistanceOriginMode.Auto && spectator));
    }
}
