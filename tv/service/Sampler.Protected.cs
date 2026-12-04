using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using LightFlowSync.Core;

namespace LightFlowSync.Service
{
    /// <summary>
    /// Copy-protected video. On some firmware secvideo_api_capture_screen
    /// returns -4 for as long as a protected stream plays: measured on a 2022
    /// Frame LS03B (Tizen 6.5) during Netflix, 866 consecutive refusals with
    /// the requested size and format otherwise intact. Without frames the
    /// lights fade out after the idle time.
    ///
    /// The TV's own colour sampler keeps answering during that refusal, so
    /// while it lasts the edge colours come from a ring of sample points
    /// instead. It is much coarser than a frame: a few 16x16 blocks, two per
    /// settle time, interpolated around the edge zones. The full-frame call is
    /// retried every couple of seconds and takes over again as soon as it is
    /// allowed. A TV without the sampler behaves exactly as before.
    ///
    /// When the room has no light along the bottom edge (see
    /// ZoneMap.NeedsBottom), the ring's bottom points are not read at all, so
    /// each frame takes fewer reads. Those frames are published without a
    /// bottom edge, and the mapping leaves it out.
    ///
    /// A sampled frame counts as a picture for the menu's capture status, so
    /// "No picture" is shown only when neither source is giving one.
    ///
    /// While the sampler's readings report low input lag (taken to be Game
    /// Mode), each slot is given at least ColourSampler.LowInputLagSettleMs
    /// before it is read: with Game Mode on, the lights flickered at the settle
    /// time the TV reports. Otherwise the TV's own settle time is kept.
    /// </summary>
    static partial class Sampler
    {
        const int CopyProtected = -4;
        /// About half a second of refusals at the failing-call pace, well inside the idle fade.
        const int RefusalsBeforeSampler = 6;
        /// How long to follow the sampler before asking for a full frame again.
        const int RetryFullFrameMs = 2000;
        const int SamplePoints = 16;
        /// Full: top and bottom points sit inside the picture of a 2.39:1 film (bars 12.8% each).
        const double TopBottomInset = 0.15, SideInset = 0.04;
        /// Cinema: clear of bars up to 2.76:1 (17.8% each). 4:3: clear of side bars (12.5% each).
        const double CinemaInset = 0.19, FourThreeInset = 0.165;
        /// Auto: one probe round (an outer and an inner point) this often, alternating sides and top/bottom.
        const int ProbeEveryMs = 1000;

        /// The picture shape chosen in the menu; set by Run.
        static Func<string> _pictureShape = () => Advanced.PictureShapes.Full;
        static readonly BarDetector _bars = new BarDetector();
        static long _nextProbe;
        static int _probeTurn;
        static string _fullFrameShape = Advanced.PictureShapes.Full;
        static double _layoutTop = TopBottomInset, _layoutSide = SideInset;

        /// <summary>What Auto sees now: full, cinema, four_three or boxed.</summary>
        internal static string ShapeDetected { get { return _samplerOnly || _protectedActive ? _bars.Detected : _fullFrameShape; } }

        /// The insets for the chosen shape and, for Auto, what the probes found.
        static void Insets(out double top, out double side)
        {
            string shape = _pictureShape();
            bool auto = shape == Advanced.PictureShapes.Auto;
            top = shape == Advanced.PictureShapes.Cinema || auto && _bars.TopBottomBars ? CinemaInset : TopBottomInset;
            side = shape == Advanced.PictureShapes.FourThree || auto && _bars.SideBars ? FourThreeInset : SideInset;
        }

