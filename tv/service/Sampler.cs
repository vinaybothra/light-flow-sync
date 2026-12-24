using System;
using System.Diagnostics;
using System.Threading;
using LightFlowSync.Core;
using LightFlowSync.Panel;

namespace LightFlowSync.Service
{
    /// <summary>
    /// Continuous ambilight edge sampler.
    ///
    /// Full frames come from the firmware's capture library (see
    /// NativeFrameCapture). Firmware without it, and copy-protected video it
    /// refuses, use the TV's colour sampler instead (Sampler.Protected.cs).
    ///
    /// For each captured frame the sampler:
    ///   - bulk-copies the planes once instead of marshalling per pixel;
    ///   - reads only border regions, not the whole buffer;
    ///   - detects letterbox bars and samples inside them, so bars do not wash the
    ///     colours to black;
    ///   - publishes sRGB triples directly to the local Hue sender's mailbox,
    ///     ordered top L-R, right T-B, bottom R-L, left B-T;
    ///   - tells the mapping to leave the bottom edge out when the room has no
    ///     light along it (see CaptureUsesBottom), so subtitles and other
    ///     bottom-of-picture detail do not reach lights that sit elsewhere.
    /// </summary>
    static partial class Sampler
    {
        static volatile bool _running;
        static double[] _smoothedZones;
        static double[] _previousTargets;
        /// Monotonic seconds (Stopwatch), so a wall-clock change cannot stall or jump the smoothing.
        static double _lastSmoothAt = double.NaN;
        static double _fastSmoothUntil;

        public static void Stop() => _running = false;

        /// Set once neither the capture library nor the colour sampler can be used;
        /// final for this process, so later runs neither retry nor log again.
        static volatile bool _captureMissing;
        internal static bool CaptureMissing { get { return _captureMissing; } }

        /// Failed calls in a row kept at the frame pace before the wait starts doubling.
        const int FailuresAtFramePace = 3;
        /// The longest wait between failing capture calls.
        const int LongestFailureWaitMs = 1000;

        // Written by the capture thread, read when the menu asks for its report.
        static volatile bool _captureBottom = true, _capturePublished;

        /// <summary>
        /// Whether lights may draw on the bottom edge of a full captured frame.
        /// The frame always contains that edge, but when the room has no light
        /// along it the frame is published as having none, and the mapping then
        /// leaves it out exactly as it does for a colour-sampler frame. A strip
        /// up the sides and across the top then follows the lowest side zones
        /// at its ends instead of mixing in the bottom of the picture, where
        /// subtitles sit. Until a session has read the room, the bottom is used.
        /// </summary>
        internal static bool CaptureUsesBottom(int hCount, int vCount, Action<string, string> log)
        {
            bool bottom = _needsBottom(hCount, vCount);
            if (bottom != _captureBottom || !_capturePublished)
            {
                // Logged when the bottom is first left out, and on every later change.
                if (!bottom || _capturePublished)
                    log("Sampler", bottom ? "a light sits along the bottom edge; captured frames use it"
                        : "no light along the bottom edge; captured frames leave it out");
                _captureBottom = bottom;
                _capturePublished = true;
            }
            return bottom;
        }

        /// <summary>
        /// One line for Technical details → Timings once a captured frame has
        /// been published. Empty before that and on a TV whose only source is
        /// the colour sampler, which reports its own ring.
        /// </summary>
        internal static string CaptureEdgeReport
        {
            get
            {
                return !_capturePublished ? ""
                    : _captureBottom ? "Screen capture: bottom edge in use"
                    : "Screen capture: bottom edge left out; no light sits along it";
            }
        }

