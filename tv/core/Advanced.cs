using System;
using System.Collections.Generic;
using System.Globalization;

namespace LightFlowSync.Core
{
    /// <summary>
    /// The Advanced settings. Each default is the choice recommended for an
    /// evening at home (full-screen shape, warm glow, flash limiter on, active from
    /// 17:00, night comfort from 18:00), and a name this version does not know
    /// reads as the default.
    /// </summary>
    public static class Advanced
    {
        public static class PictureShapes
        {
            /// <summary>Full: today's sample points. Cinema: top and bottom points clear of bars up to 2.76:1.
            /// FourThree: side points clear of 4:3 bars. Auto: probes find the bars.</summary>
            public const string Full = "full", Auto = "auto", Cinema = "cinema", FourThree = "four_three";
            public const string Default = Full;
            public static bool IsValid(string s) { return s == Full || s == Auto || s == Cinema || s == FourThree; }
        }

        public static class DarkScenes
        {
            /// <summary>Follow: as before. Dark: a nearly black light goes off. Glow: a dark picture leaves a warm glow.</summary>
            public const string Follow = "follow", Dark = "dark", Glow = "glow";
            public const string Default = Glow;
            public static bool IsValid(string s) { return s == Follow || s == Dark || s == Glow; }
        }

        public static class FlashLimit
        {
            public const string Off = "off", On = "on";
            public const string Default = On;
            public static bool IsValid(string s) { return s == Off || s == On; }
        }

        public static class ActiveHours
        {
            public const string Always = "always", Sunset = "sunset";
            public const string Default = "17:00";
            public static readonly int[] StartHours = { 17, 18, 19, 20 };
            /// <summary>The window always closes at this hour the next morning.</summary>
            public const int EndHour = 5;
            public static bool IsValid(string s) { return s == Always || s == Sunset || Array.IndexOf(StartHours, HourOf(s)) >= 0; }
        }

        public static class NightComfort
        {
            public const string Off = "off";
            public const string Default = "18:00";
            public static readonly int[] StartHours = { 18, 19, 20, 21, 22, 23, 0 };
            public const int EndHour = 6;
            /// <summary>Output while it is active, in linear light, on top of the Brightness level.</summary>
            public const double Scale = 0.6;
            /// <summary>How long it takes to come on or go off while the lights are streaming.</summary>
            public const double FadeSeconds = 60;
            public static bool IsValid(string s) { return s == Off || Array.IndexOf(StartHours, HourOf(s)) >= 0; }
        }

        public static readonly int[] MaxChoices = { 100, 80, 60, 40, 20 };
        public static readonly int[] FloorChoices = { 0, 5, 10, 20 };

        /// <summary>"18:00" → 18; anything else → -1.</summary>
        public static int HourOf(string value)
        {
            if (value == null || value.Length != 5 || value[2] != ':' || value[3] != '0' || value[4] != '0') return -1;
            return int.TryParse(value.Substring(0, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int h) && h >= 0 && h < 24 ? h : -1;
        }

        public static string Hour(int hour) { return hour.ToString("00", CultureInfo.InvariantCulture) + ":00"; }

        /// <summary>
        /// Whether sync may stream at <paramref name="local"/>. A sunset start
        /// with no known sunset never blocks sync: missing data must not leave
        /// the lights dark.
        /// </summary>
        public static bool IsOpen(DateTime local, string activeFrom, TimeSpan? sunset)
        {
            TimeSpan? start = StartOf(activeFrom, sunset);
            if (start == null) return true;
            TimeSpan t = local.TimeOfDay;
            return t >= start.Value || t < TimeSpan.FromHours(ActiveHours.EndHour);
        }

        /// <summary>When the window opens, or null for always (or a sunset that is not known).</summary>
        public static TimeSpan? StartOf(string activeFrom, TimeSpan? sunset)
        {
            if (activeFrom == ActiveHours.Sunset) return sunset;
            int hour = HourOf(activeFrom);
            return hour < 0 ? (TimeSpan?)null : TimeSpan.FromHours(hour);
        }

        public static bool NightActive(DateTime local, string nightFrom)
        {
            int hour = HourOf(nightFrom);
            if (hour < 0) return false;
            TimeSpan t = local.TimeOfDay, end = TimeSpan.FromHours(NightComfort.EndHour);
            return hour == 0 ? t < end : t >= TimeSpan.FromHours(hour) || t < end;
        }
    }