        /// <summary>
        /// One probe round for Auto: an outer point where the ring reads today and
        /// an inner one just past the bar depth, on the left or right side, or the
        /// top or bottom edge, in turn. Returns false when the sampler failed.
        /// </summary>
        static bool Probe(ColourSampler sampler, Action<string, string> log, CancellationToken token)
        {
            int turn = _probeTurn++ & 3;
            bool sides = (turn & 1) == 0, far = (turn & 2) != 0;
            double ou, ov, iu, iv;
            if (sides) { ov = iv = 0.5; ou = far ? 1 - SideInset : SideInset; iu = far ? 1 - FourThreeInset : FourThreeInset; }
            else { ou = iu = 0.5; ov = far ? 1 - TopBottomInset : TopBottomInset; iv = far ? 1 - CinemaInset : CinemaInset; }
            if (sampler.Set(0, PointX(sampler, ou), PointY(sampler, ov)) != 0 || sampler.Set(1, PointX(sampler, iu), PointY(sampler, iv)) != 0)
                return false;
            if (token.WaitHandle.WaitOne(sampler.SettleMs)) return true;
            if (sampler.Get(0, out int r0, out int g0, out int b0) != 0 || sampler.Get(1, out int r1, out int g1, out int b1) != 0) return false;
            double outer = BarDetector.Luma(Colour.SrgbToLinear((byte)r0), Colour.SrgbToLinear((byte)g0), Colour.SrgbToLinear((byte)b0));
            double inner = BarDetector.Luma(Colour.SrgbToLinear((byte)r1), Colour.SrgbToLinear((byte)g1), Colour.SrgbToLinear((byte)b1));
            if (_bars.Feed(sides, outer, inner, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency))
                log("Sampler", "picture shape: " + _bars.Detected + (sides ? " (side bars " : " (top and bottom bars ")
                    + ((sides ? _bars.SideBars : _bars.TopBottomBars) ? "found)" : "gone)"));
            return true;
        }

        static int PointX(ColourSampler sampler, double u) { return BlockAt(u, sampler.FullWidth, sampler.BlockWidth); }
        static int PointY(ColourSampler sampler, double v) { return BlockAt(v, sampler.FullHeight, sampler.BlockHeight); }
        /// The corner of a block centred at <paramref name="fraction"/> of the sampler space, kept inside it.
        static int BlockAt(double fraction, int full, int block)
        { return Clamp((int)(fraction * full) - block / 2, 0, Math.Max(0, full - block)); }
        const int RoundFailuresBeforeRest = 24, RestSeconds = 30;

        static ColourSampler _colourSampler;
        static bool _colourSamplerTried, _protectedActive;
        /// True once RunSamplerOnly has started: the sampler is the only source.
        static bool _samplerOnly;
        static string _colourSamplerStatus = "";
        static int _nextRound, _roundFailures;
        static long _restUntil;
        /// Whether low input lag was last logged as on; each switch is logged once.
        static bool _lowInputLagLogged;

        static int _layoutZones, _layoutPoints;
        static bool _layoutBottom = true;
        /// Whether the room needs the bottom edge of an h x v capture; set by Run.
        static Func<int, int, bool> _needsBottom = (h, v) => true;
        static int[] _pointX, _pointY, _zoneBefore, _zoneAfter;
        static double[] _zoneWeight, _pointLinear;
        static bool[] _pointValid;

