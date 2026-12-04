using System;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace LightFlowSync.Core
{
    /// <summary>A credential-free, immutable snapshot for the local control panel.</summary>
    public sealed class PairingStatus
    {
        public string Context { get; }
        public string Stage { get; }
        public bool Busy { get; }
        public string Message { get; }
        public string BridgeIp { get; }
        public string BridgesJson { get; }
        public string AreasJson { get; }
        public string RequestId { get; }
        internal PairingStatus(string context, string stage, bool busy, string message, string bridgeIp,
            PairingBridge[] bridges, EntertainmentArea[] areas, string requestId)
        {
            Context = context; Stage = stage; Busy = busy; Message = message; BridgeIp = bridgeIp;
            BridgesJson = JsonConvert.SerializeObject(bridges); AreasJson = EntertainmentArea.WriteList(areas);
            RequestId = requestId;
        }
    }

    /// <summary>
    /// Owns setup independently of capture. Network/stop work runs off the TV
    /// event thread. A pairing context rejects controls from the previous bridge.
    /// </summary>
    public sealed class PairingController
    {
        private readonly PairingStore _store;
        private readonly IHuePairingNetwork _network;
        private readonly Action<SyncConfiguration, Action<SyncConfiguration>> _start;
        private readonly Func<bool> _stop;
        private readonly TimeSpan _buttonWindow;
        private readonly object _gate = new object();
        private PairingRecord _record;
        private PairingBridge[] _bridges = new PairingBridge[0];
        private EntertainmentArea[] _areas = new EntertainmentArea[0];
        private CancellationTokenSource _cancel;
        private string _lastRequest, _stage, _message = "";
        private bool _busy, _resetting;
        // Finding an area while choosing one. Only the latest request counts.
        private static readonly System.Text.RegularExpressions.Regex FindRequest =
            new System.Text.RegularExpressions.Regex("^(?:stop|area:[0-9a-fA-F-]{36})$");
        private string _find = "stop", _found = "stop";
        private string[] _flashed = new string[0];
        private bool _finding;
        /// <summary>The finder's current work, for tests.</summary>
        public Task FindWork { get; private set; } = Task.CompletedTask;
        private volatile PairingStatus _status;
        public PairingStatus Status { get { return _status; } }
        public Task Work { get; private set; } = Task.CompletedTask;

        public PairingController(PairingStore store, IHuePairingNetwork network,
            Action<SyncConfiguration, Action<SyncConfiguration>> start, Func<bool> stop, TimeSpan? buttonWindow = null)
        {
            _store = store; _network = network; _start = start; _stop = stop;
            _buttonWindow = buttonWindow ?? TimeSpan.FromSeconds(30);
            try { _record = store.Load(); }
            catch (Exception ex)
            {
                _record = new PairingRecord();
                // A setup from a newer version says so; anything else is simply unreadable.
                _message = ex is ConfigurationException && ex.Message == PairingStore.Newer ? ex.Message
                    : "Saved setup could not be read. Find your bridge to set up again.";
            }
            _stage = SavedStage();
            if (_record.Ready) StartRuntime();
            Publish();
        }

        public bool AllowsControls(string context)
        { lock (_gate) return !_busy && _stage == "ready" && context == _record.Context; }

        public bool Request(string requestId, string context, string command, string value = null)
        {
            lock (_gate)
            {
                if (string.IsNullOrEmpty(requestId) || requestId.Length > 80 || context != _record.Context) return false;
                if (_lastRequest == requestId) return true;
                if (_busy) return false;
                _lastRequest = requestId;
                _busy = true; _resetting = command == "reset"; _message = "";
                _cancel = new CancellationTokenSource();
                // Discovery probes are bounded even on a noisy LAN. Pairing
                // has its own 30-second button window and can be retried.
                _cancel.CancelAfter(command == "discover" ? TimeSpan.FromSeconds(45) : command == "pair" ? _buttonWindow : TimeSpan.FromSeconds(20));
                if (_resetting) _stage = "resetting";
                Publish();
                Work = Task.Run(() => Run(command, value, _cancel.Token));
                return true;
            }
        }

        /// <summary>
        /// While an area is being chosen, flashes the lights of "area:&lt;id&gt;" for a few
        /// seconds, or ends that with "stop". Ignored at any other stage.
        /// </summary>
        public void Identify(string context, string request)
        {
            // Single lights are found once set up; anything else here is ignored, not an error.
            if (request == null || !FindRequest.IsMatch(request)) return;
            request = request.ToLowerInvariant();
            lock (_gate)
            {
                if (context != _record.Context) return;
                if (request != "stop" && (_busy || _stage != "areas" || !_record.HasCredentials || _record.Ready)) return;
                _find = request;
                if (_finding || _find == _found) return;
                _finding = true;
                FindWork = Task.Run(() => FindLoop());
            }
        }

        private void FindLoop()
        {
            while (true)
            {
                string request; BridgeSettings bridge;
                lock (_gate)
                {
                    if (_find == _found) { _finding = false; return; }
                    request = _find;
                    bridge = PairingStore.Copy(_record).Configuration.Bridge;
                }
                try
                {
                    using (var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
                    {
                        if (_flashed.Length > 0) { string[] old = _flashed; _flashed = new string[0]; _network.StopFlash(bridge, old, cancel.Token); }
                        if (request != "stop" && bridge.Username != null) _flashed = _network.FlashArea(bridge, request.Substring(5), cancel.Token);
                    }
                }
                catch (Exception) { /* finding is a hint, never an error: the next request tries again */ }
                lock (_gate) _found = request;
            }
        }

        public void Cancel()
        {
            CancellationTokenSource cancel;
            lock (_gate) cancel = _resetting ? null : _cancel;
            try { cancel?.Cancel(); } catch (ObjectDisposedException) { }
        }

        // Setup work runs on its own task while the launcher reads the status, so
        // every field the status shows is read and written under _gate. Network
        // calls and saves run outside it.
        private PairingRecord Record { get { lock (_gate) return _record; } }
        private void SetStage(string stage, bool publish = false)
        {
            lock (_gate) { _stage = stage; if (publish) Publish(); }
        }
        private void SetMessage(string message) { lock (_gate) _message = message; }

        private void Run(string command, string value, CancellationToken token)
        {
            try
            {
                switch (command)
                {
                    case "discover":
                        Require(!Record.HasCredentials);
                        SetStage("bridges", true);
                        PairingBridge[] found = _network.Discover(token);
                        lock (_gate) _bridges = found;
                        if (found.Length == 0) SetMessage("No bridges found. Check the network, search again, or enter its IP address.");
                        break;
                    case "choose":
                        Require(!Record.HasCredentials);
                        PairingBridge selected;
                        lock (_gate) selected = Array.Find(_bridges, b => b.Id == value);
                        if (selected == null) throw new ConfigurationException("That bridge is no longer listed. Search again.");
                        Choose(selected, token);
                        break;
                    case "manual":
                        Require(!Record.HasCredentials);
                        Choose(_network.Probe(value, token), token);
                        break;
                    case "pair":
                        Require(Record.HasBridge && !Record.HasCredentials);
                        Pair(token);
                        LoadAreas(token);
                        break;
                    case "areas":
                        Require(Record.HasCredentials && !Record.Ready);
                        LoadAreas(token);
                        break;
                    case "area":
                        Require(Record.HasCredentials && !Record.Ready);
                        EntertainmentArea area;
                        lock (_gate) area = Array.Find(_areas, a => a.Id == value);
                        if (area == null) throw new ConfigurationException("That room is no longer listed. Refresh rooms.");
                        var ready = PairingStore.Copy(Record);
                        ready.Configuration.Area = new AreaSettings { Id = area.Id, Name = area.Name };
                        ready.Configuration.Tv.AreaSelectedOnTv = true;
                        Save(ready, token);
                        Identify(Record.Context, "stop");
                        StartRuntime();
                        SetStage("ready");
                        break;
                    case "reset": Reset(); break;
                    default: throw new ConfigurationException("Unknown setup action. Reopen the app.");
                }
            }
            catch (OperationCanceledException)
            {
                lock (_gate)
                {
                    _message = command == "pair" && !_record.HasCredentials
                        ? "Pairing wasn't completed."
                        : "Setup stopped. You can try again.";
                    if (_record.HasCredentials) _stage = SavedStage();
                }
            }
            catch (Exception ex)
            {
                lock (_gate)
                {
                    _message = ex is ConfigurationException || ex is BridgeException
                        ? ex.Message : "Setup could not finish. Check the bridge and try again.";
                    if (_stage == "resetting") _stage = SavedStage();
                }
            }
            finally
            {
                lock (_gate)
                {
                    _busy = false; _resetting = false;
                    _cancel.Dispose(); _cancel = null;
                    Publish();
                }
            }
        }

        private void Choose(PairingBridge bridge, CancellationToken token)
        {
            var next = PairingStore.Copy(Record);
            next.Configuration.Bridge = new BridgeSettings { Id = bridge.Id, Ip = bridge.Ip };
            next.Configuration.Area = new AreaSettings();
            Save(next, token);
            SetStage("button");
        }

        private void Pair(CancellationToken token)
        {
            SetStage("button", true);
            while (true)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    BridgeCredentials credentials = _network.Pair(Record.Configuration.Bridge, pin =>
                    {
                        var pinned = PairingStore.Copy(Record);
                        pinned.Configuration.Bridge.CertificateSha256 = pin;
                        Save(pinned, token);
                    }, token);
                    var paired = PairingStore.Copy(Record);
                    paired.Configuration.Bridge.Username = credentials.Username;
                    paired.Configuration.Bridge.ClientKey = credentials.ClientKey;
                    Save(paired, token);
                    SetStage("areas", true);
                    return;
                }
                catch (LinkButtonNotPressedException)
                {
                    if (token.WaitHandle.WaitOne(1000)) token.ThrowIfCancellationRequested();
                }
            }
        }

        private void LoadAreas(CancellationToken token)
        {
            SetStage("areas", true);
            EntertainmentArea[] areas = _network.Areas(Record.Configuration.Bridge, token);
            lock (_gate) _areas = areas;
            if (areas.Length == 0) SetMessage("Create an Entertainment area in the Hue phone app, then choose Refresh rooms.");
        }

        private void Reset()
        {
            // Once confirmed, cleanup runs to completion even if the UI closes.
            // The platform must join the old sender AND capture before returning.
            if (!_stop())
            {
                SetStage("reset_failed");
                throw new ConfigurationException("Sync is still shutting down. Your pairing was kept. Wait a moment, then try again.");
            }
            PairingRecord old = Record;
            if (old.Ready) { old = _store.Load(); lock (_gate) _record = old; } // includes the persisted off/colour/brightness settings
            var fresh = new PairingRecord();
            fresh.Configuration.Tv.ColourMode = old.Configuration.Tv.ColourMode;
            fresh.Configuration.Tv.Brightness = old.Configuration.Tv.Brightness;
            try { _store.Save(fresh); }
            catch
            {
                // A failed reset keeps a usable, stopped old configuration.
                if (old.Ready)
                {
                    lock (_gate) _record.Configuration.Output.Enabled = false;
                    StartRuntime();
                }
                throw;
            }
            lock (_gate)
            {
                _record = fresh;
                _bridges = new PairingBridge[0]; _areas = new EntertainmentArea[0];
                _stage = "welcome";
            }
        }

        private void StartRuntime()
        {
            string context;
            SyncConfiguration configuration;
            lock (_gate) { context = _record.Context; configuration = PairingStore.Copy(_record).Configuration; }
            _start(configuration, config => _store.SaveConfiguration(context, config));
        }
        private void Save(PairingRecord next, CancellationToken token)
        {
            lock (_gate)
            {
                token.ThrowIfCancellationRequested();
                _store.Save(next); _record = next;
            }
        }
        /// <summary>The stage the saved record resumes at. Call under _gate.</summary>
        private string SavedStage() { return _record.Ready ? "ready" : _record.HasCredentials ? "areas" : _record.HasBridge ? "button" : "welcome"; }
        private static void Require(bool condition)
        { if (!condition) throw new ConfigurationException("Setup has changed. Reopen the app to continue."); }
        private void Publish()
        {
            lock (_gate) _status = new PairingStatus(_record.Context, _stage, _busy, _message,
                _record.Configuration.Bridge.Ip, _bridges, _areas, _lastRequest);
        }
    }
}
