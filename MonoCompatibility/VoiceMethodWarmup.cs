using System;
using System.Collections.Generic;
using System.Reflection;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Subtitle;
using Subtitle.Config;
using Subtitle.Utils;
using SubtitleSystem;

// This file is only compiled for the three Unity Mono clients. Requesting a
// method's entry point asks Mono to JIT that body, without executing the method.
// No entry point is retained or invoked. Never include EFT or Harmony targets.
public static partial class SubtitlePatch
{
    internal static IEnumerable<MethodInfo> VoiceMethods()
    {
        foreach (var method in VoiceMethodWarmup.Select(typeof(SubtitlePatch),
            nameof(OnPlayed), nameof(ResolveSpeaker), nameof(EmitPhrase), nameof(SuppressDuplicate),
            nameof(PrepareVoiceGate), nameof(NeedsVoiceProcessing),
            nameof(GetDynamicHearingRange), nameof(GetRoleTagFromPlayer), nameof(GetAITypeOrPlayer), nameof(MapAITypeLabel), nameof(GetSelfPronounOption),
            nameof(GetDisplayName), nameof(ResolveCharacter), nameof(ResolveVoiceKey), nameof(TryVoiceKeyFromSpeaker),
            nameof(TryVoiceKeyFromProfile), nameof(SafeGetSpeakerIdFromObj), nameof(GetDupWindowSec),
            nameof(GetBotOwnerByPlayer), nameof(TryGetAccountId), nameof(TryResolveByProfileMap), nameof(MapVoiceKeyLabel)))
            yield return method;
        foreach (var method in VoiceMethodWarmup.Select(typeof(Subtitle_PlayDirectPatch), nameof(Subtitle_PlayDirectPatch.OnDirect)))
            yield return method;
        foreach (var method in typeof(VoicePlayback).GetMethods(VoiceMethodWarmup.Local))
            yield return method;
    }
}

namespace SubtitleSystem
{
    public static partial class PhraseSubtitle
    {
        internal static IEnumerable<MethodInfo> PlaybackMethods()
        {
            foreach (var method in VoiceMethodWarmup.Select(typeof(PhraseSubtitle),
                nameof(ResolveEvent), nameof(DescribeSource), nameof(Remember), nameof(RenderLine), nameof(FindLines),
                nameof(EditedText), nameof(EnsureLoaded), nameof(NormalizeVoice)))
                yield return method;
            foreach (var method in VoiceMethodWarmup.Bodies(typeof(EventLookup))) yield return method;
            foreach (var method in VoiceMethodWarmup.Bodies(typeof(EventLookup).GetNestedTypes(BindingFlags.NonPublic)))
                yield return method;
        }
    }

    public partial class SubtitleManager
    {
        internal static IEnumerable<MethodInfo> DisplayMethods()
        {
            // The outer TryAdd methods alone do not compile layout, pooled views
            // or the MoveNext bodies run synchronously by StartCoroutine.
            foreach (var method in VoiceMethodWarmup.Select(typeof(SubtitleManager),
                nameof(CapturePreparation), nameof(WarmIdlePool), nameof(PrepareStatus), nameof(PrepareEffectLayer),
                nameof(ApplySubtitleWrap), nameof(MeasurePreferredSize), nameof(Recycle), nameof(RecycleWorld3DBubble),
                nameof(ClearWorld3DBubbles), nameof(GetWorld3DMaxWidth),
                nameof(ForceWrapByLength), nameof(ApplyWrapBySetting), nameof(CountVisibleChars)))
                yield return method;

            if (Settings.EnableSubtitle?.Value == true)
            {
                foreach (var method in VoiceMethodWarmup.Select(typeof(SubtitleManager),
                    nameof(TryAddSubtitle), nameof(ShowPlayback), nameof(DisplayPlayback), nameof(CreateSubtitleLine),
                    nameof(ConfigureRow), nameof(CreateRowShell), nameof(AcquireRow), nameof(ReserveSubtitleSlot), nameof(GetMinimumReadingTime),
                    nameof(ApplyRowLayoutAndBackground), nameof(ResizeRowByMeasure), nameof(UpdateSubtitleLines),
                    nameof(ShouldUseAutoLongMarquee), nameof(UpdateMarqueePosition), nameof(SetAnimatedLineHeight),
                    nameof(SubtitleLifecycleCoroutine), nameof(LineStateValid), nameof(GetSubtitleFadeInSec),
                    nameof(GetSubtitleMaxVisibleLines), nameof(GetSubtitleMaxLineChars), nameof(GetOrCreateRowBackground)))
                    yield return method;
                foreach (var method in VoiceMethodWarmup.Bodies(typeof(ListenerSubtitleStatus), typeof(SubtitleRowCenter),
                    typeof(SubtitlePlayback), typeof(SubtitleLineState)))
                    yield return method;
            }
            if (Settings.EnableWorld3D?.Value == true)
            {
                foreach (var method in VoiceMethodWarmup.Select(typeof(SubtitleManager),
                    nameof(TryAddWorld3D), nameof(AddBubble), nameof(ResolveWorld3DAnchor), nameof(RefreshWorld3DSnapshot),
                    nameof(ReserveWorld3DCharacterSlot), nameof(CreateWorld3DBubble), nameof(GetWorld3DBubble),
                    nameof(UpdateWorld3DBubbles), nameof(UpdateWorld3DStack), nameof(GetWorld3DCamera),
                    nameof(GetWorld3DOverlay), nameof(UpdateWorld3DOverlayGroup), nameof(ApplyWorld3DWrap),
                    nameof(GetWorld3DDistanceAdjustedScale), nameof(GetWorld3DExtraDurationSec),
                    nameof(GetWorld3DStackMaxLines), nameof(GetWorld3DFadeInSec), nameof(GetWorld3DFadeOutSec),
                    nameof(IsWorld3DOverlayOccluded), nameof(PrepareOverlayProjection), nameof(GetGameplayCamera), nameof(IsWorld3DView),
                    nameof(ResolveHeadTransform), nameof(TryGetHeadTransform), nameof(TryGetPlayerTransform), nameof(ExtractTransform)))
                    yield return method;
                foreach (var method in VoiceMethodWarmup.Bodies(typeof(World3DBubble), typeof(World3DAnchor),
                    typeof(OverlayProjection), typeof(World3DBubbleRules), typeof(World3DRenderViewport)))
                    yield return method;
            }
            if (Settings.EnableDanmaku?.Value == true)
                foreach (var method in VoiceMethodWarmup.Select(typeof(SubtitleManager),
                    nameof(TryAddDanmaku), nameof(TrySpawnDanmaku), nameof(GetDanmakuItem), nameof(CoMoveLeft),
                    nameof(CoSpawnLoop), nameof(GetDanmakuItemSpeed), nameof(PickLaneGreedy)))
                    yield return method;
        }
    }
}