        /// <summary>
        /// Publishes sampler frames for a while. True when the caller should go
        /// straight back to one full-frame attempt; false when this TV cannot
        /// follow a protected picture and the normal backoff applies.
        /// </summary>
        static bool FollowProtectedPicture(Func<int, int, byte[], ColourPalette[], byte[], double, double, bool, bool> publish,
            Action<string, string> log, CancellationToken token, Func<CaptureDemand> demand, int hc, int vc, byte[] packet,
            CaptureHealth status = null)
        {
            if (!_colourSamplerTried)
            {
                _colourSamplerTried = true;
                _colourSampler = ColourSampler.Load(out _colourSamplerStatus);
                log("Sampler", "copy-protected picture; color sampler "
                    + (_colourSampler == null ? "unavailable: " : "in use: ") + _colourSamplerStatus);
            }
            ColourSampler sampler = _colourSampler;
            long entered = Stopwatch.GetTimestamp();
            if (sampler == null || entered < _restUntil) return false;
            try
            {
                bool bottom = _needsBottom(hc, vc);
                // Layout rebuilds the ring for the new value.
                if (bottom != _layoutBottom)
                    log("Sampler", bottom ? "measuring the bottom edge" : "no light along the bottom edge; not measuring it");
                Layout(sampler, hc, vc, bottom);
                if (!_protectedActive)
                {
                    // Never carry colours over from an earlier protected stream.
                    _protectedActive = true;
                    _nextRound = 0;
                    Array.Clear(_pointValid, 0, _pointValid.Length);
                }
                int slots = Math.Min(sampler.Slots, 4);
                int rounds = (_layoutPoints + slots - 1) / slots;
                while (_running && !token.IsCancellationRequested && demand() != CaptureDemand.None)
                {
                    // The room was read or changed, or the picture shape: go round again with the new ring.
                    if (_needsBottom(hc, vc) != _layoutBottom) break;
                    Insets(out double wantTop, out double wantSide);
                    if (wantTop != _layoutTop || wantSide != _layoutSide) break;
                    if (_pictureShape() == Advanced.PictureShapes.Auto && SlotsForProbe(sampler) && Stopwatch.GetTimestamp() >= _nextProbe)
                    {
                        _nextProbe = Stopwatch.GetTimestamp() + ProbeEveryMs * Stopwatch.Frequency / 1000;
                        Probe(sampler, log, token);
                        if (token.IsCancellationRequested) return true;
                    }
                    long started = Stopwatch.GetTimestamp();
                    // Read every point before the first frame; afterwards refresh half the ring per frame.
                    int pass = AllPointsValid() ? Math.Max(1, rounds / 2) : rounds;
                    for (int n = 0; n < pass; n++)
                    {
                        int round = _nextRound;
                        _nextRound = (round + 1) % rounds;
                        bool failed = false;
                        // Slots in one round read points from opposite sides of the ring.
                        for (int slot = 0; slot < slots; slot++)
                        {
                            int point = round + slot * rounds;
                            if (point < _layoutPoints && sampler.Set(slot, _pointX[point], _pointY[point]) != 0) failed = true;
                        }
                        if (token.WaitHandle.WaitOne(sampler.SettleMs)) return true;
                        for (int slot = 0; slot < slots; slot++)
                        {
                            int point = round + slot * rounds;
                            if (point >= _layoutPoints) continue;
                            if (sampler.Get(slot, out int r, out int g, out int b) != 0) { failed = true; continue; }
                            _pointLinear[point * 3] = Colour.SrgbToLinear((byte)r);
                            _pointLinear[point * 3 + 1] = Colour.SrgbToLinear((byte)g);
                            _pointLinear[point * 3 + 2] = Colour.SrgbToLinear((byte)b);
                            _pointValid[point] = true;
                        }
                        if ((sampler.LowInputLag != 0) != _lowInputLagLogged)
                        {
                            _lowInputLagLogged = sampler.LowInputLag != 0;
                            log("Sampler", (_lowInputLagLogged ? "low input lag (Game Mode) reported (" + sampler.LowInputLag + ")"
                                : "low input lag no longer reported") + "; waiting " + sampler.SettleMs + " ms per read");
                        }
                        if (!failed) { _roundFailures = 0; continue; }
                        if (++_roundFailures < RoundFailuresBeforeRest) continue;
                        _roundFailures = 0;
                        _restUntil = Stopwatch.GetTimestamp() + RestSeconds * Stopwatch.Frequency;
                        log("Sampler", "color sampler calls keep failing; resting " + RestSeconds + "s");
                        return false;
                    }
                    sampler.Proven();
                    long returned = Stopwatch.GetTimestamp();
                    if (AllPointsValid())
                    {
                        byte[] raw = BuildSampledFrame(packet);
                        if (token.IsCancellationRequested || !_running) return true;
                        bool published = publish(hc, vc, packet, null, raw, started / (double)Stopwatch.Frequency,
                            returned / (double)Stopwatch.Frequency, _layoutBottom);
                        // The refused full-frame call started the menu's "No picture"
                        // timer; a sampled frame is a picture and clears it.
                        status?.Attempt(true, published, returned / (double)Stopwatch.Frequency);
                        // Only waiting for a picture: about one a second is enough.
                        if (demand() == CaptureDemand.Slow && WaitForNext(token, demand, started, 0)) return true;
                    }
                    if ((returned - entered) * 1000 / Stopwatch.Frequency >= RetryFullFrameMs) break;
                }
                return true;
            }
            catch (Exception ex) when (!IsNativeFault(ex))
            {
                // A managed failure, for example in the interpolation or a callback:
                // rest as after failing rounds, then try the sampler again.
                _roundFailures = 0;
                _restUntil = Stopwatch.GetTimestamp() + RestSeconds * Stopwatch.Frequency;
                log("Sampler", "color sampler call failed (" + ex.GetType().Name + "); resting " + RestSeconds + "s");
                return false;
            }
            catch (Exception ex)
            {
                // The native side faulted: it is not called again in this process.
                _colourSampler = null;
                _colourSamplerStatus = "stopped (" + ex.GetType().Name + ")";
                log("Sampler", "color sampler " + _colourSamplerStatus);
                return false;
            }
        }

        /// <summary>Exceptions that come from the native library or its binding, not from managed code.</summary>
        static bool IsNativeFault(Exception ex)
        {
            return ex is AccessViolationException || ex is System.Runtime.InteropServices.SEHException
                || ex is System.Runtime.InteropServices.MarshalDirectiveException || ex is DllNotFoundException
                || ex is EntryPointNotFoundException || ex is BadImageFormatException;
        }

