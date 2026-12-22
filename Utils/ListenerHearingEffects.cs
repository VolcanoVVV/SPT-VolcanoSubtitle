using System;
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using UnityEngine;
using Audio.Effects;

namespace Subtitle.Utils
{
    internal static class ListenerHearingEffects
    {
        internal static float ReadLocalTinnitus()
        {
            try
            {
                var audio = Singleton<BetterAudio>.Instance;
                var listener = audio != null ? audio.ListenerPlayer : null;
                return listener != null && listener.IsYourPlayer && listener.HealthController?.IsAlive == true
                    ? ReadTinnitus(audio) : 0f;
            }
            catch (Exception error)
            {
                LogUnavailable("tinnitus", error);
                return 0f;
            }
        }

        // Warm the actual listener's read-only health query. No health values
        // or listener references survive the slice. Range is recomputed on Play.
        internal static bool PrepareListener()
        {
            if (Config.Settings.DynamicHearingEffectsEnabled?.Value != true) return false;
            var audio = Singleton<BetterAudio>.Instance;
            var listener = audio != null ? audio.ListenerPlayer : null;
            var health = listener != null && listener.IsYourPlayer ? listener.HealthController : null;
            if (health == null || !health.IsAlive) return false;
            var effects = Read(audio, health, null);
            _ = effects.GetRangeMultiplier(
                Config.Settings.DynamicHearingTinnitusRangePercent?.Value ?? DynamicHearingRange.DefaultTinnitusRangePercent,
                Config.Settings.DynamicHearingInfectionEffectPercent?.Value ?? DynamicHearingRange.NormalRangePercent);
            return true;
        }

        internal static float ReadTinnitus(BetterAudio audio)
        {
            try
            {
                var effects = audio?.HearingEffectsController?._effects;
                if (effects != null)
                {
                    float intensity = 0f;
                    int count = effects.Count;
                    for (int i = 0; i < count; i++)
                    {
                        var tinnitus = effects[i]?.TryCast<TinnitusHearingEffect>();
                        if (tinnitus != null && tinnitus.IsEnabled && !tinnitus._isPaused)
                            intensity = Math.Max(intensity, DynamicHearingRange.TinnitusIntensity(tinnitus._timeLeft, tinnitus._duration));
                    }
                    return intensity;
                }
            }
            catch (Exception e)
            {
                LogUnavailable("tinnitus", e);
            }
            return 0f;
        }

        // Call for the living local player who owns the current BetterAudio listener.
        internal static HearingEffectState Read(BetterAudio audio, IHealthController health,
            SubtitlePerformance.VoiceSample detail)
        {
            detail?.Mark(SubtitlePerformance.VoicePoint.EffectsEntry);
            float tinnitus = ReadTinnitus(audio);
            detail?.Mark(SubtitlePerformance.VoicePoint.TinnitusRead);
            // This client models infection with filter curves and has no hearing-range percentage.
            return new HearingEffectState(tinnitus, 0f, 0f);
        }

        private static void LogUnavailable(string effect, Exception error)
        {
            if (Config.Settings.VoiceEventDebugLog?.Value == true && LogThrottle.Allow("voice.hearing." + effect, 10))
                Plugin.Log?.LogWarning("[SubtitleDbg] hearing effect unavailable (" + effect + "): " + error.Message);
        }
    }
}
