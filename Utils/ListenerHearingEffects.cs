using System;
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using UnityEngine;
#if GAME_IL2CPP
using Audio.Effects;
#else
using System.Reflection;
#if GAME_3_11
using HealthConfiguration = BackendConfigSettingsClass;
using ZombieInfectionEffect = GInterface329;
#elif GAME_4_0
using HealthConfiguration = BackendConfigSettingsClass;
using ZombieInfectionEffect = GInterface355;
#else
using HealthConfiguration = EFT.GlobalConfiguration;
using ZombieInfectionEffect = EFT.HealthSystem.IZombieInfection;
#endif
#endif

namespace Subtitle.Utils
{
    internal static class ListenerHearingEffects
    {
#if !GAME_IL2CPP
        // Resolve only the declared fields we read, including private base members.
        // No Harmony startup, instance reads or game callbacks during menu warmup.
        private static FieldInfo Field(Type type, string name)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public |
                                       BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (; type != null; type = type.BaseType)
            {
                var field = type.GetField(name, flags);
                if (field != null) return field;
            }
            return null;
        }

        // All three supported Mono clients store the actual length and end time in these fields.
        private static readonly FieldInfo TinnitusDuration = Field(typeof(BetterAudio), "float_1");
        private static readonly FieldInfo TinnitusEndTime = Field(typeof(BetterAudio), "float_2");
#if GAME_4_1
        private static readonly FieldInfo TinnitusPaused = Field(typeof(BetterAudio), "_isInitialized");
        // 4.1 client builds expose this field under different names.
        private static readonly FieldInfo InfectionBuildupTime =
            Field(typeof(EffectsSettings.ZombieInfectionSettings), "СumulativeTime") ??
            Field(typeof(EffectsSettings.ZombieInfectionSettings), "float_0");
#else
        private static readonly FieldInfo TinnitusPaused = Field(typeof(BetterAudio), "bool_0");
#endif
#endif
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
#if GAME_IL2CPP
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
#else
                if (TinnitusPaused?.GetValue(audio) is bool paused && !paused &&
                    TinnitusDuration?.GetValue(audio) is float duration && TinnitusEndTime?.GetValue(audio) is float endTime)
                    return DynamicHearingRange.TinnitusIntensity(endTime - Time.time, duration);
#endif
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
#if GAME_IL2CPP
            // This client models infection with filter curves and has no hearing-range percentage.
            return new HearingEffectState(tinnitus, 0f, 0f);
#else
            float infection = 0f;
            float penalty = 0f;
            try
            {
                var effect = health.FindActiveEffect<ZombieInfectionEffect>(EBodyPart.Head);
                detail?.Mark(SubtitlePerformance.VoicePoint.InfectionQuery);
                if (effect != null)
                {
                    var settings = Singleton<HealthConfiguration>.Instance?.Health?.Effects?.ZombieInfection;
                    if (settings != null)
                    {
#if GAME_4_1
                        if (!(InfectionBuildupTime?.GetValue(settings) is float buildup))
                            return new HearingEffectState(tinnitus, 0f, 0f);
#else
                        float buildup = settings.float_0;
#endif
                        infection = DynamicHearingRange.InfectionIntensity(effect.WholeTime, buildup);
                        penalty = settings.HearingDebuffPercentage;
                    }
                }
            }
            catch (Exception e)
            {
                LogUnavailable("infection", e);
            }

            return new HearingEffectState(tinnitus, infection, penalty);
#endif
        }

        private static void LogUnavailable(string effect, Exception error)
        {
            if (Config.Settings.VoiceEventDebugLog?.Value == true && LogThrottle.Allow("voice.hearing." + effect, 10))
                Plugin.Log?.LogWarning("[SubtitleDbg] hearing effect unavailable (" + effect + "): " + error.Message);
        }
    }
}