        /// <param name="publish">Takes the frame and whether lights may draw on its
        /// bottom edge. The colour sampler does not measure an unused bottom;
        /// screen capture always measures it and only marks it unused.</param>
        /// <param name="needsBottom">Whether the room has a light along the bottom
        /// edge of an hCount x vCount capture. Null means always.</param>
        public static void Run(Func<int, int, byte[], ColourPalette[], byte[], double, double, bool, bool> publish, Action<string, string> log,
                               CancellationToken token, Func<bool> shouldCapture, Func<bool> gatherPalette,
                               CaptureHealth status = null, Func<int, int, bool> needsBottom = null, Func<string> pictureShape = null)
        {
            Start(needsBottom, pictureShape);
            if (_captureMissing) { status?.MarkUnavailable(); return; }
            if (!CaptureAllowed())
            {
                log("Sampler", "full-frame capture left alone: " + _captureHeld);
                RunSamplerOnly(publish, log, token, shouldCapture, status);
                return;
            }
            NativeFrameCapture capture = null;
            string source = "its crash marker could not be written";
            if (CaptureGuard.Enter("load", PanelProtocol.Version))
            {
                try { capture = NativeFrameCapture.Load(Config.CaptureWidth, Config.CaptureHeight, out source); }
                finally { CaptureGuard.Leave(); }
            }
            if (capture == null)
            {
                log("Sampler", "no full-frame capture: " + source);
                RunSamplerOnly(publish, log, token, shouldCapture, status);
                return;
            }
            using (capture)
            {
                log("Sampler", "using " + source + " at " + Config.CaptureWidth + "x" + Config.CaptureHeight);
                RunFullFrame(capture, publish, log, token, shouldCapture, gatherPalette, status);
            }
        }

        /// <summary>
        /// The full-frame capture call runs inside the TV's own library, where a
        /// fault ends the service and no catch can stop it. The guard remembers such
        /// an end across starts, so the next starts use the colour sampler instead
        /// of ending again.
        /// </summary>
        static readonly CrashGuard CaptureGuard = new CrashGuard("lightflow.capture");
        /// Capture calls that are named in the guard before the call is trusted.
        const int GuardedCaptureCalls = 50;
        /// Accepted frames after which the capture has proved itself in this start.
        const int FramesThatProveCapture = 5;
        static bool? _captureAllowed;
        static string _captureHeld = "";
        static int _guardedCalls, _provingFrames;
        static bool _captureProven;

        /// Decided once per start of the service: each ask would count as a start.
        static bool CaptureAllowed()
        {
            if (_captureAllowed == null) _captureAllowed = CaptureGuard.MayTry(PanelProtocol.Version, out _captureHeld);
            return _captureAllowed.Value;
        }

        /// <summary>
        /// One line for Technical details → Timings while the full-frame capture
        /// is left alone after it ended the service. Empty otherwise.
        /// </summary>
        internal static string CaptureGuardReport
        {
            get { return _captureHeld.Length == 0 ? "" : "Screen capture not in use: " + _captureHeld; }
        }

        /// The settings one run of the sampler reads.
        static void Start(Func<int, int, bool> needsBottom, Func<string> pictureShape)
        {
            _running = true;
            _needsBottom = needsBottom ?? ((hCount, vCount) => true);
            _pictureShape = pictureShape ?? (() => Advanced.PictureShapes.Full);
            _captureBottom = true; _capturePublished = false;
        }

