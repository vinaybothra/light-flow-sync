using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Newtonsoft.Json.Linq;
using LightFlowSync.Core;
using Xunit;

namespace LightFlowSync.Core.Tests
{
    public class DimmerSwitchTests
    {
        const string DeviceV2 = "aaaaaaaa-0000-4000-8000-000000000001", DeviceV1 = "aaaaaaaa-0000-4000-8000-000000000002";
        static string Button(int device, int control) { return $"bbbbbbbb-000{device}-4000-8000-00000000000{control}"; }

        static JObject Device(string id, string model, string product, string name, int device, int buttons = 4)
        {
            var services = new JArray(Enumerable.Range(1, buttons).Select(i => new JObject { ["rid"] = Button(device, i), ["rtype"] = "button" }));
            services.Add(new JObject { ["rid"] = "cccccccc-0000-4000-8000-00000000000" + device, ["rtype"] = "device_power" });
            return new JObject
            {
                ["id"] = id, ["type"] = "device", ["metadata"] = new JObject { ["name"] = name },
                ["product_data"] = new JObject { ["model_id"] = model, ["product_name"] = product }, ["services"] = services
            };
        }

        static JArray Buttons(int device, int count = 4)
        {
            return new JArray(Enumerable.Range(1, count).Select(i => new JObject
            { ["id"] = Button(device, i), ["type"] = "button", ["metadata"] = new JObject { ["control_id"] = i } }));
        }

        static DimmerSwitch V2 => DimmerSwitch.From(Device(DeviceV2, "RWL022", "Hue dimmer switch", "Living room dimmer", 1), Buttons(1));
        static DimmerSwitch V1Elsewhere => new DimmerSwitch(DeviceV1, "Bedroom dimmer", V1.Roles.ToDictionary(r => r.Key, r => r.Value), otherRoom: true);
        static DimmerSwitch V1 => DimmerSwitch.From(Device(DeviceV1, "RWL021", "Hue dimmer switch", "Old dimmer", 2), Buttons(2));

        static string Event(string button, string ev)
        {
            var data = new JArray(new JObject
            {
                ["creationtime"] = "2026-12-05T20:00:00Z", ["id"] = "e1", ["type"] = "update",
                ["data"] = new JArray(new JObject
                {
                    ["id"] = button, ["type"] = "button", ["owner"] = new JObject { ["rid"] = DeviceV2, ["rtype"] = "device" },
                    ["button"] = new JObject { ["button_report"] = new JObject { ["event"] = ev, ["updated"] = "2026-12-05T20:00:00Z" } }
                })
            });
            return "id: 1:0\ndata: " + data.ToString(Newtonsoft.Json.Formatting.None) + "\n\n";
        }

        static List<string> Parse(params string[] chunks)
        {
            var seen = new List<string>();
            var parser = new EventStreamParser((id, ev) => seen.Add(id + " " + ev));
            foreach (string chunk in chunks) { byte[] b = Encoding.UTF8.GetBytes(chunk); parser.Feed(b, b.Length); }
            return seen;
        }

        // ---- The bridge's event stream ----

        [Fact]
        public void ButtonReportsComeThroughWhateverTheChunking()
        {
            string stream = ": hi\n\n" + Event(Button(1, 2), "initial_press") + Event(Button(1, 2), "repeat");
            var expected = new[] { Button(1, 2) + " initial_press", Button(1, 2) + " repeat" };
            Assert.Equal(expected, Parse(stream));
            // One byte at a time, and with CRLF line ends.
            Assert.Equal(expected, Parse(stream.Select(c => c.ToString()).ToArray()));
            Assert.Equal(expected, Parse(stream.Replace("\n", "\r\n")));
        }