    /// <summary>Local time of day. The TV's clock in the service, a fake in tests.</summary>
    public interface IWallClock { DateTime LocalNow { get; } }

    public sealed class SystemWallClock : IWallClock
    {
        public static readonly SystemWallClock Instance = new SystemWallClock();
        public DateTime LocalNow { get { return DateTime.Now; } }
    }

    /// <summary>The most and least one light may show, in percent of full, in linear light.</summary>
    public struct LightLimit
    {
        public int Max, Min;
        public LightLimit(int max, int min) { Max = max; Min = min; }
        public static readonly LightLimit None = new LightLimit(100, 0);
        public bool IsNone { get { return Max >= 100 && Min <= 0; } }
        /// <summary>Only the menu's choices; a floor is never above the max.</summary>
        public static bool IsValid(int max, int min)
        { return Array.IndexOf(Advanced.MaxChoices, max) >= 0 && Array.IndexOf(Advanced.FloorChoices, min) >= 0 && min <= max; }
    }

    /// <summary>
    /// The last passes before a picture is packed, in this order: the black
    /// screen hold, dark scenes, flash limiter, night comfort's dimming, each light's max and floor, then
    /// night comfort's warm whites. Works in linear light on sRGB in and out, and
    /// keeps each colour's hue, except that night comfort turns whites warm. One
    /// instance per session; the time-based passes keep their own state.
    /// </summary>
    public sealed class OutputShaper
    {
        /// <summary>2700 K white, linear RGB with a peak of one.</summary>
        internal static readonly double[] WarmWhite = { 1.0, 0.397, 0.0953 };
        public const double DarkOff = 0.02, DarkOn = 0.03;
        public const double GlowEnter = 0.03, GlowLevel = 0.08, GlowAfterSeconds = 0.5, GlowFadeSeconds = 0.4;
        public const double FlashRise = 0.45, FlashWindowSeconds = 0.12, FlashSpreadSeconds = 0.4;
        /// <summary>A fully black screen keeps the last colours this long, then fades them over BlackFadeSeconds.</summary>
        public const double BlackHoldSeconds = 0.75, BlackFadeSeconds = 2.0;
        /// <summary>The linear peak at or below which a channel reads as black: the bar detector's 6/255.</summary>
        internal static readonly double BlackPeak = Colour.SrgbToLinear(BarDetector.BlackLuma / 255.0);

        private bool[] _off;
        private double[][] _lastHue;
        private double _darkSince = double.NaN, _glowFrom = double.NaN;
        private double _lastNow = double.NaN, _shownMean;
        private bool _limiting;
        private double _flashFrom;
        /// <summary>The last picture that was not black, in linear light, and when the black screen began.</summary>
        private double[][] _lit;
        private double _blackSince = double.NaN, _holdFade;
        /// <summary>How far night comfort has faded in (0 to 1); NaN until the first picture.</summary>
        private double _night = double.NaN;
        private readonly Queue<KeyValuePair<double, double>> _recent = new Queue<KeyValuePair<double, double>>();

        public void Reset()
        {
            _off = null; _darkSince = double.NaN; _glowFrom = double.NaN;
            _lastNow = double.NaN; _limiting = false; _recent.Clear();
            _lit = null; _blackSince = double.NaN;
        }

        /// <summary>Whether this setup changes anything at all. When not, Apply returns its input untouched.</summary>
        public static bool Shapes(string dark, bool flash, bool night, LightLimit[] limits)
        {
            if (dark != Advanced.DarkScenes.Follow || flash || night) return true;
            if (limits != null) foreach (LightLimit l in limits) if (!l.IsNone) return true;
            return false;
        }

