using System;
using System.Diagnostics;
using System.Threading;

namespace LightFlowSync.Core
{
    public interface ISyncClock
    {
        double Now { get; }
        void WaitUntil(double deadline, CancellationToken token, WaitHandle wake = null);
    }

    public sealed class MonotonicClock : ISyncClock
    {
        public static readonly MonotonicClock Instance = new MonotonicClock();
        // One pair of handles per thread, refilled for each wait instead of a new array.
        [ThreadStatic] private static WaitHandle[] _pair;
        public double Now { get { return (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency; } }
        public void WaitUntil(double deadline, CancellationToken token, WaitHandle wake = null)
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                double remaining = deadline - Now;
                if (remaining <= 0) return;
                int ms = (int)Math.Min(int.MaxValue, Math.Ceiling(remaining * 1000));
                if (wake != null)
                {
                    WaitHandle[] pair = _pair ?? (_pair = new WaitHandle[2]);
                    pair[0] = token.WaitHandle; pair[1] = wake;
                    int signal;
                    try { signal = WaitHandle.WaitAny(pair, ms); }
                    finally { pair[0] = pair[1] = null; }
                    token.ThrowIfCancellationRequested();
                    if (signal == 1) return;
                }
                else if (token.WaitHandle.WaitOne(ms)) token.ThrowIfCancellationRequested();
            }
        }
    }

    public sealed class EdgeFrame
    {
        public int HCount { get; }
        public int VCount { get; }
        public double CapturedAt { get; }
        // In production CapturedAt is the capture-call start, not the source
        // presentation time. Preserve return/publication separately for latency.
        public double CaptureReturnedAt { get; }
        public double PublishedAt { get; }
        public long Sequence { get; }
        /// <summary>The zones as RGB triples, one after another: zone i is at i * 3.</summary>
        internal byte[] Rgb { get; }
        /// <summary>The zones before the sampler's response, in the same layout, or null.</summary>
        internal byte[] RawRgb { get; }
        internal int ZoneCount { get { return Rgb.Length / 3; } }
        internal ColourPalette[] Palettes { get; }
        /// <summary>
        /// False when no light may draw on the bottom zones. The colour sampler
        /// then did not measure them and they hold no picture; screen capture
        /// measured them, but the room has no light along the bottom edge.
        /// </summary>
        public bool HasBottom { get; }
        internal EdgeFrame(int h, int v, byte[] rgb, double at, long sequence, ColourPalette[] palettes = null, byte[] rawRgb = null,
                           double? captureReturnedAt = null, double? publishedAt = null, bool hasBottom = true)
        { HCount = h; VCount = v; Rgb = rgb; CapturedAt = at; Sequence = sequence; Palettes = palettes; RawRgb = rawRgb;
          CaptureReturnedAt = captureReturnedAt ?? at; PublishedAt = publishedAt ?? CaptureReturnedAt; HasBottom = hasBottom; }
        public byte[][] CopyZones()
        {
            var copy = new byte[ZoneCount][];
            for (int i = 0; i < copy.Length; i++) copy[i] = new[] { Rgb[i * 3], Rgb[i * 3 + 1], Rgb[i * 3 + 2] };
            return copy;
        }
    }

    /// <summary>Port of edges.repair_unwritten, including lower-index tie breaking.</summary>
    public static class FrameRepair
    {
        public static bool IsUnwritten(byte[] rgb)
        { return rgb[0] == 0 && rgb[2] == 0 && rgb[1] >= 126 && rgb[1] <= 142; }

        private static bool IsUnwritten(byte[] rgb, int at)
        { return rgb[at] == 0 && rgb[at + 2] == 0 && rgb[at + 1] >= 126 && rgb[at + 1] <= 142; }

        public static byte[][] Repair(byte[][] zones, out int repairedCount)
        {
            var bad = new bool[zones.Length];
            repairedCount = 0;
            for (int i = 0; i < zones.Length; i++)
                if (bad[i] = IsUnwritten(zones[i])) repairedCount++;
            int[] sources = Sources(bad, repairedCount);
            if (sources == null) return repairedCount == 0 ? zones : null;
            var result = new byte[zones.Length][];
            for (int i = 0; i < zones.Length; i++) result[i] = zones[sources[i]];
            return result;
        }

        /// <summary>
        /// The same repair on RGB triples laid out one after another. Null when no
        /// zone needs it (repairedCount 0) or none can be repaired (every zone
        /// unwritten); otherwise the zone each zone takes its colour from.
        /// </summary>
        internal static int[] Sources(byte[] rgb, out int repairedCount)
        {
            int count = rgb.Length / 3;
            repairedCount = 0;
            for (int i = 0; i < count; i++) if (IsUnwritten(rgb, i * 3)) repairedCount++;
            if (repairedCount == 0) return null;
            var bad = new bool[count];
            for (int i = 0; i < count; i++) bad[i] = IsUnwritten(rgb, i * 3);
            return Sources(bad, repairedCount);
        }

        private static int[] Sources(bool[] bad, int badCount)
        {
            if (badCount == 0 || badCount == bad.Length) return null;
            var sources = new int[bad.Length];
            for (int i = 0; i < bad.Length; i++)
            {
                sources[i] = i;
                if (!bad[i]) continue;
                int nearest = -1, distance = int.MaxValue;
                for (int g = 0; g < bad.Length; g++)
                {
                    if (bad[g]) continue;
                    int gap = Math.Abs(g - i);
                    gap = Math.Min(gap, bad.Length - gap);
                    if (gap < distance) { nearest = g; distance = gap; }
                }
                sources[i] = nearest;
            }
            return sources;
        }

        /// <summary>A copy of the triples with each zone taken from its source zone.</summary>
        internal static byte[] Apply(byte[] rgb, int[] sources)
        {
            var result = new byte[rgb.Length];
            for (int i = 0; i < sources.Length; i++)
                Buffer.BlockCopy(rgb, sources[i] * 3, result, i * 3, 3);
            return result;
        }
    }

    /// <summary>
    /// Capture and sender share exactly one immutable frame. Publish copies the
    /// sampler's reusable RGB buffer; nothing is queued and no UDP is involved.
    /// All-corrupt frames leave the previous timestamp intact so idle handling
    /// still releases a capture path that produces nothing usable.
    /// </summary>
    public sealed class FrameMailbox : IDisposable
    {
        private readonly object _gate = new object();
        private readonly AutoResetEvent _changed = new AutoResetEvent(false);
        private EdgeFrame _latest;
        private long _sequence, _repaired, _dropped;
        public WaitHandle Changed { get { return _changed; } }
        // 64-bit counters are read under the lock: a 32-bit TV could see half a write.
        public long RepairedZones { get { lock (_gate) return _repaired; } }
        public long DroppedFrames { get { lock (_gate) return _dropped; } }

        public bool Publish(int h, int v, byte[] rgb, double capturedAt, bool repair = true, ColourPalette[] palettes = null, byte[] rawRgb = null,
                            double? captureReturnedAt = null, double? publishedAt = null, bool hasBottom = true)
        {
            double returned = captureReturnedAt ?? capturedAt, published = publishedAt ?? returned;
            if (!SyncConfiguration.Finite(capturedAt) || !SyncConfiguration.Finite(returned) || !SyncConfiguration.Finite(published)
                || returned < capturedAt || published < returned)
                throw new ArgumentException("Invalid capture timestamps.");
            if (h < 0 || v < 0 || h + v == 0 || rgb == null || rgb.Length != (h + v) * 6)
                throw new ArgumentException("Invalid capture frame geometry or RGB length.");
            int count = (h + v) * 2;
            if (rawRgb != null && rawRgb.Length != rgb.Length) throw new ArgumentException("Invalid raw capture RGB length.");
            if (palettes != null && (palettes.Length != count || Array.Exists(palettes, p => p == null)))
                throw new ArgumentException("Invalid capture palette geometry.");
            int repaired = 0;
            int[] sources = repair ? FrameRepair.Sources(rgb, out repaired) : null;
            bool dropped = repaired == count;
            byte[] zones = null, rawZones = null;
            if (!dropped)
            {
                // One copy of the sampler's reusable buffer per frame. A repaired
                // zone takes its colour, raw colour and palette from the same zone.
                zones = sources == null ? (byte[])rgb.Clone() : FrameRepair.Apply(rgb, sources);
                if (rawRgb != null) rawZones = sources == null ? (byte[])rawRgb.Clone() : FrameRepair.Apply(rawRgb, sources);
                if (palettes != null)
                {
                    var copy = new ColourPalette[count]; // individual palettes are immutable
                    for (int i = 0; i < count; i++) copy[i] = palettes[sources == null ? i : sources[i]];
                    palettes = copy;
                }
            }
            lock (_gate)
            {
                _repaired += repaired;
                if (dropped) { _dropped++; return false; }

                _latest = new EdgeFrame(h, v, zones, capturedAt, ++_sequence, palettes, rawZones, returned, published, hasBottom);
                _changed.Set();
            }
            return true;
        }

        public EdgeFrame Latest { get { lock (_gate) return _latest; } }
        internal void Acknowledge(long sequence)
        {
            lock (_gate)
                if (_latest != null && _latest.Sequence == sequence) _changed.Reset();
        }
        public void Wake() { _changed.Set(); }
        public void Dispose() { _changed.Dispose(); }
    }
}
