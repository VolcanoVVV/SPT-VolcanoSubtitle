using BepInEx.Logging;
using Comfort.Common;
using EFT;
using HarmonyLib;
using Subtitle;
using Subtitle.Config;
using Subtitle.Utils;
using VoicePoint = Subtitle.Utils.SubtitlePerformance.VoicePoint;
using VoiceResult = Subtitle.Utils.SubtitlePerformance.VoiceResult;
using VoiceSample = Subtitle.Utils.SubtitlePerformance.VoiceSample;
using SubtitleSystem;
using System;
using SPTushonka.Reflection.Patching;
using System.Reflection;
using UnityEngine;
using static Subtitle.Config.Settings;
using SpeakerClass = EFT.BaseSpeaker;

public static partial class SubtitlePatch
{
    // 调试日志源（输出均由 EnableDebugTools / DanmakuDebugVerbose 等开关控制）
    private static readonly ManualLogSource s_Log =
        BepInEx.Logging.Logger.CreateLogSource("Subtitle.Debug");
    private static float s_LastZombieSubtitleTime = -999f;
    private static float s_LastZombieDanmakuTime = -999f;
    private static float s_LastZombieWorld3DTime = -999f;

    private static readonly VoiceEventGate RecentVoices = new();
    private static bool s_VoiceGateReady;

    internal static void PrepareVoiceGate()
    {
        if (s_VoiceGateReady) return;
        RecentVoices.Prepare();
        _ = GetDupWindowSec();
        _ = Settings.GuessRoleKindFromAiType("assault");
        _ = Settings.IsAiRoleVisible(Settings.Channel.Subtitle, Settings.RoleKind.Scav);
        _ = VoiceLanguages.NormalizeVoiceKey("_default");
        // Exercise localized role lookup and HTML color conversion without
        // creating a playback event or caching a label across language changes.
        _ = Settings.WrapRoleTag(Settings.GetRoleLabel("assault", "Scav"),
            Settings.RoleKind.Scav, Settings.Channel.Subtitle);
        s_VoiceGateReady = true;
    }

    internal static void ClearRaidState()
    {
        RecentVoices.Clear();
        s_LastZombieSubtitleTime = s_LastZombieDanmakuTime = s_LastZombieWorld3DTime = -999f;
    }

    // Performance sampling alone should not trigger player resolution. Explicit live
    // inspection, logging and bot audition still need the event even with no output.
    private static bool NeedsVoiceProcessing()
    {
        if (Settings.EnableSubtitle?.Value == true || Settings.EnableDanmaku?.Value == true ||
            Settings.EnableWorld3D?.Value != false || Settings.VoiceEventDebugLog?.Value == true ||
            Subtitle.DebugTools.DebugDiagnosticsPanel.IsOpen || Subtitle.DebugTools.DebugPhrasePanel.BotPlaybackPending)
            return true;
        SubtitlePerformance.BypassVoice();
        return false;
    }

    private static float GetDupWindowSec()
    {
        try
        {
            if (Settings.VoiceDedupWindowSec != null)
            {
                float v = Settings.VoiceDedupWindowSec.Value;
                if (v < 0f) v = 0f;
                if (v > 1.0f) v = 1.0f;
                return v;
            }
        }
        catch { }
        return 0.40f;
    }


    // voiceKey → 标签 的映射函数
    private static string MapVoiceKeyLabel(string voiceKey)
    {
        if (string.IsNullOrEmpty(voiceKey)) return I18n.Text("Speaker.Voice", "声线");
        string mapped;
        if (SubtitleEnum.DEFAULT_VOICE_KEY_LABELS.TryGetValue(voiceKey, out mapped) && !string.IsNullOrEmpty(mapped))
            return mapped;

        // 兜底：做一点点美化（不直接裸露原 key 形态）
        try
        {
            // usec_1 -> USEC-1
            var pretty = voiceKey.Replace('_', '-').ToUpperInvariant();
            return string.IsNullOrEmpty(pretty) ? I18n.Text("Speaker.Voice", "声线") : pretty;
        }
        catch { return I18n.Text("Speaker.Voice", "声线"); }
    }

    private static string GetDisplayName(IPlayer player, bool ai)
    {
        try
        {
            var name = player?.Profile?.Nickname;
            if (string.IsNullOrEmpty(name) && ai) name = player?.AIData?.BotOwner?.Profile?.Nickname;
            if (!string.IsNullOrEmpty(name)) return name;
        }
        catch { /* A remote profile may be unavailable during spawn or extraction. */ }
        return I18n.Text("Speaker.Unknown", "未知");
    }

    internal sealed class SpeakerPlayPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(typeof(SpeakerClass),
            nameof(SpeakerClass.Play), new[] { typeof(EPhraseTrigger), typeof(ETagStatus), typeof(bool),
                typeof(Il2CppSystem.Nullable<int>), typeof(ETagFilter) });