        /// <summary>
        /// Shapes one picture. <paramref name="lift"/> and <paramref name="gain"/>
        /// are what produced it, so dark scenes are judged on the picture itself,
        /// not on the Brightness lift. <paramref name="limits"/> has one entry per
        /// channel (or is null). With <paramref name="timed"/> false (the scene
        /// held for the menu) only night comfort and the limits apply.
        /// </summary>
        public double[][] Apply(double[][] srgb, double now, double gain, double lift, string dark, bool flash, bool night,
            LightLimit[] limits, bool timed = true, double[][] source = null)
        {
            if (srgb == null) return null;
            bool fading = timed && _night > 0;
            if (!Shapes(dark, flash, night || fading, limits)) { if (timed) { Reset(); _night = 0; } return srgb; }
            int n = srgb.Length;
            var c = new double[n][];
            for (int i = 0; i < n; i++)
                c[i] = new[] { Colour.SrgbToLinear(srgb[i][0]), Colour.SrgbToLinear(srgb[i][1]), Colour.SrgbToLinear(srgb[i][2]) };
            if (_lastHue == null || _lastHue.Length != n) { _lastHue = new double[n][]; _off = null; }
            for (int i = 0; i < n; i++) if (Peak(c[i]) > 0.004) _lastHue[i] = Normalised(c[i]);

            double nightK = night ? 1 : 0;
            if (timed)
            {
                double dt = double.IsNaN(_lastNow) ? 0 : Math.Max(0, now - _lastNow);
                _lastNow = now;
                // Already on when the lights start: at once. Coming on or going off while they stream: a slow fade.
                if (double.IsNaN(_night)) _night = nightK;
                else _night = night ? Math.Min(1, _night + dt / Advanced.NightComfort.FadeSeconds)
                                    : Math.Max(0, _night - dt / Advanced.NightComfort.FadeSeconds);
                nightK = _night;
                bool glow = dark == Advanced.DarkScenes.Glow;
                // Judged before the hold, so the glow's timer runs from the moment the picture went dark.
                bool pictureDark = glow && MeanSourcePeak(c, gain, lift) < GlowEnter;
                bool holding = dark != Advanced.DarkScenes.Follow && HoldThroughBlack(c, now, gain, lift, source, glow);
                if (dark == Advanced.DarkScenes.Follow) { _lit = null; _blackSince = double.NaN; }
                if (dark == Advanced.DarkScenes.Dark) GoDark(c, gain, lift); else _off = null;
                if (glow) Glow(c, now, pictureDark, holding); else { _darkSince = double.NaN; _glowFrom = double.NaN; }
                if (flash || night) LimitFlash(c, now, dt, source); else { _limiting = false; _recent.Clear(); _shownMean = Mean(c); }
            }
            if (nightK > 0) foreach (double[] x in c) Scale(x, 1 - (1 - Advanced.NightComfort.Scale) * nightK);
            if (limits != null)
                for (int i = 0; i < n && i < limits.Length; i++)
                {
                    LightLimit l = limits[i];
                    if (l.IsNone) continue;
                    double peak = Peak(c[i]), max = l.Max / 100.0, min = l.Min / 100.0;
                    if (peak > max) Scale(c[i], max / peak);
                    // No floor once the picture has faded out (no picture for a while).
                    else if (peak < min && gain > 1e-6)
                    {
                        if (peak > 1e-6) Scale(c[i], min / peak);
                        else { double[] hue = _lastHue[i] ?? WarmWhite; c[i] = new[] { hue[0] * min, hue[1] * min, hue[2] * min }; }
                    }
                }
            if (nightK > 0) foreach (double[] x in c) WarmWhites(x, nightK);
            var result = new double[n][];
            for (int i = 0; i < n; i++)
                result[i] = new[] { Colour.LinearToSrgb(Clamp01(c[i][0])), Colour.LinearToSrgb(Clamp01(c[i][1])), Colour.LinearToSrgb(Clamp01(c[i][2])) };
            return result;
        }

        /// <summary>The picture's own peak before the Brightness lift and gain: the inverse of BrightnessLevels.Curve.</summary>
        internal static double SourcePeak(double shownPeak, double gain, double lift)
        {
            if (!(gain > 1e-6)) return 0;
            double p = Math.Min(1, shownPeak / gain);
            return lift > 1 ? p / (lift - (lift - 1) * p) : p;
        }

        /// <summary>
        /// Moves a white or pale colour toward 2700 K at the same peak, by how
        /// white it is (its smallest channel over its largest), so a strong
        /// colour keeps its hue and a white wall turns warm.
        /// </summary>
        internal static void WarmWhites(double[] x, double amount)
        {
            double peak = Peak(x);
            if (peak < 0.004) return;
            double w = Math.Min(x[0], Math.Min(x[1], x[2])) / peak * amount;
            for (int k = 0; k < 3; k++) x[k] += (WarmWhite[k] * peak - x[k]) * w;
        }

