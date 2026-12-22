using System;
using EFT;
using Subtitle.Config;
using Subtitle.Utils;
using SubtitleSystem;
using UnityEngine;
using VoicePoint = Subtitle.Utils.SubtitlePerformance.VoicePoint;
using VoiceResult = Subtitle.Utils.SubtitlePerformance.VoiceResult;
using VoiceSample = Subtitle.Utils.SubtitlePerformance.VoiceSample;
#if GAME_4_1
using SpeakerClass = EFT.BaseSpeaker;
#else
using SpeakerClass = PhraseSpeakerClass;
#endif

public static partial class SubtitlePatch
{
    private static void EmitPhrase(SpeakerClass speakerInstance, IPlayer speakerPlayer, string netIdStr,
        EPhraseTrigger trigger, bool isLocalSpeaker, IPlayer mainPlayer, TaggedClip clip, bool localPlayPath, VoiceSample trace,
        ETagStatus tags = default, TagBank bank = null)
    {
        trace?.Mark(VoicePoint.EmitEntry);
        // Each invocation owns its state, including nested Play / PlayDirect calls.
        var playback = new VoicePlayback
        {
            speakerInstance = speakerInstance, speakerPlayer = speakerPlayer, netIdStr = netIdStr,
            trigger = trigger, isLocalSpeaker = isLocalSpeaker, clip = clip,
            localPlayPath = localPlayPath, trace = trace
        };
        playback.Run(mainPlayer, tags, bank);
    }

    private struct VoicePlayback
    {
        internal SpeakerClass speakerInstance;
        internal IPlayer speakerPlayer;
        internal string netIdStr;
        internal EPhraseTrigger trigger;
        internal TaggedClip clip;
        internal bool isLocalSpeaker, localPlayPath;
        internal VoiceSample trace;

        private bool diagnosticsOn, botPlayback, duplicateSuppressed, measureSource, usesCamera;
        private bool detailed => diagnosticsOn || botPlayback;
        private float? distMeters, dynamicLimit, dynamicLimitW3d;
        private float limitSub, limitDm, limitW3d, nearW3d;
        private bool mixedLimits, subInRange, dmInRange, worldInRange, hideSelfBubble;
        private bool subEnabled, dmEnabled, worldEnabled, hideSubtitle, hideDanmaku, hideWorld3D;
        private bool speakerIsAi, isFriendly, resolveLine, isZombieNonTagilla;
        private string aiTypeRaw, triggerText, voiceKey, nameForShow;
        private Settings.RoleKind kind;
        private CharacterDialogue character;
        private PhraseSubtitle.RecentLine recent;
        private PhraseSubtitle.EventSources sources;
        private string textSub, textDm, textW3d, subStatus, dmStatus, w3dStatus;
        private SubtitleEffectPlan botEffects, sharedEffects;
        private bool resolvedEffects;
        private int acceptedChannels;
        private BilingualSubtitles.OriginalLookup _original;
        private string description, sharedRole, effectPrefix;

        internal void Run(IPlayer mainPlayer, ETagStatus tags, TagBank bank)
        {
            if (!CheckRange(mainPlayer) || !CheckRoles()) return;
            ReadIdentity(tags, bank);
            if (resolveLine) ResolveDialogue();
            FilterChannels();
            trace?.Candidates(subStatus == Pending, dmStatus == Pending, w3dStatus == Pending);
            if (duplicateSuppressed)
            {
                trace?.Outcome(VoiceResult.Duplicate);
                if (diagnosticsOn) RecordHistory();
                return;
            }

            // A filtered diagnostic event still needs a history entry, but it must
            // not initialize renderers, resolve styles or count as a dispatch.
            if (subStatus == Pending || dmStatus == Pending || w3dStatus == Pending)
            {
                Dispatch();
                trace?.Mark(VoicePoint.Dispatch);
            }
            else if (!detailed)
            {
                trace?.Rejected(resolveLine);
                return;
            }
            Complete();
        }

        private const string Pending = "PENDING";