        /// <summary>
        /// For firmware without the full-frame capture library at all (e.g. Tizen 9,
        /// where libsec-video-capture.so.0 is gone and the rest of the capture stack
        /// is SMACK-restricted). Runs the colour sampler as the only source.
        /// When the sampler is not usable either, capture is reported as
        /// unavailable, exactly as before. While the sampler keeps failing the
        /// menu is told there is no picture, as it is for a refused capture.
        /// </summary>
        static void RunSamplerOnly(Func<int, int, byte[], ColourPalette[], byte[], double, double, bool, bool> publish,
            Action<string, string> log, CancellationToken token, Func<CaptureDemand> demand, CaptureHealth status)
        {
            _samplerOnly = true;
            if (!_colourSamplerTried)
            {
                _colourSamplerTried = true;
                _colourSampler = ColourSampler.Load(out _colourSamplerStatus);
            }
            log("Sampler", "no full-frame capture; color sampler "
                + (_colourSampler == null ? "unavailable: " : "in use: ") + _colourSamplerStatus);
            if (_colourSampler == null) { GiveUp(status); return; }

            int hc = Config.HorizontalZones, vc = Config.VerticalZones;
            var packet = new byte[(hc + vc) * 2 * 3];
            ResetTemporalState((hc + vc) * 2);
            while (_running && !token.IsCancellationRequested)
            {
                if (demand() == CaptureDemand.None)
                {
                    status?.Paused();
                    _protectedActive = false;
                    token.WaitHandle.WaitOne(100);
                    continue;
                }
                // FollowProtectedPicture hands back control every RetryFullFrameMs;
                // with no full-frame path there is nothing to retry, so just go again.
                if (FollowProtectedPicture(publish, log, token, demand, hc, vc, packet, status)) continue;
                if (_colourSampler == null) { GiveUp(status); return; }
                // Resting after repeated failed rounds, or the sampler was not ready yet.
                // A stop during the wait is not a capture fault.
                if (_running && !token.IsCancellationRequested)
                    status?.Attempt(false, false, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
                token.WaitHandle.WaitOne(1000);
            }
        }

        /// Neither source works: tell the menu, and stop trying in this process.
        static void GiveUp(CaptureHealth status)
        {
            _captureMissing = true;
            status?.MarkUnavailable();
        }

        /// <summary>
        /// One line for Technical details → Timings: why the sampler is used,
        /// what the TV reports for it (slots, block size, settle time) and the
        /// ring in use. Empty until the sampler has been tried.
        /// </summary>
        internal static string SamplerReport
        {
            get
            {
                if (!_colourSamplerTried) return "";
                if (_colourSampler == null) return "Color sampler not in use: " + _colourSamplerStatus;
                string text = "Color sampler (" + (_samplerOnly ? "no full-frame capture" : "copy-protected picture") + "): "
                    + _colourSamplerStatus;
                if (_pointX != null) text += "; " + _layoutPoints + " points" + (_layoutBottom ? "" : ", bottom edge not read")
                    + (_pictureShape() == Advanced.PictureShapes.Full ? "" : "; shape " + _pictureShape() + (_pictureShape() == Advanced.PictureShapes.Auto ? " (" + _bars.Detected + ")" : ""));
                ColourSampler sampler = _colourSampler;
                if (sampler != null && sampler.LowInputLag != 0)
                    text += "; Game Mode (low input lag " + sampler.LowInputLag + "), waiting " + sampler.SettleMs + " ms per read";
                return text;
            }
        }

        static bool SlotsForProbe(ColourSampler sampler) { return sampler.Slots >= 2; }

        static bool AllPointsValid()
        {
            foreach (bool valid in _pointValid) if (!valid) return false;
            return true;
        }

        /// Zone centres in the published order (top L-R, right T-B, bottom R-L,
        /// left B-T), a ring of sample points on some of them, and for every
        /// zone the two ring points it lies between. Without
        /// <paramref name="bottom"/>, the points that fall on bottom zones are
        /// left out of the ring; the others keep their places.
        static void Layout(ColourSampler sampler, int hc, int vc, bool bottom = true)
        {
            int zones = (hc + vc) * 2;
            Insets(out double topInset, out double sideInset);
            if (_pointX != null && _layoutZones == zones && _layoutBottom == bottom && _layoutTop == topInset && _layoutSide == sideInset) return;
            int bottomFrom = hc + vc, bottomTo = 2 * hc + vc;
            int ring = Math.Min(SamplePoints, zones);
            var kept = new List<int>();
            for (int p = 0; p < ring; p++)
            {
                int at = (int)((p + 0.5) * zones / ring);
                if (bottom || at < bottomFrom || at >= bottomTo) kept.Add(at);
            }
            int points = kept.Count;
            var u = new double[zones];
            var v = new double[zones];
            // With side bars, top and bottom points spread across the picture between
            // them; otherwise across the whole width, as they always have.
            double uFrom = sideInset == SideInset ? 0 : sideInset;
            double span = 1 - 2 * topInset, width = 1 - 2 * uFrom;
            int zone = 0;
            for (int i = 0; i < hc; i++, zone++) { u[zone] = uFrom + (i + 0.5) / hc * width; v[zone] = topInset; }
            for (int i = 0; i < vc; i++, zone++) { u[zone] = 1 - sideInset; v[zone] = topInset + (i + 0.5) / vc * span; }
            for (int i = 0; i < hc; i++, zone++) { u[zone] = 1 - uFrom - (i + 0.5) / hc * width; v[zone] = 1 - topInset; }
            for (int i = 0; i < vc; i++, zone++) { u[zone] = sideInset; v[zone] = 1 - topInset - (i + 0.5) / vc * span; }

            var pointZone = new int[points];
            var pointX = new int[points];
            var pointY = new int[points];
            for (int p = 0; p < points; p++)
            {
                int at = kept[p];
                pointZone[p] = at;
                pointX[p] = PointX(sampler, u[at]);
                pointY[p] = PointY(sampler, v[at]);
            }

            var before = new int[zones];
            var after = new int[zones];
            var weight = new double[zones];
            for (zone = 0; zone < zones; zone++)
            {
                int next = 0;
                while (next < points && pointZone[next] <= zone) next++;
                int a = (next - 1 + points) % points, b = next % points;
                int from = next == 0 ? pointZone[a] - zones : pointZone[a];
                int to = next >= points ? pointZone[b] + zones : pointZone[b];
                before[zone] = a;
                after[zone] = b;
                weight[zone] = to == from ? 0 : (zone - from) / (double)(to - from);
                // Never blend across the skipped bottom: the right side keeps its
                // lowest point and the left side its own.
                if (!bottom && pointZone[a] < bottomFrom && pointZone[b] >= bottomTo)
                    weight[zone] = zone < bottomFrom ? 0 : 1;
            }
            // Unmeasured bottom zones copy the top zone above them. No light reads
            // them; this only keeps the shared smoothing's scene-cut statistics
            // from seeing them frozen.
            if (!bottom)
                for (int i = 0; i < hc; i++)
                {
                    int below = bottomFrom + i, above = hc - 1 - i;   // bottom runs right to left
                    before[below] = before[above]; after[below] = after[above]; weight[below] = weight[above];
                }

            _pointX = pointX; _pointY = pointY; _zoneBefore = before; _zoneAfter = after; _zoneWeight = weight;
            _pointLinear = new double[points * 3];
            _pointValid = new bool[points];
            _layoutPoints = points;
            _layoutZones = zones;
            _layoutBottom = bottom;
            _layoutTop = topInset; _layoutSide = sideInset;
            // The ring changed size: start its rounds again from the first.
            _nextRound = 0;
        }

        /// Interpolates the ring in linear light, then the same gamut mapping,
        /// temporal smoothing and raw copy as a captured frame.
        static byte[] BuildSampledFrame(byte[] packet)
        {
            var targets = new double[_layoutZones * 3];
            for (int zone = 0; zone < _layoutZones; zone++)
            {
                int a = _zoneBefore[zone] * 3, b = _zoneAfter[zone] * 3;
                double w = _zoneWeight[zone];
                LinearRgb colour = HueGamut.Map(new LinearRgb(
                    _pointLinear[a] + (_pointLinear[b] - _pointLinear[a]) * w,
                    _pointLinear[a + 1] + (_pointLinear[b + 1] - _pointLinear[a + 1]) * w,
                    _pointLinear[a + 2] + (_pointLinear[b + 2] - _pointLinear[a + 2]) * w));
                targets[zone * 3] = colour.R;
                targets[zone * 3 + 1] = colour.G;
                targets[zone * 3 + 2] = colour.B;
            }
            return FinishFrame(targets, packet);
        }
    }
}