namespace Subtitle.Config
{
    internal partial class Settings
    {
        internal static IEnumerable<MethodInfo> PlaybackMethods() =>
            VoiceMethodWarmup.Select(typeof(Settings), nameof(IsAiRoleVisible), nameof(GuessRoleKindFromAiType),
                nameof(TryGetUserRoleKind), nameof(GetRoleLabel), nameof(MapAITypeLabelLocal), nameof(GetColorEntry),
                nameof(LookupColor), nameof(GetRoleColor), nameof(GetTextColor), nameof(ChooseSpeakerLabel),
                nameof(WrapRoleTag), nameof(GetSubtitleRolePriority), nameof(ReadRowBackground), nameof(ReadFontStyle),
                nameof(ApplyChannelTextStyle), nameof(ApplyTMPShadow), nameof(ToTMPAlignment), nameof(TryGetTextAnchor));
    }
}

namespace Subtitle
{
    internal static class VoiceMethodWarmup
    {
        internal const BindingFlags Local = BindingFlags.DeclaredOnly | BindingFlags.NonPublic |
                                            BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;

        // A time budget keeps the many small accessors from delaying glyph preparation.
        // A single JIT compilation cannot be interrupted, so also cap the batch count.
        private const int MaxMethodsPerStep = 5;
        private static readonly long Budget = Math.Max(1, Stopwatch.Frequency / 2000);

        internal static IEnumerable<MethodInfo> Bodies(params Type[] owners)
        {
            foreach (var owner in owners)
                foreach (var method in owner.GetMethods(Local))
                    if (!method.IsSpecialName) yield return method;
        }

        internal static IEnumerable<MethodInfo> Select(Type owner, params string[] names)
        {
            foreach (string name in names)
                foreach (var method in owner.GetMember(name, MemberTypes.Method, Local))
                {
                    var body = (MethodInfo)method;
                    yield return body;
                    if (body.ReturnType != typeof(System.Collections.IEnumerator)) continue;
                    var iterator = body.GetCustomAttribute<IteratorStateMachineAttribute>();
                    var advance = iterator?.StateMachineType.GetMethod("MoveNext", Local);
                    if (advance != null) yield return advance;
                }
        }

