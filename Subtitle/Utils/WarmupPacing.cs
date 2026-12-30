namespace Subtitle.Utils
{
    // Only called at idle checkpoints. Never add work to a loading spike.
    // A sustained 15-25 FPS must still be able to finish a finite queue.
    internal struct WarmupPacing
    {
        private int _slowSamples;

        internal bool Ready(float delta)
        {
            if (!(delta >= 0f && delta <= .070f))
            {
                _slowSamples = 0;
                return false;
            }
            if (delta > .040f && ++_slowSamples < 3) return false;
            _slowSamples = 0;
            return true;
        }
    }
}
