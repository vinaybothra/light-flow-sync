using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace LightFlowSync.Core
{
    public sealed class StreamControl
    {
        private readonly object _gate = new object();
        private bool _enabled;
        private double _holdUntil;
        private string _colourMode;
        private string _responseMode;
        private string _brightness, _preview;
        public StreamControl(bool enabled, string colourMode = ColourModes.Average, string responseMode = ResponseModes.Default,
            string brightness = BrightnessLevels.Default)
        { _enabled = enabled; SetColourMode(colourMode); SetResponseMode(responseMode); SetBrightness(brightness); }
        public bool Enabled { get { lock (_gate) return _enabled; } }
        public string ColourMode { get { lock (_gate) return _colourMode; } }
        public string ResponseMode { get { lock (_gate) return _responseMode; } }
        public string Brightness { get { lock (_gate) return _brightness; } }
        public void SetBrightness(string level)
        {
            if (!BrightnessLevels.IsValid(level)) throw new ConfigurationException("Choose a brightness from the list.");
            lock (_gate) _brightness = level;
        }
        /// <summary>
        /// The level the menu's brightness picker has highlighted, or null. It
        /// is shown only on the scene the lights hold while the menu is open,
        /// and is never saved.
        /// </summary>
        public string PreviewBrightness { get { lock (_gate) return _preview; } }
        public void SetPreviewBrightness(string level)
        {
            if (level != null && !BrightnessLevels.IsValid(level)) throw new ConfigurationException("Choose a brightness from the list.");
            lock (_gate) _preview = level;
        }
        public void SetResponseMode(string mode)
        {
            if (!ResponseModes.IsValid(mode)) throw new ConfigurationException("Unknown response mode.");
            lock (_gate) _responseMode = mode;
        }
        public void SetColourMode(string mode)
        {
            if (!ColourModes.IsValid(mode)) throw new ConfigurationException("Choose Average or Dominant color.");
            lock (_gate) _colourMode = mode;
        }
        public double HoldUntil { get { lock (_gate) return _holdUntil; } }
        public void SetEnabled(bool enabled) { lock (_gate) _enabled = enabled; }

        private string _whenStill = StillActions.Keep;
        /// <summary>A StillActions name: what happens once the picture has been still for a while.</summary>
        public string WhenStill { get { lock (_gate) return _whenStill; } }
        public void SetWhenStill(string action)
        {
            if (!StillActions.IsValid(action)) throw new ConfigurationException("Choose an effect from the list.");
            lock (_gate) _whenStill = action;
        }

        // The Advanced output passes (see OutputShaper). Every change bumps the
        // version, so a scene the menu holds is drawn again with it.
        private string _darkScenes = Advanced.DarkScenes.Follow;
        private bool _flashLimit, _night;
        private Dictionary<string, LightLimit> _limits = new Dictionary<string, LightLimit>(StringComparer.OrdinalIgnoreCase);
        private string _previewLight;
        private LightLimit _previewLimit;
        private int _shapingVersion;
        public int ShapingVersion { get { lock (_gate) return _shapingVersion; } }
        public string DarkScenes { get { lock (_gate) return _darkScenes; } }
        public bool FlashLimit { get { lock (_gate) return _flashLimit; } }
        /// <summary>Whether Night comfort is active now. Set by the service from its wall clock.</summary>
        public bool NightActive { get { lock (_gate) return _night; } }
        public void SetDarkScenes(string value)
        {
            if (!Advanced.DarkScenes.IsValid(value)) throw new ConfigurationException("Choose from the list.");
            lock (_gate) { if (_darkScenes != value) { _darkScenes = value; _shapingVersion++; } }
        }
        public void SetFlashLimit(bool on) { lock (_gate) { if (_flashLimit != on) { _flashLimit = on; _shapingVersion++; } } }
        public void SetNightActive(bool on) { lock (_gate) { if (_night != on) { _night = on; _shapingVersion++; } } }
        private int _dimmerLevel = Advanced.DimmerLevels.Default;
        /// <summary>The dimmer switch's step, in percent of full: scales every light, on top of the Brightness level.</summary>
        public int DimmerLevel { get { lock (_gate) return _dimmerLevel; } }
        public double DimmerScale { get { lock (_gate) return _dimmerLevel / 100.0; } }
        public void SetDimmerLevel(int percent)
        {
            if (!Advanced.DimmerLevels.IsValid(percent)) throw new ConfigurationException("Choose a dimmer level from the list.");
            lock (_gate) { if (_dimmerLevel != percent) { _dimmerLevel = percent; _shapingVersion++; } }
        }
        /// <summary>Each light's limit, keyed by its entertainment service id (Channel.Light).</summary>
        public void SetLightLimits(IDictionary<string, LightLimit> limits)
        {
            var copy = new Dictionary<string, LightLimit>(StringComparer.OrdinalIgnoreCase);
            if (limits != null) foreach (var pair in limits) if (!pair.Value.IsNone) copy[pair.Key] = pair.Value;
            lock (_gate) { _limits = copy; _shapingVersion++; }
        }
        /// <summary>
        /// Shows one light at a limit the menu's picker has highlighted, without
        /// saving it; a null light ends the preview. Like the brightness preview,
        /// only the scene held for the menu uses it.
        /// </summary>
        public void PreviewLightLimit(string light, LightLimit limit)
        {
            lock (_gate)
            {
                if (_previewLight == light && (light == null || _previewLimit.Max == limit.Max && _previewLimit.Min == limit.Min)) return;
                _previewLight = light; _previewLimit = limit; _shapingVersion++;
            }
        }
        /// <summary>One limit per channel, in channel order, or null when no light has one.</summary>
        public LightLimit[] LimitsFor(Channel[] channels, bool withPreview)
        {
            lock (_gate)
            {
                LightLimit[] result = null;
                for (int i = 0; i < channels.Length; i++)
                {
                    string light = channels[i].Light;
                    LightLimit limit;
                    if (withPreview && _previewLight != null && string.Equals(light, _previewLight, StringComparison.OrdinalIgnoreCase)) limit = _previewLimit;
                    else if (string.IsNullOrEmpty(light) || !_limits.TryGetValue(light, out limit)) continue;
                    if (limit.IsNone) continue;
                    if (result == null) { result = new LightLimit[channels.Length]; for (int k = 0; k < result.Length; k++) result[k] = LightLimit.None; }
                    result[i] = limit;
                }
                return result;
            }
        }

        private int[] _highlight = new int[0];
        private double _highlightFrom, _highlightUntil;
        /// <summary>
        /// Flashes these channels white over whatever the stream shows, until
        /// the given time, so a light can be found while it streams.
        /// </summary>
        public void Highlight(int[] channelIds, double now, double until)
        {
            lock (_gate)
            {
                bool same = _highlightUntil > now && _highlight.SequenceEqual(channelIds ?? new int[0]);
                _highlight = (channelIds ?? new int[0]).ToArray();
                if (!same) _highlightFrom = now;
                _highlightUntil = until;
            }
        }
        public void ClearHighlight() { lock (_gate) { _highlight = new int[0]; _highlightUntil = 0; } }
        /// <summary>The channels to flash at this moment, and whether they are lit now (2 flashes a second).</summary>
        public int[] Highlighted(double now, out bool lit)
        {
            lock (_gate)
            {
                lit = false;
                if (_highlightUntil <= now || _highlight.Length == 0) return null;
                lit = ((long)Math.Floor((now - _highlightFrom) * 4)) % 2 == 0;
                return _highlight;
            }
        }
        public void Hold(double now, double seconds)
        {
            if (!SyncConfiguration.Finite(seconds)) throw new ArgumentException("Invalid hold duration.");
            lock (_gate) _holdUntil = now + Math.Max(0, Math.Min(60, seconds));
        }
    }

    public sealed class SenderStats
    {
        public long Sent { get; internal set; }
        public long Fresh { get; internal set; }
        public long Repeated { get; internal set; }
        public long Idle { get; internal set; }
        public long Late { get; internal set; }
        public double StartedAt { get; internal set; }
        public double EndedAt { get; internal set; }
        public double TotalAgeSeconds { get; internal set; }
        public double MaxAgeSeconds { get; internal set; }
        public double TotalPublicationAgeSeconds { get; internal set; }
        public double WorstSendMs { get; internal set; }
        /// <summary>Why the loop ended: see <see cref="SessionEnd"/>.</summary>
        public string EndReason { get; internal set; } = SessionEnd.Stopped;
        /// <summary>When it ended because the picture was still: the picture at that moment.</summary>
        internal EdgeFrame StillFrame { get; set; }
        public string Describe(double now)
        {
            double elapsed = Math.Max(1e-6, (EndedAt > 0 ? EndedAt : now) - StartedAt);
            long carried = Fresh + Repeated;
            return string.Format(CultureInfo.InvariantCulture,
                "sent={0:F1}Hz new_frames={1} repeated={2} idle={3} call_age_mean={4:F1}ms call_age_max={5:F1}ms late={6} worst_send={7:F1}ms publication_age_mean={8:F1}ms",
                Sent / elapsed, Fresh, Repeated, Idle, carried == 0 ? 0 : TotalAgeSeconds / carried * 1000,
                MaxAgeSeconds * 1000, Late, WorstSendMs, carried == 0 ? 0 : TotalPublicationAgeSeconds / carried * 1000);
        }
    }

    public static class SessionEnd
    {
        /// <summary>Stopped: cancelled or switched off. Released: no picture for a long time.
        /// Still: the picture stopped moving. Taken: another app now streams to the lights.
        /// Lost: the bridge ended the stream by itself.
        /// Schedule: the active hours ended. Switch: Off was pressed on the chosen dimmer switch.</summary>
        public const string Stopped = "stopped", Released = "released", Still = "still", Taken = "taken", Lost = "lost", Schedule = "schedule",
            Switch = "switch";
    }

    /// <summary>
    /// Runs on the streaming thread. Monotonic absolute deadlines enforce the
    /// send cap without adding sleeps after work. Python's current default is
    /// arrival-driven with 5 Hz keepalives; send_on_arrival=false sends every
    /// 40 ms. A stall never produces catch-up bursts. The experimental response
    /// overrides arrival-driven sending with a continuous 25 Hz colour follower.
    /// </summary>
    public sealed class SenderLoop
    {
        private readonly ISyncClock _clock;
        private readonly double _stillSeconds;
        public SenderLoop(ISyncClock clock = null, double stillSeconds = StillActions.StillSeconds)
        { _clock = clock ?? MonotonicClock.Instance; _stillSeconds = stillSeconds; }

        /// <summary>Whether two pictures differ by more than the still tolerance anywhere.</summary>
        internal static bool Moved(EdgeFrame a, EdgeFrame b)
        {
            if (a == null || b == null) return a != b;
            if (a.HCount != b.HCount || a.VCount != b.VCount || a.HasBottom != b.HasBottom || a.Rgb.Length != b.Rgb.Length) return true;
            byte[] x = a.Rgb, y = b.Rgb;
            for (int c = 0; c < x.Length; c++)
                if (Math.Abs(x[c] - y[c]) > StillActions.Tolerance) return true;
            return false;
        }

        /// <summary>The packet with the highlighted channels drawn over it, or the packet itself.</summary>
        internal static byte[] WithHighlight(byte[] message, StreamControl control, double now)
        {
            int[] channels = control.Highlighted(now, out bool lit);
            if (channels == null || message == null) return message;
            byte[] copy = (byte[])message.Clone();
            byte level = lit ? (byte)0xB3 : (byte)0;
            for (int at = HueStreamEncoder.HeaderSize; at + HueStreamEncoder.ChannelRecordSize <= copy.Length; at += HueStreamEncoder.ChannelRecordSize)
                if (Array.IndexOf(channels, (int)copy[at]) >= 0)
                    for (int b = 1; b < 7; b++) copy[at + b] = level;
            return copy;
        }

        public SenderStats Run(IDtlsSession transport, FrameMailbox frames, Channel[] channels,
                               string areaId, OutputSettings output, StreamControl control,
                               CancellationToken token, Action<string> log = null, Action firstSent = null, Action<string> lightColours = null,
                               Func<double, string> watch = null, LatencyMeter latency = null)
        {
            var stats = new SenderStats { StartedAt = _clock.Now };
            var encoder = new HueStreamEncoder(areaId, channels.Select(c => c.ChannelId).ToArray());
            // The colours shown in the menu are in channel ID order, like the area layout.
            int[] colourOrder = Enumerable.Range(0, channels.Length).OrderBy(i => channels[i].ChannelId).ToArray();
            char[] colourText = new char[Math.Max(0, channels.Length * 7 - 1)];
            ZoneMap map = null;
            DominantColourMap dominant = null;
            string lastMode = null;
            string lastResponse = null;
            var response = new OutputColourResponse();
            double[][] targets = null;
            double period = 1.0 / output.RateHz, keepalive = 1.0 / output.KeepaliveHz;
            double lastSend = _clock.Now - period, lastPoll = _clock.Now;
            double nextStats = _clock.Now + output.StatsIntervalSeconds;
            double nextColours = _clock.Now;
            long lastSequence = -1;
            // Captures missed while the menu held the lights, or while no picture
            // came, were never meant to be sent, so the latency meter does not count them.
            bool countGaps = false;
            byte[] lastMessage = null;
            byte[] black = null;
            // What the last picture sent was made from. When the menu starts
            // holding the lights, the held scene is kept without its brightness
            // level, so the menu can show it at another one.
            EdgeFrame lastFrame = null;
            double lastFade = 1;
            string lastLevel = BrightnessLevels.Default;
            double[][] held = null;
            string heldLevel = null;
            bool wasHolding = false;
            int heldVersion = -1;
            double heldDimmer = 1;
            var shaper = new OutputShaper();
            int limitsVersion = -1;
            LightLimit[] limits = null;
            // The picture the still timer compares against, and when it was first seen.
            EdgeFrame stillFrame = null;
            double stillSince = _clock.Now;
            try
            {
                while (!token.IsCancellationRequested && control.Enabled)
                {
                    EdgeFrame pending = frames.Latest;
                    string responseMode = control.ResponseMode;
                    double tickPeriod = ResponseModes.IsClocked(responseMode) ? .040 : period;
                    double due = lastSend + tickPeriod;
                    if (!ResponseModes.IsClocked(responseMode) && output.SendOnArrival && (pending == null || pending.Sequence == lastSequence))
                        _clock.WaitUntil(lastSend + keepalive, token, frames.Changed);
                    _clock.WaitUntil(due, token);
                    if (!control.Enabled) break;

                    double now = _clock.Now;
                    bool holding = control.HoldUntil > now;
                    EdgeFrame frame = holding ? null : frames.Latest;
                    bool release = false;
                    // For the latency meter: the picture this packet shows for the first time, and captures it skipped.
                    EdgeFrame firstSend = null;
                    long skipped = 0;
                    if (holding)
                    {
                        // Before the reset below discards it.
                        if (!wasHolding && lastFrame != null)
                        {
                            held = HeldScene(map, dominant, response, lastFrame, lastMode, lastResponse);
                            heldLevel = lastLevel;
                            heldVersion = control.ShapingVersion;
                            heldDimmer = control.DimmerScale;
                        }
                        response.Reset(); targets = null;
                        countGaps = false;
                        if (lastMessage == null)
                        {
                            if (black == null) black = (byte[])encoder.EncodeBlack().Clone();
                            lastMessage = black;
                        }
                        // The menu's highlighted level, or the saved one. Until either
                        // differs from the level already shown, the last packet repeats
                        // unchanged.
                        string shown = control.PreviewBrightness ?? control.Brightness;
                        int version = control.ShapingVersion;
                        // A dimmer switch press counts with the menu open too. A brightness
                        // being previewed is shown at full dimmer level, because choosing it
                        // sets the dimmer back to 100 %.
                        double dimmer = control.PreviewBrightness != null ? 1 : control.DimmerScale;
                        if (held != null && (shown != heldLevel || version != heldVersion || dimmer != heldDimmer))
                        {
                            double heldGain = lastFade * BrightnessLevels.Scale(shown) * dimmer, heldLift = BrightnessLevels.Lift(shown);
                            lastMessage = encoder.Encode(shaper.Apply(BrightnessLevels.Render(held, heldGain, heldLift), now, heldGain, heldLift,
                                control.DarkScenes, control.FlashLimit, control.NightActive, control.LimitsFor(channels, true), timed: false));
                            heldLevel = shown; heldVersion = version; heldDimmer = dimmer;
                        }
                        stats.Idle++;
                    }
                    else if (frame == null)
                    {
                        response.Reset(); targets = null;
                        if (black == null) black = (byte[])encoder.EncodeBlack().Clone();
                        lastMessage = black;
                        lastFrame = null;
                        countGaps = false;
                        stats.Idle++;
                    }
                    else
                    {
                        double age = Math.Max(0, now - frame.CapturedAt);
                        bool fresh = frame.Sequence != lastSequence;
                        if (fresh) { stats.Fresh++; firstSend = frame; if (countGaps && frame.Sequence > lastSequence + 1) skipped = frame.Sequence - lastSequence - 1; }
                        else stats.Repeated++;
                        stats.TotalAgeSeconds += age;
                        stats.TotalPublicationAgeSeconds += Math.Max(0, now - frame.PublishedAt);
                        stats.MaxAgeSeconds = Math.Max(stats.MaxAgeSeconds, age);
                        if (age > period) stats.Late++;
                        lastSequence = frame.Sequence;
                        countGaps = true;
                        frames.Acknowledge(lastSequence);
                        if (map == null || map.HCount != frame.HCount || map.VCount != frame.VCount || map.HasBottom != frame.HasBottom)
                        {
                            map = new ZoneMap(channels, frame.HCount, frame.VCount, output.Sigma, output.BlendInLinear, output.Fit,
                                frame.HasBottom);
                            dominant = null;
                            response.Reset(); targets = null;
                            log?.Invoke(map.Describe());
                        }
                        // Read once per send, so a change in the menu applies to the
                        // next packet without reconnecting or disturbing the response.
                        string brightness = control.Brightness;
                        double fade = Gain(output, age), gain = fade * BrightnessLevels.Scale(brightness) * control.DimmerScale;
                        double lift = BrightnessLevels.Lift(brightness);
                        string mode = control.ColourMode;
                        responseMode = control.ResponseMode;
                        if (mode != lastMode || responseMode != lastResponse)
                        {
                            dominant = null; lastMode = mode; lastResponse = responseMode;
                            response = new OutputColourResponse(responseMode == ResponseModes.Fast); targets = null;
                            log?.Invoke("Response: " + responseMode + "; colour=" + mode);
                        }
                        bool clocked = ResponseModes.IsClocked(responseMode);
                        if (!clocked || fresh || targets == null)
                        {
                            if (mode == ColourModes.Dominant && frame.Palettes != null)
                            {
                                if (dominant == null) dominant = new DominantColourMap(map);
                                targets = dominant.Apply(frame, clocked ? 1 : gain, responseMode == ResponseModes.Current,
                                    clocked ? 1 : lift);
                            }
                            else
                            {
                                dominant = null;
                                targets = map.ApplyRgb(responseMode == ResponseModes.Current ? frame.Rgb : frame.RawRgb ?? frame.Rgb,
                                    clocked ? 1 : gain, clocked ? 1 : lift);
                            }
                        }
                        // A clocked response follows the unlifted targets; its output takes the lift and gain.
                        int version = control.ShapingVersion;
                        if (version != limitsVersion) { limits = control.LimitsFor(channels, false); limitsVersion = version; }
                        lastMessage = encoder.Encode(shaper.Apply(clocked ? response.Apply(targets, fresh, now, gain, lift) : targets,
                            now, gain, lift, control.DarkScenes, control.FlashLimit, control.NightActive, limits, source: clocked ? targets : null));
                        lastFrame = frame; lastFade = fade; lastLevel = brightness;
                        release = output.ReleaseAfterIdleSeconds > 0 && age > output.ReleaseAfterIdleSeconds;
                        if (release) stats.EndReason = SessionEnd.Released;
                        if (fresh && Moved(stillFrame, frame)) { stillFrame = frame; stillSince = now; }
                        // Only a current picture can be still: a capture that stopped
                        // delivering frames is idle, and the timer starts again.
                        if (age > output.IdleAfterSeconds) { stillFrame = null; stillSince = now; }
                    }
                    // Time with the menu open does not count as a still picture.
                    if (holding || frame == null) { stillFrame = null; stillSince = now; }
                    if (!holding) { held = null; heldVersion = -1; }
                    wasHolding = holding;

                    // Check cancellation again after mapping: off must not send
                    // one more picture just because it arrived during the blend.
                    token.ThrowIfCancellationRequested();
                    if (!control.Enabled) break;
                    lastSend = _clock.Now;
                    byte[] message = WithHighlight(lastMessage, control, lastSend);
                    transport.Send(message);
                    stats.Sent++;
                    latency?.Sent(lastSend, firstSend, skipped);
                    // Snapshot only packets that actually reached Send. Sort anonymous
                    // records by channel ID to match the area layout; at most 4 Hz.
                    if (lightColours != null && _clock.Now >= nextColours)
                    {
                        lightColours(LightColours(message, colourOrder, colourText));
                        nextColours = _clock.Now + .25;
                    }
                    stats.WorstSendMs = Math.Max(stats.WorstSendMs, (_clock.Now - lastSend) * 1000);
                    if (stats.Sent == 1) firstSent?.Invoke();
                    if (release) break;
                    if (stillFrame != null && control.WhenStill != StillActions.Keep && _clock.Now - stillSince >= _stillSeconds)
                    {
                        stats.EndReason = SessionEnd.Still; stats.StillFrame = stillFrame;
                        log?.Invoke("The picture has been still for " + _stillSeconds.ToString("F0", CultureInfo.InvariantCulture) + " s.");
                        break;
                    }
                    string verdict = watch?.Invoke(_clock.Now);
                    if (verdict != null) { stats.EndReason = verdict; break; }
                    if (_clock.Now - lastPoll >= 1)
                    {
                        transport.Poll();
                        lastPoll = _clock.Now;
                    }
                    if (_clock.Now >= nextStats)
                    {
                        log?.Invoke(stats.Describe(_clock.Now));
                        nextStats = _clock.Now + output.StatsIntervalSeconds;
                    }
                }
            }
            finally { stats.EndedAt = _clock.Now; log?.Invoke(stats.Describe(_clock.Now)); }
            return stats;
        }

        /// <summary>
        /// The colours of the last picture sent, in linear light before fade and
        /// brightness level, from whichever stage produced them: the clocked
        /// response's follower, the Dominant selection, or the Average blend of
        /// that frame. Null when the stage has no picture.
        /// </summary>
        private static double[][] HeldScene(ZoneMap map, DominantColourMap dominant, OutputColourResponse response,
            EdgeFrame frame, string colourMode, string responseMode)
        {
            if (ResponseModes.IsClocked(responseMode)) return response.Linear();
            if (colourMode == ColourModes.Dominant && frame.Palettes != null && dominant != null) return dominant.Linear();
            return map?.ApplyLinearRgb(responseMode == ResponseModes.Current ? frame.Rgb : frame.RawRgb ?? frame.Rgb);
        }

        private const string Hex = "0123456789ABCDEF";

        /// <summary>
        /// "RRGGBB,RRGGBB,..." from the high bytes of each channel's colour in the
        /// packet, in the given order, written into a buffer kept for the session.
        /// </summary>
        internal static string LightColours(byte[] message, int[] order, char[] text)
        {
            for (int i = 0; i < order.Length; i++)
            {
                int at = HueStreamEncoder.HeaderSize + order[i] * HueStreamEncoder.ChannelRecordSize + 1, to = i * 7;
                if (i > 0) text[to - 1] = ',';
                for (int k = 0; k < 3; k++)
                {
                    byte value = message[at + k * 2];
                    text[to + k * 2] = Hex[value >> 4];
                    text[to + k * 2 + 1] = Hex[value & 15];
                }
            }
            return new string(text);
        }


        public static double Gain(OutputSettings output, double age)
        {
            double stale = age - output.IdleAfterSeconds;
            double fadeSeconds = Math.Max(1e-3, output.IdleFadeMs / 1000);
            return stale <= 0 ? output.Brightness
                : stale >= fadeSeconds ? 0 : output.Brightness * (1 - stale / fadeSeconds);
        }
    }
}