        private bool CheckRange(IPlayer mainPlayer)
        {
            // In freecam even the local body can be far from the observer.
            var observer = SubtitleObserver.Read();
            usesCamera = observer.UsesCamera;
            measureSource = !isLocalSpeaker || observer.UsesCamera;
            distMeters = measureSource ? observer.DistanceTo(speakerPlayer) : null;
            if (measureSource && !distMeters.HasValue && speakerPlayer == null && (!localPlayPath || observer.UsesCamera))
            {
                var track = speakerInstance.TrackTransform?.Original;
                if (track != null) distMeters = observer.DistanceTo(track.position);
                if (!localPlayPath && !distMeters.HasValue) { trace?.Outcome(VoiceResult.MissingDistance); return false; }
            }
            trace?.Mark(VoicePoint.Observer);
            duplicateSuppressed = localPlayPath && SuppressDuplicate(speakerInstance, netIdStr, trigger);
            diagnosticsOn = (Settings.EnableDebugTools != null && Settings.EnableDebugTools.Value) ||
                (Settings.VoiceEventDebugLog != null && Settings.VoiceEventDebugLog.Value);
            botPlayback = Subtitle.DebugTools.DebugPhrasePanel.IsBotPlayback(speakerInstance, trigger, netIdStr);
            if (!detailed && duplicateSuppressed) { trace?.Outcome(VoiceResult.Duplicate); return false; }
            subEnabled = Settings.EnableSubtitle?.Value == true;
            dmEnabled = Settings.EnableDanmaku?.Value == true;
            worldEnabled = Settings.EnableWorld3D?.Value != false;

            // 距离上限：条目为 null 时不过滤（MaxValue 等价于不过滤）
            limitSub = Settings.SubtitleMaxDistanceMeters != null ? Settings.SubtitleMaxDistanceMeters.Value : float.MaxValue;
            limitDm = Settings.DanmakuMaxDistanceMeters != null ? Settings.DanmakuMaxDistanceMeters.Value : float.MaxValue;
            limitW3d = Settings.World3DMaxDistanceMeters != null ? Settings.World3DMaxDistanceMeters.Value : float.MaxValue;

            nearW3d = World3DBubbleRules.ClampNearDistance(Settings.World3DMinDistanceMeters?.Value ?? 0f, limitW3d);

            bool fixedSub = Settings.SubtitleIgnoreDynamicHearing?.Value == true;
            bool fixedDm = Settings.DanmakuIgnoreDynamicHearing?.Value == true;
            bool fixedW3d = Settings.World3DIgnoreDynamicHearing?.Value == true;
            mixedLimits = fixedSub || fixedDm || fixedW3d;
            bool needsHearing = VoiceGate.NeedsHearing(subEnabled, dmEnabled, worldEnabled, fixedSub, fixedDm, fixedW3d);
            trace?.Mark(VoicePoint.Eligibility);
            if (!duplicateSuppressed && distMeters.HasValue && observer.UseDynamicHearing && needsHearing)
            {
                using (SubtitlePerformance.Measure(PerfPart.Hearing))
                {
                    var detail = trace?.Detail;
                    detail?.Mark(VoicePoint.HearingCall);
                    dynamicLimit = GetDynamicHearingRange(mainPlayer, clip, detail);
                }
                trace?.Mark(VoicePoint.Hearing);
            }
            limitSub = DynamicHearingRange.ResolveChannelLimit(limitSub, dynamicLimit, fixedSub);
            limitDm = DynamicHearingRange.ResolveChannelLimit(limitDm, dynamicLimit, fixedDm);
            if (!fixedW3d) dynamicLimitW3d = dynamicLimit;
            limitW3d = DynamicHearingRange.ResolveChannelLimit(limitW3d, dynamicLimitW3d, fixedW3d);

            subInRange = DynamicHearingRange.InRange(distMeters, limitSub);
            dmInRange = DynamicHearingRange.InRange(distMeters, limitDm);
            worldInRange = DynamicHearingRange.InRange(measureSource ? distMeters : 0f, limitW3d, nearW3d);
            hideSelfBubble = isLocalSpeaker && Settings.World3DShowSelf?.Value == false;
            trace?.Range(distMeters.HasValue, subEnabled, dmEnabled, worldEnabled, subInRange, dmInRange, worldInRange);
            // Check distance before looking up names, voice profiles or custom dialogue.
            if (!detailed && !HasCandidate())
            {
                trace?.Rejected(false);
                return false;
            }
            return true;
        }

        private bool HasCandidate() => VoiceGate.CanResolve(subEnabled, dmEnabled, worldEnabled,
            subInRange, dmInRange, worldInRange, hideSelfBubble, speakerPlayer != null, detailed);