        private void GoDark(double[][] c, double gain, double lift)
        {
            if (_off == null || _off.Length != c.Length) _off = new bool[c.Length];
            for (int i = 0; i < c.Length; i++)
            {
                double p = SourcePeak(Peak(c[i]), gain, lift);
                // Hysteresis: off below 2 %, back on only above 3 %, so it never flickers at the edge.
                if (_off[i] ? p > DarkOn : p < DarkOff) _off[i] = !_off[i];
                if (_off[i]) c[i] = new double[3];
            }
        }

        private static double MeanSourcePeak(double[][] c, double gain, double lift)
        {
            if (c.Length == 0) return 1;
            double sum = 0;
            foreach (double[] x in c) sum += SourcePeak(Peak(x), gain, lift);
            return sum / c.Length;
        }

        /// <summary>
        /// A fully black screen (every channel at or below 6/255 in the picture
        /// itself) keeps the last colours for BlackHoldSeconds, then fades them
        /// over BlackFadeSeconds: to the warm glow when <paramref name="toGlow"/>,
        /// otherwise to the picture. A short black frame between scenes, or an
        /// HDMI source changing format, no longer blinks the lights. A picture
        /// that has faded out (gain zero) is never held. Returns whether the
        /// hold changed this picture.
        /// </summary>
        private bool HoldThroughBlack(double[][] c, double now, double gain, double lift, double[][] source, bool toGlow)
        {
            bool live = gain > 1e-6, black = live && c.Length > 0;
            for (int i = 0; black && i < c.Length; i++)
                black = source != null && i < source.Length
                    ? Math.Max(source[i][0], Math.Max(source[i][1], source[i][2])) <= BarDetector.BlackLuma / 255.0
                    : SourcePeak(Peak(c[i]), gain, lift) <= BlackPeak;
            if (!black)
            {
                _blackSince = double.NaN;
                if (!live) _lit = null;
                else
                {
                    if (_lit == null || _lit.Length != c.Length) _lit = new double[c.Length][];
                    for (int i = 0; i < c.Length; i++) _lit[i] = (double[])c[i].Clone();
                }
                return false;
            }
            if (_lit == null || _lit.Length != c.Length) return false;
            if (double.IsNaN(_blackSince)) _blackSince = now;
            double k = Math.Max(0, now - _blackSince - BlackHoldSeconds) / BlackFadeSeconds;
            if (k >= 1) { _lit = null; return false; }
            _holdFade = k;
            for (int i = 0; i < c.Length; i++)
                for (int k3 = 0; k3 < 3; k3++)
                {
                    double to = toGlow ? WarmWhite[k3] * GlowLevel : c[i][k3];
                    c[i][k3] = _lit[i][k3] + (to - _lit[i][k3]) * k;
                }
            return true;
        }

        private void Glow(double[][] c, double now, bool dark, bool held)
        {
            if (!dark) { _darkSince = double.NaN; _glowFrom = double.NaN; return; }
            if (double.IsNaN(_darkSince)) _darkSince = now;
            // While the black screen hold runs, it fades to the glow itself, and the
            // glow keeps pace, so it is already there when the hold ends.
            if (held) { _glowFrom = now - GlowFadeSeconds * _holdFade; return; }
            if (now - _darkSince < GlowAfterSeconds) return;
            if (double.IsNaN(_glowFrom)) _glowFrom = now;
            double k = Math.Min(1, (now - _glowFrom) / GlowFadeSeconds);
            for (int i = 0; i < c.Length; i++)
                for (int k3 = 0; k3 < 3; k3++)
                    c[i][k3] += (WarmWhite[k3] * GlowLevel - c[i][k3]) * k;
        }

        private void LimitFlash(double[][] c, double now, double dt, double[][] source)
        {
            double mean = Mean(c);
            // A jump is looked for in the picture itself when the sender passes it:
            // a smoothing response has already spread the jump over several
            // packets, and by the time it would count as a flash the lights are
            // most of the way there.
            double seen = source != null ? MeanSrgb(source) : mean;
            while (_recent.Count > 0 && now - _recent.Peek().Key > FlashWindowSeconds) _recent.Dequeue();
            double before = _recent.Count > 0 ? _recent.Peek().Value : seen;
            _recent.Enqueue(new KeyValuePair<double, double>(now, seen));
            // A screen-wide jump: the mean rose by more than FlashRise within the window.
            if (!_limiting && seen - before > FlashRise && mean > _shownMean + 0.05) { _limiting = true; _flashFrom = _shownMean; }
            double shown = mean;
            if (_limiting)
            {
                // From where the lights were to the picture in FlashSpreadSeconds, whatever the size of the jump.
                shown = Math.Min(mean, _shownMean + Math.Max(.05, mean - _flashFrom) * dt / FlashSpreadSeconds);
                if (shown >= mean - 0.01) { _limiting = false; shown = mean; }
                else if (mean > 1e-6) foreach (double[] x in c) Scale(x, shown / mean);
            }
            _shownMean = shown;
        }