        [Fact]
        public void OtherResourcesBadJsonAndOversizedEventsAreIgnored()
        {
            string light = "data: [{\"type\":\"update\",\"data\":[{\"id\":\"x\",\"type\":\"light\",\"on\":{\"on\":true}}]}]\n\n";
            string bad = "data: [{\"type\":\n\n";
            string huge = "data: [" + new string(' ', EventStreamParser.MaxEventBytes + 10) + "]\n\n";
            Assert.Empty(Parse(light, bad, huge));
            // The stream recovers after each.
            Assert.Single(Parse(light, bad, huge, Event(Button(1, 3), "initial_press")));
        }

        [Fact]
        public void AnEventSplitOverSeveralDataLinesIsJoined()
        {
            string one = Event(Button(1, 2), "initial_press");
            string json = one.Substring(one.IndexOf("data: ", StringComparison.Ordinal) + 6).TrimEnd('\n');
            int half = json.Length / 2;
            Assert.Single(Parse("data: " + json.Substring(0, half) + "\ndata: " + json.Substring(half) + "\n\n"));
        }

        // ---- Switches and their buttons ----

        [Fact]
        public void EachModelsButtonsGetTheirRoles()
        {
            Assert.Equal(new[] { "power", "up", "down", "hue" }, Enumerable.Range(1, 4).Select(i => V2.Roles[Button(1, i)]));
            Assert.Equal(new[] { "on", "up", "down", "off" }, Enumerable.Range(1, 4).Select(i => V1.Roles[Button(2, i)]));
            Assert.Equal("Living room dimmer", V2.Name);
        }

        [Fact]
        public void OnlyDimmerSwitchesAreOffered()
        {
            Assert.True(DimmerSwitch.IsDimmer(Device(DeviceV2, "RWL022", "Hue dimmer switch", "A", 1)));
            Assert.True(DimmerSwitch.IsDimmer(Device(DeviceV2, "XYZ", "Hue dimmer switch", "A", 1)));
            Assert.False(DimmerSwitch.IsDimmer(Device(DeviceV2, "ROM001", "Hue smart button", "A", 1, buttons: 1)));
            Assert.False(DimmerSwitch.IsDimmer(Device(DeviceV2, "RDM002", "Hue tap dial switch", "A", 1)));
            Assert.Null(DimmerSwitch.From(Device(DeviceV2, "LCT015", "Hue color lamp", "A", 1, buttons: 0), Buttons(1)));
        }

        static JObject Group(string id, string type, params (string rid, string rtype)[] children)
        {
            return new JObject { ["id"] = id, ["type"] = type,
                ["children"] = new JArray(children.Select(c => new JObject { ["rid"] = c.rid, ["rtype"] = c.rtype })) };
        }

        static JObject Setup(string device, params (string rid, string rtype)[] where)
        {
            // As the Hue app saves a switch's setup: the switch, its buttons and the rooms it controls.
            return new JObject
            {
                ["id"] = Guid.NewGuid().ToString(), ["type"] = "behavior_instance",
                ["configuration"] = new JObject
                {
                    ["device"] = new JObject { ["rid"] = device, ["rtype"] = "device" },
                    ["where"] = new JArray(where.Select(w => new JObject { ["group"] = new JObject { ["rid"] = w.rid, ["rtype"] = w.rtype } }))
                }
            };
        }