        private bool CheckRoles()
        {
            using (SubtitlePerformance.Measure(PerfPart.Speaker))
            {
                // A single snapshot per callback, never retained across players or raids.
                speakerIsAi = speakerPlayer?.IsAI == true;
                aiTypeRaw = GetAITypeOrPlayer(speakerPlayer, speakerIsAi);
            }
            kind = Settings.GuessRoleKindFromAiType(aiTypeRaw);
            bool isAi = !isLocalSpeaker && speakerIsAi;
            hideSubtitle = isAi && !Settings.IsAiRoleVisible(Settings.Channel.Subtitle, kind);
            hideDanmaku = isAi && !Settings.IsAiRoleVisible(Settings.Channel.Danmaku, kind);
            hideWorld3D = isAi && !Settings.IsAiRoleVisible(Settings.Channel.World3D, kind);

            subEnabled &= !hideSubtitle;
            dmEnabled &= !hideDanmaku;
            worldEnabled &= !hideWorld3D;
            // Preserve debug history and audition results for rejected callbacks without
            // reading dialogue packs or consuming a random line. If a channel can play,
            // all eligible channels still participate in the shared source decision.
            resolveLine = !duplicateSuppressed && HasCandidate();
            trace?.Mark(VoicePoint.Roles);
            if (!detailed && !resolveLine) { trace?.Rejected(false); return false; }
            return true;
        }

        private void ReadIdentity(ETagStatus tags, TagBank bank)
        {
            triggerText = trigger.ToString();
            using (SubtitlePerformance.Measure(PerfPart.Speaker))
            {
                voiceKey = ResolveVoiceKey(speakerPlayer, speakerInstance);
                character = resolveLine && speakerIsAi ? ResolveCharacter(speakerPlayer, aiTypeRaw) : null;
                try { isFriendly = !isLocalSpeaker && speakerPlayer != null && speakerPlayer.IsFriendlyToMain(); }
                catch { /* A replicated player can still be initializing. */ }
                nameForShow = GetDisplayName(speakerPlayer, speakerIsAi);
            }
            if (Settings.VoiceEventDebugLog?.Value == true && LogThrottle.Allow("voice.events", .2))
            {
                try
                {
                    var source = localPlayPath ? "[SubtitleDbg]" : "[SubtitleNet]";
                    string meta = localPlayPath ? $" tags={tags} len={clip.Length:F2}s bank={bank.name}" : "";
                    s_Log.LogInfo($"{source} voiceKey={voiceKey} trigger={trigger} netId={netIdStr}{meta} aiType={aiTypeRaw} name={nameForShow} friendly={(isFriendly ? 1 : 0)}");
                }
                catch (Exception e)
                {
                    if (LogThrottle.Allow("voice.log-error", 10)) s_Log.LogWarning("[SubtitleDbg] log failed: " + e);
                }
            }

            trace?.Mark(VoicePoint.Identity);
            if (isLocalSpeaker) kind = Settings.RoleKind.Player;
            else if (isFriendly) kind = Settings.RoleKind.Teammate;
        }

        private void ResolveDialogue()
        {
            using (SubtitlePerformance.Measure(PerfPart.ResolveText))
                (textSub, textDm, textW3d) = PhraseSubtitle.ResolveEvent(voiceKey, triggerText, netIdStr,
                    subEnabled, dmEnabled, worldEnabled, character, out recent, out sources);
            trace?.Mark(VoicePoint.Resolve);
        }