        /// <summary>
        /// Captures, analyses and publishes full frames until stopped. Copy-protected
        /// video hands over to the colour sampler while the capture is refused.
        /// </summary>
        static void RunFullFrame(IFrameCapture capture, Func<int, int, byte[], ColourPalette[], byte[], double, double, bool, bool> publish,
            Action<string, string> log, CancellationToken token, Func<bool> shouldCapture, Func<bool> gatherPalette, CaptureHealth status)
        {
            int w = Config.CaptureWidth, h = Config.CaptureHeight;
            var y = new byte[w * h];
            var uv = new byte[w * h / 2];
            int hc = Config.HorizontalZones, vc = Config.VerticalZones;
            var packet = new byte[(hc + vc) * 2 * 3];
            ResetTemporalState((hc + vc) * 2);
            var health = new CaptureResultGate();
            long beginning = Stopwatch.GetTimestamp(), lastReport = beginning, rejectedAtReport = 0;
            var frameClock = new Stopwatch();
            int refusals = 0, failures = 0;
            try
            {
                while (_running && !token.IsCancellationRequested)
                {
                    if (!shouldCapture())
                    {
                        status?.Paused();
                        // Never carry ring colours or refusals over a pause.
                        _protectedActive = false;
                        refusals = 0;
                        token.WaitHandle.WaitOne(100);
                        continue;
                    }
                    frameClock.Restart();
                    long publishedBefore = health.Published;
                    // The first calls of a start are named in the guard: see CaptureGuard.
                    bool guarded = !_captureProven && _guardedCalls < GuardedCaptureCalls
                        && CaptureGuard.Enter("capture", PanelProtocol.Version);
                    int ret; bool accepted; double returnedAt; bool went;
                    try
                    {
                        went = CaptureOneFrame(capture, w, h, y, uv, hc, vc, packet, health, publish, log, token, gatherPalette,
                            out ret, out accepted, out returnedAt);
                    }
                    finally { if (guarded) CaptureGuard.Leave(); }
                    if (guarded)
                    {
                        _guardedCalls++;
                        if (accepted && ++_provingFrames >= FramesThatProveCapture) { _captureProven = true; CaptureGuard.Proven(); }
                    }
                    if (!went) break;
                    // A stop during the call is not a capture fault.
                    if (_running && !token.IsCancellationRequested)
                        status?.Attempt(accepted, health.Published != publishedBefore, returnedAt);
                    ReportStats(health, log, beginning, ref lastReport, ref rejectedAtReport);

                    // Copy-protected video: the full-frame call is refused, so follow the
                    // picture through the TV's own colour sampler until it is allowed again.
                    // Returning true means "ask for a full frame now", without the backoff.
                    if (ret != CopyProtected) { refusals = 0; _protectedActive = false; }
                    else if (++refusals >= RefusalsBeforeSampler
                             && FollowProtectedPicture(publish, log, token, shouldCapture, hc, vc, packet, status))
                        continue;

                    // Keep the frame pace. Failed and invalid calls wait a whole frame budget,
                    // then longer and longer while they keep failing.
                    failures = accepted ? 0 : failures + 1;
                    int remaining = accepted ? Config.FrameBudgetMs - (int)frameClock.ElapsedMilliseconds : FailureWaitMs(failures);
                    if (remaining > 0 && token.WaitHandle.WaitOne(remaining)) break;
                }
            }
            finally
            {
                log("Sampler", "stopped " + health.Describe(Stopwatch.GetTimestamp(), beginning));
            }
        }

        /// <summary>The wait after the given number of failed calls in a row.</summary>
        internal static int FailureWaitMs(int failures)
        {
            if (failures <= FailuresAtFramePace) return Config.FrameBudgetMs;
            int doublings = Math.Min(failures - FailuresAtFramePace, 10);
            return Math.Min(LongestFailureWaitMs, Config.FrameBudgetMs << doublings);
        }

