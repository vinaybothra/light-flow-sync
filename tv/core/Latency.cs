using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LightFlowSync.Core
{
    /// <summary>
    /// Capture-to-light timings over the last few seconds, for Diagnostics: how
    /// long a capture took, how long its colours waited before they were sent,
    /// and frames that were replaced by a newer one before they could be sent.
    /// All times are on the monotonic clock. "Sent" is the packet leaving for
    /// the bridge; the light's own fade after that is not included.
    /// </summary>
    public sealed class LatencyMeter
    {
        public const double WindowSeconds = 10;
        private const int MaxSamples = 512;

        private struct Sample { public double At, CaptureMs, WaitMs; }
        private readonly object _gate = new object();
        private readonly Queue<Sample> _fresh = new Queue<Sample>();
        private readonly Queue<double> _sends = new Queue<double>();
        private readonly Queue<KeyValuePair<double, long>> _skips = new Queue<KeyValuePair<double, long>>();
        private long _skippedTotal, _freshTotal;

        public void Reset()
        {
            lock (_gate) { _fresh.Clear(); _sends.Clear(); _skips.Clear(); _skippedTotal = _freshTotal = 0; }
        }

        /// <summary>
        /// One packet sent at <paramref name="sentAt"/>. <paramref name="frame"/>
        /// is the picture it came from when that picture is sent for the first
        /// time, else null; <paramref name="skipped"/> counts newer captures that
        /// never reached a packet since the previous one.
        /// </summary>
        public void Sent(double sentAt, EdgeFrame frame, long skipped)
        {
            lock (_gate)
            {
                _sends.Enqueue(sentAt);
                if (frame != null)
                {
                    _freshTotal++;
                    _fresh.Enqueue(new Sample
                    {
                        At = sentAt,
                        CaptureMs = Math.Max(0, frame.CaptureReturnedAt - frame.CapturedAt) * 1000,
                        WaitMs = Math.Max(0, sentAt - frame.CaptureReturnedAt) * 1000,
                    });
                }
                if (skipped > 0) { _skippedTotal += skipped; _skips.Enqueue(new KeyValuePair<double, long>(sentAt, skipped)); }
                Trim(sentAt);
            }
        }

        private void Trim(double now)
        {
            while (_fresh.Count > 0 && (now - _fresh.Peek().At > WindowSeconds || _fresh.Count > MaxSamples)) _fresh.Dequeue();
            while (_sends.Count > 0 && (now - _sends.Peek() > WindowSeconds || _sends.Count > MaxSamples)) _sends.Dequeue();
            while (_skips.Count > 0 && now - _skips.Peek().Key > WindowSeconds) _skips.Dequeue();
        }

        /// <summary>
        /// {"total_ms","total_p95_ms","total_max_ms","capture_ms","wait_ms","frames_hz","sent_hz","skipped","skipped_pct","skipped_total"},
        /// or empty when nothing has been sent in the window.
        /// </summary>
        public string Json(double now)
        {
            lock (_gate)
            {
                Trim(now);
                if (_fresh.Count == 0) return "";
                double[] totals = _fresh.Select(s => s.CaptureMs + s.WaitMs).OrderBy(t => t).ToArray();
                double span = Math.Max(1, Math.Min(WindowSeconds, now - Math.Min(_fresh.Peek().At, _sends.Count > 0 ? _sends.Peek() : now)));
                long skipped = _skips.Sum(s => s.Value);
                double captured = _fresh.Count + skipped;
                Func<double, string> f = v => v.ToString("F0", CultureInfo.InvariantCulture);
                Func<double, string> f1 = v => v.ToString("F1", CultureInfo.InvariantCulture);
                return "{\"total_ms\":" + f(totals.Average())
                    + ",\"total_p95_ms\":" + f(totals[Math.Min(totals.Length - 1, (int)Math.Ceiling(totals.Length * .95) - 1)])
                    + ",\"total_max_ms\":" + f(totals[totals.Length - 1])
                    + ",\"capture_ms\":" + f(_fresh.Average(s => s.CaptureMs))
                    + ",\"wait_ms\":" + f(_fresh.Average(s => s.WaitMs))
                    + ",\"frames_hz\":" + f1(_fresh.Count / span)
                    + ",\"sent_hz\":" + f1(_sends.Count / span)
                    + ",\"skipped\":" + skipped
                    + ",\"skipped_pct\":" + f(captured > 0 ? skipped * 100.0 / captured : 0)
                    + ",\"skipped_total\":" + _skippedTotal + "}";
            }
        }
    }
}
