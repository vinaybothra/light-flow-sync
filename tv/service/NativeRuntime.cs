using System;
using System.Globalization;
using System.Net.Http;
using System.Threading;
using LightFlowSync.Core;

namespace LightFlowSync.Service
{
    /// <summary>One bridge's workers. Replacement requires a complete stop.</summary>
    sealed class NativeRuntime
    {
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private readonly FrameMailbox _frames = new FrameMailbox();
        private readonly Thread _capture, _sender, _power, _chores;
        private readonly object _stopGate = new object();
        private volatile string _captureTiming = "";
        /// <summary>False while the TV reports standby; unknown counts as on.</summary>
        private volatile bool _tvOn = true;
        public NativeSyncService Sync { get; }
        public CancellationToken Token { get { return _stop.Token; } }
        public string CaptureTiming { get { return _captureTiming; } }
        public CaptureHealth CaptureHealth { get; }

        public NativeRuntime(SyncConfiguration config, Action<SyncConfiguration> save, Action<string> log)
        {
            Sync = new NativeSyncService(config, _frames, save, log);
            CaptureHealth = new CaptureHealth(() => Sync.Control.HoldUntil > MonotonicClock.Instance.Now);
            Sync.Hold(8);
            _sender = new Thread(() => Sync.Run(_stop.Token)) { IsBackground = true, Name = "huesync-stream" };
            // Finding lights, health and scenes: bridge reads the stream never waits for.
            _chores = new Thread(() =>
            {
                try { Sync.RunChores(_stop.Token); }
                catch (OperationCanceledException) { }
                catch (Exception ex) { log("Light requests stopped (" + ex.GetType().Name + ")."); }
            }) { IsBackground = true, Name = "huesync-lights" };
            _capture = new Thread(() =>
            {
                double started = MonotonicClock.Instance.Now;
                bool first = true;
                while (!_stop.IsCancellationRequested)
                {
                    try
                    {
                        Sampler.Run((h, v, rgb, palettes, raw, captureStarted, captureReturned, hasBottom) =>
                        {
                            bool usable = _frames.Publish(h, v, rgb, captureStarted,
                                config.Input.RepairUnwrittenZones, palettes, raw,
                                captureReturned, MonotonicClock.Instance.Now, hasBottom);
                            if (usable && first)
                            {
                                first = false;
                                _captureTiming = "capture wait " + (MonotonicClock.Instance.Now - started)
                                    .ToString("F1", CultureInfo.InvariantCulture) + "s";
                                log("Startup " + _captureTiming);
                            }
                            return usable;
                        }, (kind, message) => log(kind + ": " + message), _stop.Token,
                            () => CapturePace.For(Sync.Control.Enabled, Sync.State, _tvOn),
                            () => Sync.Control.ColourMode == ColourModes.Dominant, CaptureHealth,
                            Sync.NeedsBottomZones, () => Sync.PictureShape);
                    }
                    catch (Exception ex)
                    {
                        // For example the loader itself is missing or refused.
                        CaptureHealth.MarkUnavailable();
                        log("Capture failed (" + ex.GetType().Name + ").");
                    }
                    // Neither source works on this TV: nothing changes until the service restarts.
                    if (Sampler.CaptureMissing) { _stop.Token.WaitHandle.WaitOne(); break; }
                    if (_stop.Token.WaitHandle.WaitOne(5000)) break;
                }
            }) { IsBackground = true, Name = "huesync-capture" };
            // The TV's own device API, on this TV only. Nothing leaves the TV.
            // Asked only while sync is on: with it off, standby changes nothing.
            _power = new Thread(() =>
            {
                using (var http = new HttpClient { Timeout = TimeSpan.FromMilliseconds(800) })
                    while (!_stop.Token.WaitHandle.WaitOne(1000))
                    {
                        if (!Sync.Control.Enabled) continue;
                        bool? on = null;
                        try { on = TvPower.Parse(http.GetStringAsync(TvPower.Url).Result); }
                        catch (Exception) { /* not answering: leave the state as it was */ }
                        if (!on.HasValue) continue;
                        _tvOn = on.Value;
                        Sync.SetTvPower(on.Value);
                    }
            }) { IsBackground = true, Name = "huesync-power" };
            _sender.Start(); _capture.Start(); _power.Start(); _chores.Start();
        }

        public bool Stop(bool persistOff = true)
        {
            lock (_stopGate)
            {
                if (persistOff) Sync.SetEnabled(false);
                _stop.Cancel(); _frames.Wake(); Sampler.Stop();
                bool senderStopped = _sender.Join(11000);
                bool captureStopped = _capture.Join(1000);
                _power.Join(1000);
                _chores.Join(1000);
                // Never dispose a mailbox beneath a still-blocked native call.
                return senderStopped && captureStopped;
            }
        }
    }
}
