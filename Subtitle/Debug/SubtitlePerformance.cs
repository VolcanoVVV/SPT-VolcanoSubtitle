using System;
using System.Diagnostics;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace Subtitle.Utils
{
    internal enum PerfPart { Total, Voice, Stack, Danmaku, Bubble, Effects, Observer, ReadTable, UpdateInterval, Speaker, RowAcquire, BubbleAcquire, TextStyle, Layout, MeasureText, Warmup, PrepareGlyphs, GlyphBatch, Hearing, ResolveText, EffectPlan, VoiceHistory, MenuGlyphs, AcceptedVoice, MenuDialogue, ResolveFont, FontScan,
        // Append only. Each part needs a distinct bit in Session.Mask.
        VoiceDispatch, StackUpdate, ListenerStatus, BubbleUpdate, NativeCaptions, Count }

    // Main-thread wall time. Frame buckets run between consecutive plugin Updates.
    // Nested categories are inclusive. Only outer scopes contribute to the total.
    internal static class SubtitlePerformance
    {
        internal const int Window = 600;
        private const int Parts = (int)PerfPart.Count;
        private static Session _session;
        private static Session _active;
        // Monotonic counter lets a new capture tell if menu preparation already ran.
        internal static int MenuGlyphsAdded { get; private set; }
        internal static void NoteMenuGlyphs(int added)
        {
            MenuGlyphsAdded += added;
            if (_active != null) _active.PreloadedDuringCapture += added;
        }
        internal static bool Enabled => _active != null;
        internal static bool HasData => _session != null && _session.Frames != 0;
        internal static int Frames => _session?.Frames ?? 0;
        internal static int Events => _session?.Events ?? 0;
        internal static int Hits => _session?.Hits ?? 0;
        internal static int Misses => _session?.Misses ?? 0;
        internal static bool AllocAvailable => _session?.ReadBytes != null;
        internal static double AllocKiB => Frames == 0 ? 0 : _session.Bytes / 1024d / Frames;
        private static double Ms(long ticks) => ticks * (1000d / Stopwatch.Frequency);

        internal sealed class Peaks
        {
            private const int Limit = 8;
            private readonly long[,] _times = new long[Limit, Parts];
            private readonly int[] _frames = new int[Limit];
            private readonly long[] _bytes = new long[Limit];
            private readonly int[] _events = new int[Limit], _misses = new int[Limit];
            private readonly int _sort;
            private int _least;
            internal Peaks(PerfPart sort) => _sort = (int)sort;

            internal void Record(Session s)
            {
                if (s.Current[_sort] <= _times[_least, _sort]) return;
                _frames[_least] = s.Frames;
                _bytes[_least] = s.PendingBytes;
                _events[_least] = s.Events - s.LastEvents;
                _misses[_least] = s.Misses - s.LastMisses;
                for (int p = 0; p < Parts; p++) _times[_least,p] = s.Current[p];
                for (int i = 0; i < Limit; i++)
                    if (_times[i,_sort] < _times[_least,_sort]) _least = i;
            }

            internal JArray Export()
            {
                var result = new JArray();
                for (int i = 0; i < Limit; i++)
                {
                    if (_frames[i] == 0) continue;
                    var item = new JObject { ["frame"] = _frames[i], ["voiceEvents"] = _events[i], ["tableMisses"] = _misses[i] };
                    if (AllocAvailable) item["allocatedBytes"] = _bytes[i];
                    for (int p = 0; p < Parts; p++) item[((PerfPart)p).ToString()] = Ms(_times[i,p]);
                    result.Add(item);
                }
                return result;
            }
        }

        internal enum Boundary { CaptureStarted, CaptureReset, ViewCreated, BattlePlaybackBound, ViewReleased }

        // Sessions may begin with an existing view. Only observed transitions are recorded.
        internal static void MarkBoundary(Boundary kind)
        {
            var s = _active;
            if (s != null && s.ThreadId == Thread.CurrentThread.ManagedThreadId)
                s.BeginSegment(kind);
        }

        // Consecutive checkpoints within ONE outer dispatch, independent of the PerfPart mask.
        // First attempts, not necessarily accepted lines. A skipped branch has no timing.
        internal sealed class DispatchSample
        {
            internal Api.DialogueEffectKind TestKind;
            internal int Frame, Ordinal;
            internal bool Subtitle, Danmaku, Bubble;
            // Copied before any of this dispatch's channels acquire an object.
            internal string MenuMethods;
            internal int PoolStep, PoolSteps, Rows, DanmakuItems, Bubbles, ListenerProbes;
            internal bool OverlayPrepared, EffectLayerPrepared, GatePrepared, HearingPrepared;
            internal int PreparedLayers;
            internal long Start, Colors, Roles, Prepared, AfterSubtitle, AfterDanmaku, End;
            internal bool Complete;

            internal JObject Export()
            {
                var other = (Subtitle ? 0 : AfterSubtitle - Prepared) +
                    (Danmaku ? 0 : AfterDanmaku - AfterSubtitle) + (Bubble ? 0 : End - AfterDanmaku);
                return new JObject {
                    ["randomEffect"] = TestKind == 0 ? JValue.CreateNull() : new JValue(TestKind.ToString()),
                    ["frame"] = Frame, ["dispatchOrdinal"] = Ordinal, ["span"] = Ms(End - Start),
                    ["preparation"] = MenuMethods == null ? JValue.CreateNull() : (JToken)new JObject {
                        ["menuMethods"] = MenuMethods, ["idleStep"] = PoolStep, ["idleSteps"] = PoolSteps,
                        ["rows"] = Rows, ["danmaku"] = DanmakuItems, ["bubbles"] = Bubbles,
                        ["listenerProbes"] = ListenerProbes, ["overlayPrepared"] = OverlayPrepared,
                        ["effectLayerPrepared"] = EffectLayerPrepared, ["effectLayerChannels"] = PreparedLayers,
                        ["gatePrepared"] = GatePrepared, ["hearingPrepared"] = HearingPrepared
                    },
                    ["colors"] = Ms(Colors - Start), ["roles"] = Ms(Roles - Colors),
                    ["assembly"] = Ms(Prepared - Roles),
                    ["subtitle"] = Subtitle ? new JValue(Ms(AfterSubtitle - Prepared)) : JValue.CreateNull(),
                    ["danmaku"] = Danmaku ? new JValue(Ms(AfterDanmaku - AfterSubtitle)) : JValue.CreateNull(),
                    ["bubble"] = Bubble ? new JValue(Ms(End - AfterDanmaku)) : JValue.CreateNull(),
                    ["skippedChecks"] = Ms(other)
                };
            }
        }

        // Checkpoints belong to a single outer Play/PlayDirect callback. These are not PerfPart buckets.
        internal enum VoicePoint
        {
            ProbeSetup, Gate, CallbackEntry, Source, Speaker, BeforeEmit, EmitEntry, Observer,
            Eligibility, Hearing, Range, Roles, Identity, Resolve, Filters, Dispatch, Bookkeeping, History, Count,
            // Additional checkpoints partition two existing spans. Keep Count as the boundary for legacy parts.
            ClipArguments, PlayerArguments, HearingCall, HearingEntry, Health, AudioListener,
            Headset, EffectsCall, EffectsEntry, TinnitusRead, InfectionQuery, EffectsReturn,
            Multiplier, RangeInputs, RangeMath, DetailEnd
        }
        internal enum VoiceResult
        {
            Unknown, NoResult, ProcessingOff, NoClip, InvalidBank, LocalDirect, MissingDistance,
            Duplicate, OutOfRange, NoEligibleChannel, NoPending, NotAccepted, Accepted, DirectException
        }
        internal sealed class VoiceSample
        {
            private readonly long[] _marks = new long[(int)VoicePoint.DetailEnd];
            internal VoiceSample Detail;
            internal VoiceSample NextInFrame;
            internal long FrameTotal;
            internal int FrameEvents;
            internal int EmitSequence, HearingSequence;
            internal bool Observed(VoicePoint point) => _marks[(int)point] != 0;
            internal int SegmentIndex, Frame, Ordinal;
            internal bool Direct, Reentered, HasDistance;
            internal int EnabledMask, InRangeMask, Pending, AcceptedMask;
            internal long Start, End;
            internal VoiceResult Result;

            internal void Begin(int segment, int frame, int ordinal, bool direct, long start)
            {
                Array.Clear(_marks, 0, Detail == null ? (int)VoicePoint.Count : _marks.Length);
                EmitSequence = HearingSequence = 0;
                SegmentIndex = segment;
                Frame = frame;
                Ordinal = ordinal;
                Direct = direct;
                Reentered = HasDistance = false;
                EnabledMask = InRangeMask = Pending = -1;
                AcceptedMask = 0;
                Start = start;
                Result = VoiceResult.Unknown;
                Mark(VoicePoint.ProbeSetup);
            }

            internal void Mark(VoicePoint part) => _marks[(int)part] = Stopwatch.GetTimestamp();
            internal void Outcome(VoiceResult result) => Result = result;
            internal void Range(bool hasDistance, bool sub, bool dm, bool world, bool inSub, bool inDm, bool inWorld)
            {
                HasDistance = hasDistance;
                EnabledMask = Bits(sub, dm, world);
                InRangeMask = Bits(inSub, inDm, inWorld) & EnabledMask;
                Mark(VoicePoint.Range);
            }
            private static int Bits(bool sub, bool dm, bool world) => (sub ? 1 : 0) | (dm ? 2 : 0) | (world ? 4 : 0);
            internal void Candidates(bool sub, bool dm, bool world)
            {
                Pending = Bits(sub, dm, world);
                Mark(VoicePoint.Filters);
            }
            // Stamp costs are included. Never add these child values to the original parent.
            private JToken Children(VoicePoint start, VoicePoint end, VoicePoint first, VoicePoint last, string tail)
            {
                if (Detail == null || !Observed(start) || !Observed(end)) return JValue.CreateNull();
                long previous = _marks[(int)start], stop = _marks[(int)end];
                var child = new JObject();
                for (int i = (int)first; i <= (int)last; i++)
                {
                    long at = _marks[i];
                    if (at != 0 && (at < previous || at > stop)) return JValue.CreateNull();
                    child[((VoicePoint)i).ToString()] = at == 0 ? JValue.CreateNull() : new JValue(Ms(at - previous));
                    if (at != 0) previous = at;
                }
                child[tail] = Ms(stop - previous);
                return child;
            }

            internal void AcceptedChannel(int bit) => AcceptedMask |= bit;
            internal void Rejected(bool resolveLine)
            {
                Result = Pending > 0 ? VoiceResult.NotAccepted :
                    HasDistance && EnabledMask > 0 && InRangeMask == 0 ? VoiceResult.OutOfRange :
                    !resolveLine ? VoiceResult.NoEligibleChannel : VoiceResult.NoPending;
            }
            internal JObject Export()
            {
                var parts = new JObject();
                long previous = Start;
                for (int i = 0; i < (int)VoicePoint.Count; i++)
                {
                    long stamp = _marks[i];
                    parts[((VoicePoint)i).ToString()] = stamp == 0 ? JValue.CreateNull() : new JValue(Ms(stamp - previous));
                    if (stamp != 0) previous = stamp;
                }
                parts["Tail"] = Ms(End - previous);
                JValue Mask(int value) => value < 0 ? JValue.CreateNull() : new JValue(value);
                return new JObject {
                    ["frameTotal"] = Ms(FrameTotal), ["frameVoiceEvents"] = FrameEvents,
                    ["frame"] = Frame, ["voiceOrdinal"] = Ordinal, ["route"] = Direct ? "PlayDirect" : "Play",
                    ["nestedVoice"] = Reentered, ["result"] = Result.ToString(),
                    ["distanceKnown"] = EnabledMask < 0 ? JValue.CreateNull() : new JValue(HasDistance),
                    ["enabled"] = Mask(EnabledMask), ["inRange"] = Mask(InRangeMask), ["pending"] = Mask(Pending),
                    ["accepted"] = Mask(AcceptedMask), ["span"] = Ms(End - Start), ["parts"] = parts,
                    ["emitInSegment"] = Mask(EmitSequence == 0 ? -1 : EmitSequence),
                    ["hearingInSegment"] = Mask(HearingSequence == 0 ? -1 : HearingSequence),
                    ["rangeClass"] = EnabledMask <= 0 || !HasDistance ? "Unknown" :
                        InRangeMask == 0 ? "AllOutside" : InRangeMask == EnabledMask ? "AllInside" : "Mixed",
                    ["emitEntryMs"] = Children(VoicePoint.BeforeEmit, VoicePoint.EmitEntry,
                        VoicePoint.ClipArguments, VoicePoint.PlayerArguments, "MethodEntry"),
                    ["hearingMs"] = Children(VoicePoint.Eligibility, VoicePoint.Hearing,
                        VoicePoint.HearingCall, VoicePoint.RangeMath, "ReturnAndScope")
                };
            }
        }

        private struct Segment
        {
            internal Boundary Kind;
            internal int AfterFrame;
            internal int Voice, Hearing, ListenerStatus, BubbleUpdate;
            internal int SeenChannels, SampleCount;
            internal int Probed, Kept, Observed, Rejections, Discarded, Unsampled;
            internal int Emits, Hearings;

            internal JObject Export(int completedFrames)
            {
                int? Published(int frame) => frame > 0 && frame <= completedFrames ? (int?)frame : null;
                return new JObject {
                    ["boundary"] = Kind.ToString(),
                    ["afterFrame"] = AfterFrame,
                    ["firstObservedFrame"] = new JObject {
                        ["Voice"] = Published(Voice), ["Hearing"] = Published(Hearing),
                        ["ListenerStatus"] = Published(ListenerStatus), ["BubbleUpdate"] = Published(BubbleUpdate)
                    }
                };
            }
        }

        // Independent of the sparse first-voice probes. Store the actual elapsed
        // time between accepted outer callbacks within a single view.
        internal sealed class PlaybackHistory
        {
            private struct Item
            {
                internal int Frame, Event, Channels, Segment, FrameEvents;
                internal long Gap, Voice;
            }

            // Keep the latest 32 restarts independently, so a burst of speech
            // before export cannot evict the quiet intervals under investigation.
            private const int Recent = 128, Restarts = 32;
            private readonly Item[] _items = new Item[Recent + Restarts];
            private readonly long[,] _timings = new long[Recent + Restarts, Parts];
            private int _count, _pending, _segment, _restarts, _pendingRestarts;
            private long _previous = -1;
            private int _afterTen;
            private long _peakAfterTen;

            internal void Boundary()
            {
                _previous = -1;
                _segment++;
            }

            internal void Accept(int frame, int sequence, int channels, long start, long duration)
            {
                long gap = _previous < 0 ? -1 : start - _previous;
                _previous = start;
                if (gap >= 10L * Stopwatch.Frequency)
                {
                    _afterTen++;
                    _peakAfterTen = Math.Max(_peakAfterTen, duration);
                }
                var sample = new Item {
                    Frame = frame, Event = sequence, Segment = _segment, Channels = channels, Gap = gap, Voice = duration
                };
                _items[_count++ % Recent] = sample;
                if (_pending < Recent) _pending++;
                if (gap >= 5L * Stopwatch.Frequency)
                {
                    _items[Recent + _restarts++ % Restarts] = sample;
                    if (_pendingRestarts < Restarts) _pendingRestarts++;
                }
            }

            internal void Flush(Session session)
            {
                while (_pending > 0) Complete(session, (_count - _pending--) % Recent);
                while (_pendingRestarts > 0)
                    Complete(session, Recent + (_restarts - _pendingRestarts--) % Restarts);
            }

            private void Complete(Session session, int index)
            {
                _items[index].FrameEvents = session.Events - session.LastEvents;
                for (int p = 0; p < Parts; p++) _timings[index, p] = session.Current[p];
            }

            private JArray Samples(int offset, int limit, int count, int pending)
            {
                var samples = new JArray();
                for (int i = Math.Max(0, count - limit); i < count - pending; i++)
                {
                    int slot = offset + i % limit;
                    var entry = _items[slot];
                    var frame = new JObject();
                    for (int p = 0; p < Parts; p++)
                        if (_timings[slot, p] > 0 || p == 0)
                            frame[((PerfPart)p).ToString()] = Ms(_timings[slot, p]);
                    samples.Add(new JObject {
                        ["frame"] = entry.Frame, ["event"] = entry.Event, ["segment"] = entry.Segment,
                        ["accepted"] = entry.Channels, ["frameVoiceEvents"] = entry.FrameEvents,
                        ["gapMs"] = entry.Gap < 0 ? JValue.CreateNull() : new JValue(Ms(entry.Gap)),
                        ["callbackMs"] = Ms(entry.Voice), ["frameMs"] = frame
                    });
                }
                return samples;
            }

            internal JObject Export()
            {
                return new JObject {
                    ["basis"] = "Accepted outer voice starts within a segment. First gap null. Frame timers overlap and include other events. Acceptance does not guarantee a drawn pixel.",
                    ["after10s"] = _afterTen, ["peakCallbackAfter10sMs"] = Ms(_peakAfterTen),
                    ["after5s"] = _restarts,
                    ["restarts"] = Samples(Recent, Restarts, _restarts, _pendingRestarts),
                    ["omitted"] = Math.Max(0, _count - Recent), ["pending"] = _pending,
                    ["recent"] = Samples(0, Recent, _count, _pending)
                };
            }
        }

        internal sealed class ResourceHistory
        {
            private struct Point
            {
                internal int Frame, Rows, Danmaku, Bubbles, ActiveLines, Queued, Speakers, Collections;
                internal long Heap, At;
            }
            private readonly Point[] _points = new Point[128];
            private int _count;
            private long _next, _start;

            internal bool Due(long now) => now >= _next;

            internal void Record(int frame, long now, int rows, int danmaku, int bubbles,
                int activeLines, int queued, int speakers)
            {
                _next = now + 30L * Stopwatch.Frequency;
                if (_count == 0) _start = now;
                _points[_count++ % _points.Length] = new Point {
                    Frame = frame, At = now - _start, Rows = rows, Danmaku = danmaku, Bubbles = bubbles,
                    ActiveLines = activeLines, Queued = queued, Speakers = speakers,
                    Heap = GC.GetTotalMemory(false), Collections = GC.CollectionCount(0)
                };
            }

            internal JArray Export()
            {
                var samples = new JArray();
                for (int i = Math.Max(0, _count - _points.Length); i < _count; i++)
                {
                    var point = _points[i % _points.Length];
                    samples.Add(new JObject {
                        ["frame"] = point.Frame, ["elapsedMs"] = Ms(point.At),
                        ["rowPool"] = point.Rows, ["danmakuPool"] = point.Danmaku, ["bubblePool"] = point.Bubbles,
                        ["activeLines"] = point.ActiveLines, ["queued"] = point.Queued, ["speakers"] = point.Speakers,
                        ["managedHeapBytes"] = point.Heap, ["gen0Collections"] = point.Collections
                    });
                }
                return samples;
            }
        }

        internal sealed class Session
        {
            internal readonly bool TestAtStart = DebugDialogueEffects.Enabled;
            internal bool TestEnabled = DebugDialogueEffects.Enabled;
            internal int TestChanges;
            internal readonly int[,] TestCounts = new int[3, SubtitleEffectPlan.LayerCount + 1];

            internal JObject ExportTest()
            {
                var result = new JObject {
                    ["enabledAtStart"] = TestAtStart, ["enabledAtEnd"] = TestEnabled, ["changes"] = TestChanges
                };
                string[] channels = { "subtitle", "danmaku", "bubble" };
                for (int c = 0; c < channels.Length; c++)
                {
                    var counts = new JObject();
                    for (int i = 1; i <= SubtitleEffectPlan.LayerCount; i++)
                        if (TestCounts[c, i] > 0) counts[((Api.DialogueEffectKind)i).ToString()] = TestCounts[c, i];
                    result[channels[c]] = counts;
                }
                return result;
            }

            internal readonly int ThreadId = Thread.CurrentThread.ManagedThreadId;
            internal readonly Func<long> ReadBytes;
            internal readonly long[] Current = new long[Parts];
            internal readonly long[,] Samples = new long[Parts, Window];
            internal readonly long[] Voice = new long[Window];
            internal readonly long[] AcceptedVoice = new long[Window];
            internal readonly int PreloadedAtStart = MenuGlyphsAdded;
            internal int PreloadedDuringCapture;
            internal bool Accepted;
            internal int AcceptedChannels;
            internal bool CrossedBoundary;
            internal readonly PlaybackHistory Playback = new PlaybackHistory();
            internal readonly ResourceHistory Resources = new ResourceHistory();
            internal readonly long[] Scratch = new long[Window];
            internal readonly Peaks SlowSubtitle = new Peaks(PerfPart.Total);
            internal readonly Peaks SlowUpdates = new Peaks(PerfPart.UpdateInterval);
            internal int LastEvents, LastMisses;
            private long _lastUpdate;
            internal long Bytes, PendingBytes;
            internal int Frames, Events, Hits, Misses, Mask;
            internal int RowsCreated, BubblesCreated, RowReuses, BubbleReuses, MeasureHits, MeasureMisses, Bypassed;
            internal readonly int[] Calls = new int[Parts];
            private const int SegmentLimit = 32;
            private readonly Segment[] _segments = new Segment[SegmentLimit];
            private int _segmentCount, _omitted;

            // A single reusable working slot per segment, retained only for the first witnesses.
            // One early exit, three classified rejections and six independent firsts at most.
            private const int VoiceLimit = 10, ProbeLimit = 128;
            private VoiceSample _frameSamples;
            private readonly VoiceSample[] _callbacks = new VoiceSample[SegmentLimit * VoiceLimit];
            internal VoiceSample PendingVoice;

            internal VoiceSample BeginVoice(bool direct, long start)
            {
                if (_omitted != 0 || PendingVoice != null) return null;
                int index = _segmentCount - 1;
                ref var segment = ref _segments[index];
                if (segment.Probed >= ProbeLimit || segment.Kept == VoiceLimit)
                {
                    segment.Unsampled++;
                    return null;
                }
                segment.Probed++;
                var sample = _callbacks[index * VoiceLimit + segment.Kept];
                // No extra timer reads once both paths have comparators or after 16 EmitPhrase calls.
                sample.Detail = segment.Emits < 16 &&
                    (segment.Hearings < 3 || (segment.Observed & 28) != 28) ? sample : null;
                sample.Begin(index, Frames + 1, Events + 1, direct, start);
                PendingVoice = sample;
                return sample;
            }

            internal void FinishVoice(long end)
            {
                var sample = PendingVoice;
                if (sample == null) return;
                PendingVoice = null;
                ref var segment = ref _segments[sample.SegmentIndex];
                if (_omitted != 0 || sample.SegmentIndex != _segmentCount - 1 || sample.Frame != Frames + 1)
                {
                    segment.Discarded++;
                    return;
                }
                sample.End = end;
                if (sample.Observed(VoicePoint.EmitEntry)) sample.EmitSequence = ++segment.Emits;
                if (sample.Observed(VoicePoint.Hearing)) sample.HearingSequence = ++segment.Hearings;
                int flags = 0;
                if (sample.EnabledMask < 0) flags |= 1;
                if (sample.Pending > 0) flags |= 2;
                if (sample.AcceptedMask != 0) flags |= 4;
                if (sample.AcceptedMask == 7) flags |= 64;
                if (sample.HasDistance && sample.EnabledMask > 0)
                    flags |= sample.InRangeMask == 0 ? 8 : 16;
                if (sample.Pending > 0 && sample.AcceptedMask == 0) flags |= 32;
                bool keep = (flags & ~segment.Observed) != 0;
                segment.Observed |= flags;
                if (sample.EnabledMask >= 0 && sample.AcceptedMask == 0 && segment.Rejections < 3)
                {
                    segment.Rejections++;
                    keep = true;
                }
                if (keep)
                {
                    segment.Kept++;
                    sample.NextInFrame = _frameSamples;
                    _frameSamples = sample;
                }
                else segment.Discarded++;
            }

            // At most three distinct attempts per segment. Reserve all slots at capture start.
            private readonly DispatchSample[] _dispatch = new DispatchSample[SegmentLimit * 3];
            internal bool NeedsDispatch => _omitted == 0 && _segments[_segmentCount - 1].SeenChannels != 7;

            internal DispatchSample FirstAttempt(bool subtitle, bool danmaku, bool bubble)
            {
                int index = _segmentCount - 1;
                ref var segment = ref _segments[index];
                int pending = (subtitle ? 1 : 0) | (danmaku ? 2 : 0) | (bubble ? 4 : 0);
                if (_omitted != 0 || (pending & ~segment.SeenChannels) == 0) return null;
                segment.SeenChannels |= pending;
                var sample = _dispatch[index * 3 + segment.SampleCount++];
                sample.Frame = Frames + 1;
                sample.Ordinal = Calls[(int)PerfPart.VoiceDispatch] + 1;
                sample.Subtitle = subtitle;
                sample.Danmaku = danmaku;
                sample.Bubble = bubble;
                return sample;
            }

            internal void BeginSegment(Boundary kind)
            {
                Playback.Boundary();
                if ((Mask & (1 << (int)PerfPart.Voice)) != 0) CrossedBoundary = true;
                if (_segmentCount == _segments.Length)
                {
                    _omitted++;
                    return;
                }
                _segments[_segmentCount++] = new Segment { Kind = kind, AfterFrame = Frames };
            }

            internal void Observe(PerfPart part)
            {
                // Once full, never attribute subsequent views to the last retained segment.
                if (_omitted != 0) return;
                ref var segment = ref _segments[_segmentCount - 1];
                switch (part)
                {
                    case PerfPart.Voice:
                        if (segment.Voice == 0) segment.Voice = Frames + 1;
                        break;
                    case PerfPart.Hearing:
                        if (segment.Hearing == 0) segment.Hearing = Frames + 1;
                        break;
                    case PerfPart.ListenerStatus:
                        if (segment.ListenerStatus == 0) segment.ListenerStatus = Frames + 1;
                        break;
                    case PerfPart.BubbleUpdate:
                        if (segment.BubbleUpdate == 0) segment.BubbleUpdate = Frames + 1;
                        break;
                }
            }

            internal JObject ExportLifecycle()
            {
                var segments = new JArray();
                for (int i = 0; i < _segmentCount; i++)
                {
                    var segment = _segments[i].Export(Frames);
                    var samples = new JArray();
                    for (int j = 0; j < _segments[i].SampleCount; j++)
                    {
                        var sample = _dispatch[i * 3 + j];
                        if (sample.Complete && sample.Frame <= Frames) samples.Add(sample.Export());
                    }
                    segment["firstDispatchesMs"] = samples;
                    var callbacks = new JArray();
                    for (int j = 0; j < _segments[i].Kept; j++)
                    {
                        var sample = _callbacks[i * VoiceLimit + j];
                        if (sample.Frame <= Frames) callbacks.Add(sample.Export());
                    }
                    segment["voiceSamplesMs"] = callbacks;
                    segment["voiceDiscarded"] = _segments[i].Discarded;
                    segment["voiceNotSampled"] = _segments[i].Unsampled;
                    segments.Add(segment);
                }
                return new JObject { ["segments"] = segments, ["omittedSegments"] = _omitted };
            }

            internal Session(Boundary start = Boundary.CaptureStarted)
            {
                for (int i = 0; i < _dispatch.Length; i++) _dispatch[i] = new DispatchSample();
                for (int i = 0; i < _callbacks.Length; i++) _callbacks[i] = new VoiceSample();
                BeginSegment(start);
                try
                {
                    var method = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
                    if (method == null) return;
                    var read = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), method);
                    // Some runtimes return a constant zero, even for a known allocation.
                    long before = read();
                    var probe = new byte[256];
                    if (before >= 0 && read() - before >= probe.Length) ReadBytes = read;
                    GC.KeepAlive(probe);
                }
                catch (Exception) { /* Some runtimes expose an unimplemented method. */ }
            }

            internal void Flush(bool final = false)
            {
                if (Mask != 0) return;
                // Start/stop can fall in the middle of a frame. Do not classify
                // the partial interval as a whole-game stall.
                long now = Stopwatch.GetTimestamp();
                if (_lastUpdate != 0 && !final) Current[(int)PerfPart.UpdateInterval] = now - _lastUpdate;
                _lastUpdate = now;
                int slot = Frames % Window;
                for (int i = 0; i < Parts; i++) Samples[i, slot] = Current[i];
                Frames++;
                Bytes += PendingBytes;
                SlowSubtitle.Record(this);
                SlowUpdates.Record(this);
                Playback.Flush(this);
                // Keep the measured frame total even when eight more expensive frames
                // displace the first voice from the peak lists. Include late UI updates.
                while (_frameSamples != null)
                {
                    var sample = _frameSamples;
                    _frameSamples = sample.NextInFrame;
                    sample.NextInFrame = null;
                    sample.FrameTotal = Current[(int)PerfPart.Total];
                    sample.FrameEvents = Events - LastEvents;
                }
                LastEvents = Events;
                LastMisses = Misses;
                PendingBytes = 0;
                Array.Clear(Current, 0, Parts);
            }
        }

        internal static void Start() => _active = _session = new Session();
        internal static void Stop()
        {
            if (_active != null && _active.Current[0] != 0) _active.Flush(final: true);
            _active = null;
        }
        internal static void Reset()
        {
            if (Enabled) _active = _session = new Session(Boundary.CaptureReset);
            else _session = null;
        }
        internal static void Tick() => _active?.Flush();
        internal static void Cache(bool hit)
        {
            var s = _active;
            if (s == null || s.ThreadId != Thread.CurrentThread.ManagedThreadId) return;
            if (hit) s.Hits++;
            else s.Misses++;
        }

        internal static void Pool(bool bubble, bool reused)
        {
            var s = _active;
            if (s == null) return;
            if (bubble) { if (reused) s.BubbleReuses++; else s.BubblesCreated++; }
            else { if (reused) s.RowReuses++; else s.RowsCreated++; }
        }

        internal static void Measurement(bool hit)
        {
            if (_active == null) return;
            if (hit) _active.MeasureHits++;
            else _active.MeasureMisses++;
        }

        internal static void TestModeChanged(bool enabled)
        {
            var s = _active;
            if (s == null || s.ThreadId != Thread.CurrentThread.ManagedThreadId || s.TestEnabled == enabled) return;
            s.TestEnabled = enabled;
            s.TestChanges++;
        }

        internal static void TestAccepted(int channel, Api.DialogueEffectKind kind)
        {
            var s = _active;
            if (s != null && s.ThreadId == Thread.CurrentThread.ManagedThreadId)
                s.TestCounts[channel, (int)kind]++;
        }

        internal static ResourceHistory PendingResources(long now)
        {
            var s = _active;
            return s != null && s.ThreadId == Thread.CurrentThread.ManagedThreadId && s.Resources.Due(now)
                ? s.Resources : null;
        }

        internal static void AcceptVoice(int channels = 0)
        {
            var s = _active;
            if (s != null && s.ThreadId == Thread.CurrentThread.ManagedThreadId &&
                (s.Mask & (1 << (int)PerfPart.Voice)) != 0)
            {
                s.Accepted = true;
                s.AcceptedChannels |= channels;
            }
        }

        internal static void BypassVoice()
        {
            if (_active != null && _active.ThreadId == Thread.CurrentThread.ManagedThreadId) _active.Bypassed++;
        }

        internal static Scope Measure(PerfPart part)
        {
            var s = _active;
            if (s == null || s.ThreadId != Thread.CurrentThread.ManagedThreadId) return default;
            if ((s.Mask & (1 << (int)part)) != 0)
            {
                if (part == PerfPart.Voice && s.PendingVoice != null) s.PendingVoice.Reentered = true;
                return default;
            }
            s.Observe(part);
            return new Scope(s, (int)part);
        }

        internal readonly struct Scope : IDisposable
        {
            private readonly Session _owner;
            private readonly int _part;
            private readonly long _start, _bytes;
            internal Scope(Session owner, int part)
            {
                _owner = owner;
                _part = part;
                _bytes = owner.Mask == 0 && owner.ReadBytes != null ? owner.ReadBytes() : 0;
                owner.Mask |= 1 << part;
                _start = Stopwatch.GetTimestamp();
            }

            internal VoiceSample TraceVoice(bool direct) =>
                _owner != null && _part == (int)PerfPart.Voice ? _owner.BeginVoice(direct, _start) : null;

            internal bool NeedsDispatch => _owner != null && _part == (int)PerfPart.VoiceDispatch && _owner.NeedsDispatch;
            internal DispatchSample FirstAttempt(bool subtitle, bool danmaku, bool bubble) =>
                NeedsDispatch ? _owner.FirstAttempt(subtitle, danmaku, bubble) : null;

            public void Dispose()
            {
                var s = _owner;
                if (s == null) return;
                long ticks = Stopwatch.GetTimestamp() - _start;
                s.Calls[_part]++;
                s.Current[_part] += ticks;
                s.Mask &= ~(1 << _part);
                if (s.Mask == 0)
                {
                    s.Current[0] += ticks;
                    if (s.ReadBytes != null) s.PendingBytes += Math.Max(0, s.ReadBytes() - _bytes);
                }
                if (_part != (int)PerfPart.Voice) return;
                bool crossed = s.CrossedBoundary;
                s.CrossedBoundary = false;
                if (s.PendingVoice != null) s.FinishVoice(_start + ticks);
                s.Voice[s.Events++ % Window] = ticks;
                if (s.Accepted)
                {
                    // A voice that outlives its view still counts in aggregate
                    // timings but must not start the next view's idle clock.
                    if (!crossed) s.Playback.Accept(s.Frames + 1, s.Events, s.AcceptedChannels, _start, ticks);
                    s.AcceptedChannels = 0;
                    s.Accepted = false;
                    int accepted = (int)PerfPart.AcceptedVoice;
                    s.AcceptedVoice[s.Calls[accepted]++ % Window] = ticks;
                    s.Current[accepted] += ticks;
                }
            }
        }

        internal static (int Count, double Mean, double P95, double Peak) Stats(PerfPart part)
        {
            var s = _session;
            if (s == null) return default;
            var events = part == PerfPart.Voice ? s.Voice : part == PerfPart.AcceptedVoice ? s.AcceptedVoice : null;
            int available = Math.Min(Window, events != null ? s.Calls[(int)part] : s.Frames);
            int n = 0;
            long sum = 0;
            for (int i = 0; i < available; i++)
            {
                long value = events != null ? events[i] : s.Samples[(int)part, i];
                if (part == PerfPart.UpdateInterval && value == 0) continue;
                s.Scratch[n++] = value;
                sum += value;
            }
            if (n == 0) return default;
            Array.Sort(s.Scratch, 0, n);
            return (n, Ms(sum) / n, Ms(s.Scratch[(95 * n - 1) / 100]), Ms(s.Scratch[n - 1]));
        }

        internal static JObject Report(string version, string target)
        {
            var s = _session;
            if (s == null) throw new InvalidOperationException();
            var stats = new JObject();
            for (int i = 0; i < Parts; i++)
            {
                var part = (PerfPart)i;
                var row = Stats(part);
                stats[part.ToString()] = new JObject {
                    ["unit"] = part == PerfPart.Voice || part == PerfPart.AcceptedVoice ? "ms/event" : "ms/frame",
                    ["n"] = row.Count, ["mean"] = row.Mean, ["p95"] = row.P95, ["max"] = row.Peak };
            }
            var calls = new JObject();
            for (int p = 1; p < Parts; p++)
                if (p != (int)PerfPart.UpdateInterval) calls[((PerfPart)p).ToString()] = s.Calls[p];
            return new JObject {
                ["randomEffectTest"] = s.ExportTest(),
                ["playback"] = s.Playback.Export(),
                ["resources"] = s.Resources.Export(),
                ["calls"] = calls,
                ["pool"] = new JObject { ["rowsCreated"] = s.RowsCreated, ["rowsReused"] = s.RowReuses,
                    ["bubblesCreated"] = s.BubblesCreated, ["bubblesReused"] = s.BubbleReuses },
                ["measureHits"] = s.MeasureHits, ["measureMisses"] = s.MeasureMisses,
                ["bypassedVoiceEvents"] = s.Bypassed,
                ["menuGlyphsAddedAtStart"] = s.PreloadedAtStart,
                ["menuGlyphsAddedDuringCapture"] = s.PreloadedDuringCapture,
                ["schema"] = 5, ["plugin"] = version, ["target"] = target, ["utc"] = DateTime.UtcNow,
                ["scope"] = "Total counts timed main-thread scopes. UpdateInterval is the whole interval between plugin Updates, not subtitle cost. Nested categories overlap. Excludes GPU and deferred Unity layout/rendering outside hooks.",
                ["frames"] = Frames, ["voiceEvents"] = Events, ["tableHits"] = Hits, ["tableMisses"] = Misses,
                ["allocatedBytes"] = AllocAvailable ? new JValue(s.Bytes) : JValue.CreateNull(),
                ["buildMvid"] = typeof(SubtitlePerformance).Module.ModuleVersionId.ToString("D"),
                ["dispatchScope"] = "firstDispatchesMs records one outer VoiceDispatch per new channel attempt in each segment. Parts partition span; null means skipped. Attempts can fail. Other timers overlap. Excludes deferred work.",
                ["voiceSampleScope"] = "Play/PlayDirect only. Per segment inspect up to 128 outer events, retain up to 10 including the first pre-range exit, first three post-range nonacceptances, first pending, accepted, all-three accepted, failed pending and first known all-out / any-in range. frameTotal includes all measured work in the frame, across frameVoiceEvents outer voice callbacks and UI updates. Mask 1 subtitle, 2 danmaku, 4 bubble. Pending is pre-dispatch eligibility. Accepted means channel returned true, not drawn. Range precedes role filters. ProbeSetup includes tracing overhead. EmitEntry includes argument evaluation and entry. Parts end at each named checkpoint; null means not reached; Tail ends at Voice disposal. Parts sum to span. Other timers overlap. Nested voice time included; outcomes refer to the outer callback. Discarded includes repeats and boundary crossings.",
                ["voiceDetailScope"] = "emitEntryMs and hearingMs partition parts.EmitEntry and parts.Hearing respectively. Skipped or unmeasured = null. PlayDirect has already evaluated arguments. Numbering starts at 1 per captured segment, including unretained callbacks. Detail ends after 16 emits or three hearing observations plus accepted and range comparators. Ranges are channel eligibility before filtering, not physical proximity. Entry times can include compilation, setup and instrumentation.",
                ["lifecycle"] = s.ExportLifecycle(),
                ["rolling"] = stats, ["slowestFramesMs"] = s.SlowSubtitle.Export(),
                ["longestUpdateIntervalsMs"] = s.SlowUpdates.Export() };
        }
    }
}
