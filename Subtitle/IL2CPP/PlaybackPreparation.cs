using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Subtitle.Config;
using Subtitle.Utils;
using SubtitleSystem;

namespace Subtitle
{
    // The game is IL2CPP, but the plugin runs on CoreCLR. Compile only our
    // managed playback bodies. Do not invoke them or touch game state here.
    internal static class PlaybackPreparation
    {
        private const BindingFlags Local = BindingFlags.DeclaredOnly | BindingFlags.Public |
                                           BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        private static int _started;
        private static volatile string _status = "pending";
        internal static string Status => _status;

        internal static void Start()
        {
            if (Interlocked.Exchange(ref _started, 1) != 0) return;
            if (!RuntimeFeature.IsDynamicCodeCompiled)
            {
                _status = "unavailable";
                return;
            }
            _status = "running";
            _ = Task.Run(Prepare);
        }

        private static void Prepare()
        {
            int prepared = 0, skipped = 0;
            void Compile(MethodInfo method)
            {
                if (method == null || method.IsAbstract || method.ContainsGenericParameters ||
                    method.DeclaringType.Assembly != typeof(PlaybackPreparation).Assembly) return;
                try
                {
                    RuntimeHelpers.PrepareMethod(method.MethodHandle);
                    prepared++;
                }
                catch (Exception) { skipped++; }
            }

            void Select(Type owner, params string[] names)
            {
                if (owner == null) { skipped++; return; }
                if (names.Length == 0)
                {
                    foreach (var method in owner.GetMethods(Local))
                        if (!method.IsSpecialName) Compile(method);
                    return;
                }
                foreach (var name in names)
                {
                    var methods = owner.GetMember(name, MemberTypes.Method, Local);
                    if (methods.Length == 0) skipped++;
                    foreach (MethodInfo method in methods)
                    {
                        Compile(method);
                        if (method.ReturnType != typeof(System.Collections.IEnumerator)) continue;
                        var iterator = method.GetCustomAttribute<IteratorStateMachineAttribute>();
                        Compile(iterator?.StateMachineType.GetMethod("MoveNext", Local));
                    }
                }
            }

            try
            {
                Select(typeof(SubtitlePatch), nameof(SubtitlePatch.PhraseSpeakerPlayPostfix), "OnPlayed", "EmitPhrase",
                    "SuppressDuplicate", "GetDynamicHearingRange", "ResolveCharacter", "GetDisplayName",
                    "ResolveVoiceKey", "GetRoleTagFromPlayer", "NeedsVoiceProcessing",
                    "PrepareVoiceGate", "MapVoiceKeyLabel");
                Select(typeof(SpeakerIndex), "ResolveSpeaker", "TryGetBySpeaker");
                Select(typeof(SpeakerIdentity), "Read", "Visible");
                Select(typeof(VoiceEventGate), "Suppress");
                Select(typeof(SubtitlePatch.SpeakerPlayPatch), "Postfix");
                Select(typeof(SubtitlePatch).GetNestedType("VoicePlayback", Local));
                Select(typeof(SubtitlePatch.Subtitle_PlayDirectPatch), "Postfix", "OnDirect");
                Select(typeof(PhraseSubtitle), "ResolveEvent", "EnsureLoaded", "RenderLine", "FindLines", "EditedText");
                Select(typeof(PhraseSubtitle).GetNestedType("EventLookup", Local));
                Select(typeof(CharacterDialogue), nameof(CharacterDialogue.Resolve));
                Select(typeof(VoiceLanguages), nameof(VoiceLanguages.IsVoice), nameof(VoiceLanguages.NormalizeVoiceKey));
                Select(typeof(SubtitleObserver));
                Select(typeof(VoiceGate));
                Select(typeof(DynamicHearingRange));
                Select(typeof(ListenerHearingEffects));
                Select(typeof(PhraseFilterManager), "GetAllowFlags", "EvaluateLine");
                Select(typeof(Settings), nameof(Settings.GetRoleLabel), "GetColorEntry", nameof(Settings.ChooseSpeakerLabel),
                    nameof(Settings.GetRoleColor), nameof(Settings.GetTextColor), nameof(Settings.WrapRoleTag),
                    "ReadRowBackground", "ApplyChannelTextStyle", "ApplyTMPShadow");
                Select(typeof(SubtitleChannelFonts), "Apply", "SetText", "PrepareGlyphs", "MixText", "ComposeText");
                Select(typeof(SubtitleManager), "TryAddSubtitle", "TryAddDanmaku", "TryAddWorld3D", "ShowPlayback",
                    "DisplayPlayback", "CreateSubtitleLine", "ConfigureRow", "AcquireRow", "ReserveSubtitleSlot",
                    "ApplyRowLayoutAndBackground", "ResizeRowByMeasure", "UpdateSubtitleLines", "SubtitleLifecycleCoroutine",
                    "AddBubble", "GetWorld3DBubble", "ResolveWorld3DAnchor", "UpdateWorld3DBubbles", "UpdateWorld3DStack",
                    "GetWorld3DCamera", "RefreshWorld3DSnapshot", "ReserveWorld3DCharacterSlot",
                    "GetWorld3DOverlay", "PrepareOverlayProjection", "IsWorld3DOverlayOccluded",
                    "UpdateWorld3DOverlayGroup", "TrySpawnDanmaku", "GetDanmakuItem", "CoMoveLeft", "CoSpawnLoop");
                Select(typeof(SubtitleManager).GetNestedType("World3DBubble", Local), "Show", "SetContent", "ApplyStyle",
                    "UpdateWorldPosition", "UpdateLifetime", "UpdateLayout", "PlaceOnOverlay", "UpdateEffects");
                Select(typeof(SubtitleEffectRules), "Build", "SharedText");
                Select(typeof(SubtitleEffectRenderer), "SetPlan", "Update", "RenderEffects", "UpdateWarp", "Repaint", "SetLayer");
                Select(typeof(SubtitlePerformance), nameof(SubtitlePerformance.AcceptVoice), nameof(SubtitlePerformance.Measure));
                Select(typeof(SubtitlePerformance.Session), "BeginVoice", "FinishVoice", "FirstAttempt");
                _status = skipped == 0 && prepared > 0 ? "ready" : "partial";
            }
            catch (Exception) { _status = "skipped"; }
        }
    }
}