        /// <summary>
        /// One capture call, checked by the result gate and, when accepted,
        /// analysed and published. False when the call threw: the loop ends.
        /// </summary>
        static bool CaptureOneFrame(IFrameCapture capture, int w, int h, byte[] y, byte[] uv, int hc, int vc, byte[] packet,
            CaptureResultGate health, Func<int, int, byte[], ColourPalette[], byte[], double, double, bool, bool> publish,
            Action<string, string> log, CancellationToken token, Func<bool> gatherPalette,
            out int ret, out bool accepted, out double returnedAt)
        {
            long captureStarted = Stopwatch.GetTimestamp();
            accepted = false; returnedAt = 0;
            try { ret = capture.Capture(w, h); }
            catch (Exception ex) { log("Sampler", "capture threw " + ex.GetType().Name); ret = 0; return false; }
            long captureReturned = Stopwatch.GetTimestamp();
            returnedAt = captureReturned / (double)Stopwatch.Frequency;
            int returnedWidth = capture.Width, returnedHeight = capture.Height, format = capture.Format;
            accepted = health.Process(ret, returnedWidth, returnedHeight, format, w, h, captureStarted, captureReturned, () =>
            {
                if (token.IsCancellationRequested || !_running) return false;
                // Invalid metadata never reaches these copies or the mailbox.
                capture.CopyTo(y, uv);
                ColourPalette[] palettes = gatherPalette() ? new ColourPalette[(hc + vc) * 2] : null;
                byte[] raw = AnalyseFrame(y, uv, w, h, hc, vc, packet, palettes);
                if (token.IsCancellationRequested || !_running) return false;
                // The consumer owns a copy before returning. Call start is
                // observable; the actual source presentation time is unknown.
                return publish(hc, vc, packet, palettes, raw, captureStarted / (double)Stopwatch.Frequency,
                    captureReturned / (double)Stopwatch.Frequency, CaptureUsesBottom(hc, vc, log));
            });
            if (!accepted)
            {
                long rejected = health.NativeErrors + health.InvalidMetadata;
                if (rejected % 50 == 1)
                    log("Sampler", "capture rejected ret=" + ret + " output=" + returnedWidth + "x" + returnedHeight
                        + " format=" + format + " (rejected=" + rejected + ")");
            }
            return true;
        }

        /// <summary>
        /// The capture counters, at most every StatsIntervalSec and only when
        /// calls were rejected since the last line. A healthy capture logs nothing.
        /// </summary>
        static void ReportStats(CaptureResultGate health, Action<string, string> log, long beginning,
            ref long lastReport, ref long rejectedAtReport)
        {
            long now = Stopwatch.GetTimestamp();
            if ((now - lastReport) / (double)Stopwatch.Frequency < Config.StatsIntervalSec) return;
            lastReport = now;
            long rejected = health.NativeErrors + health.InvalidMetadata;
            if (rejected == rejectedAtReport) return;
            rejectedAtReport = rejected;
            log("Stats", health.Describe(now, beginning));
        }

        /// <summary>
        /// Finds the picture inside any bars, notes its shape for Auto, and builds
        /// the frame's edge colours.
        /// </summary>
        static byte[] AnalyseFrame(byte[] y, byte[] uv, int w, int h, int hc, int vc, byte[] packet, ColourPalette[] palettes)
        {
            int top = FindContentTop(y, w, h), bottom = FindContentBottom(y, w, h);
            if (bottom - top < h / 8) { top = 0; bottom = h; }
            // Side bars (4:3) only when the picture shape asks for them;
            // Full and Cinema keep the whole width.
            int left = 0, right = w;
            string shape = _pictureShape();
            if (shape == Advanced.PictureShapes.Auto || shape == Advanced.PictureShapes.FourThree)
            {
                left = FindContentLeft(y, w, h, top, bottom);
                right = FindContentRight(y, w, h, top, bottom);
                if (right - left < w / 8) { left = 0; right = w; }
            }
            _fullFrameShape = left > w / 50 ? (bottom - top < h * 49 / 50 ? "boxed" : Advanced.PictureShapes.FourThree)
                : top > h / 50 ? Advanced.PictureShapes.Cinema : Advanced.PictureShapes.Full;
            return BuildFrame(y, uv, w, h, top, bottom, hc, vc, packet, palettes, left, right);
        }

        /// First row from the top starting a run of lit rows. A single-row test is
        /// defeated by subtitles sitting inside the bottom bar: the detected content
        /// area jumped between 268 and 298 rows frame to frame. Requiring a run
        /// ignores isolated bright bands.
        static int FindContentTop(byte[] y, int w, int h)
        {
            int run = 0;
            for (int row = 0; row < h / 2; row++)
            {
                if (RowMean(y, w, row) > Config.LetterboxLumaThreshold)
                {
                    if (++run >= Config.LetterboxRunRows) return row - run + 1;
                }
                else run = 0;
            }
            return 0;
        }

