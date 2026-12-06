using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LightFlowSync.Core
{
    /// <summary>
    /// Watches, while we stream, whether another app has taken the lights.
    /// The bridge read runs in the background so the sender never waits on it.
    /// </summary>
    internal sealed class TakeoverWatch
    {
        public const double IntervalSeconds = 5, UnreachableSeconds = 20;
        private double _failingSince = double.NaN;
        private readonly IBridgeClient _bridge;
        private readonly string _areaId;
        private readonly Action<Action> _background;
        private readonly CancellationToken _token;
        private double _next = double.NegativeInfinity;
        private int _running;
        private volatile string _verdict;
        private string _streamer;
        private bool _seenActive;

        public TakeoverWatch(IBridgeClient bridge, string areaId, Action<Action> background, CancellationToken token)
        { _bridge = bridge; _areaId = areaId; _background = background; _token = token; }

        /// <summary>Null while the lights are still ours; otherwise a <see cref="SessionEnd"/> reason.</summary>
        public string Check(double now)
        {
            if (_verdict != null) return _verdict;
            if (double.IsNegativeInfinity(_next)) _next = now + IntervalSeconds;
            if (now < _next || Interlocked.CompareExchange(ref _running, 1, 0) != 0) return null;
            _next = now + IntervalSeconds;
            _background(() =>
            {
                try { Look(); _failingSince = double.NaN; }
                catch (Exception)
                {
                    // One failed read is not a takeover. A bridge that stays out of
                    // reach (rebooting, a new address, Wi-Fi gone) ends the session,
                    // so the service reconnects, finding the bridge again if needed,
                    // instead of streaming into the void.
                    if (double.IsNaN(_failingSince)) _failingSince = now;
                    else if (now - _failingSince >= UnreachableSeconds) _verdict = SessionEnd.Lost;
                }
                finally { Volatile.Write(ref _running, 0); }
            });
            return _verdict;
        }

        private void Look()
        {
            JObject area = _bridge.Area(_areaId, _token);
            string who = (string)area["active_streamer"]?["rid"];
            if ((string)area["status"] == "active")
            {
                if (_seenActive && _streamer != null && who != null && !string.Equals(who, _streamer, StringComparison.OrdinalIgnoreCase))
                    _verdict = SessionEnd.Taken;
                _seenActive = true;
                if (_streamer == null) _streamer = who;
                return;
            }
            // Never seen active: too early to tell, or a bridge that does not report it.
            if (!_seenActive) return;
            bool other = _bridge.Areas(_token).Any(a => a is JObject o && (string)o["status"] == "active"
                && !string.Equals((string)o["id"], _areaId, StringComparison.OrdinalIgnoreCase));
            _verdict = other ? SessionEnd.Taken : SessionEnd.Lost;
        }
    }

    /// <summary>How an area or a light is shown when someone looks for it.</summary>
    public static class LightFinding
    {
        /// <summary>Two colours from the app icon, for finding an area: violet and amber.</summary>
        public static readonly double[][] Colours = { new[] { 0.2485, 0.0917 }, new[] { 0.5614, 0.4156 } };
        public const int AreaFlashMs = 6000;
    }

    public sealed partial class NativeSyncService
    {
        private const double AreaFlashSeconds = LightFinding.AreaFlashMs / 1000.0, LightFlashSeconds = 2.5, LightRepeatSeconds = 2;
        /// <summary>How long a find request lasts unless the launcher sends it again.</summary>
        private const double FindSeconds = 30;
        private static readonly Regex IdentifyRequest = new Regex(
            "^(?:stop|area:[0-9a-fA-F-]{36}|light:[0-9a-fA-F-]{36}:[0-9]{1,2})$", RegexOptions.CultureInvariant);

        private volatile string _streamingArea;
        private readonly object _choreGate = new object();
        private readonly AutoResetEvent _choresWake = new AutoResetEvent(false);
        private string _identify = "stop", _identifyDone = "stop";
        private double _identifyNext, _identifyAt;
        private bool _healthWanted, _scenesWanted;
        private volatile string _healthJson = "", _scenesJson = "", _switchesJson = "";
        private IBridgeClient _choreBridge;
        private readonly List<string> _signalled = new List<string>();
        private sealed class AreaLights
        {
            public readonly JObject Area; public readonly IReadOnlyList<string> Lights; public readonly double ReadAt;
            public AreaLights(JObject area, IReadOnlyList<string> lights, double at) { Area = area; Lights = lights; ReadAt = at; }
        }
        private readonly Dictionary<string, AreaLights> _areaLights = new Dictionary<string, AreaLights>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The health report for the selected area, as JSON, or empty before the first read.</summary>
        public string HealthJson { get { return _healthJson; } }
        private int _switchesVersion;
        private string _switchesShown = "", _switchesShownFrom;
        private int _switchesShownVersion = -1;
        /// <summary>
        /// The bridge's dimmer switches, [{id, name, on, battery, low}], as JSON,
        /// where on says whether each steers sync; empty before the first health read.
        /// </summary>
        public string SwitchesJson
        {
            get
            {
                string raw = _switchesJson;
                lock (_gate)
                {
                    if (ReferenceEquals(raw, _switchesShownFrom) && _switchesShownVersion == _switchesVersion) return _switchesShown;
                    string shown = "";
                    if (raw.Length > 0)
                    {
                        JArray list = ParseJsonArray(raw);
                        foreach (JObject s in list.OfType<JObject>())
                        {
                            bool other = (bool)(s["other_room"] ?? false);
                            s["on"] = _config.Tv.DimmerSwitches.TryGetValue((string)s["id"] ?? "", out bool on) ? on : !other;
                            s.Remove("other_room");
                        }
                        shown = list.ToString(Formatting.None);
                    }
                    _switchesShown = shown; _switchesShownFrom = raw; _switchesShownVersion = _switchesVersion;
                    return shown;
                }
            }
        }
        /// <summary>The scenes that include the selected area's lights, as JSON, or empty before the first read.</summary>
        public string ScenesJson { get { return _scenesJson; } }

        /// <summary>
        /// Finds an area (all its lights flash in two colours) or one light of it
        /// (it blinks every 2 s), or stops: "area:&lt;id&gt;", "light:&lt;id&gt;:&lt;n&gt;"
        /// or "stop". Only the latest request counts.
        /// </summary>
        public void Identify(string request)
        {
            if (request == null || !IdentifyRequest.IsMatch(request)) throw new ConfigurationException("Unknown light to find.");
            request = request.ToLowerInvariant();
            // Sending the same request again keeps it going for another 30 s.
            lock (_choreGate) { _identifyAt = _clock.Now; if (request == _identify) return; _identify = request; }
            _choresWake.Set();
        }

        /// <summary>Ends any find request, as when the TV turns off.</summary>
        private void StopFinding()
        {
            lock (_choreGate) _identify = "stop";
            _choresWake.Set();
        }

        public void RefreshHealth() { lock (_choreGate) _healthWanted = true; _choresWake.Set(); }
        public void RefreshScenes() { lock (_choreGate) _scenesWanted = true; _choresWake.Set(); }

        /// <summary>The worker for finding lights, health and scenes. Runs on its own thread.</summary>
        public void RunChores(CancellationToken token)
        {
            var handles = new[] { _choresWake, token.WaitHandle };
            try
            {
                while (!token.IsCancellationRequested)
                {
                    double wait = ChoreStep(token);
                    WaitHandle.WaitAny(handles, TimeSpan.FromSeconds(Math.Max(0.05, Math.Min(5, wait))));
                }
            }
            finally { DropChoreBridge(); }
        }

        /// <summary>Does whatever is due now. Returns how long until something else will be.</summary>
        internal double ChoreStep(CancellationToken token)
        {
            double now = _clock.Now;
            string request; bool health, scenes;
            lock (_choreGate)
            {
                if (_identify != "stop" && now - _identifyAt >= FindSeconds) _identify = "stop";
                request = _identify; health = _healthWanted; scenes = _scenesWanted;
                _healthWanted = false; _scenesWanted = false;
            }
            try
            {
                if (request != _identifyDone || _identifyNext > 0 && now >= _identifyNext) Find(request, now, token);
                if (health) ReadHealth(token);
                if (scenes) ReadScenes(token);
                if (now >= _sunsetNext) ReadSunset(now, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                // A failed read is shown as missing, not as an error: the next request tries again.
                _log("Light request failed (" + (ex is BridgeException ? ex.Message : ex.GetType().Name) + ").");
                DropChoreBridge();
            }
            double wait = _identifyNext > 0 ? Math.Max(0, _identifyNext - _clock.Now) : 5;
            // Wake in time to end a request that is not sent again.
            lock (_choreGate) if (_identify != "stop") wait = Math.Min(wait, Math.Max(0, _identifyAt + FindSeconds - _clock.Now));
            return wait;
        }

        private void DropChoreBridge()
        {
            try { _choreBridge?.Dispose(); } catch (Exception) { }
            _choreBridge = null;
            // What was read through it is read again with the next connection.
            _areaLights.Clear();
        }

        private ILightActions ChoreBridge(CancellationToken token)
        {
            if (_choreBridge == null)
            {
                var bridge = _makeBridge(_config.Bridge, CreateTrust());
                try { bridge.VerifyIdentity(token); }
                catch { bridge.Dispose(); throw; }
                _choreBridge = bridge;
            }
            return _choreBridge as ILightActions;
        }

        /// <summary>The area and its lights, read at most every 30 s. Connects first, so the bridge is never missing.</summary>
        private AreaLights LightsOf(string areaId, CancellationToken token)
        {
            double now = _clock.Now;
            ILightActions extras = ChoreBridge(token);
            if (extras == null) return null;
            if (_areaLights.TryGetValue(areaId, out AreaLights cached) && now - cached.ReadAt < 30) return cached;
            JObject area = _choreBridge.Area(areaId, token);
            var read = new AreaLights(area, extras.FixtureLights(area, token), now);
            _areaLights[areaId] = read;
            return read;
        }

        private void Find(string request, double now, CancellationToken token)
        {
            if (request != _identifyDone)
            {
                // End what the previous request started.
                Control.ClearHighlight();
                if (_signalled.Count > 0)
                {
                    ILightActions extras = ChoreBridge(token);
                    foreach (string light in _signalled)
                        try { extras?.Signal(light, "no_signal", 0, null, token); }
                        catch (BridgeIdentityException) { throw; }
                        catch (BridgeException) { }
                    _signalled.Clear();
                }
                _identifyDone = request; _identifyNext = 0;
            }
            if (request == "stop" || _state == SyncState.Busy) { _identifyNext = 0; return; }
            string[] parts = request.Split(':');
            string areaId = parts[1];
            int index = parts.Length > 2 ? int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture) : -1;
            AreaLights lights = LightsOf(areaId, token);
            if (lights == null) return;
            if (string.Equals(_streamingArea, areaId, StringComparison.OrdinalIgnoreCase) && _state == SyncState.Streaming)
            {
                // Streaming lights ignore other commands, so flash them through the stream.
                Channel[] ordered = BridgeClient.ParseChannels(lights.Area).OrderBy(c => c.ChannelId).ToArray();
                int[][] fixtures = EntertainmentArea.FixturesOf(lights.Area, ordered);
                int[] channels = index < 0 ? ordered.Select(c => c.ChannelId).ToArray()
                    : fixtures != null && index < fixtures.Length ? fixtures[index].Distinct().Select(i => ordered[i].ChannelId).ToArray() : new int[0];
                Control.Highlight(channels, now, now + (index < 0 ? AreaFlashSeconds : LightFlashSeconds));
                _frames.Wake();
                _identifyNext = index < 0 ? 0 : now + LightRepeatSeconds;
                return;
            }
            ILightActions bridge = ChoreBridge(token);
            if (index < 0)
            {
                foreach (string light in lights.Lights.Where(l => l != null).Distinct())
                {
                    bridge.Signal(light, "alternating", LightFinding.AreaFlashMs, LightFinding.Colours, token);
                    _signalled.Add(light);
                }
                _identifyNext = 0;
            }
            else
            {
                if (index < lights.Lights.Count && lights.Lights[index] != null) bridge.Identify(lights.Lights[index], token);
                _identifyNext = now + LightRepeatSeconds;
            }
        }

        private void ReadHealth(CancellationToken token)
        {
            string areaId = AreaId;
            if (string.IsNullOrEmpty(areaId)) { _healthJson = ""; return; }
            AreaLights lights = LightsOf(areaId, token);
            if (lights == null) return;
            JObject health = ChoreBridge(token).Health(lights.Lights, token);
            // The switches carry ids for choosing one; the health report itself names no device.
            JToken switches = health["switches"];
            health.Remove("switches");
            _switchesJson = (switches ?? new JArray()).ToString(Formatting.None);
            _healthJson = health.ToString(Formatting.None);
        }

        private void ReadScenes(CancellationToken token)
        {
            string areaId = AreaId;
            if (string.IsNullOrEmpty(areaId)) { _scenesJson = "[]"; return; }
            AreaLights lights = LightsOf(areaId, token);
            if (lights == null) return;
            _scenesJson = ChoreBridge(token).Scenes(lights.Lights, token).ToString(Formatting.None);
        }
    }
}