        private void FilterChannels()
        {
            bool allowSubtitle = subInRange && !string.IsNullOrEmpty(textSub);
            bool allowDanmaku = dmInRange && !string.IsNullOrEmpty(textDm);
            bool allowWorld3d = worldInRange && !hideSelfBubble && !string.IsNullOrEmpty(textW3d);
            string reasonSub = null, reasonDm = null, reasonW3d = null;
            if (detailed)
            {
                if (resolveLine && subEnabled && string.IsNullOrEmpty(textSub))
                    reasonSub = PhraseSubtitle.DescribeRejectedSource(sources.Subtitle);
                if (resolveLine && dmEnabled && string.IsNullOrEmpty(textDm))
                    reasonDm = PhraseSubtitle.DescribeRejectedSource(sources.Danmaku);
                if (resolveLine && worldEnabled && string.IsNullOrEmpty(textW3d))
                    reasonW3d = PhraseSubtitle.DescribeRejectedSource(sources.Bubble);
                if (Settings.EnableWorld3D?.Value == false) reasonW3d = "FILTER: channel disabled";
                if (hideSelfBubble) reasonW3d = "FILTER: local player hidden";
                if (!measureSource && !worldInRange) reasonW3d = "FILTER: near distance";
            }

            if (detailed && distMeters.HasValue)
            {
                float d = distMeters.Value;
                if (!subInRange) reasonSub = $"FILTER: distance {d:0.0}m > {limitSub:0.0}m";
                if (!dmInRange) reasonDm = $"FILTER: distance {d:0.0}m > {limitDm:0.0}m";
                if (!worldInRange) reasonW3d = d < nearW3d
                    ? $"FILTER: distance {d:0.0}m < {nearW3d:0.0}m"
                    : $"FILTER: distance {d:0.0}m > {limitW3d:0.0}m";

                // 距离过滤调试日志（仅 Play 路径原有此日志）
                if (localPlayPath && Settings.VoiceEventDebugLog != null && Settings.VoiceEventDebugLog.Value &&
                    (!allowSubtitle || !allowDanmaku) && LogThrottle.Allow("voice.distance", 2))
                {
                    try
                    {
                        string mode = "fixed";
                        if (dynamicLimit.HasValue)
                            mode = mixedLimits ? "mixed" : "dynamic";

                        s_Log.LogInfo("[SubtitleDbg] filtered by distance: d=" + Mathf.RoundToInt(d) + "m"
                            + " sub<=" + limitSub
                            + " dm<=" + limitDm
                            + " w3d<=" + limitW3d
                            + " origin=" + (usesCamera ? "camera" : "player") + " mode=" + mode);
                    }
                    catch { }
                }
            }
            isZombieNonTagilla = kind == Settings.RoleKind.Zombie &&
                (aiTypeRaw ?? "").IndexOf("tagilla", StringComparison.OrdinalIgnoreCase) < 0;
            if (isZombieNonTagilla)
            {
                float now = Time.unscaledTime;
                VoiceGate.CheckCooldown(Settings.SubtitleZombieEnabled?.Value != false,
                    Settings.SubtitleZombieCooldownSec?.Value ?? 0, now - s_LastZombieSubtitleTime, ref allowSubtitle, ref reasonSub);
                VoiceGate.CheckCooldown(Settings.DanmakuZombieEnabled?.Value != false,
                    Settings.DanmakuZombieCooldownSec?.Value ?? 0, now - s_LastZombieDanmakuTime, ref allowDanmaku, ref reasonDm);
                VoiceGate.CheckCooldown(Settings.World3DZombieEnabled?.Value != false,
                    Settings.World3DZombieCooldownSec?.Value ?? 0, now - s_LastZombieWorld3DTime, ref allowWorld3d, ref reasonW3d);
            }
            const string roleHidden = "FILTER: AI role disabled";
            subStatus = Settings.EnableSubtitle?.Value != true ? "FILTER: channel disabled"
                : duplicateSuppressed ? "FILTER: duplicate voice event"
                : hideSubtitle ? roleHidden
                : allowSubtitle ? Pending : (reasonSub ?? "FILTER");
            dmStatus = Settings.EnableDanmaku?.Value != true ? "FILTER: channel disabled"
                : duplicateSuppressed ? "FILTER: duplicate voice event"
                : hideDanmaku ? roleHidden
                : allowDanmaku ? Pending : (reasonDm ?? "FILTER");
            w3dStatus = duplicateSuppressed ? "FILTER: duplicate voice event"
                : hideWorld3D && Settings.EnableWorld3D?.Value != false ? roleHidden
                : allowWorld3d ? Pending : (reasonW3d ?? "FILTER");
        }