        /// One past the last row from the bottom ending a run of lit rows.
        static int FindContentBottom(byte[] y, int w, int h)
        {
            int run = 0;
            for (int row = h - 1; row > h / 2; row--)
            {
                if (RowMean(y, w, row) > Config.LetterboxLumaThreshold)
                {
                    if (++run >= Config.LetterboxRunRows) return row + run;
                }
                else run = 0;
            }
            return h;
        }

        /// First column from the left starting a run of lit columns, within the content rows.
        internal static int FindContentLeft(byte[] y, int w, int h, int top, int bottom)
        {
            int run = 0;
            for (int col = 0; col < w / 2; col++)
            {
                if (ColumnMean(y, w, col, top, bottom) > Config.LetterboxLumaThreshold)
                {
                    if (++run >= Config.LetterboxRunRows) return col - run + 1;
                }
                else run = 0;
            }
            return 0;
        }

        /// One past the last column from the right ending a run of lit columns.
        internal static int FindContentRight(byte[] y, int w, int h, int top, int bottom)
        {
            int run = 0;
            for (int col = w - 1; col > w / 2; col--)
            {
                if (ColumnMean(y, w, col, top, bottom) > Config.LetterboxLumaThreshold)
                {
                    if (++run >= Config.LetterboxRunRows) return col + run;
                }
                else run = 0;
            }
            return w;
        }

        static int ColumnMean(byte[] y, int w, int col, int top, int bottom)
        {
            long sum = 0;
            int n = 0;
            for (int row = top; row < bottom; row += 8) { sum += y[row * w + col]; n++; }
            return n == 0 ? 0 : (int)(sum / n);
        }

        static int RowMean(byte[] y, int w, int row)
        {
            long sum = 0;
            int n = 0;
            int b = row * w;
            for (int c = 0; c < w; c += 8) { sum += y[b + c]; n++; }
            return n == 0 ? 0 : (int)(sum / n);
        }

        static byte[] BuildFrame(byte[] y, byte[] uv, int w, int h,
                                int contentTop, int contentBottom,
                                int hc, int vc, byte[] packet, ColourPalette[] palettes = null,
                                int contentLeft = 0, int contentRight = -1)
        {
            if (contentRight < 0) contentRight = w;
            int ch = contentBottom - contentTop, cw = contentRight - contentLeft;
            int depthY = Math.Max(2, ch * Config.EdgeDepthPercent / 100);
            int depthX = Math.Max(2, cw * Config.EdgeDepthPercent / 100);
            int zone = 0;
            var targets = new double[(hc + vc) * 2 * 3];

            // Top, left to right
            for (int i = 0; i < hc; i++)
                zone = SampleZone(y, uv, w, contentLeft + i * cw / hc, contentLeft + (i + 1) * cw / hc,
                                  contentTop, contentTop + depthY, targets, zone, palettes);

            // Right, top to bottom
            for (int i = 0; i < vc; i++)
                zone = SampleZone(y, uv, w, contentRight - depthX, contentRight,
                                  contentTop + i * ch / vc, contentTop + (i + 1) * ch / vc,
                                  targets, zone, palettes);

            // Bottom, right to left
            for (int i = 0; i < hc; i++)
            {
                int sourceZone = hc - 1 - i;
                zone = SampleZone(y, uv, w, contentLeft + sourceZone * cw / hc, contentLeft + (sourceZone + 1) * cw / hc,
                                  contentBottom - depthY, contentBottom, targets, zone, palettes);
            }

            // Left, bottom to top
            for (int i = 0; i < vc; i++)
            {
                int sourceZone = vc - 1 - i;
                zone = SampleZone(y, uv, w, contentLeft, contentLeft + depthX,
                                  contentTop + sourceZone * ch / vc,
                                  contentTop + (sourceZone + 1) * ch / vc, targets, zone, palettes);
            }

            return FinishFrame(targets, packet);
        }