        [PatchPostfix]
        public static void Postfix(SpeakerClass __instance, EPhraseTrigger trigger, ETagStatus tags, TagBank __result)
        {
            try { PhraseSpeakerPlayPostfix(__instance, trigger, tags, __result); }
            catch (Exception e)
            {
                if (LogThrottle.Allow("voice.play", 10)) s_Log.LogWarning("[Subtitle] Play failed: " + e);
            }
        }
    }

    public static void PhraseSpeakerPlayPostfix(
        SpeakerClass __instance,
        EPhraseTrigger trigger,
        ETagStatus tags,
        TagBank __result)
    {
        using (var voice = SubtitlePerformance.Measure(PerfPart.Voice))
        {
            var trace = voice.TraceVoice(false);
            if (__result != null)
            {
                if (NeedsVoiceProcessing())
                {
                    trace?.Mark(VoicePoint.Gate);
                    OnPlayed(__instance, trigger, tags, __result, trace);
                }
                else trace?.Outcome(VoiceResult.ProcessingOff);
            }
            else trace?.Outcome(VoiceResult.NoResult);
        }
    }

    private static void OnPlayed(SpeakerClass __instance, EPhraseTrigger trigger, ETagStatus tags, TagBank __result, VoiceSample trace)
    {
        trace?.Mark(VoicePoint.CallbackEntry);
        // 1) 失败/忽略直接退出
        if (__result == null) { trace?.Outcome(VoiceResult.NoResult); return; }
        // 2) 取到已选中的具体剪辑（BaseSpeaker.Clip 是公开字段）
        TaggedClip clip = __instance.Clip;
        if (clip == null) { trace?.Outcome(VoiceResult.NoClip); return; }

        GameWorld gw = Singleton<GameWorld>.Instance;

        trace?.Mark(VoicePoint.Source);
        IPlayer speakerPlayer;
        using (SubtitlePerformance.Measure(PerfPart.Speaker))
            speakerPlayer = SpeakerIndex.ResolveSpeaker(__instance, gw);

        trace?.Mark(VoicePoint.Speaker);
        trace?.Mark(VoicePoint.BeforeEmit);
        string netIdText = clip.NetId.ToString();
        var sourceTrigger = __result.Trigger;
        trace?.Detail?.Mark(VoicePoint.ClipArguments);
        bool localSpeaker = speakerPlayer?.IsYourPlayer == true;
        var localPlayer = gw?.MainPlayer as IPlayer;
        trace?.Detail?.Mark(VoicePoint.PlayerArguments);
        EmitPhrase(__instance, speakerPlayer, netIdText, sourceTrigger,
            localSpeaker, localPlayer, clip, true, trace, tags, __result);
    }

    private static CharacterDialogue ResolveCharacter(IPlayer player, string role, int? roleId)
    {
        if (player == null || !CharacterDialogue.HasPacks) return null;
        return CharacterDialogue.Resolve(player.ProfileId, role, roleId, player.Profile?.Info?.Nickname);
    }

    private static bool SuppressDuplicate(SpeakerClass speaker, int netId, EPhraseTrigger trigger)
    {
        bool duplicate = RecentVoices.Suppress(speaker.Pointer, (int)trigger, netId, Time.unscaledTime, GetDupWindowSec());
        if (duplicate && Settings.DanmakuDebugVerbose?.Value == true && LogThrottle.Allow("voice.dedup", 1))
            s_Log.LogInfo($"[DeDup] duplicate {trigger} clip {netId}");
        return duplicate;
    }

    private static string GetRoleTagFromPlayer(IPlayer p, Settings.Channel ch, SpeakerIdentity identity,
        string displayName, string voiceKey)
    {
        if (p == null) return I18n.Text("Speaker.Unknown", "未知");
        if (identity.IsAi) return identity.AiLabel;

        if (p.IsYourPlayer)
        {
            var opt = GetSelfPronounOption(ch, false);

            if (opt == SelfPronounOption.略称) return I18n.Text("Speaker.Self", "你");
            if (opt == SelfPronounOption.玩家名)
            {
                return string.IsNullOrEmpty(displayName) ? I18n.Text("Speaker.Self", "你") : displayName;
            }
            if (opt == SelfPronounOption.声线名)
            {
                var label = MapVoiceKeyLabel(voiceKey);
                return string.IsNullOrEmpty(label) ? I18n.Text("Speaker.Self", "你") : label;
            }
        }

        // 友军玩家（队友）
        if (identity.Friendly)
        {
            var optTm = GetSelfPronounOption(ch, true);

            if (optTm == SelfPronounOption.略称)
            {
                // 在队友语境下，“你”按需求展示为“队友”
                return I18n.Text("Speaker.Teammate", "队友");
            }
            if (optTm == SelfPronounOption.玩家名)
            {
                return string.IsNullOrEmpty(displayName) ? I18n.Text("Speaker.Teammate", "队友") : displayName;
            }
            if (optTm == SelfPronounOption.声线名)
            {
                var label = MapVoiceKeyLabel(voiceKey);
                return string.IsNullOrEmpty(label) ? I18n.Text("Speaker.Teammate", "队友") : label;
            }
        }

        switch (p.Side)
        {
            case EPlayerSide.Bear: return "BEAR";
            case EPlayerSide.Usec: return "USEC";
            case EPlayerSide.Savage: return "Scav";
            default: return I18n.Text("Speaker.Unknown", "未知");
        }
    }

    private static SelfPronounOption GetSelfPronounOption(Settings.Channel ch, bool teammate)
    {
        switch (ch)
        {
            case Settings.Channel.Subtitle:
                if (teammate)
                    return Subtitle.Config.Settings.SubtitleTeammateSelfPronoun != null
                        ? Subtitle.Config.Settings.SubtitleTeammateSelfPronoun.Value
                        : SelfPronounOption.玩家名;
                return Subtitle.Config.Settings.SubtitlePlayerSelfPronoun != null
                    ? Subtitle.Config.Settings.SubtitlePlayerSelfPronoun.Value
                    : SelfPronounOption.玩家名;
            case Settings.Channel.Danmaku:
                if (teammate)
                    return Subtitle.Config.Settings.DanmakuTeammateSelfPronoun != null
                        ? Subtitle.Config.Settings.DanmakuTeammateSelfPronoun.Value
                        : SelfPronounOption.玩家名;
                return Subtitle.Config.Settings.DanmakuPlayerSelfPronoun != null
                    ? Subtitle.Config.Settings.DanmakuPlayerSelfPronoun.Value
                    : SelfPronounOption.玩家名;
            case Settings.Channel.World3D:
                if (teammate)
                    return Subtitle.Config.Settings.World3DTeammateSelfPronoun != null
                        ? Subtitle.Config.Settings.World3DTeammateSelfPronoun.Value
                        : SelfPronounOption.玩家名;
                return Subtitle.Config.Settings.World3DPlayerSelfPronoun != null
                    ? Subtitle.Config.Settings.World3DPlayerSelfPronoun.Value
                    : SelfPronounOption.玩家名;
            default:
                return SelfPronounOption.玩家名;
        }
    }

    // PlayerVoice identifies the bank actually loaded by the speaker, including replicated voices.
    private static string ResolveVoiceKey(SpeakerClass speaker) =>
        VoiceLanguages.NormalizeVoiceKey(speaker?.PlayerVoice) ?? "_default";

    private static float? GetDynamicHearingRange(IPlayer mainPlayer, TaggedClip clip, VoiceSample detail)
    {
        detail?.Mark(VoicePoint.HearingEntry);
        if (mainPlayer == null || clip == null)
            return null;

        try
        {
            if (!mainPlayer.IsYourPlayer) { detail?.Mark(VoicePoint.Health); return null; }
            var health = mainPlayer.HealthController;
            bool alive = health?.IsAlive == true;
            detail?.Mark(VoicePoint.Health);
            if (!alive) return null;

            var audio = Singleton<BetterAudio>.Instance;
            var listener = audio != null ? audio.ListenerPlayer : null;
            bool mismatch = listener == null || !listener.IsYourPlayer || listener.ProfileId != mainPlayer.ProfileId;
            detail?.Mark(VoicePoint.AudioListener);
            if (mismatch) return null;

            var headset = audio.CurrentHeadphonesTemplate;
            detail?.Mark(VoicePoint.Headset);
            float effectMultiplier = 1f;
            if (Settings.DynamicHearingEffectsEnabled?.Value == true)
            {
                detail?.Mark(VoicePoint.EffectsCall);
                var effects = ListenerHearingEffects.Read(audio, health, detail);
                detail?.Mark(VoicePoint.EffectsReturn);
                effectMultiplier = effects.GetRangeMultiplier(
                    Settings.DynamicHearingTinnitusRangePercent?.Value ?? DynamicHearingRange.DefaultTinnitusRangePercent,
                    Settings.DynamicHearingInfectionEffectPercent?.Value ?? DynamicHearingRange.NormalRangePercent);
                detail?.Mark(VoicePoint.Multiplier);
            }

            var falloff = clip.Falloff;
            var bonus = audio.ProtagonistHearing;
            var rolloff = headset?.RolloffMultiplier ?? 1f;
            int correction = Settings.DynamicHearingRangeCorrectionMeters?.Value ?? 0;
            detail?.Mark(VoicePoint.RangeInputs);
            var range = DynamicHearingRange.Calculate(falloff, bonus, rolloff, correction, effectMultiplier);
            detail?.Mark(VoicePoint.RangeMath);
            return range;
        }
        catch (Exception e)
        {
            if (Settings.VoiceEventDebugLog?.Value == true && LogThrottle.Allow("voice.hearing", 10))
                s_Log.LogWarning("[SubtitleDbg] dynamic hearing range unavailable: " + e.Message);
            return null;
        }
    }

    // ========== 正式补丁：统一捕捉“远端复刻语音”的播放入口 ==========
    // Fika 在对端复刻时会调用游戏本体的 BaseSpeaker.PlayDirect(trigger, index)
    // 单机/本地玩家仍由 Play(...) 后缀负责；这里仅处理“非本地玩家”，避免重复
    internal sealed class Subtitle_PlayDirectPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(typeof(SpeakerClass),
            nameof(SpeakerClass.PlayDirect), new[] { typeof(EPhraseTrigger), typeof(int) });

        [PatchPostfix]
        public static void Postfix(SpeakerClass __instance, EPhraseTrigger trigger, int index)
        {
            try
            {
                using var voice = SubtitlePerformance.Measure(PerfPart.Voice);
                var trace = voice.TraceVoice(true);
                if (NeedsVoiceProcessing())
                {
                    trace?.Mark(VoicePoint.Gate);
                    OnDirect(__instance, trigger, index, trace);
                }
                else trace?.Outcome(VoiceResult.ProcessingOff);
            }
            catch (Exception error)
            {
                if (LogThrottle.Allow("voice.direct", 10)) s_Log.LogWarning("[Subtitle] PlayDirect failed: " + error);
            }
        }

        internal static void OnDirect(SpeakerClass __instance, EPhraseTrigger trigger, int index, VoiceSample trace)
        {
            trace?.Mark(VoicePoint.CallbackEntry);
            try
            {
                // PlayDirect uses the bank index. Translation and targeted effects use the clip's NetId.
                if (index < 0 || __instance.PhrasesBanks?.TryGetValue(trigger, out var bank) != true)
                { trace?.Outcome(VoiceResult.InvalidBank); return; }
                var clips = bank?.Clips;
                TaggedClip clip = clips != null && index < clips.Length ? clips[index] : null;
                if (clip == null) { trace?.Outcome(VoiceResult.NoClip); return; }
                trigger = bank.Trigger;

                var gw = Singleton<GameWorld>.Instance;
                var main = gw?.MainPlayer;
                IPlayer mainPlayer = main as IPlayer;
                if (main != null && UnityCompat.SameObject(main.Speaker, __instance)) { trace?.Outcome(VoiceResult.LocalDirect); return; }
                trace?.Mark(VoicePoint.Source);
                IPlayer speaker;
                using (SubtitlePerformance.Measure(PerfPart.Speaker))
                    speaker = SpeakerIndex.ResolveSpeaker(__instance, gw);
                trace?.Mark(VoicePoint.Speaker);
                if (speaker?.IsYourPlayer == true) { trace?.Outcome(VoiceResult.LocalDirect); return; }

                // Subtitles and danmaku can use the replicated bank while the actor is still unindexed.
                // The 3D channel needs the actor's transform and is gated in EmitPhrase.
                string netIdStr = clip.NetId.ToString();
                // —— 去重（防护 PlayDirect 自身的重复调用；本地玩家已被提前 return）——
                if (SuppressDuplicate(__instance, clip.NetId, trigger))
                {
                    trace?.Outcome(VoiceResult.Duplicate);
                    const string duplicate = "FILTER: duplicate voice event";
                    Subtitle.DebugTools.DebugPhrasePanel.ObserveBotPlayback(__instance, trigger, netIdStr, duplicate, duplicate, duplicate);
                    if ((Settings.EnableDebugTools != null && Settings.EnableDebugTools.Value) ||
                        (Settings.VoiceEventDebugLog != null && Settings.VoiceEventDebugLog.Value))
                    {
                        var identity = SpeakerIdentity.Read(speaker, false);
                        using (SubtitlePerformance.Measure(PerfPart.VoiceHistory))
                            Subtitle.DebugTools.DebugDiagnostics.RecordVoice(ResolveVoiceKey(__instance),
                                trigger.ToString(), netIdStr, GetDisplayName(speaker, identity.IsAi), identity.Role, null,
                                duplicate, duplicate, duplicate);
                    }
                    return;
                }
                trace?.Mark(VoicePoint.BeforeEmit);
                EmitPhrase(__instance, speaker, netIdStr, trigger, false, mainPlayer, clip, false, trace);
            }
            catch (Exception e)
            {
                trace?.Outcome(VoiceResult.DirectException);
                if (LogThrottle.Allow("voice.direct", 10))
                    s_Log.LogWarning("[Subtitle] PlayDirectPatch failed: " + e);
            }
        }
    }
}