        private void Dispatch()
        {
            float clipLength = -1f;
            try { if (clip != null) clipLength = clip.Length; } catch { }

            bool showRoleSub = Settings.SubtitleShowRoleTag == null ? true : Settings.SubtitleShowRoleTag.Value;
            bool showRoleDm = Settings.DanmakuShowRoleTag == null ? true : Settings.DanmakuShowRoleTag.Value;
            bool showRoleW3d = Settings.World3DShowRoleTag == null ? true : Settings.World3DShowRoleTag.Value;

            bool showDistSub = Settings.SubtitleShowDistance != null && Settings.SubtitleShowDistance.Value;
            bool showDistDm = Settings.DanmakuShowDistance != null && Settings.DanmakuShowDistance.Value;
            bool showDistW3d = Settings.World3DShowDistance != null && Settings.World3DShowDistance.Value;
            // Include role labels, text assembly and channel dispatch, up to acceptance bookkeeping.
            using (var dispatch = SubtitlePerformance.Measure(PerfPart.VoiceDispatch))
            {
                var sample = dispatch.NeedsDispatch
                    ? dispatch.FirstAttempt(subStatus == Pending, dmStatus == Pending, w3dStatus == Pending)
                    : null;
                if (sample != null) sample.Start = System.Diagnostics.Stopwatch.GetTimestamp();
                Color colorSub = subStatus != Pending ? default : Settings.GetTextColor(kind, Settings.Channel.Subtitle);
                Color colorDm = dmStatus != Pending ? default : Settings.GetTextColor(kind, Settings.Channel.Danmaku);
                Color colorW3d = w3dStatus != Pending ? default : Settings.GetTextColor(kind, Settings.Channel.World3D);
                if (sample != null) sample.Colors = System.Diagnostics.Stopwatch.GetTimestamp();

                // 2) 判定是不是 PMC / Scav（兼容 AI 与玩家）：
                bool isPMC = false, isSCAV = false;
                try
                {
                    // 先看 AI 归类（Settings.GuessRoleKindFromAiType 的结果）
                    isPMC = (kind == Settings.RoleKind.PmcBear || kind == Settings.RoleKind.PmcUsec);
                    isSCAV = (kind == Settings.RoleKind.Scav);

                    // 玩家侧再兜底一次——按 Side 区分 PMC/Scav
                    if (speakerPlayer != null && !speakerIsAi)
                    {
                        var side = speakerPlayer.Side;
                        if (side == EPlayerSide.Bear || side == EPlayerSide.Usec) isPMC = true;
                        if (side == EPlayerSide.Savage) isSCAV = true;
                    }
                }
                catch { }

                string roleColoredSub = RolePrefix(isPMC, isSCAV, Settings.Channel.Subtitle, showRoleSub && subStatus == Pending);
                string roleColoredDm = RolePrefix(isPMC, isSCAV, Settings.Channel.Danmaku, showRoleDm && dmStatus == Pending);
                string roleColoredW3d = RolePrefix(isPMC, isSCAV, Settings.Channel.World3D, showRoleW3d && w3dStatus == Pending);
                if (sample != null) sample.Roles = System.Diagnostics.Stopwatch.GetTimestamp();
                string fullSub = roleColoredSub + textSub;
                string fullDm = roleColoredDm + textDm;
                string fullW3d = roleColoredW3d + textW3d;

                // 距离数字与本次语音过滤共用同一份观察位置。
                string distanceSuffix = null;
                if (distMeters.HasValue && (showDistSub || showDistDm || showDistW3d))
                {
                    int m = Mathf.RoundToInt(distMeters.Value);
                    if (m != 0) distanceSuffix = " <b>·</b>" + m + "m";
                }
                if (!string.IsNullOrEmpty(distanceSuffix))
                {
                    if (showDistSub && subStatus == Pending)
                        fullSub += distanceSuffix;
                    if (showDistDm && dmStatus == Pending)
                        fullDm += distanceSuffix;
                    if (showDistW3d && w3dStatus == Pending)
                        fullW3d += distanceSuffix;
                }

                // 各频道独立投递；诊断在投递结束后记录，失败不会阻断另外两个频道。
                var manager = SubtitleManager.Instance;
                if (sample != null && manager != null) manager.CapturePreparation(sample);
                // ResolveEvent guarantees a common body for every accepted channel. Roll random effects once.
                float dur = clipLength >= 0f ? Mathf.Max(0f, clipLength) + 0.5f : 0.8f;
                if (sample != null) sample.Prepared = System.Diagnostics.Stopwatch.GetTimestamp();
                if (subStatus == Pending) SendSubtitle(manager, roleColoredSub, fullSub, colorSub, dur, clipLength);
                if (sample != null) sample.AfterSubtitle = System.Diagnostics.Stopwatch.GetTimestamp();
                if (dmStatus == Pending) SendDanmaku(manager, roleColoredDm, fullDm, colorDm);
                if (sample != null) sample.AfterDanmaku = System.Diagnostics.Stopwatch.GetTimestamp();
                if (w3dStatus == Pending) SendBubble(manager, roleColoredW3d, fullW3d, colorW3d, dur);
                if (sample != null)
                {
                    sample.End = System.Diagnostics.Stopwatch.GetTimestamp();
                    sample.TestKind = sharedEffects?.TestKind ?? 0;
                    sample.Complete = true;
                }
            }
        }