        /// <summary>
        /// The shared end of every frame, captured or sampled: temporal smoothing
        /// into <paramref name="packet"/>, and the unsmoothed colours as sRGB bytes.
        /// Both responses come from the same picture, so switching in the sender
        /// can never consume a frame processed in the old mode.
        /// </summary>
        static byte[] FinishFrame(double[] targets, byte[] packet)
        {
            ApplyTemporalSmoothing(targets, packet);
            var raw = new byte[targets.Length];
            for (int i = 0; i < raw.Length; i++)
                raw[i] = (byte)Clamp((int)Math.Round(LinearToSrgb(targets[i]) * 255.0), 0, 255);
            return raw;
        }

        /// Convert every sampled pixel to sRGB and then linear light before averaging.
        /// A saturation/brightness salience weight stops large dull areas from washing
        /// small vivid highlights grey, while the non-zero base weight preserves neutral
        /// and dark scenes. The final linear-light mean is clipped to Hue Gamut C.
        static int SampleZone(byte[] y, byte[] uv, int w,
                              int x0, int x1, int y0, int y1,
                              double[] targets, int zone, ColourPalette[] palettes)
        {
            double sumR = 0, sumG = 0, sumB = 0, sumWeight = 0;
            var palette = palettes == null ? null : new ColourPalette.Builder();
            int step = Config.ZoneSampleStep;

            for (int row = y0; row < y1; row += step)
            {
                int rowBase = row * w;
                for (int col = x0; col < x1; col += step)
                {
                    // NV12 indexing is measured-correct: interleaved U,V, one pair per
                    // 2x2 luma block, with a chroma row stride of exactly w bytes.
                    int cBase = (row / 2) * w;
                    int ci = cBase + (col / 2) * 2;
                    int u = ci + 1 < uv.Length ? uv[ci] : 128;
                    int v = ci + 1 < uv.Length ? uv[ci + 1] : 128;

                    int c = y[rowBase + col] - 16;
                    int d = u - 128;
                    int e = v - 128;
                    int r8 = Clamp((298 * c + 409 * e + 128) >> 8, 0, 255);
                    int g8 = Clamp((298 * c - 100 * d - 208 * e + 128) >> 8, 0, 255);
                    int b8 = Clamp((298 * c + 516 * d + 128) >> 8, 0, 255);

                    double sr = r8 / 255.0;
                    double sg = g8 / 255.0;
                    double sb = b8 / 255.0;
                    double hi = Math.Max(sr, Math.Max(sg, sb));
                    double lo = Math.Min(sr, Math.Min(sg, sb));
                    double saturation = hi > 0.000001 ? (hi - lo) / hi : 0;
                    double weight = Config.SalienceBaseWeight
                                  + Config.SalienceBrightnessWeight * hi * hi
                                  + Config.SalienceSaturationWeight * saturation * saturation * hi;

                    double lr = Colour.SrgbToLinear((byte)r8), lg = Colour.SrgbToLinear((byte)g8), lb = Colour.SrgbToLinear((byte)b8);
                    sumR += lr * weight;
                    sumG += lg * weight;
                    sumB += lb * weight;
                    palette?.Add(sr, sg, sb, lr, lg, lb, weight);
                    sumWeight += weight;
                }
            }

            LinearRgb color = sumWeight > 0
                ? new LinearRgb(sumR / sumWeight, sumG / sumWeight, sumB / sumWeight)
                : new LinearRgb(0, 0, 0);
            color = HueGamut.Map(color);
            if (palettes != null) palettes[zone] = palette.Build();

            int target = zone * 3;
            targets[target] = color.R;
            targets[target + 1] = color.G;
            targets[target + 2] = color.B;
            return zone + 1;
        }

        static void ResetTemporalState(int zoneCount)
        {
            _smoothedZones = new double[zoneCount * 3];
            _previousTargets = new double[zoneCount * 3];
            _lastSmoothAt = double.NaN;
            _fastSmoothUntil = double.NegativeInfinity;
        }