        private static IEnumerable<MethodInfo> Targets()
        {
            if (Settings.DynamicHearingEffectsEnabled?.Value == true)
                foreach (var method in Select(typeof(ListenerHearingEffects), nameof(ListenerHearingEffects.Read),
                    nameof(ListenerHearingEffects.ReadTinnitus), nameof(ListenerHearingEffects.ReadLocalTinnitus),
                    nameof(ListenerHearingEffects.PrepareListener)))
                    yield return method;
            foreach (var method in SubtitlePatch.VoiceMethods()) yield return method;
            foreach (var method in Select(typeof(DebugTools.DebugPhrasePanel), nameof(DebugTools.DebugPhrasePanel.IsBotPlayback)))
                yield return method;
            foreach (var method in Select(typeof(CharacterDialogue), nameof(CharacterDialogue.Resolve))) yield return method;
            foreach (var method in Select(typeof(VoiceLanguages), nameof(VoiceLanguages.IsVoice),
                nameof(VoiceLanguages.NormalizeVoiceKey))) yield return method;
            foreach (var method in Select(typeof(SubtitlePerformance.Session), nameof(SubtitlePerformance.Session.BeginVoice),
                nameof(SubtitlePerformance.Session.FinishVoice), nameof(SubtitlePerformance.Session.FirstAttempt))) yield return method;
            foreach (var method in Bodies(typeof(HearingEffectState), typeof(SubtitlePerformance.VoiceSample)))
                if (method.Name != nameof(SubtitlePerformance.VoiceSample.Export)) yield return method;
            foreach (var method in Settings.PlaybackMethods()) yield return method;
            foreach (var method in Select(typeof(PhraseFilterManager), nameof(PhraseFilterManager.GetAllowFlags),
                nameof(PhraseFilterManager.EvaluateLine))) yield return method;
            foreach (var method in PhraseSubtitle.PlaybackMethods()) yield return method;
            foreach (var method in Select(typeof(CustomDialogueStore), nameof(CustomDialogueStore.Get))) yield return method;
            foreach (var method in Select(typeof(StreamerFilter), nameof(StreamerFilter.Apply))) yield return method;
            foreach (var method in Select(typeof(BilingualSubtitles), nameof(BilingualSubtitles.TrySplit),
                nameof(BilingualSubtitles.HasSecondary), nameof(BilingualSubtitles.Mode))) yield return method;
            foreach (var method in Select(typeof(SubtitleEffectRules), nameof(SubtitleEffectRules.Build),
                nameof(SubtitleEffectRules.SharedText))) yield return method;
            foreach (var method in Bodies(typeof(SubtitleMetrics), typeof(FriendlyUtils), typeof(VoiceGate),
                typeof(DynamicHearingRange), typeof(BilingualSubtitles.OriginalLookup), typeof(SubtitleObserver))) yield return method;
            foreach (var method in Select(typeof(SubtitleChannelFonts), nameof(SubtitleChannelFonts.Apply),
                nameof(SubtitleChannelFonts.SetText), nameof(SubtitleChannelFonts.StripFontMarkup),
                nameof(SubtitleChannelFonts.AlignBilingual))) yield return method;
            foreach (var method in Select(typeof(DebugTools.DebugDiagnostics), nameof(DebugTools.DebugDiagnostics.RecordVoice)))
                yield return method;
            foreach (var method in Select(typeof(DebugTools.DebugDiagnosticsPanel), nameof(DebugTools.DebugDiagnosticsPanel.NotifyChanged)))
                yield return method;
            foreach (var method in Select(typeof(SubtitlePerformance), nameof(SubtitlePerformance.AcceptVoice)))
                yield return method;
            foreach (var method in SubtitleManager.DisplayMethods()) yield return method;
            // SetPlan, layered text and TMP callbacks can first execute inside
            // the synchronous portion of the danmaku coroutine.
            if (Settings.SubtitleEffectsEnabled?.Value == true)
            {
                foreach (var method in Bodies(typeof(SubtitleEffectRules).GetNestedTypes(BindingFlags.NonPublic)))
                    yield return method;
                foreach (var method in Bodies(typeof(SubtitleEffectPlan), typeof(SubtitleEffectText),
                    typeof(SubtitleEffectRenderer), typeof(Patch.SubtitleTextWarpPatch), typeof(SubtitleStatusAnimation)))
                    yield return method;
            }
        }

        internal static string Status { get; private set; } = "pending";
        private static bool _metadataPending = true;
        private static IEnumerator<MethodInfo> _pending = Targets().GetEnumerator();

        internal static bool Step()
        {
            if (_pending == null) return false;
            int processed = 0;
            using (SubtitlePerformance.Measure(PerfPart.MenuDialogue))
            {
                try
                {
                    if (_metadataPending)
                    {
                        _metadataPending = false;
                        if (Settings.DynamicHearingEffectsEnabled?.Value == true)
                        {
                            RuntimeHelpers.RunClassConstructor(typeof(ListenerHearingEffects).TypeHandle);
                            return true;
                        }
                    }
                    long start = Stopwatch.GetTimestamp();
                    while (processed < MaxMethodsPerStep)
                    {
                        if (!_pending.MoveNext()) break;
                        var method = _pending.Current;
                        if (method.DeclaringType.Assembly == typeof(VoiceMethodWarmup).Assembly &&
                            !method.ContainsGenericParameters && !method.IsAbstract)
                            _ = method.MethodHandle.GetFunctionPointer();
                        if (++processed == MaxMethodsPerStep || Stopwatch.GetTimestamp() - start >= Budget) return true;
                    }
                    Status = "ready";
                }
                catch (Exception error)
                {
                    Status = "skipped";
                    // Optional on runtimes where method preparation is unavailable.
                    Plugin.Log?.LogWarning("Voice method warmup skipped: " + error.Message);
                }
                _pending.Dispose();
                _pending = null;
                return processed != 0;
            }
        }
    }
}