        private static double MeanSrgb(double[][] srgb)
        {
            if (srgb.Length == 0) return 0;
            double sum = 0;
            foreach (double[] x in srgb)
                sum += 0.2126 * Colour.SrgbToLinear(x[0]) + 0.7152 * Colour.SrgbToLinear(x[1]) + 0.0722 * Colour.SrgbToLinear(x[2]);
            return sum / srgb.Length;
        }

        private static double Mean(double[][] c)
        {
            if (c.Length == 0) return 0;
            double sum = 0;
            foreach (double[] x in c) sum += 0.2126 * x[0] + 0.7152 * x[1] + 0.0722 * x[2];
            return sum / c.Length;
        }
        private static double Peak(double[] x) { return Math.Max(x[0], Math.Max(x[1], x[2])); }
        private static double[] Normalised(double[] x) { double p = Peak(x); return new[] { x[0] / p, x[1] / p, x[2] / p }; }
        private static void Scale(double[] x, double k) { x[0] *= k; x[1] *= k; x[2] *= k; }
        private static double Clamp01(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
    }

    /// <summary>
    /// Finds black bars from pairs of probe readings, one at the edge where the
    /// sample points sit and one just inside the usual bar depth. An edge
    /// counts as barred once the outer probe has stayed black for 3 s while the
    /// inner one shows picture; it counts as clear again after 1 s of picture
    /// at the outer probe. A frame that is dark at both probes changes nothing,
    /// so a dark scene is never mistaken for bars.
    /// </summary>
    public sealed class BarDetector
    {
        /// <summary>sRGB luma (0 to 255) at or below which a probe reads as black.</summary>
        public const double BlackLuma = 6, LitLuma = 16;
        public const double EnterSeconds = 3, LeaveSeconds = 1;

        private sealed class Edge
        {
            public bool Barred;
            public double Since = double.NaN;
        }
        private readonly Edge _sides = new Edge(), _topBottom = new Edge();

        public bool SideBars { get { return _sides.Barred; } }
        public bool TopBottomBars { get { return _topBottom.Barred; } }

        /// <summary>full, cinema, four_three, or boxed (both).</summary>
        public string Detected
        {
            get
            {
                return _sides.Barred && _topBottom.Barred ? "boxed" : _sides.Barred ? Advanced.PictureShapes.FourThree
                    : _topBottom.Barred ? Advanced.PictureShapes.Cinema : Advanced.PictureShapes.Full;
            }
        }

        public void Reset() { _sides.Barred = _topBottom.Barred = false; _sides.Since = _topBottom.Since = double.NaN; }

        /// <summary>One pair of readings, as sRGB luma 0 to 255. Returns true when the verdict for that edge changed.</summary>
        public bool Feed(bool sides, double outerLuma, double innerLuma, double now)
        {
            Edge e = sides ? _sides : _topBottom;
            bool barLike = outerLuma <= BlackLuma && innerLuma >= LitLuma;
            bool clearLike = outerLuma > BlackLuma;
            bool towardChange = e.Barred ? clearLike : barLike;
            if (!towardChange)
            {
                // A dark frame (both probes black) neither confirms nor clears bars.
                if (e.Barred || !(outerLuma <= BlackLuma && innerLuma < LitLuma)) e.Since = double.NaN;
                return false;
            }
            if (double.IsNaN(e.Since)) e.Since = now;
            if (now - e.Since < (e.Barred ? LeaveSeconds : EnterSeconds)) return false;
            e.Barred = !e.Barred; e.Since = double.NaN;
            return true;
        }

        /// <summary>sRGB luma (0 to 255) of a linear-light colour.</summary>
        public static double Luma(double r, double g, double b)
        { return Colour.LinearToSrgb(0.2126 * r + 0.7152 * g + 0.0722 * b) * 255.0; }
    }
}