        /// Smooth in linear light so interpolation does not reintroduce the gamma bug.
        /// A broad abrupt change is treated as a scene cut and gets a short time constant;
        /// ordinary drift deliberately settles slowly to keep the wall light from strobing.
        static void ApplyTemporalSmoothing(double[] targets, byte[] packet)
        {
            double now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
            if (double.IsNaN(_lastSmoothAt) || _smoothedZones.Length != targets.Length)
            {
                if (_smoothedZones.Length != targets.Length) ResetTemporalState(targets.Length / 3);
                Array.Copy(targets, _smoothedZones, targets.Length);
                Array.Copy(targets, _previousTargets, targets.Length);
                _lastSmoothAt = now;
            }
            else
            {
                int zoneCount = targets.Length / 3;
                int abruptlyChanged = 0;
                double frameDelta = 0;
                for (int zone = 0; zone < zoneCount; zone++)
                {
                    int i = zone * 3;
                    double delta = DisplayDelta(targets, _previousTargets, i);
                    frameDelta += delta;
                    if (delta >= Config.SceneCutThreshold) abruptlyChanged++;
                }

                int requiredZones = Math.Max(1, zoneCount * Config.SceneCutZonePercent / 100);
                if (frameDelta / zoneCount >= Config.SceneCutThreshold
                    && abruptlyChanged >= requiredZones)
                    _fastSmoothUntil = now + Config.SceneCutHoldMs / 1000.0;

                double dt = now - _lastSmoothAt;
                dt = Clamp(dt, 0.010, 0.250);
                bool sceneCutResponse = now <= _fastSmoothUntil;
                for (int zone = 0; zone < zoneCount; zone++)
                {
                    int i = zone * 3;
                    double localDelta = DisplayDelta(targets, _smoothedZones, i);
                    double urgency = Clamp(localDelta / 0.50, 0, 1);
                    double localTimeMs = Config.SmoothSlowTimeMs
                                       - (Config.SmoothSlowTimeMs - Config.SmoothUrgentTimeMs) * urgency * urgency;
                    double timeMs = sceneCutResponse ? Config.SmoothFastTimeMs : localTimeMs;
                    double alpha = 1.0 - Math.Exp(-dt / (timeMs / 1000.0));
                    _smoothedZones[i] += (targets[i] - _smoothedZones[i]) * alpha;
                    _smoothedZones[i + 1] += (targets[i + 1] - _smoothedZones[i + 1]) * alpha;
                    _smoothedZones[i + 2] += (targets[i + 2] - _smoothedZones[i + 2]) * alpha;
                }

                Array.Copy(targets, _previousTargets, targets.Length);
                _lastSmoothAt = now;
            }

            int packetIndex = 0;
            for (int i = 0; i < _smoothedZones.Length; i++)
                packet[packetIndex++] = (byte)Clamp(
                    (int)Math.Round(LinearToSrgb(_smoothedZones[i]) * 255.0), 0, 255);
        }

        static double DisplayDelta(double[] a, double[] b, int i)
        {
            double dr = Math.Abs(LinearToSrgb(a[i]) - LinearToSrgb(b[i]));
            double dg = Math.Abs(LinearToSrgb(a[i + 1]) - LinearToSrgb(b[i + 1]));
            double db = Math.Abs(LinearToSrgb(a[i + 2]) - LinearToSrgb(b[i + 2]));
            return Math.Max(dr, Math.Max(dg, db));
        }

        static double LinearToSrgb(double value)
        {
            value = Clamp(value, 0, 1);
            return value <= 0.0031308
                ? value * 12.92
                : 1.055 * Math.Pow(value, 1.0 / 2.4) - 0.055;
        }

        static int Clamp(int v, int lo, int hi) => v < lo ? lo : (v > hi ? hi : v);
        static double Clamp(double v, double lo, double hi) => v < lo ? lo : (v > hi ? hi : v);
    }
}