        private void SendSubtitle(SubtitleManager manager, string prefix, string full, Color color, float dur, float clipLength)
        {
            try
            {
                float voiceDuration = clipLength;
                try
                {
                    var audioClip = clip?.Clip;
                    float audioLength = audioClip != null ? audioClip.length : 0f;
                    if (audioLength > 0f) voiceDuration = audioLength;
                }
                catch { /* The tagged clip duration still works when its audio asset is unavailable. */ }
                var plan = EffectsFor(prefix, textSub);
                bool accepted = manager != null && manager.isActiveAndEnabled &&
                    manager.TryAddSubtitle(WithOriginal(full, textSub, prefix,
                        Settings.Channel.Subtitle), color, dur, kind, plan, voiceDurationSec: voiceDuration);
                if (botPlayback && accepted) botEffects = plan;
                if (accepted) { acceptedChannels |= 1; trace?.AcceptedChannel(1); }
                subStatus = manager == null || !manager.isActiveAndEnabled ? "DROP: manager unavailable" :
                    accepted ? Acceptance("ACCEPTED | ") : "DROP: subtitle capacity or panel";
                if (accepted && isZombieNonTagilla) s_LastZombieSubtitleTime = Time.unscaledTime;
            }
            catch (Exception e)
            {
                subStatus = "ERROR: dispatch";
                if (LogThrottle.Allow("dispatch.subtitle", 10)) s_Log.LogWarning("[Subtitle] dispatch failed: " + e);
            }
        }

        private void SendDanmaku(SubtitleManager manager, string prefix, string full, Color color)
        {
            try
            {
                var plan = EffectsFor(prefix, textDm);
                bool accepted = manager != null && manager.isActiveAndEnabled &&
                    manager.TryAddDanmaku(WithOriginal(full, textDm, prefix,
                        Settings.Channel.Danmaku), color, plan);
                if (botPlayback && accepted && botEffects == null) botEffects = plan;
                if (accepted) { acceptedChannels |= 2; trace?.AcceptedChannel(2); }
                dmStatus = manager == null || !manager.isActiveAndEnabled ? "DROP: manager unavailable" :
                    accepted ? Acceptance("QUEUED | ") : "DROP: danmaku layer";
                if (accepted && isZombieNonTagilla) s_LastZombieDanmakuTime = Time.unscaledTime;
            }
            catch (Exception e)
            {
                dmStatus = "ERROR: dispatch";
                if (LogThrottle.Allow("dispatch.danmaku", 10)) s_Log.LogWarning("[Danmaku] dispatch failed: " + e);
            }
        }

        private void SendBubble(SubtitleManager manager, string prefix, string full, Color color, float dur)
        {
            try
            {
                var plan = EffectsFor(prefix, textW3d);
                bool accepted = manager != null && manager.isActiveAndEnabled && speakerPlayer != null &&
                    manager.TryAddWorld3D(speakerPlayer, WithOriginal(full, textW3d, prefix,
                        Settings.Channel.World3D), color, dur, dynamicLimitW3d, effects: plan);
                if (botPlayback && accepted && botEffects == null) botEffects = plan;
                if (accepted) { acceptedChannels |= 4; trace?.AcceptedChannel(4); }
                w3dStatus = manager == null || !manager.isActiveAndEnabled ? "DROP: manager unavailable" :
                    speakerPlayer == null ? "DROP: speaker unresolved" :
                    accepted ? Acceptance("ACCEPTED | ") : "DROP: world anchor or capacity";
                if (accepted && isZombieNonTagilla) s_LastZombieWorld3DTime = Time.unscaledTime;
            }
            catch (Exception e)
            {
                w3dStatus = "ERROR: dispatch";
                if (LogThrottle.Allow("dispatch.world3d", 10)) s_Log.LogWarning("[World3D] dispatch failed: " + e);
            }
        }

