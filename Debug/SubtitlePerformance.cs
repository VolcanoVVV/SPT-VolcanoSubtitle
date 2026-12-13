using System;
using System.Diagnostics;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace Subtitle.Utils
{
    internal enum PerfPart { Total, Voice, Stack, Danmaku, Bubble, Effects, Observer, ReadTable, UpdateInterval, Speaker, RowAcquire, BubbleAcquire, TextStyle, Layout, MeasureText, Warmup, PrepareGlyphs, GlyphBatch, Hearing, ResolveText, EffectPlan, VoiceHistory, MenuGlyphs, AcceptedVoice, MenuDialogue, Count }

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

        internal sealed class Session
        {
            internal readonly int ThreadId = Thread.CurrentThread.ManagedThreadId;
            internal readonly Func<long> ReadBytes;
            internal readonly long[] Current = new long[Parts];
            internal readonly long[,] Samples = new long[Parts, Window];
            internal readonly long[] Voice = new long[Window];
            internal readonly long[] AcceptedVoice = new long[Window];
            internal readonly int PreloadedAtStart = MenuGlyphsAdded;
            internal int PreloadedDuringCapture;
            internal bool Accepted;
            internal readonly long[] Scratch = new long[Window];
            internal readonly Peaks SlowSubtitle = new Peaks(PerfPart.Total);
            internal readonly Peaks SlowUpdates = new Peaks(PerfPart.UpdateInterval);
            internal int LastEvents, LastMisses;
            private long _lastUpdate;
            internal long Bytes, PendingBytes;
            internal int Frames, Events, Hits, Misses, Mask;
            internal int RowsCreated, BubblesCreated, RowReuses, BubbleReuses, MeasureHits, MeasureMisses, Bypassed;
            internal readonly int[] Calls = new int[Parts];
            internal Session()
            {
                try
                {
                    var method = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
                    if (method == null) return;
                    var read = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), method);
                    // Some Unity Mono builds return a constant zero, even for a known allocation.
                    long before = read();
                    var probe = new byte[256];
                    if (before >= 0 && read() - before >= probe.Length) ReadBytes = read;
                    GC.KeepAlive(probe);
                }
                catch (Exception) { /* Some Mono builds expose an unimplemented method. */ }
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
            if (Enabled) Start();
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

        internal static void AcceptVoice()
        {
            var s = _active;
            if (s != null && s.ThreadId == Thread.CurrentThread.ManagedThreadId &&
                (s.Mask & (1 << (int)PerfPart.Voice)) != 0)
                s.Accepted = true;
        }

        internal static void BypassVoice()
        {
            if (_active != null && _active.ThreadId == Thread.CurrentThread.ManagedThreadId) _active.Bypassed++;
        }

        internal static Scope Measure(PerfPart part)
        {
            var s = _active;
            if (s == null || s.ThreadId != Thread.CurrentThread.ManagedThreadId || (s.Mask & (1 << (int)part)) != 0)
                return default;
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
                s.Voice[s.Events++ % Window] = ticks;
                if (s.Accepted)
                {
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
                ["calls"] = calls,
                ["pool"] = new JObject { ["rowsCreated"] = s.RowsCreated, ["rowsReused"] = s.RowReuses,
                    ["bubblesCreated"] = s.BubblesCreated, ["bubblesReused"] = s.BubbleReuses },
                ["measureHits"] = s.MeasureHits, ["measureMisses"] = s.MeasureMisses,
                ["bypassedVoiceEvents"] = s.Bypassed,
                ["menuGlyphsAddedAtStart"] = s.PreloadedAtStart,
                ["menuGlyphsAddedDuringCapture"] = s.PreloadedDuringCapture,
                ["schema"] = 4, ["plugin"] = version, ["target"] = target, ["utc"] = DateTime.UtcNow,
                ["scope"] = "Total counts timed main-thread scopes. UpdateInterval is the whole interval between plugin Updates, not subtitle cost. Nested categories overlap. Excludes GPU and deferred Unity layout/rendering outside hooks.",
                ["frames"] = Frames, ["voiceEvents"] = Events, ["tableHits"] = Hits, ["tableMisses"] = Misses,
                ["allocatedBytes"] = AllocAvailable ? new JValue(s.Bytes) : JValue.CreateNull(),
                ["rolling"] = stats, ["slowestFramesMs"] = s.SlowSubtitle.Export(),
                ["longestUpdateIntervalsMs"] = s.SlowUpdates.Export() };
        }
    }
}