        [Fact]
        public void EverySwitchSteersSyncUnlessItsSetupIsForOtherRoomsOnly()
        {
            const string DeviceV2b = "aaaaaaaa-0000-4000-8000-000000000003", DeviceV2c = "aaaaaaaa-0000-4000-8000-000000000004";
            var devices = new JArray(Device(DeviceV2, "RWL022", "Hue dimmer switch", "Living room dimmer", 1),
                Device(DeviceV1, "RWL021", "Hue dimmer switch", "Bedroom dimmer", 2),
                Device(DeviceV2b, "RWL022", "Hue dimmer switch", "Hall dimmer", 3),
                Device(DeviceV2c, "RWL022", "Hue dimmer switch", "New dimmer", 4),
                Device("dddddddd-0000-4000-8000-000000000003", "ROM001", "Hue smart button", "Button", 5, buttons: 1),
                new JObject { ["id"] = "lamp-device", ["type"] = "device", ["services"] = new JArray() });
            var buttons = new JArray(Buttons(1).Concat(Buttons(2)).Concat(Buttons(3)).Concat(Buttons(4)));
            var lights = new JArray(new JObject { ["id"] = "lamp", ["owner"] = new JObject { ["rid"] = "lamp-device" } });
            var rooms = new JArray(Group("living", "room", ("lamp-device", "device")), Group("bedroom", "room", ("other-device", "device")),
                Group("hall", "room", (DeviceV2b, "device")));
            var zones = new JArray(Group("tv-zone", "zone", ("lamp", "light")));
            var behaviors = new JArray(Setup(DeviceV2, ("tv-zone", "zone")), Setup(DeviceV1, ("bedroom", "room")),
                new JObject { ["type"] = "behavior_instance", ["configuration"] = new JObject { ["where"] = new JArray() } });
            var power = new JArray(new JObject { ["owner"] = new JObject { ["rid"] = DeviceV1 }, ["power_state"] = new JObject { ["battery_level"] = 9, ["battery_state"] = "critical" } });

            List<DimmerSwitch> all = DimmerSwitch.All(new[] { "lamp" }, lights, devices, buttons, behaviors, rooms, zones, power);
            Assert.Equal(new[] { "Bedroom dimmer", "Hall dimmer", "Living room dimmer", "New dimmer" }, all.Select(d => d.Name));
            // Living room: set up for a zone with the lamp. New: no setup known. Bedroom and hall: only other rooms.
            Assert.Equal(new[] { true, true, false, false }, all.Select(d => d.OtherRoom));
            Assert.Equal(9, all[0].Battery);
            Assert.True(all[0].Low);
            Assert.Null(all[2].Battery);

            // A setup for the whole home counts as the area's room.
            behaviors.Add(Setup(DeviceV1, ("home", "bridge_home")));
            Assert.False(DimmerSwitch.All(new[] { "lamp" }, lights, devices, buttons, behaviors, rooms, zones, power)[0].OtherRoom);

            JArray json = DimmerSwitch.ToJson(all);
            NativeOracle.EqualJson(JObject.Parse(@"{""id"":""" + DeviceV1 + @""",""name"":""Bedroom dimmer"",""other_room"":true,""battery"":9,""low"":true}"), json[0]);
            JObject health = BridgeClient.HealthReport(new string[0], new JArray(), devices, new JArray(), new JArray(), power);
            Assert.Empty((JArray)health["accessories"]);   // a dimmer switch is listed with the switches instead
        }

        // ---- Following a switch ----

        static (SwitchWatch watch, List<int> steps) Watch(Func<DimmerSwitch, bool> controls = null)
        {
            var steps = new List<int>();
            var watch = new SwitchWatch(null, null, controls ?? (_ => true), steps.Add, null, CancellationToken.None);
            watch.Use(new[] { V2, V1 });
            return (watch, steps);
        }

        [Fact]
        public void BrightenAndDimStepOnAPressAndWhileHeld()
        {
            var (watch, steps) = Watch();
            watch.Handle(Button(1, 2), "initial_press");
            watch.Handle(Button(1, 2), "repeat");
            watch.Handle(Button(1, 2), "long_release");
            watch.Handle(Button(1, 3), "initial_press");
            watch.Handle(Button(1, 3), "short_release");
            watch.Handle(Button(1, 4), "initial_press");   // the Hue button does nothing here
            Assert.Equal(new[] { 1, 1, -1 }, steps);
            Assert.Null(watch.Check());
        }

        [Fact]
        public void OffOrPowerEndsTheSessionAndOnDoesNot()
        {
            var (v2, _) = Watch();
            v2.Handle(Button(1, 1), "initial_press");
            Assert.Equal(SessionEnd.Switch, v2.Check());

            var (v1, steps) = Watch();
            v1.Handle(Button(2, 1), "initial_press");      // On
            Assert.Null(v1.Check());
            v1.Handle(Button(2, 4), "initial_press");      // Off
            Assert.Equal(SessionEnd.Switch, v1.Check());
            v1.Handle(Button(2, 2), "initial_press");      // nothing after Off
            Assert.Empty(steps);
        }

        [Fact]
        public void ASwitchTurnedOffAndUnknownButtonsAreIgnored()
        {
            bool v1On = false;
            var (watch, steps) = Watch(d => d.Id == DeviceV2 || v1On);
            watch.Handle(Button(2, 2), "initial_press");
            watch.Handle(Button(2, 4), "initial_press");
            watch.Handle(Button(7, 2), "initial_press");
            Assert.Empty(steps);
            Assert.Null(watch.Check());
            v1On = true;                                         // turned on mid-session: counts at once
            watch.Handle(Button(2, 2), "initial_press");
            Assert.Equal(new[] { 1 }, steps);
        }

        sealed class Events : ISwitchEvents
        {
            public DimmerSwitch[] Found = { V2 };
            public int Listens;
            public readonly BlockingCollection<(string, string)> Presses = new BlockingCollection<(string, string)>();
            public Exception FailFirst;
            public IReadOnlyList<DimmerSwitch> Switches(IReadOnlyList<string> areaLights, CancellationToken token) { return Found; }
            public void Listen(Action<string, string> onButton, CancellationToken token)
            {
                if (Interlocked.Increment(ref Listens) == 1 && FailFirst != null) throw FailFirst;
                foreach (var (id, ev) in Presses.GetConsumingEnumerable(token)) onButton(id, ev);
            }
        }

        [Fact]
        public void TheWatchListensAgainAfterTheStreamFailsAndStopsWithTheSession()
        {
            var events = new Events { FailFirst = new BridgeConnectionException("gone") };
            var steps = new List<int>();
            using var stop = new CancellationTokenSource();
            var watch = new SwitchWatch(events, null, _ => true, s => { lock (steps) steps.Add(s); }, null, stop.Token);
            var run = new Thread(watch.Run);
            run.Start();
            events.Presses.Add((Button(1, 3), "initial_press"));
            Assert.True(SpinWait.SpinUntil(() => { lock (steps) return steps.Count == 1; }, 10000), "the press after the retry arrives");
            Assert.Equal(2, events.Listens);
            stop.Cancel();
            Assert.True(run.Join(5000));
        }

        [Fact]
        public void AWatchWhoseSessionIsGoneEndsInsteadOfThrowing()
        {
            // A watch on a background thread must never throw: it would end the whole service.
            var source = new CancellationTokenSource();
            CancellationToken token = source.Token;
            source.Dispose();
            var events = new Events { FailFirst = new BridgeConnectionException("gone") };
            var log = new List<string>();
            new SwitchWatch(events, null, _ => true, _ => { }, log.Add, token).Run();
            Assert.Contains(log, l => l.Contains("event stream failed (gone)"));
            Assert.Contains(log, l => l.Contains("watch ended"));
        }

        [Fact]
        public void ABridgeWithoutDimmerSwitchesStopsTheWatchQuietly()
        {
            var events = new Events { Found = new DimmerSwitch[0] };
            var log = new List<string>();
            new SwitchWatch(events, null, _ => true, _ => { }, log.Add, CancellationToken.None).Run();
            Assert.Equal(0, events.Listens);
            Assert.Contains(log, l => l.Contains("none on the bridge"));
        }

        // ---- Levels, settings and the sender ----

        [Fact]
        public void LevelsStepAndStopAtTheEnds()
        {
            Assert.Equal(80, Advanced.DimmerLevels.Step(100, -1));
            Assert.Equal(100, Advanced.DimmerLevels.Step(100, 1));
            Assert.Equal(10, Advanced.DimmerLevels.Step(10, -1));
            Assert.Equal(45, Advanced.DimmerLevels.Step(30, 1));
            Assert.Equal(100, Advanced.DimmerLevels.Step(55, -1));   // not a level: back to the default
        }

        [Fact]
        public void TheSwitchChoicesAndLevelAreSavedAndReadSafely()
        {
            var json = JObject.Parse(NativeOracle.Config().Serialize());
            var tv = SyncConfiguration.Parse(json.ToString()).Tv;
            Assert.Empty(tv.DimmerSwitches);
            Assert.Equal(100, tv.DimmerLevel);
            json["tv"]["dimmer_switches"] = new JObject { [DeviceV2.ToUpperInvariant()] = false, [DeviceV1] = true, ["../device"] = false, ["dddddddd-0000-4000-8000-000000000003"] = "yes" };
            json["tv"]["dimmer_level"] = 45;
            tv = SyncConfiguration.Parse(json.ToString()).Tv;
            Assert.Equal(new Dictionary<string, bool> { [DeviceV2] = false, [DeviceV1] = true }, tv.DimmerSwitches);
            Assert.Equal(45, tv.DimmerLevel);
            Assert.Equal(tv.DimmerSwitches, SyncConfiguration.Parse(JObject.Parse(json.ToString()).ToString()).Tv.DimmerSwitches);
            json["tv"]["dimmer_switches"] = "nonsense";
            json["tv"]["dimmer_level"] = 50;
            Assert.ThrowsAny<Exception>(() => SyncConfiguration.Parse(json.ToString()));
            json["tv"]["dimmer_switches"] = null;
            tv = SyncConfiguration.Parse(json.ToString()).Tv;
            Assert.Empty(tv.DimmerSwitches);
            Assert.Equal(100, tv.DimmerLevel);
        }

        static int Red(JObject send)
        {
            // HueStream v2: a 52-byte header, then per channel an id and three 16-bit values.
            string hex = (string)send["message"];
            return Convert.ToInt32(hex.Substring(53 * 2, 4), 16);
        }

        [Fact]
        public void TheDimmerLevelScalesWhatTheLightsAreSent()
        {
            int RedAt(int level)
            {
                var clock = new VirtualClock();
                using var mailbox = new FrameMailbox();
                mailbox.Publish(1, 1, Enumerable.Repeat((byte)255, 12).ToArray(), 0);
                var control = new StreamControl(true, responseMode: ResponseModes.Current);
                control.SetDimmerLevel(level);
                var transport = new RecordingDtls(clock);
                transport.AfterSend = () => { if (transport.Sends.Count == 3) control.SetEnabled(false); };
                var channels = new[] { new Channel(0, 0, 0, 0) };
                new SenderLoop(clock).Run(transport, mailbox, channels, NativeOracle.Config().Area.Id, NativeOracle.Config().Output, control,
                    CancellationToken.None, _ => { });
                return Red(transport.Sends[1]);
            }
            int full = RedAt(100), dimmed = RedAt(30);
            Assert.True(full > 60000, "full white is sent near the top");
            Assert.InRange(dimmed, 1000, full * 2 / 3);
        }

        [Fact]
        public void WithTheMenuOpenADimmerStepChangesTheHeldColoursAndABrightnessPreviewShowsFullLevel()
        {
            var clock = new VirtualClock();
            using var mailbox = new FrameMailbox();
            mailbox.Publish(1, 1, Enumerable.Repeat((byte)255, 12).ToArray(), 0);
            var control = new StreamControl(true, responseMode: ResponseModes.Current);
            var transport = new RecordingDtls(clock);
            var red = new Dictionary<string, int>();
            transport.AfterSend = () =>
            {
                int n = transport.Sends.Count;
                if (n == 3) { red["streaming"] = Red(transport.Sends[2]); control.Hold(clock.Now, 60); }
                if (n == 6) { red["held"] = Red(transport.Sends[5]); control.SetDimmerLevel(30); }
                if (n == 9) { red["dimmed"] = Red(transport.Sends[8]); control.SetPreviewBrightness(BrightnessLevels.Standard); }
                if (n == 12) { red["preview"] = Red(transport.Sends[11]); control.SetEnabled(false); }
            };
            var channels = new[] { new Channel(0, 0, 0, 0) };
            new SenderLoop(clock).Run(transport, mailbox, channels, NativeOracle.Config().Area.Id, NativeOracle.Config().Output, control,
                CancellationToken.None, _ => { });
            Assert.Equal(red["streaming"], red["held"]);
            Assert.InRange(red["dimmed"], 1000, red["held"] * 2 / 3);
            Assert.Equal(red["held"], red["preview"]);
        }

        [Fact]
        public void TheHealthReadReusesTheSwitchSetupForAMinuteAndTheWatchReadsItFresh()
        {
            var device = Device(DeviceV2, "RWL022", "Hue dimmer switch", "Living room dimmer", 1);
            var handler = new ScriptedHttp();
            handler.Respond = request =>
            {
                string type = request.RequestUri.AbsolutePath.Substring("/clip/v2/resource/".Length);
                JArray data = type == "device" ? new JArray(device) : type == "button" ? Buttons(1) : new JArray();
                return ScriptedHttp.Json(new JObject { ["errors"] = new JArray(), ["data"] = data }.ToString());
            };
            int Reads(string type) => handler.Requests.Count(r => (string)r["path"] == "/clip/v2/resource/" + type);
            using (var client = new BridgeClient(NativeOracle.Config().Bridge, handler))
            {
                Assert.Single(client.Health(new string[0], CancellationToken.None)["switches"]);
                client.Health(new string[0], CancellationToken.None);
                Assert.Equal(2, Reads("device"));
                Assert.Equal(1, Reads("button"));
                Assert.Equal(1, Reads("zone"));
                Assert.Single(client.Switches(new string[0], CancellationToken.None));
                Assert.Equal(2, Reads("button"));
            }
        }

        // ---- A whole session ----

        sealed class SwitchBridge : IBridgeClient, ISwitchEvents
        {
            public readonly List<JArray> Restored = new List<JArray>();
            public readonly BlockingCollection<(string, string)> Presses = new BlockingCollection<(string, string)>();
            public readonly AutoResetEvent Delivered = new AutoResetEvent(false);
            public void VerifyIdentity(CancellationToken token) { }
            public JArray Areas(CancellationToken token) { return new JArray(); }
            public JObject Area(string id, CancellationToken token) { return (JObject)NativeOracle.Data["parsed"][0]["area"].DeepClone(); }
            public IReadOnlyList<string> LightIdsFor(JObject area, CancellationToken token) { return new[] { "off", "white", "colour" }; }
            public IReadOnlyList<JObject> LightStates(IReadOnlyList<string> ids, CancellationToken token)
            { return NativeOracle.Data["states"].Cast<JObject>().Select(s => (JObject)s.DeepClone()).ToArray(); }
            public void SetTransitionTimeZero(IReadOnlyList<string> ids, CancellationToken token) { }
            public void SetStreaming(string id, bool start, CancellationToken token) { }
            public int RestoreLightStates(IReadOnlyList<JObject> states, CancellationToken token)
            { lock (Restored) Restored.Add(new JArray(states.Select(s => s.DeepClone()))); return states.Count; }
            public IReadOnlyList<DimmerSwitch> Switches(IReadOnlyList<string> areaLights, CancellationToken token)
            {
                Asked = areaLights;
                return new[] { V2, V1Elsewhere };
            }
            public IReadOnlyList<string> Asked;
            public int Listening, Listens;
            public void Listen(Action<string, string> onButton, CancellationToken token)
            {
                Interlocked.Increment(ref Listening); Interlocked.Increment(ref Listens);
                try { foreach (var (id, ev) in Presses.GetConsumingEnumerable(token)) { onButton(id, ev); Delivered.Set(); } }
                finally { Interlocked.Decrement(ref Listening); }
            }
            public void Dispose() { }
        }

        [Fact]
        public void EachSessionsSwitchWatchEndsWithItsSession()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new SwitchBridge();
            var cfg = NativeOracle.Config();
            cfg.Bridge.HttpsPort = 12345;
            // The picture stops after a few packets, so the first session ends by itself.
            cfg.Output.IdleAfterSeconds = .2; cfg.Output.ReleaseAfterIdleSeconds = .5;
            byte[] grey = Enumerable.Repeat((byte)90, 12).ToArray();
            int sessions = 0;
            bool listened = false, firstEnded = false;
            var sync = new NativeSyncService(cfg, frames, _ => { }, clock: clock, makeBridge: (_, trust) => bridge, connect: (_, token) =>
            {
                if (++sessions == 2) firstEnded = SpinWait.SpinUntil(() => Volatile.Read(ref bridge.Listening) == 0, 5000);
                var transport = new RecordingDtls(clock);
                transport.AfterSend = () =>
                {
                    if (sessions == 1 && transport.Sends.Count == 2)
                        listened = SpinWait.SpinUntil(() => Volatile.Read(ref bridge.Listening) == 1, 5000);
                    if (transport.Sends.Count < 5) frames.Publish(1, 1, grey, clock.Now);
                };
                return transport;
            });
            frames.Publish(1, 1, grey, 0);
            clock.At(3, () => frames.Publish(1, 1, grey, clock.Now));   // a new picture starts the next session
            clock.At(6, stop.Cancel);
            sync.Run(stop.Token);
            Assert.True(listened, "the first session's watch was listening");
            Assert.True(sessions >= 2, "a second session started");
            Assert.True(firstEnded, "the first session's watch ended before the next session");
            Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref bridge.Listening) == 0, 5000), "no watch outlives the service");
        }

        [Fact]
        public void InASessionTheSwitchDimsAndItsOffTurnsTheLightsAndSyncOff()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new SwitchBridge();
            var saves = new List<SyncConfiguration>();
            var cfg = NativeOracle.Config();
            cfg.Bridge.HttpsPort = 12345;
            NativeSyncService sync = null;
            void Press(int control, int device = 1)
            {
                bridge.Presses.Add((Button(device, control), "initial_press"));
                Assert.True(bridge.Delivered.WaitOne(5000), "the press reached the watch");
            }
            sync = new NativeSyncService(cfg, frames, c => saves.Add(SyncConfiguration.Parse(c.Serialize())), clock: clock,
                makeBridge: (_, trust) => bridge, connect: (_, token) =>
                {
                    var transport = new RecordingDtls(clock);
                    transport.AfterSend = () =>
                    {
                        frames.Publish(1, 1, Enumerable.Repeat((byte)90, 12).ToArray(), clock.Now);
                        // The bedroom switch serves another room: its Off is left alone.
                        if (transport.Sends.Count == 5) { Press(3); Press(3); Press(4, device: 2); }
                        if (transport.Sends.Count == 10) Press(1);
                    };
                    return transport;
                });
            frames.Publish(1, 1, Enumerable.Repeat((byte)90, 12).ToArray(), 0);
            clock.At(5, stop.Cancel);
            sync.Run(stop.Token);

            Assert.Equal(new[] { "off", "white", "colour" }, bridge.Asked);
            Assert.Equal(60, sync.DimmerLevel);
            Assert.False(sync.Control.Enabled);
            Assert.Contains(saves, s => s.Tv.DimmerLevel == 60);
            Assert.Contains(saves, s => !s.Output.Enabled);
            var allOff = new JArray(NativeOracle.Data["states"].Select(s => new JObject { ["id"] = s["id"].DeepClone(), ["on"] = false }));
            Assert.Single(bridge.Restored);
            NativeOracle.EqualJson(allOff, bridge.Restored[0]);
        }
    }
}
