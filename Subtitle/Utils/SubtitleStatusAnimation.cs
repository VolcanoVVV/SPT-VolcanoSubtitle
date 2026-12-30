using System;

namespace Subtitle.Utils
{
    internal static class SubtitleStatusAnimation
    {
        internal const float TremorReleaseSeconds = .48f;
        internal const float StunReleaseSeconds = 3f;
        internal const float DefaultTremorMotionScale = 3.5f;
        internal const float DefaultStunGhostJitter = 2.45f;
        internal const float DefaultContusionGhostJitter = 2.2f;
        internal const float DefaultGhostJitterRate = 2.49f;
        internal const float DefaultContusionSwayScale = 1f;
        internal const float DefaultContusionWarp = 1.6f;
        internal const float DefaultContusionWarpRate = .2f;

        internal static float Smooth01(float value)
        {
            if (float.IsNaN(value)) return 0f;
            float t = Math.Max(0f, Math.Min(value, 1f));
            return t * t * (3f - 2f * t);
        }

        internal static float TremorTail(float elapsed)
            => Smooth01(1f - elapsed / TremorReleaseSeconds);

        internal static float StunGhost(float strength, float timeLeft)
            => Math.Max(0f, Math.Min(float.IsNaN(strength) ? 0f : strength, 1f)) *
                Smooth01(timeLeft / StunReleaseSeconds);

        internal static float GhostNoise(double phase, uint seed)
        {
            uint sample = unchecked((uint)phase);
            float blend = Smooth01((float)(phase - Math.Floor(phase)));
            float from = RandomSigned(sample, seed);
            return from + (RandomSigned(unchecked(sample + 1), seed) - from) * blend;
        }

        private static float RandomSigned(uint sample, uint seed)
        {
            // Deterministic per axis and layer. It does not advance the game's RNG.
            uint value = unchecked((sample + seed) * 0x9E3779B9u);
            value = unchecked((value ^ (value >> 16)) * 0x21F0AAADu);
            value ^= value >> 15;
            return (value & 0xffffu) / 32767.5f - 1f;
        }

        internal static void Warp(float x, float y, float amplitude, float phase, float em,
            out float dx, out float dy)
        {
            float column = x / em;
            float row = y / em;
            dx = amplitude * (.68f * (float)Math.Sin(row * 1.4f + column * .14f - phase) +
                .32f * (float)Math.Sin(column * .54f + phase * 2f));
            dy = amplitude * (.78f * (float)Math.Sin(column * .52f + row * .31f + phase) +
                .22f * (float)Math.Sin(row * 1.7f - phase * 2f));
        }
    }
}