        private string RolePrefix(bool isPMC, bool isSCAV, Settings.Channel channel, bool needed)
        {
            if (!needed) return null;
            // Only the local player and teammates have a channel-specific pronoun.
            // Name visibility and color are still applied independently below.
            string label = sharedRole;
            if (label == null)
            {
                label = GetRoleTagFromPlayer(speakerPlayer, channel, speakerIsAi, aiTypeRaw, nameForShow, voiceKey, isFriendly);
                if (!isLocalSpeaker && !isFriendly) sharedRole = label;
            }
            label = Settings.ChooseSpeakerLabel(channel, isPMC, isSCAV, label, nameForShow);
            return Settings.WrapRoleTag(label + I18n.SpeakerSeparator, kind, channel);
        }

        private SubtitleEffectPlan EffectsFor(string prefix, string body)
        {
            if (!resolvedEffects)
            {
                resolvedEffects = true;
                using (SubtitlePerformance.Measure(PerfPart.EffectPlan))
                {
                    sharedEffects = SubtitleEffectRules.Build(null, body, aiTypeRaw, voiceKey, triggerText, netIdStr,
                        cultist: kind == Settings.RoleKind.Cultist, sourceVoice: recent.Voice, sourceId: recent.Id);
                    if (DebugDialogueEffects.Enabled) sharedEffects = DebugDialogueEffects.Apply(sharedEffects, body);
                }
            }
            // Plans are immutable after Build. Keep the last prefix within
            // this event only, and never modify a plan held by another channel.
            if (sharedEffects != null && prefix != effectPrefix)
            {
                sharedEffects = sharedEffects.WithPrefix(prefix);
                effectPrefix = prefix;
            }
            return sharedEffects;
        }

        private string WithOriginal(string full, string dialogue, string prefix, Settings.Channel channel)
        {
            string original = _original.Read(voiceKey, triggerText, netIdStr, channel);
            if (original == null || string.Equals(original, dialogue, StringComparison.OrdinalIgnoreCase)) return full;
            if (channel == Settings.Channel.Danmaku)
            {
                full = full.Replace('\r', ' ').Replace('\n', ' ');
                original = original.Replace('\r', ' ').Replace('\n', ' ');
            }
            return BilingualSubtitles.Append(full, original, prefix);
        }

        private string Acceptance(string label)
        {
            if (!diagnosticsOn) return label;
            if (description == null)
                description = PhraseSubtitle.DescribeSource(sources.Best, voiceKey, triggerText, netIdStr, character);
            return label + description;
        }

        private void Complete()
        {
            if (acceptedChannels != 0)
            {
                trace?.Outcome(VoiceResult.Accepted);
                SubtitlePerformance.AcceptVoice(acceptedChannels);
                if (!botPlayback) PhraseSubtitle.Remember(recent);
            }
            else trace?.Rejected(resolveLine);
            if (botPlayback)
                Subtitle.DebugTools.DebugPhrasePanel.ObserveBotPlayback(speakerInstance, trigger, netIdStr, subStatus, dmStatus, w3dStatus, botEffects);
            trace?.Mark(VoicePoint.Bookkeeping);
            if (diagnosticsOn) RecordHistory();
            if (Settings.VoiceEventDebugLog != null && Settings.VoiceEventDebugLog.Value &&
                LogThrottle.Allow("voice.dispatch-summary", 0.5))
                s_Log.LogInfo("[SubtitleDispatch] voice=" + voiceKey + " trigger=" + triggerText + " netId=" + netIdStr +
                    " | subtitle=" + subStatus + " | danmaku=" + dmStatus + " | world3d=" + w3dStatus);
        }

        private void RecordHistory()
        {
            using (SubtitlePerformance.Measure(PerfPart.VoiceHistory))
                Subtitle.DebugTools.DebugDiagnostics.RecordVoice(voiceKey, triggerText, netIdStr,
                    nameForShow, aiTypeRaw, distMeters, subStatus, dmStatus, w3dStatus);
            trace?.Mark(VoicePoint.History);
        }
    }
}
