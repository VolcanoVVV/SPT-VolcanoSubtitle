using System;

namespace Subtitle.Utils
{
    internal static class DynamicHearingRange
    {
        internal const int MinCorrectionMeters = -30;
        internal const int MaxCorrectionMeters = 100;
        internal const int DefaultTinnitusRangePercent = 35;
        internal const int NormalRangePercent = 100;
        internal const int MaxInfectionEffectPercent = 200;

        internal static float? Calculate(int clipFalloffMeters, float hearingBonus, float headsetMultiplier,
            int correctionMeters, float effectMultiplier = 1f)
        {
            if (clipFalloffMeters < 0 || float.IsNaN(hearingBonus) || float.IsInfinity(hearingBonus) ||
                headsetMultiplier < 0f || float.IsNaN(headsetMultiplier) || float.IsInfinity(headsetMultiplier))
                return null;

            // EFT scales speech falloff by at least 1 for hearing skill, then by the headset rolloff.
            float nativeRange = clipFalloffMeters * Math.Max(1f, 1f + hearingBonus) * headsetMultiplier;
            int correction = Math.Max(MinCorrectionMeters, Math.Min(MaxCorrectionMeters, correctionMeters));
            float range = nativeRange + correction;
            return float.IsNaN(range) || float.IsInfinity(range)
                ? (float?)null
                : Math.Max(0f, range) * Clamp01(effectMultiplier, 1f);
        }

        // Unknown distance cannot prove that a line is out of range.
        internal static bool InRange(float? distance, float limit, float minimum = 0f) =>
            !distance.HasValue || (distance.Value >= minimum && distance.Value <= limit);

        internal static float ResolveChannelLimit(float fixedLimit, float? dynamicLimit, bool ignoreDynamic)
        {
            return ignoreDynamic ? fixedLimit : dynamicLimit ?? fixedLimit;
        }

        internal static float TinnitusIntensity(float remainingSeconds, float durationSeconds)
        {
            return durationSeconds > 0f && !float.IsInfinity(durationSeconds)
                ? Clamp01(remainingSeconds / durationSeconds)
                : 0f;
        }

        internal static float InfectionIntensity(float elapsedSeconds, float buildupSeconds)
        {
            if (float.IsNaN(elapsedSeconds) || elapsedSeconds < 0f ||
                float.IsNaN(buildupSeconds) || float.IsInfinity(buildupSeconds))
                return 0f;
            return buildupSeconds <= 0f || float.IsPositiveInfinity(elapsedSeconds)
                ? 1f
                : Clamp01(elapsedSeconds / buildupSeconds);
        }

        internal static float Clamp01(float value, float fallback = 0f)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? fallback : Math.Max(0f, Math.Min(1f, value));
        }
    }

    internal readonly struct HearingEffectState
    {
        internal float TinnitusIntensity { get; }
        internal float InfectionIntensity { get; }
        internal float InfectionPenalty { get; }

        internal HearingEffectState(float tinnitusIntensity, float infectionIntensity, float infectionPenalty)
        {
            TinnitusIntensity = DynamicHearingRange.Clamp01(tinnitusIntensity);
            InfectionIntensity = DynamicHearingRange.Clamp01(infectionIntensity);
            InfectionPenalty = DynamicHearingRange.Clamp01(infectionPenalty);
        }

        internal float GetRangeMultiplier(int tinnitusRangePercent, int infectionEffectPercent)
        {
            float tinnitusFloor = DynamicHearingRange.Clamp01(tinnitusRangePercent / 100f);
            float tinnitus = 1f - TinnitusIntensity * (1f - tinnitusFloor);
            int infectionStrength = Math.Max(0, Math.Min(DynamicHearingRange.MaxInfectionEffectPercent, infectionEffectPercent));
            float infection = 1f - DynamicHearingRange.Clamp01(InfectionIntensity * InfectionPenalty * (infectionStrength / 100f));
            return Math.Min(tinnitus, infection);
        }
    }
}
