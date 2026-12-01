using System;

namespace Subtitle.Utils
{
    internal static class World3DBubbleRules
    {
        internal const float DefaultFadeIn = .06f;
        internal const float DefaultFadeOut = .09f;

        internal static float ClampNearDistance(float nearDistance, float maximum)
        {
            if (float.IsNaN(nearDistance) || float.IsNaN(maximum)) return 0f;
            return Math.Max(0f, Math.Min(nearDistance, maximum));
        }

        internal static bool IsInRange(float distance, float minimum, float maximum)
        {
            return distance >= minimum && distance <= maximum;
        }

        internal static float DistanceMultiplier(float distance, float start, float minimum)
        {
            return distance <= start ? 1f : Math.Max(minimum, start / distance);
        }

        internal static float SmoothOpacity(float progress)
        {
            float t = Math.Max(0f, Math.Min(progress, 1f));
            return t * t * (3f - 2f * t);
        }
    }
}
