using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LightFlowSync.Core
{
    /// <summary>
    /// A Hue dimmer switch: its buttons by service id, each with what it does
    /// while sync runs. While the TV streams, the bridge's own action for a
    /// press is overwritten by the next packet, so sync acts on it instead.
    /// </summary>
    public sealed class DimmerSwitch
    {
        public const string Up = "up", Down = "down", Off = "off", Power = "power", On = "on", Hue = "hue";
        public string Id { get; }
        public string Name { get; }
        public IReadOnlyDictionary<string, string> Roles { get; }
        /// <summary>
        /// The Hue app set it up only for rooms or zones without a light of the
        /// area. Such a switch is left alone unless turned on; every other one,
        /// including one whose setup is unknown, steers sync unless turned off.
        /// </summary>
        public bool OtherRoom { get; }
        public int? Battery { get; }
        public bool Low { get; }

        public DimmerSwitch(string id, string name, IDictionary<string, string> roles, bool otherRoom = false, int? battery = null, bool low = false)
        {
            Id = id; Name = name; OtherRoom = otherRoom; Battery = battery; Low = low;
            Roles = new Dictionary<string, string>(roles, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// The first switch (RWL020, RWL021) has On, Brighten, Dim and Off. The
        /// second (RWL022) has one power button, Brighten, Dim and a Hue button.
        /// </summary>
        public static string RoleOf(string modelId, int controlId)
        {
            bool first = modelId == "RWL020" || modelId == "RWL021";
            switch (controlId)
            {
                case 1: return first ? On : Power;
                case 2: return Up;
                case 3: return Down;
                case 4: return first ? Off : Hue;
                default: return null;
            }
        }

        /// <summary>A device the menu offers: a switch with buttons whose product is a dimmer switch.</summary>
        public static bool IsDimmer(JToken device)
        {
            string model = (string)device?["product_data"]?["model_id"] ?? "";
            string product = (string)device?["product_data"]?["product_name"] ?? "";
            int buttons = (device?["services"] as JArray ?? new JArray()).Count(s => (string)s["rtype"] == "button");
            return buttons >= 4 && (model.StartsWith("RWL", StringComparison.OrdinalIgnoreCase)
                || product.IndexOf("dimmer", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>
        /// The bridge's dimmer switches by name, at most 20, with their batteries.
        /// The rooms a switch serves come from its Hue app setup (a behavior_instance
        /// that names the switch or one of its buttons lists rooms, zones or the
        /// whole home) and from a room that holds the switch itself.
        /// </summary>
        internal static List<DimmerSwitch> All(IReadOnlyList<string> areaLights, JArray lights, JArray devices, JArray buttons,
            JArray behaviors, JArray rooms, JArray zones, JArray power)
        {
            var area = new HashSet<string>((areaLights ?? new string[0]).Where(l => l != null), StringComparer.OrdinalIgnoreCase);
            var owners = new HashSet<string>(lights.Where(l => area.Contains((string)l["id"] ?? "")).Select(l => (string)l["owner"]?["rid"])
                .Where(o => o != null), StringComparer.OrdinalIgnoreCase);
            var areaGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JToken group in rooms.Concat(zones))
                if (group["id"] != null && Children(group).Any(c => area.Contains(c) || owners.Contains(c))) areaGroups.Add((string)group["id"]);

            var found = new List<DimmerSwitch>();
            foreach (JToken device in devices)
            {
                DimmerSwitch basic = From(device, buttons);
                if (basic == null) continue;
                var own = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { basic.Id };
                foreach (JToken s in device["services"] as JArray ?? new JArray()) if (s["rid"] != null) own.Add((string)s["rid"]);
                bool home = false;
                var groups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (JToken behavior in behaviors)
                {
                    var config = behavior["configuration"] as JContainer;
                    if (config == null || !config.Descendants().Any(t => t.Type == JTokenType.String && own.Contains((string)t))) continue;
                    foreach (JObject target in config.Descendants().OfType<JObject>())
                    {
                        string type = (string)target["rtype"], rid = (string)target["rid"];
                        if (rid == null) continue;
                        if (type == "bridge_home") home = true;
                        else if (type == "room" || type == "zone") groups.Add(rid);
                    }
                }
                foreach (JToken room in rooms)
                    if (room["id"] != null && Children(room).Contains(basic.Id, StringComparer.OrdinalIgnoreCase)) groups.Add((string)room["id"]);
                bool otherRoom = !home && groups.Count > 0 && !groups.Overlaps(areaGroups);

                JToken state = power.FirstOrDefault(p => string.Equals((string)p["owner"]?["rid"], basic.Id, StringComparison.OrdinalIgnoreCase))?["power_state"];
                JToken percent = state?["battery_level"];
                string level = (string)state?["battery_state"];
                found.Add(new DimmerSwitch(basic.Id, basic.Name, basic.Roles.ToDictionary(r => r.Key, r => r.Value), otherRoom,
                    percent != null && percent.Type == JTokenType.Integer ? Math.Max(0, Math.Min(100, (int)percent)) : (int?)null,
                    level == "low" || level == "critical"));
            }
            return found.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).Take(20).ToList();
        }

        private static IEnumerable<string> Children(JToken group)
        {
            return (group["children"] as JArray ?? new JArray()).Select(c => (string)c["rid"]).Where(r => r != null);
        }

        /// <summary>For the menu: [{id, name, other_room, battery, low}], without the buttons.</summary>
        internal static JArray ToJson(IEnumerable<DimmerSwitch> switches)
        {
            return new JArray(switches.Select(s =>
            {
                var o = new JObject { ["id"] = s.Id, ["name"] = s.Name, ["other_room"] = s.OtherRoom };
                if (s.Battery != null) { o["battery"] = s.Battery.Value; o["low"] = s.Low; }
                return o;
            }));
        }

        /// <summary>The device and its button resources, or null when the device is not a dimmer switch.</summary>
        public static DimmerSwitch From(JToken device, JArray buttons)
        {
            if (device == null || !IsDimmer(device)) return null;
            string id = (string)device["id"];
            string model = (string)device["product_data"]?["model_id"] ?? "";
            var own = new HashSet<string>((device["services"] as JArray ?? new JArray())
                .Where(s => (string)s["rtype"] == "button").Select(s => (string)s["rid"]).Where(r => r != null), StringComparer.OrdinalIgnoreCase);
            var roles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (JToken button in buttons ?? new JArray())
            {
                string rid = (string)button["id"];
                JToken control = button["metadata"]?["control_id"];
                if (rid == null || !own.Contains(rid) || control == null || control.Type != JTokenType.Integer) continue;
                string role = RoleOf(model, (int)control);
                if (role != null) roles[rid] = role;
            }
            return new DimmerSwitch(id.ToLowerInvariant(), TvSettings.CleanName((string)device["metadata"]?["name"]) ?? "Dimmer switch", roles);
        }
    }

    /// <summary>The bridge's button presses, for sessions that follow a dimmer switch.</summary>
    public interface ISwitchEvents
    {
        /// <summary>The bridge's dimmer switches, each marked when it serves only other rooms than these lights'.</summary>
        IReadOnlyList<DimmerSwitch> Switches(IReadOnlyList<string> areaLights, CancellationToken token);
        /// <summary>
        /// Calls back with (button id, event) for each button report until the
        /// token is cancelled or the bridge closes the stream. Throws when the
        /// stream cannot be opened.
        /// </summary>
        void Listen(Action<string, string> onButton, CancellationToken token);
    }

    /// <summary>
    /// Reads the bridge's server-sent events: lines, a blank line ends an event,
    /// lines starting with ':' are comments. Each event's data is a JSON array of
    /// updates; button reports are passed on. A line or event over 64 KiB is
    /// dropped, never buffered without limit.
    /// </summary>
    public sealed class EventStreamParser
    {
        public const int MaxEventBytes = 64 * 1024;
        private readonly Action<string, string> _onButton;
        private readonly List<byte> _line = new List<byte>();
        private readonly StringBuilder _data = new StringBuilder();
        private bool _overflow;

        public EventStreamParser(Action<string, string> onButton) { _onButton = onButton; }

        public void Feed(byte[] buffer, int count)
        {
            for (int i = 0; i < count; i++)
            {
                byte b = buffer[i];
                if (b == (byte)'\n') { Line(); continue; }
                if (b == (byte)'\r') continue;
                if (_line.Count >= MaxEventBytes) { _overflow = true; continue; }
                _line.Add(b);
            }
        }

        private void Line()
        {
            string line = Encoding.UTF8.GetString(_line.ToArray());
            _line.Clear();
            if (line.Length == 0) { Dispatch(); return; }
            if (line[0] == ':') return;
            if (!line.StartsWith("data:", StringComparison.Ordinal)) return;
            string value = line.Substring(5);
            if (value.StartsWith(" ", StringComparison.Ordinal)) value = value.Substring(1);
            if (_data.Length + value.Length > MaxEventBytes) { _overflow = true; return; }
            if (_data.Length > 0) _data.Append('\n');
            _data.Append(value);
        }

        private void Dispatch()
        {
            string data = _data.ToString();
            bool overflow = _overflow;
            _data.Clear(); _overflow = false;
            if (overflow || data.Length == 0) return;
            JArray events;
            try
            {
                using (var reader = new JsonTextReader(new System.IO.StringReader(data)) { MaxDepth = 32 })
                    events = JToken.ReadFrom(reader) as JArray;
            }
            catch (JsonException) { return; }
            if (events == null) return;
            foreach (JToken update in events)
            {
                if ((string)update?["type"] != "update") continue;
                foreach (JToken resource in update["data"] as JArray ?? new JArray())
                {
                    if ((string)resource?["type"] != "button") continue;
                    string id = (string)resource["id"];
                    JToken button = resource["button"];
                    string ev = (string)button?["button_report"]?["event"] ?? (string)button?["last_event"];
                    if (id != null && ev != null) _onButton(id, ev);
                }
            }
        }
    }

    /// <summary>
    /// Follows the bridge's dimmer switches while a session streams. A press
    /// counts only from a switch that controls sync at that moment, so turning one
    /// on or off in the menu takes effect at once. Brighten and Dim step the sync
    /// brightness on a press and while held; Off (or the power button) ends the
    /// session with <see cref="SessionEnd.Switch"/>. Reconnects while the session
    /// lasts; a bridge without dimmer switches stops it quietly.
    /// </summary>
    internal sealed class SwitchWatch
    {
        public const double RetrySeconds = 2, SlowRetrySeconds = 5;
        private readonly ISwitchEvents _events;
        private readonly IReadOnlyList<string> _areaLights;
        private readonly Func<DimmerSwitch, bool> _controls;
        private readonly Action<int> _step;
        private readonly Action<string> _log;
        private readonly CancellationToken _token;
        private Dictionary<string, (DimmerSwitch device, string role)> _buttons = new Dictionary<string, (DimmerSwitch, string)>();
        private volatile string _verdict;

        public SwitchWatch(ISwitchEvents events, IReadOnlyList<string> areaLights, Func<DimmerSwitch, bool> controls,
            Action<int> step, Action<string> log, CancellationToken token)
        {
            _events = events; _areaLights = areaLights ?? new string[0]; _controls = controls;
            _step = step; _log = log ?? (_ => { }); _token = token;
        }

        /// <summary>Null while sync goes on; <see cref="SessionEnd.Switch"/> once Off was pressed.</summary>
        public string Check() { return _verdict; }

        /// <summary>The switches whose buttons count.</summary>
        internal void Use(IEnumerable<DimmerSwitch> switches)
        {
            var map = new Dictionary<string, (DimmerSwitch, string)>(StringComparer.OrdinalIgnoreCase);
            foreach (DimmerSwitch device in switches)
                foreach (var role in device.Roles) map[role.Key] = (device, role.Value);
            _buttons = map;
        }

        /// <summary>
        /// Runs until the session's token is cancelled. Never throws: it runs on a
        /// background thread, where an exception would end the whole service.
        /// </summary>
        public void Run()
        {
            try { Follow(); }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
            catch (Exception ex) { _log("Dimmer switch: stopped following the switches (" + ex.GetType().Name + ")."); }
            _log("Dimmer switch: watch ended.");
        }

        private void Follow()
        {
            bool known = false;
            int failures = 0;
            while (!_token.IsCancellationRequested)
            {
                try
                {
                    if (!known)
                    {
                        IReadOnlyList<DimmerSwitch> switches = _events.Switches(_areaLights, _token);
                        if (switches.Count == 0) { _log("Dimmer switch: none on the bridge."); return; }
                        Use(switches);
                        known = true;
                        _log("Dimmer switch: " + string.Join(", ", switches.Select(d => d.Name + (_controls(d) ? " controls sync" : " left alone"))) + ".");
                    }
                    if (failures == 0 || failures % 10 == 0) _log("Dimmer switch: listening for presses.");
                    _events.Listen(Handle, _token);
                    failures = 0;
                }
                catch (OperationCanceledException) { return; }
                catch (BridgeAccessException) { _log("Dimmer switch: the bridge refused the event stream."); return; }
                catch (BridgeIdentityException) { _log("Dimmer switch: the bridge's certificate changed; not listening."); return; }
                catch (Exception ex)
                {
                    failures++;
                    // The first failure and then every tenth, so a bridge that is away does not flood the log.
                    if (failures == 1 || failures % 10 == 0)
                        _log("Dimmer switch: " + (known ? "event stream" : "reading the switches") + " failed (" + Describe(ex) + "); trying again.");
                }
                if (_verdict != null) return;
                double wait = failures > 2 ? SlowRetrySeconds : RetrySeconds;
                if (_token.WaitHandle.WaitOne(TimeSpan.FromSeconds(wait))) return;
            }
        }

        private static string Describe(Exception ex)
        {
            return ex is BridgeHttpException http ? "HTTP " + http.Status : ex is BridgeException ? ex.Message : ex.GetType().Name;
        }

        internal void Handle(string buttonId, string ev)
        {
            if (_verdict != null || buttonId == null || !_buttons.TryGetValue(buttonId, out var button) || !_controls(button.device)) return;
            bool press = ev == "initial_press", held = ev == "repeat";
            switch (button.role)
            {
                case DimmerSwitch.Up: if (press || held) _step(1); break;
                case DimmerSwitch.Down: if (press || held) _step(-1); break;
                case DimmerSwitch.Off:
                case DimmerSwitch.Power:
                    if (press) { _verdict = SessionEnd.Switch; _log("Dimmer switch: Off pressed on " + button.device.Name + "; stopping sync."); }
                    break;
            }
        }
    }

    public sealed partial class BridgeClient : ISwitchEvents
    {
        public IReadOnlyList<DimmerSwitch> Switches(IReadOnlyList<string> areaLights, CancellationToken token)
        {
            return SwitchesFrom(areaLights, Clip(HttpMethod.Get, "light", null, token), Clip(HttpMethod.Get, "device", null, token),
                new JArray(), token, reuse: false);
        }

        /// <summary>How long the health read reuses the buttons, setups and rooms it read.</summary>
        internal const int SetupReuseMs = 60000;
        private readonly object _setupGate = new object();
        private JArray[] _setup;
        private readonly System.Diagnostics.Stopwatch _setupAge = new System.Diagnostics.Stopwatch();

        /// <summary>
        /// The dimmer switches among these devices; reads buttons, setups and rooms only
        /// when there is one. The health read, repeated while the menu is open, reuses
        /// those four reads for a minute: they rarely change, and each read made the
        /// Lights and accessories page wait longer before it could flash a light.
        /// </summary>
        private List<DimmerSwitch> SwitchesFrom(IReadOnlyList<string> areaLights, JArray lights, JArray devices, JArray power, CancellationToken token,
            bool reuse)
        {
            if (!devices.Any(DimmerSwitch.IsDimmer)) return new List<DimmerSwitch>();
            JArray[] setup = null;
            if (reuse)
                lock (_setupGate)
                    if (_setup != null && _setupAge.ElapsedMilliseconds < SetupReuseMs) setup = _setup;
            if (setup == null)
            {
                setup = new[] { Clip(HttpMethod.Get, "button", null, token), Optional("behavior_instance", token),
                    Clip(HttpMethod.Get, "room", null, token), Clip(HttpMethod.Get, "zone", null, token) };
                lock (_setupGate) { _setup = setup; _setupAge.Restart(); }
            }
            return DimmerSwitch.All(areaLights, lights, devices, setup[0], setup[1], setup[2], setup[3], power);
        }

        /// <summary>A resource list an older bridge may not have: empty then, instead of failing the read.</summary>
        private JArray Optional(string type, CancellationToken token)
        {
            try { return Clip(HttpMethod.Get, type, null, token); }
            catch (BridgeHttpException ex) when (ex.Status == 404) { return new JArray(); }
        }

        public void Listen(Action<string, string> onButton, CancellationToken token)
        {
            using (var http = new HttpClient(_newHandler(), true)
            {
                BaseAddress = new UriBuilder("https", _settings.Ip, _settings.HttpsPort).Uri,
                Timeout = Timeout.InfiniteTimeSpan
            })
            using (var request = new HttpRequestMessage(HttpMethod.Get, "/eventstream/clip/v2"))
            using (var opening = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                // Never log the request or the stream: an error could echo the key.
                request.Headers.Accept.ParseAdd("text/event-stream");
                request.Headers.Add("hue-application-key", _settings.Username);
                opening.CancelAfter(_settings.HttpTimeoutMs);
                HttpResponseMessage response;
                try { response = http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, opening.Token).GetAwaiter().GetResult(); }
                catch (HttpRequestException)
                {
                    Exception trustFailure = _trustFailure;
                    if (trustFailure != null) throw trustFailure;
                    throw new BridgeConnectionException("Could not open the bridge's event stream.");
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                { throw new BridgeConnectionException("The bridge's event stream did not open in time."); }
                using (response)
                {
                    int status = (int)response.StatusCode;
                    if (status == 401 || status == 403) throw new BridgeAccessException();
                    if (!response.IsSuccessStatusCode) throw new BridgeHttpException(status);
                    var parser = new EventStreamParser(onButton);
                    // A blocking read ends when the session ends: the token closes the reply.
                    using (token.Register(response.Dispose))
                    {
                        try
                        {
                            using (var stream = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                            {
                                var chunk = new byte[4096];
                                int read;
                                while ((read = stream.Read(chunk, 0, chunk.Length)) > 0) parser.Feed(chunk, read);
                            }
                            // Closing the reply on cancel can look like the end of the stream.
                            token.ThrowIfCancellationRequested();
                        }
                        catch (Exception ex) when (token.IsCancellationRequested && (ex is System.IO.IOException || ex is ObjectDisposedException || ex is HttpRequestException))
                        { token.ThrowIfCancellationRequested(); }
                        catch (Exception ex) when (ex is System.IO.IOException || ex is ObjectDisposedException || ex is HttpRequestException)
                        { throw new BridgeConnectionException("The bridge's event stream closed."); }
                    }
                }
            }
        }
    }
}
