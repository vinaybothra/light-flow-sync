using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace LightFlowSync.Core
{
    /// <summary>Owns the bridge session and light restoration, entirely off Tizen.</summary>
    /// <summary>Another app is streaming to the lights. Not an error: sync waits and starts once they are free.</summary>
    public sealed class AreaBusyException : BridgeException
    {
        public AreaBusyException(string message) : base(message) { }
    }

    public sealed partial class NativeSyncService
    {
        private readonly SyncConfiguration _config;
        private readonly FrameMailbox _frames;
        private readonly ISyncClock _clock;
        private readonly Action<SyncConfiguration> _save;
        private readonly Action<string> _log;
        private readonly Func<BridgeSettings, BridgeTrust, IBridgeClient> _makeBridge;
        private readonly Func<BridgeSettings, CancellationToken, IDtlsSession> _connect;
        private readonly Func<string, bool, CancellationToken, string> _discover;
        // The cloud lookup is asked at most once an hour while reconnecting.
        private const double CloudLookupSeconds = 3600;
        private double _cloudNext = double.NegativeInfinity;
        private readonly object _gate = new object();
        private CancellationTokenSource _session;
        private volatile string _state = "waiting";
        private volatile string _error = "";
        private sealed class LightSnapshot
        {
            public readonly string AreaId, Colours;
            public LightSnapshot(string areaId, string colours) { AreaId = areaId; Colours = colours; }
        }
        private volatile LightSnapshot _lightColours;
        public string LightColours
        {
            get
            {
                lock (_gate)
                {
                    var snapshot = _lightColours;
                    return Control.Enabled && State == "streaming" && snapshot != null && snapshot.AreaId == _config.Area.Id
                        ? snapshot.Colours : "";
                }
            }
        }
        private volatile string _settingsWarning = "";
        private volatile string _startupReport = "";
        private volatile string _shutdownReport = "";
        private volatile string _areasJson = "[]", _areasError = "";
        private EntertainmentArea[] _areas = new EntertainmentArea[0];
        // The streaming room's channels, null until a session has read them.
        private volatile Channel[] _channels;
        private sealed class BottomNeed
        {
            public readonly Channel[] Channels; public readonly int HCount, VCount; public readonly bool Needed;
            public BottomNeed(Channel[] channels, int h, int v, bool needed) { Channels = channels; HCount = h; VCount = v; Needed = needed; }
        }
        private volatile BottomNeed _bottomNeed;
        private int _areaRevision;
        private volatile bool _tvStandby;
        private readonly Action<Action> _background;

        /// <summary>
        /// The lights while the picture is still: the snapshot taken before sync
        /// first changed them, kept so that the effect playing now is never
        /// mistaken for the owner's own light state.
        /// </summary>
        private sealed class Kept
        {
            public readonly string AreaId; public readonly IReadOnlyList<string> Ids; public readonly IReadOnlyList<JObject> Previous;
            public readonly EdgeFrame Frame; public readonly int Revision;
            public Kept(string areaId, IReadOnlyList<string> ids, IReadOnlyList<JObject> previous, EdgeFrame frame, int revision)
            { AreaId = areaId; Ids = ids; Previous = previous; Frame = frame; Revision = revision; }
        }
        private volatile Kept _kept;
        /// <summary>
        /// The snapshot of a session that lost the bridge and could not give the
        /// lights back. The next session of that area keeps it instead of taking
        /// a new one, which would capture sync's own colours as the owner's.
        /// </summary>
        private volatile Kept _unrestored;

        public StreamControl Control { get; }
        public string State { get { return _state; } }
        public string Error { get { return _error; } }
        public string SettingsWarning { get { return _settingsWarning; } }
        public string StartupReport { get { return _startupReport; } }
        public string ShutdownReport { get { return _shutdownReport; } }
        public string AreaName { get { lock (_gate) return _config.Area.Name ?? "Entertainment area"; } }
        public string AreaId { get { lock (_gate) return _config.Area.Id; } }
        public string AreasJson { get { return _areasJson; } }
        public string AreasError { get { return _areasError; } }
        public string WhenTvOff { get { lock (_gate) return _config.Tv.WhenTvOff; } }
        public string TvOffScene { get { lock (_gate) return _config.Tv.TvOffScene; } }
        public string TvOffSceneName { get { lock (_gate) return _config.Tv.TvOffSceneName; } }
        public string WhenStill { get { return Control.WhenStill; } }
        public bool Receiving
        {
            get { EdgeFrame frame = _frames.Latest; return frame != null && _clock.Now - frame.CapturedAt <= _config.Output.IdleAfterSeconds; }
        }

        public NativeSyncService(SyncConfiguration config, FrameMailbox frames,
            Action<SyncConfiguration> save, Action<string> log = null, ISyncClock clock = null,
            Func<BridgeSettings, BridgeTrust, IBridgeClient> makeBridge = null,
            Func<BridgeSettings, CancellationToken, IDtlsSession> connect = null,
            Func<string, bool, CancellationToken, string> discover = null, Action<Action> background = null, IWallClock wall = null)
        {
            _wall = wall ?? SystemWallClock.Instance;
            config.Validate();
            _config = config; _frames = frames; _save = save ?? throw new ArgumentNullException(nameof(save));
            _clock = clock ?? MonotonicClock.Instance;
            _log = log ?? (_ => { });
            _makeBridge = makeBridge ?? ((settings, trust) => new BridgeClient(settings, trust, _log));
            _connect = connect ?? ((settings, token) => DtlsClient.Connect(settings, token));
            _discover = discover ?? BridgeDiscovery.Find;
            _background = background ?? (work => ThreadPool.QueueUserWorkItem(_ => work()));
            Control = new StreamControl(config.Output.Enabled, config.Tv.ColourMode, config.Tv.ResponseMode, config.Tv.Brightness);
            Control.SetWhenStill(config.Tv.WhenStill);
            Control.SetDarkScenes(config.Tv.DarkScenes);
            Control.SetFlashLimit(config.Tv.FlashLimit == Advanced.FlashLimit.On);
            ApplyLightLimits();
            UpdateSchedule(true);
        }

        /// <summary>
        /// Whether the streaming room has a light along the bottom edge of an
        /// hCount x vCount capture (see ZoneMap.NeedsBottom). True until a session
        /// has read the room, so nothing is skipped before its lights are known.
        /// Both picture sources ask: the colour sampler to skip reading that edge,
        /// screen capture to keep it out of the mapping.
        /// </summary>
        public bool NeedsBottomZones(int hCount, int vCount)
        {
            Channel[] channels = _channels;
            if (channels == null || channels.Length == 0) return true;
            BottomNeed cached = _bottomNeed;
            if (cached != null && cached.Channels == channels && cached.HCount == hCount && cached.VCount == vCount)
                return cached.Needed;
            bool needed = ZoneMap.NeedsBottom(channels, hCount, vCount, _config.Output.Fit);
            _bottomNeed = new BottomNeed(channels, hCount, vCount, needed);
            return needed;
        }

        public void SetResponseMode(string mode)
        {
            lock (_gate)
            {
                if (mode == Control.ResponseMode) return;
                Control.SetResponseMode(mode);
                _config.Tv.ResponseMode = mode;
                _frames.Wake();
                _log("Response mode: " + mode + " (output-clocked uses continuous 25 Hz)");
                try { _save(_config); _settingsWarning = ""; }
                catch (Exception) { _settingsWarning = "The response choice could not be saved; a restart may reset it."; }
            }
        }

        public void SetColourMode(string mode)
        {
            // Live change: no DTLS disconnect, area restart or new light snapshot.
            lock (_gate)
            {
                if (mode == Control.ColourMode) return;
                Control.SetColourMode(mode);
                _config.Tv.ColourMode = mode;
                _frames.Wake();
                try { _save(_config); _settingsWarning = ""; }
                catch (Exception) { _settingsWarning = "The color choice could not be saved; a restart may reset it."; }
            }
        }

        public void SetBrightness(string level)
        {
            // Live change, like the colour mode: the sender reads it per packet.
            lock (_gate)
            {
                if (level == Control.Brightness) return;
                Control.SetBrightness(level);
                _config.Tv.Brightness = level;
                _frames.Wake();
                _log("Brightness: " + level);
                try { _save(_config); _settingsWarning = ""; }
                catch (Exception) { _settingsWarning = "The brightness choice could not be saved; a restart may reset it."; }
            }
        }

        /// <summary>
        /// The TV's power state, from TvPower. Standby ends the session with the
        /// owner's choice and keeps a new one from starting, because the sampler
        /// still returns frames while the screen is off. On lets sync resume.
        /// </summary>
        public void SetTvPower(bool on)
        {
            CancellationTokenSource cancel = null;
            lock (_gate)
            {
                if (on != _tvStandby) return;
                _tvStandby = !on;
                _log(on ? "TV is on." : "TV is turning off.");
                if (!on) { _lightColours = null; cancel = _session; }
            }
            try { cancel?.Cancel(); }
            catch (ObjectDisposedException) { }
            if (!on) StopFinding();
            _frames.Wake();
        }

        /// <summary>
        /// Chooses what the lights do when the TV turns off. Read only when a
        /// session ends, so it never interrupts streaming.
        /// </summary>
        public void SetWhenTvOff(string action)
        {
            if (!TvOffActions.IsValid(action)) throw new ConfigurationException("Choose what the lights do from the list.");
            lock (_gate)
            {
                if (action == _config.Tv.WhenTvOff) return;
                _config.Tv.WhenTvOff = action;
                _log("When the TV turns off: " + action);
                try { _save(_config); _settingsWarning = ""; }
                catch (Exception) { _settingsWarning = "The choice for when the TV turns off could not be saved; a restart may reset it."; }
            }
        }

        /// <summary>
        /// Chooses the scene recalled when the TV turns off. It must be one of
        /// the scenes last listed for the area, which also gives its name.
        /// </summary>
        public void SetTvOffScene(string id)
        {
            string name = null;
            foreach (JToken scene in ParseJsonArray(ScenesJson))
                if (string.Equals((string)scene["id"], id, StringComparison.OrdinalIgnoreCase)) name = (string)scene["name"];
            if (!TvSettings.IsResourceId(id) || name == null)
                throw new ConfigurationException("That scene is unavailable. Open the list again.");
            lock (_gate)
            {
                if (string.Equals(id, _config.Tv.TvOffScene, StringComparison.OrdinalIgnoreCase) && name == _config.Tv.TvOffSceneName) return;
                _config.Tv.TvOffScene = id;
                _config.Tv.TvOffSceneName = name;
                try { _save(_config); _settingsWarning = ""; }
                catch (Exception) { _settingsWarning = "The scene for when the TV turns off could not be saved; a restart may reset it."; }
            }
        }

        /// <summary>Chooses what plays while the picture is still. Read by the sender on every packet.</summary>
        public void SetWhenStill(string action)
        {
            if (!StillActions.IsValid(action)) throw new ConfigurationException("Choose an effect from the list.");
            lock (_gate)
            {
                if (action == _config.Tv.WhenStill) return;
                Control.SetWhenStill(action);
                _config.Tv.WhenStill = action;
                _log("When the picture is still: " + action);
                try { _save(_config); _settingsWarning = ""; }
                catch (Exception) { _settingsWarning = "The choice for a still picture could not be saved; a restart may reset it."; }
            }
            _frames.Wake();
        }

        private static JArray ParseJsonArray(string json)
        {
            try { return string.IsNullOrEmpty(json) ? new JArray() : JArray.Parse(json); }
            catch (Exception) { return new JArray(); }
        }

        /// <summary>
        /// Shows the scene the menu holds at <paramref name="level"/> without
        /// saving anything; null returns it to the saved level. Only a held
        /// scene uses it.
        /// </summary>
        public void PreviewBrightness(string level)
        {
            if (level == Control.PreviewBrightness) return;
            Control.SetPreviewBrightness(level);
            _frames.Wake();
        }

        public void SetEnabled(bool enabled)
        {
            CancellationTokenSource cancel = null;
            lock (_gate)
            {
                _config.Output.Enabled = enabled;
                Control.SetEnabled(enabled);
                if (!enabled) { _lightColours = null; cancel = _session; }
            }
            // Cancellation can invoke HttpClient callbacks; do not run those
            // while holding the same gate a TLS pin persistence callback needs.
            try { cancel?.Cancel(); }
            catch (ObjectDisposedException) { /* the session already ended */ }
            _frames.Wake();
            // Begin release before doing synchronous Preference serialization
            // and storage. A slow save must not hold the network session open.
            lock (_gate)
            {
                try { _save(_config); _settingsWarning = ""; }
                catch (Exception)
                {
                    _settingsWarning = "The power setting could not be saved; a restart may reset it.";
                }
            }
        }

        public void Hold(double seconds)
        {
            Control.Hold(_clock.Now, seconds);
            _frames.Wake();
        }

        /// <summary>Run off the platform event thread; listing areas never takes light ownership.</summary>
        public void RefreshAreas(CancellationToken token)
        {
            try
            {
                using (IBridgeClient bridge = _makeBridge(_config.Bridge, CreateTrust()))
                {
                    bridge.VerifyIdentity(token);
                    EntertainmentArea[] areas = EntertainmentArea.FromBridge(bridge.Areas(token));
                    lock (_gate)
                    {
                        _areas = areas;
                        _areasJson = EntertainmentArea.WriteList(areas);
                        _areasError = areas.Length == 0 ? "No usable entertainment areas. Create one in the Hue app." : "";
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                _areasError = ex is BridgeException || ex is BridgeIdentityException
                    ? ex.Message : "Could not load entertainment areas. Try again.";
            }
        }

        public void SelectArea(string id)
        {
            CancellationTokenSource cancel;
            lock (_gate)
            {
                EntertainmentArea selected = Array.Find(_areas, a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));
                if (selected == null) throw new ConfigurationException("That area is unavailable. Refresh the area list.");
                bool changed = !string.Equals(_config.Area.Id, selected.Id, StringComparison.OrdinalIgnoreCase);
                if (!changed && _config.Tv.AreaSelectedOnTv) return;
                AreaSettings previous = _config.Area;
                bool previouslySelected = _config.Tv.AreaSelectedOnTv;
                _config.Area = new AreaSettings { Id = selected.Id, Name = selected.Name };
                _config.Tv.AreaSelectedOnTv = true;
                try { _save(_config); }
                catch
                {
                    _config.Area = previous;
                    _config.Tv.AreaSelectedOnTv = previouslySelected;
                    throw new ConfigurationException("Could not save the area choice. The previous area remains selected.");
                }
                if (!changed) return;
                _lightColours = null;
                _areaRevision++;
                _error = "";
                cancel = _session;
            }
            // The old session's area ID and light snapshot are fixed at its start.
            // Cancel it, let its cleanup complete, then the loop takes the new area.
            try { cancel?.Cancel(); }
            catch (ObjectDisposedException) { }
            _frames.Wake();
        }

        private BridgeTrust CreateTrust()
        {
            lock (_gate)
                return new BridgeTrust(_config.Bridge.Id, _config.Bridge.CertificateSha256, pin =>
                {
                    lock (_gate)
                    {
                        string old = _config.Bridge.CertificateSha256;
                        // Area listing and streaming may establish TLS concurrently.
                        // A second TOFU callback must honour the first persisted pin.
                        if (!string.IsNullOrEmpty(old) && !string.Equals(old, pin, StringComparison.OrdinalIgnoreCase))
                            throw new BridgeIdentityException("The Hue bridge certificate has changed.");
                        _config.Bridge.CertificateSha256 = pin;
                        try { _save(_config); }
                        catch { _config.Bridge.CertificateSha256 = old; throw; }
                    }
                });
        }

        public void Run(CancellationToken token)
        {
            int attempt = 0;
            double[] backoff = { 1, 2, 5, 10, 20, 30 };
            while (!token.IsCancellationRequested)
            {
                int areaRevision = Volatile.Read(ref _areaRevision);
                try
                {
                    // An effect is playing because the picture went still: wait for it
                    // to move, or give the lights back if sync no longer wants them.
                    if (_kept != null && !Rest(token)) continue;
                    SetState(Control.Enabled ? (UpdateSchedule(true) ? "waiting" : "scheduled") : "off");
                    // Outside the active hours the lights are left alone: no session starts.
                    while (!token.IsCancellationRequested
                        && (!UpdateSchedule(false) || !Control.Enabled || !Receiving || _tvStandby))
                    {
                        string idle = !Control.Enabled ? "off" : _open ? "waiting" : "scheduled";
                        if (State != idle) SetState(idle);
                        _clock.WaitUntil(_clock.Now + 0.25, token, _frames.Changed);
                    }
                    token.ThrowIfCancellationRequested();
                    using (var session = CancellationTokenSource.CreateLinkedTokenSource(token))
                    {
                        string areaId;
                        lock (_gate)
                        {
                            _session = session;
                            // The area and its revision together: the room may have
                            // changed while sync waited above.
                            areaId = _config.Area.Id;
                            areaRevision = _areaRevision;
                            if (!Control.Enabled || _tvStandby) session.Cancel();
                        }
                        try { RunSession(session.Token, areaId, token, areaRevision); attempt = 0; }
                        finally { lock (_gate) _session = null; }
                    }
                }
                catch (OperationCanceledException) { if (token.IsCancellationRequested) break; }
                catch (AreaBusyException ex)
                {
                    // Not an error and no backoff: look again every 10 s, quietly.
                    _error = "";
                    attempt = 0;
                    SetState("busy");
                    _log(ex.Message);
                    try
                    {
                        double deadline = _clock.Now + 10;
                        while (Control.Enabled && !_tvStandby && _clock.Now < deadline && areaRevision == Volatile.Read(ref _areaRevision))
                            _clock.WaitUntil(Math.Min(deadline, _clock.Now + 0.25), token, _frames.Changed);
                    }
                    catch (OperationCanceledException) { break; }
                }
                catch (AreaMissingException ex)
                {
                    // Retrying cannot bring the room back. Wait for the owner to
                    // choose another, or to switch sync off and on to try again.
                    Fail(ex.Message);
                    attempt = 0;
                    try
                    {
                        while (Control.Enabled && areaRevision == Volatile.Read(ref _areaRevision))
                            _clock.WaitUntil(_clock.Now + 0.25, token);
                    }
                    catch (OperationCanceledException) { break; }
                }
                // Another device at the saved address is not fatal: it is retried below.
                catch (BridgeIdentityException ex) when (!(ex is BridgeMovedException)) { Fail(ex.Message); return; }
                catch (BridgeAccessException ex) { Fail(ex.Message); return; }
                catch (ConfigurationException ex) { Fail(ex.Message); return; }
                catch (Exception ex)
                {
                    // Our own exception messages contain no credentials. Never
                    // expose arbitrary network/parser exception text to the UI.
                    _error = ex is BridgeException || ex is DtlsException ? ex.Message : "Hue session failed (" + ex.GetType().Name + ").";
                    SetState("retrying");
                    _log(_error);
                    try
                    {
                        if ((ex is BridgeConnectionException || ex is BridgeMovedException) && _config.Bridge.HttpsPort == 443)
                            Rediscover(token);
                        double deadline = _clock.Now + backoff[Math.Min(attempt++, backoff.Length - 1)];
                        // Incoming video must not defeat reconnect backoff.
                        while (Control.Enabled && _clock.Now < deadline && areaRevision == Volatile.Read(ref _areaRevision))
                            _clock.WaitUntil(Math.Min(deadline, _clock.Now + 0.25), token);
                    }
                    catch (OperationCanceledException) { break; }
                    catch (BridgeIdentityException failure) { Fail(failure.Message); return; }
                    catch (ConfigurationException failure) { Fail(failure.Message); return; }
                }
            }
            SetState("stopped");
        }

        /// <summary>
        /// Looks for the bridge at a new address. An address found is used only
        /// once the bridge there passes the same pinned identity check as every
        /// connection; a failed save of it is a warning, not an error.
        /// </summary>
        private void Rediscover(CancellationToken token)
        {
            string id, current;
            lock (_gate) { id = _config.Bridge.Id; current = _config.Bridge.Ip; }
            // The local network every time; the internet lookup at most once an hour.
            string ip = _discover(id, false, token);
            if (ip == null && _clock.Now >= _cloudNext)
            {
                _cloudNext = _clock.Now + CloudLookupSeconds;
                ip = _discover(id, true, token);
            }
            if (ip == null || ip == current) return;
            BridgeSettings candidate;
            lock (_gate) candidate = _config.Bridge.At(ip);
            try
            {
                using (IBridgeClient bridge = _makeBridge(candidate, CreateTrust()))
                    bridge.VerifyIdentity(token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            // The bridge itself with a changed certificate stays fatal, wherever it is.
            catch (BridgeIdentityException ex) when (!(ex is BridgeMovedException)) { throw; }
            catch (Exception) { _log("The address found is not this bridge; looking again later."); return; }
            lock (_gate)
            {
                _config.Bridge.Ip = ip;
                SaveSetting("The bridge's new address could not be saved; it will be looked for again after a restart.");
            }
            _log("Found the bridge at a new address.");
        }

        /// <summary>Saves the configuration; a failure becomes the settings warning. Call under _gate.</summary>
        private void SaveSetting(string failure)
        {
            try { _save(_config); _settingsWarning = ""; }
            catch (Exception) { _settingsWarning = failure; }
        }

        private void RunSession(CancellationToken token, string areaId, CancellationToken shutdownToken, int areaRevision)
        {
            token.ThrowIfCancellationRequested();
            SetState("connecting");
            var startup = new SessionTiming(_clock, report => _startupReport = report, _log);
            startup.Begin("bridge");
            var trust = CreateTrust();
            using (IBridgeClient bridge = _makeBridge(_config.Bridge, trust))
            {
                bridge.VerifyIdentity(token);
                Channel[] channels;
                IReadOnlyList<string> ids;
                IReadOnlyList<JObject> previous;
                // Coming back from a still picture: the lights are playing an effect,
                // so use the snapshot taken before it instead of a new one.
                Kept kept = _kept;
                bool reused = kept != null && string.Equals(kept.AreaId, areaId, StringComparison.OrdinalIgnoreCase);
                Kept unrestored = _unrestored;
                bool recovered = !reused && unrestored != null && string.Equals(unrestored.AreaId, areaId, StringComparison.OrdinalIgnoreCase);
                if (recovered) { kept = unrestored; _log("Reconnected; keeping the light states from before the connection was lost."); }
                // Forget the previous room's lights until this session reads its own.
                _channels = null;
                while (true)
                {
                    // Establish pinned HTTPS while the panel is open. Reading
                    // identity changes no lights. Fetch the area and snapshot
                    // only after release, so a long panel visit cannot leave
                    // us with stale membership or restoration state.
                    WaitForPlayback(token, startup);
                    startup.Begin("area read");
                    JObject area = bridge.Area(areaId, token);
                    if ((string)area["status"] == "active")
                        throw new AreaBusyException("Another app is streaming to this entertainment area.");
                    foreach (JToken other in bridge.Areas(token))
                        if (other is JObject otherArea && (string)otherArea["status"] == "active")
                            throw new AreaBusyException("Another app is streaming to an entertainment area.");
                    channels = BridgeClient.ParseChannels(area);
                    _channels = channels;
                    ids = reused || recovered ? kept.Ids : bridge.LightIdsFor(area, token);
                    startup.Begin("snapshot");
                    previous = reused || recovered ? kept.Previous : bridge.LightStates(ids, token);
                    token.ThrowIfCancellationRequested();
                    // A panel opened during those reads needs a new snapshot
                    // after it closes, before the first transition write.
                    if (Control.HoldUntil <= _clock.Now && Receiving) break;
                }
                bool modified = false, startAttempted = false;
                SenderStats stats = null;
                var shutdown = new SessionTiming(_clock, report => _shutdownReport = report, _log, "stop");
                try
                {
                    // Snapshot before ANY write. The try covers transition
                    // writes and ambiguous start timeouts as well as streaming.
                    token.ThrowIfCancellationRequested();
                    modified = true;
                    if (reused) _kept = null;
                    _unrestored = null;
                    startup.Begin("prepare");
                    bridge.SetTransitionTimeZero(ids, token);
                    WaitForPlayback(token, startup, requireCapture: false);
                    token.ThrowIfCancellationRequested();
                    if (!Receiving) return;
                    startAttempted = true;
                    startup.Begin("area start");
                    bridge.SetStreaming(areaId, true, token);
                    _clock.WaitUntil(_clock.Now + 0.35, token);
                    startup.Begin("DTLS");
                    using (IDtlsSession transport = Connect(token))
                    {
                        try
                        {
                            _error = "";
                            startup.Begin("first frame");
                            var watch = new TakeoverWatch(bridge, areaId, _background, token);
                            Latency.Reset();
                            stats = new SenderLoop(_clock).Run(transport, _frames, channels, areaId,
                                _config.Output, Control, token, _log, () =>
                                {
                                    startup.Complete();
                                    _streamingArea = areaId;
                                    SetState("streaming");
                                    RefreshHealth();
                                }, colours => _lightColours = new LightSnapshot(areaId, colours), now =>
                                    // The active hours closing ends the session and gives the lights back.
                                    !UpdateSchedule(false) ? SessionEnd.Schedule : watch.Check(now), Latency);
                        }
                        finally
                        {
                            _lightColours = null;
                            _streamingArea = null;
                            Control.ClearHighlight();
                            if (stats?.EndReason != SessionEnd.Taken) SetState("restoring");
                            shutdown.Begin("DTLS close");
                        }
                    }
                }
                finally
                {
                    string ended = stats?.EndReason;
                    var extras = bridge as ILightActions;
                    if (modified && ended == SessionEnd.Taken)
                    {
                        // The lights belong to the other app now: neither stop its
                        // stream nor put our snapshot over its picture.
                        _lightColours = null;
                        _log("Another app took over the lights; leaving them as they are.");
                    }
                    else if (modified)
                    {
                        _lightColours = null;
                        bool still = ended == SessionEnd.Still && extras != null && Control.Enabled && !_tvStandby
                            && !shutdownToken.IsCancellationRequested && areaRevision == Volatile.Read(ref _areaRevision);
                        SetState(still ? "resting" : "restoring");
                        // Stop/off cancels session work, not the cleanup that
                        // gives the lights back. Bound teardown independently.
                        using (var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
                        {
                            if (startAttempted)
                            {
                                shutdown.Begin("area stop");
                                try { bridge.SetStreaming(areaId, false, cleanup.Token); }
                                catch (BridgeIdentityException) { throw; }
                                catch (Exception) { _log("Could not stop the entertainment stream cleanly."); }
                            }
                            if (still)
                            {
                                shutdown.Begin("effect");
                                _kept = new Kept(areaId, ids, previous, stats.StillFrame, areaRevision);
                                PlayEffect(extras, previous, Control.WhenStill, cleanup.Token);
                            }
                            else
                            {
                                if (reused && extras != null) ClearEffects(extras, ids, cleanup.Token);
                                bool tvOff = TvTurnedOff(shutdownToken, areaRevision);
                                shutdown.Begin(tvOff ? "lights off" : "restore");
                                // Not given back (the bridge is out of reach): keep the snapshot for the next session.
                                if (!ApplyEnd(bridge, previous, tvOff, cleanup.Token))
                                    _unrestored = new Kept(areaId, ids, previous, null, areaRevision);
                            }
                            shutdown.Complete();
                        }
                    }
                }
                if (stats?.EndReason == SessionEnd.Taken)
                    throw new AreaBusyException("Another app took over the lights.");
            }
        }

        /// <summary>
        /// Plays the effect on every light of the area, at the brightness each
        /// had before sync (40 % for a light that was off).
        /// </summary>
        private void PlayEffect(ILightActions extras, IReadOnlyList<JObject> previous, string effect, CancellationToken token)
        {
            foreach (JObject state in previous)
            {
                string id = (string)state["id"];
                if (string.IsNullOrEmpty(id)) continue;
                double brightness = (bool?)state["on"] == true && state["brightness"] != null && state["brightness"].Type != JTokenType.Null
                    ? (double)state["brightness"] : 40;
                try { extras.PlayEffect(id, effect, brightness, token); }
                catch (BridgeIdentityException) { throw; }
                catch (Exception) { _log("Could not start the effect on a light."); }
            }
            _log("Still picture: playing " + effect + ".");
        }

        private void ClearEffects(ILightActions extras, IReadOnlyList<string> ids, CancellationToken token)
        {
            foreach (string id in ids)
            {
                try { extras.ClearEffect(id, token); }
                catch (BridgeIdentityException) { throw; }
                catch (Exception) { _log("Could not end the effect on a light."); }
            }
        }

        /// <summary>
        /// Gives the lights back when a session or a rest ends: the snapshot,
        /// or, when the TV turned off, the owner's choice for that.
        /// </summary>
        private bool ApplyEnd(IBridgeClient bridge, IReadOnlyList<JObject> previous, bool tvOff, CancellationToken token)
        {
            string action = tvOff ? WhenTvOff : TvOffActions.Restore;
            var extras = bridge as ILightActions;
            try
            {
                if (action == TvOffActions.Scene)
                {
                    string scene = TvOffScene;
                    if (scene != null && extras != null)
                    {
                        try { extras.RecallScene(scene, token); _log("TV off: recalled the chosen scene."); return true; }
                        catch (BridgeIdentityException) { throw; }
                        catch (BridgeConnectionException) { throw; }
                        catch (BridgeException) { }
                    }
                    _settingsWarning = "The scene for when the TV turns off could not be recalled. Your lights were restored instead.";
                    action = TvOffActions.Restore;
                }
                if (action == TvOffActions.Off || action == TvOffActions.Sunset && extras == null)
                    return Restore(bridge, LightsOff(previous), tvOff, token);
                if (!Restore(bridge, previous, tvOff, token)) return false;
                if (action != TvOffActions.Sunset) return true;
                // From the restored look, each light that was on fades out slowly.
                foreach (JObject state in previous)
                {
                    string id = (string)state["id"];
                    if (string.IsNullOrEmpty(id) || (bool?)state["on"] != true) continue;
                    try { extras.Sunset(id, TvOffActions.SunsetMs, token); }
                    catch (BridgeIdentityException) { throw; }
                    catch (Exception)
                    {
                        _log("A light has no sunset; turning it off.");
                        bridge.RestoreLightStates(LightsOff(new[] { state }), token);
                    }
                }
            }
            catch (BridgeIdentityException) { throw; }
            catch (Exception) { _log(tvOff ? "Could not apply the choice for when the TV turns off." : "Light restoration was incomplete."); return false; }
            return true;
        }

        /// <summary>Writes the states back; true only when every light was written.</summary>
        private bool Restore(IBridgeClient bridge, IReadOnlyList<JObject> states, bool tvOff, CancellationToken token)
        {
            if (bridge.RestoreLightStates(states, token) >= BridgeClient.LightsIn(states)) return true;
            _log(tvOff ? "Could not apply the choice for when the TV turns off." : "Light restoration was incomplete.");
            return false;
        }

        /// <summary>
        /// Waits while an effect plays for a still picture. True when the
        /// picture moves and sync should start again with the kept snapshot;
        /// false when the rest ended and the lights were given back.
        /// </summary>
        private bool Rest(CancellationToken token)
        {
            Kept kept = _kept;
            if (kept == null) return true;
            SetState("resting");
            try
            {
                // The end of the active hours ends the rest too, and gives the lights back.
                while (Control.Enabled && !_tvStandby && kept.Revision == Volatile.Read(ref _areaRevision) && UpdateSchedule(false))
                {
                    EdgeFrame latest = _frames.Latest;
                    if (latest != null && Receiving && SenderLoop.Moved(kept.Frame, latest))
                    {
                        _log("The picture moved; sync continues.");
                        return true;
                    }
                    _clock.WaitUntil(_clock.Now + 0.25, token, _frames.Changed);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            SetState("restoring");
            bool tvOff = TvTurnedOff(token, kept.Revision), given = false;
            using (var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
            {
                try
                {
                    using (IBridgeClient bridge = _makeBridge(_config.Bridge, CreateTrust()))
                    {
                        if (bridge is ILightActions extras) ClearEffects(extras, kept.Ids, cleanup.Token);
                        given = ApplyEnd(bridge, kept.Previous, tvOff, cleanup.Token);
                    }
                }
                catch (BridgeIdentityException ex) when (!(ex is BridgeMovedException)) { Fail(ex.Message); }
                catch (Exception) { _log("Could not give the lights back after the effect."); }
            }
            _kept = null;
            // Not given back (the bridge is out of reach): keep the snapshot for
            // the next session, which would otherwise take the effect as the owner's.
            if (!given) _unrestored = new Kept(kept.AreaId, kept.Ids, kept.Previous, null, kept.Revision);
            return false;
        }

        /// <summary>
        /// Whether this session ended because the TV turned off (standby, or the
        /// service shutting down with sync on) and the owner asked for the lights
        /// to go off then. Stop sync turns Enabled off and an area change bumps
        /// the revision first, so both still restore.
        /// </summary>
        private bool TvTurnedOff(CancellationToken shutdownToken, int areaRevision)
        {
            return WhenTvOff != TvOffActions.Restore && Control.Enabled
                && areaRevision == Volatile.Read(ref _areaRevision)
                && (_tvStandby || shutdownToken.IsCancellationRequested);
        }

        internal static IReadOnlyList<JObject> LightsOff(IReadOnlyList<JObject> previous)
        {
            var off = new List<JObject>(previous.Count);
            foreach (JObject state in previous)
                off.Add(new JObject { ["id"] = state["id"]?.DeepClone(), ["on"] = false });
            return off;
        }

        private void WaitForPlayback(CancellationToken token, SessionTiming startup, bool requireCapture = true)
        {
            while (Control.HoldUntil > _clock.Now || requireCapture && !Receiving)
            {
                startup.Begin(Control.HoldUntil > _clock.Now ? "panel" : "capture");
                // Do not log a new stage for every captured frame.
                bool holding = Control.HoldUntil > _clock.Now;
                do { _clock.WaitUntil(_clock.Now + 0.1, token, _frames.Changed); }
                while (holding ? Control.HoldUntil > _clock.Now : !Receiving && Control.HoldUntil <= _clock.Now);
            }
            token.ThrowIfCancellationRequested();
        }

        private IDtlsSession Connect(CancellationToken token)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                token.ThrowIfCancellationRequested();
                try { return _connect(_config.Bridge, token); }
                catch (DtlsException) when (attempt < 2)
                { _clock.WaitUntil(_clock.Now + 0.5 * (attempt + 1), token); }
            }
            throw new DtlsException("Could not establish DTLS.");
        }

        private void SetState(string state) { _state = state; _log("Hue: " + state); }
        private void Fail(string message) { _error = message; SetState("error"); _log(message); }
    }
}
