using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using Newtonsoft.Json.Linq;
using LightFlowSync.Core;
using LightFlowSync.Panel;
using Xunit;

namespace LightFlowSync.Core.Tests
{
    public partial class HueExtrasTests
    {
        static readonly string AreaId = (string)NativeOracle.Data["parsed"][0]["area"]["id"];
        const string SceneId = "4f0c7a61-5b2e-4d8e-9a3c-1e2f3a4b5c6d";

        sealed class FakeHue : IBridgeClient, ILightActions
        {
            public readonly List<string> Trace = new List<string>();
            public readonly List<JArray> Restored = new List<JArray>();
            public Func<JObject> AreaReply = () => (JObject)NativeOracle.Data["parsed"][0]["area"].DeepClone();
            public Func<JArray> AreasReply = () => new JArray();
            public bool SceneFails;
            /// <summary>Out of reach: every request fails as a network error would.</summary>
            public volatile bool Down;
            void Reach() { if (Down) { Trace.Add("unreachable"); throw new BridgeConnectionException("The Hue bridge did not answer."); } }
            public void VerifyIdentity(CancellationToken token) { Reach(); }
            public JArray Areas(CancellationToken token) { Reach(); return AreasReply(); }
            public JObject Area(string id, CancellationToken token) { Reach(); return AreaReply(); }
            public IReadOnlyList<string> LightIdsFor(JObject area, CancellationToken token) { return new[] { "off", "white", "colour", "minimal", "on" }; }
            public IReadOnlyList<JObject> LightStates(IReadOnlyList<string> ids, CancellationToken token)
            {
                Trace.Add("snapshot");
                return NativeOracle.Data["states"].Cast<JObject>().Select(s => (JObject)s.DeepClone()).ToArray();
            }
            public void SetTransitionTimeZero(IReadOnlyList<string> ids, CancellationToken token) { }
            public void SetStreaming(string id, bool start, CancellationToken token) { Reach(); Trace.Add(start ? "start" : "stop"); }
            /// <summary>Like the real client: a bridge out of reach writes no light, and the count says so.</summary>
            public int RestoreLightStates(IReadOnlyList<JObject> states, CancellationToken token)
            {
                if (Down) { Trace.Add("unreachable"); return 0; }
                Trace.Add("restore"); Restored.Add(new JArray(states.Select(s => s.DeepClone())));
                return states.Count;
            }
            public IReadOnlyList<string> FixtureLights(JObject area, CancellationToken token)
            { return Enumerable.Range(0, 8).Select(i => "L" + i).ToArray(); }
            public void Identify(string light, CancellationToken token) { Trace.Add("identify:" + light); }
            public void Signal(string light, string signal, int durationMs, double[][] colours, CancellationToken token)
            { Trace.Add("signal:" + signal + ":" + light); }
            public void PlayEffect(string light, string effect, double brightness, CancellationToken token)
            { Trace.Add("effect:" + effect + ":" + light + ":" + brightness); }
            public void ClearEffect(string light, CancellationToken token) { Trace.Add("clear:" + light); }
            public void Sunset(string light, int durationMs, CancellationToken token) { Trace.Add("sunset:" + light + ":" + durationMs); }
            public void RecallScene(string scene, CancellationToken token)
            {
                if (SceneFails) throw new BridgeException("Bridge returned HTTP 404.");
                Trace.Add("scene:" + scene);
            }
            public JArray Scenes(IReadOnlyList<string> lights, CancellationToken token)
            { return new JArray(new JObject { ["id"] = SceneId, ["name"] = "Relax", ["room"] = "Living room" }); }
            public JArray Switches;
            public JObject Health(IReadOnlyList<string> lights, CancellationToken token)
            {
                Reach(); Trace.Add("health");
                var report = new JObject { ["lights"] = new JArray(), ["accessories"] = new JArray(), ["bridge"] = new JObject { ["update"] = "none" } };
                if (Switches != null) report["switches"] = Switches.DeepClone();
                return report;
            }
            public TimeSpan? SunsetTime;
            public TimeSpan? SunsetToday(CancellationToken token) { return SunsetTime; }
            public void Dispose() { }
        }

        static NativeSyncService Make(VirtualClock clock, FrameMailbox frames, FakeHue bridge, Action<SyncConfiguration> edit = null,
            Action<RecordingDtls, NativeSyncService> afterSend = null, IWallClock wall = null)
        {
            var cfg = NativeOracle.Config();
            cfg.Bridge.HttpsPort = 12345;
            edit?.Invoke(cfg);
            NativeSyncService sync = null;
            sync = new NativeSyncService(cfg, frames, _ => { }, clock: clock, makeBridge: (_, trust) => bridge,
                connect: (_, token) =>
                {
                    var transport = new RecordingDtls(clock);
                    if (afterSend != null) transport.AfterSend = () => afterSend(transport, sync);
                    return transport;
                }, background: work => work(), wall: wall);
            return sync;
        }

        static byte[] Picture(byte value) { return Enumerable.Repeat(value, 12).ToArray(); }
        static void Publish(FrameMailbox frames, byte[] picture, double at) { frames.Publish(1, 1, picture, at); }

        // ---- 5. A still picture plays an effect and sync comes back when it moves ----

        [Fact]
        public void AStillPicturePlaysTheEffectThenSyncResumesWithTheFirstSnapshot()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new FakeHue();
            byte[] picture = Picture(90);
            var sync = Make(clock, frames, bridge, c => c.Tv.WhenStill = "candle",
                (transport, s) => Publish(frames, picture, clock.Now));
            Publish(frames, picture, 0);
            string resting = null, streaming = null;
            clock.At(35, () => resting = sync.State);
            clock.At(40, () => { picture = Picture(200); Publish(frames, picture, 40); });
            clock.At(43, () => streaming = sync.State);
            clock.At(45, stop.Cancel);
            sync.Run(stop.Token);

            Assert.Equal("resting", resting);
            Assert.Equal("streaming", streaming);
            Assert.Single(bridge.Trace, "snapshot");
            Assert.Equal(2, bridge.Trace.Count(t => t == "start"));
            // Each light at the brightness it had before sync; 40 % for one that was off.
            Assert.Contains("effect:candle:white:54", bridge.Trace);
            Assert.Contains("effect:candle:colour:67", bridge.Trace);
            Assert.Contains("effect:candle:off:40", bridge.Trace);
            // The rest kept the snapshot, so it never restored in between.
            int effect = bridge.Trace.IndexOf("effect:candle:white:54");
            Assert.True(bridge.Trace.IndexOf("restore") > bridge.Trace.LastIndexOf("start"));
            Assert.True(bridge.Trace.IndexOf("clear:white") > effect);
            Assert.Single(bridge.Restored);
            NativeOracle.EqualJson(NativeOracle.Data["states"], bridge.Restored[0]);
        }

        [Fact]
        public void KeepLeavesAStillPictureStreaming()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new FakeHue();
            var sync = Make(clock, frames, bridge, null, (transport, s) => Publish(frames, Picture(90), clock.Now));
            Publish(frames, Picture(90), 0);
            string state = null;
            clock.At(39, () => state = sync.State);
            clock.At(40, stop.Cancel);
            sync.Run(stop.Token);
            Assert.Equal("streaming", state);
            Assert.DoesNotContain(bridge.Trace, t => t.StartsWith("effect:"));
            Assert.Single(bridge.Trace, "start");
        }

        [Fact]
        public void StopSyncWhileRestingEndsTheEffectAndRestores()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new FakeHue();
            var sync = Make(clock, frames, bridge, c => { c.Tv.WhenStill = "fire"; c.Tv.WhenTvOff = TvOffActions.Off; },
                (transport, s) => Publish(frames, Picture(90), clock.Now));
            Publish(frames, Picture(90), 0);
            clock.At(35, () => sync.SetEnabled(false));
            clock.At(37, stop.Cancel);
            sync.Run(stop.Token);
            Assert.Single(bridge.Trace, "start");
            Assert.True(bridge.Trace.IndexOf("restore") > bridge.Trace.IndexOf("clear:on"));
            // Stop sync always restores, whatever the choice for the TV.
            NativeOracle.EqualJson(NativeOracle.Data["states"], bridge.Restored.Single());
        }

        [Fact]
        public void TheTvTurningOffWhileRestingAppliesTheTvOffChoice()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new FakeHue();
            var sync = Make(clock, frames, bridge, c => { c.Tv.WhenStill = "cosmos"; c.Tv.WhenTvOff = TvOffActions.Off; },
                (transport, s) => Publish(frames, Picture(90), clock.Now));
            Publish(frames, Picture(90), 0);
            clock.At(35, () => sync.SetTvPower(false));
            clock.At(37, stop.Cancel);
            sync.Run(stop.Token);
            Assert.Contains("clear:white", bridge.Trace);
            Assert.True(bridge.Restored.Single().All(s => (bool)s["on"] == false));
        }

        // ---- 6. Another app takes the lights ----

        static JObject AreaWith(string status, string streamer)
        {
            var area = (JObject)NativeOracle.Data["parsed"][0]["area"].DeepClone();
            area["status"] = status;
            if (streamer != null) area["active_streamer"] = new JObject { ["rid"] = streamer, ["rtype"] = "auth_v1" };
            return area;
        }

        [Fact]
        public void WhenAnotherAppTakesTheLightsSyncStepsAsideAndWaits()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new FakeHue
            {
                AreaReply = () => clock.Now < 4 ? AreaWith("inactive", null) : clock.Now < 8 ? AreaWith("active", "us") : AreaWith("active", "them")
            };
            var sync = Make(clock, frames, bridge, null, (transport, s) => Publish(frames, Picture(90), clock.Now));
            Publish(frames, Picture(90), 0);
            string state = null;
            clock.At(13, () => state = sync.State);
            clock.At(15, stop.Cancel);
            sync.Run(stop.Token);
            Assert.Equal("busy", state);
            Assert.Equal("", sync.Error);
            Assert.Single(bridge.Trace, "start");
            // The other app owns the lights: no stop of its stream, no snapshot over its picture.
            Assert.DoesNotContain("stop", bridge.Trace);
            Assert.DoesNotContain("restore", bridge.Trace);
        }

        [Fact]
        public void WhenTheBridgeEndsTheStreamByItselfTheLightsAreRestored()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new FakeHue
            {
                AreaReply = () => clock.Now < 4 ? AreaWith("inactive", null) : clock.Now < 8 ? AreaWith("active", "us") : AreaWith("inactive", null)
            };
            var sync = Make(clock, frames, bridge, null, (transport, s) => Publish(frames, Picture(90), clock.Now));
            Publish(frames, Picture(90), 0);
            clock.At(11, stop.Cancel);
            sync.Run(stop.Token);
            int restore = bridge.Trace.IndexOf("restore");
            Assert.True(restore > bridge.Trace.IndexOf("stop"));
            NativeOracle.EqualJson(NativeOracle.Data["states"], bridge.Restored[0]);
        }

        // ---- 4. More choices for when the TV turns off ----

        static FakeHue StandbyRun(Action<SyncConfiguration> edit, Action<FakeHue> setup = null, Action<NativeSyncService> check = null)
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new FakeHue();
            setup?.Invoke(bridge);
            var sync = Make(clock, frames, bridge, edit, (transport, s) =>
            {
                Publish(frames, Picture(90), clock.Now);
                if (transport.Sends.Count == 5) s.SetTvPower(false);
            });
            Publish(frames, Picture(90), 0);
            clock.At(4, stop.Cancel);
            sync.Run(stop.Token);
            check?.Invoke(sync);
            return bridge;
        }

        [Fact]
        public void SunsetRestoresThenFadesEveryLightThatWasOn()
        {
            var bridge = StandbyRun(c => c.Tv.WhenTvOff = TvOffActions.Sunset);
            NativeOracle.EqualJson(NativeOracle.Data["states"], bridge.Restored.Single());
            var sunsets = bridge.Trace.Where(t => t.StartsWith("sunset:")).ToArray();
            Assert.Equal(new[] { "sunset:white:1800000", "sunset:colour:1800000", "sunset:on:1800000" }, sunsets);
            Assert.True(bridge.Trace.IndexOf(sunsets[0]) > bridge.Trace.IndexOf("restore"));
        }

        [Fact]
        public void TheChosenSceneIsRecalledInsteadOfARestore()
        {
            var bridge = StandbyRun(c => { c.Tv.WhenTvOff = TvOffActions.Scene; c.Tv.TvOffScene = SceneId; });
            Assert.Contains("scene:" + SceneId, bridge.Trace);
            Assert.DoesNotContain("restore", bridge.Trace);
        }

        [Fact]
        public void AMissingSceneRestoresAndSaysSo()
        {
            string warning = null;
            var bridge = StandbyRun(c => { c.Tv.WhenTvOff = TvOffActions.Scene; c.Tv.TvOffScene = SceneId; },
                b => b.SceneFails = true, s => warning = s.SettingsWarning);
            NativeOracle.EqualJson(NativeOracle.Data["states"], bridge.Restored.Single());
            Assert.Contains("scene", warning);
        }

        [Fact]
        public void NewSettingsReadSafely()
        {
            var json = JObject.Parse(NativeOracle.Config().Serialize());
            json["tv"]["when_tv_off"] = "sunset";
            json["tv"]["when_still"] = "disco";
            json["tv"]["tv_off_scene"] = "../../light";
            json["tv"]["tv_off_scene_name"] = "Relax\nnow";
            var tv = SyncConfiguration.Parse(json.ToString()).Tv;
            Assert.Equal(TvOffActions.Sunset, tv.WhenTvOff);
            Assert.Equal(StillActions.Default, tv.WhenStill);
            Assert.Equal("fire", StillActions.Default);
            Assert.Null(tv.TvOffScene);
            Assert.Equal("Relax now", tv.TvOffSceneName);
            json["tv"]["when_still"] = "underwater";
            json["tv"]["tv_off_scene"] = SceneId.ToUpperInvariant();
            tv = SyncConfiguration.Parse(json.ToString()).Tv;
            Assert.Equal("underwater", tv.WhenStill);
            Assert.Equal(SceneId, tv.TvOffScene);
        }

        [Fact]
        public void OnlyAListedSceneCanBeChosen()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            var sync = Make(clock, frames, new FakeHue());
            Assert.Throws<ConfigurationException>(() => sync.SetTvOffScene(SceneId));
            sync.RefreshScenes();
            sync.ChoreStep(CancellationToken.None);
            sync.SetTvOffScene(SceneId);
            Assert.Equal("Relax", sync.TvOffSceneName);
            Assert.Throws<ConfigurationException>(() => sync.SetTvOffScene("00000000-0000-0000-0000-000000000001"));
            Assert.Throws<ConfigurationException>(() => sync.SetWhenStill("disco"));
            sync.SetWhenStill("enchant");
            Assert.Equal("enchant", sync.WhenStill);
        }

        // ---- 1 and 7. Finding an area or a light ----

        [Fact]
        public void FindingAnIdleAreaSignalsItsLightsAndALightBlinksUntilFocusMoves()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            var bridge = new FakeHue();
            var sync = Make(clock, frames, bridge);
            sync.Identify("area:" + AreaId);
            sync.ChoreStep(CancellationToken.None);
            Assert.Equal(8, bridge.Trace.Count(t => t.StartsWith("signal:alternating:")));

            sync.Identify("light:" + AreaId + ":1");
            sync.ChoreStep(CancellationToken.None);
            Assert.Equal(8, bridge.Trace.Count(t => t.StartsWith("signal:no_signal:")));
            Assert.Single(bridge.Trace, "identify:L1");
            clock.Advance(2.1);
            sync.ChoreStep(CancellationToken.None);
            Assert.Equal(2, bridge.Trace.Count(t => t == "identify:L1"));

            sync.Identify("stop");
            sync.ChoreStep(CancellationToken.None);
            clock.Advance(5);
            sync.ChoreStep(CancellationToken.None);
            Assert.Equal(2, bridge.Trace.Count(t => t == "identify:L1"));
            Assert.Throws<ConfigurationException>(() => sync.Identify("light:../x:1"));
        }

        [Fact]
        public void FindingALightEndsAfterThirtySecondsUnlessAskedAgain()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            var bridge = new FakeHue();
            var sync = Make(clock, frames, bridge);
            int Blinks() => bridge.Trace.Count(t => t == "identify:L1");
            sync.Identify("light:" + AreaId + ":1");
            int at29 = 0, at40 = 0;
            for (double t = 0; t <= 40; t += 1)
            {
                clock.Advance(t);
                sync.ChoreStep(CancellationToken.None);
                if (t == 29) at29 = Blinks();
            }
            at40 = Blinks();
            Assert.True(at29 >= 14, "blinks by 29 s: " + at29);
            Assert.Equal(at29, at40);

            // Asked again before the 30 s are up, it keeps blinking.
            sync.Identify("light:" + AreaId + ":2");
            for (double t = 41; t <= 100; t += 1)
            {
                clock.Advance(t);
                if (t == 65) sync.Identify("light:" + AreaId + ":2");
                sync.ChoreStep(CancellationToken.None);
            }
            int late = bridge.Trace.Count(t => t == "identify:L2");
            Assert.InRange(late, 25, 28);
        }

        [Fact]
        public void TheTvTurningOffStopsFindingLights()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            var bridge = new FakeHue();
            var sync = Make(clock, frames, bridge);
            sync.Identify("area:" + AreaId);
            sync.ChoreStep(CancellationToken.None);
            Assert.Equal(8, bridge.Trace.Count(t => t.StartsWith("signal:alternating:")));
            sync.SetTvPower(false);
            sync.ChoreStep(CancellationToken.None);
            Assert.Equal(8, bridge.Trace.Count(t => t.StartsWith("signal:no_signal:")));
        }

        [Fact]
        public void FindingALightThatStreamsFlashesItsChannelsInTheStream()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new FakeHue();
            var sends = new List<byte[]>();
            var sync = Make(clock, frames, bridge, null, (transport, s) =>
            {
                Publish(frames, Picture(90), clock.Now);
                sends.Add(Convert.FromHexString((string)transport.Sends.Last()["message"]));
            });
            Publish(frames, Picture(90), 0);
            int before = 0;
            clock.At(1, () =>
            {
                before = sends.Count;
                // The third light of the fixture area is channel 3 alone.
                sync.Identify("light:" + AreaId + ":2");
                sync.ChoreStep(CancellationToken.None);
            });
            clock.At(3, stop.Cancel);
            sync.Run(stop.Token);

            Func<byte[], int, byte[]> record = (message, channel) =>
            {
                for (int at = HueStreamEncoder.HeaderSize; at + HueStreamEncoder.ChannelRecordSize <= message.Length; at += HueStreamEncoder.ChannelRecordSize)
                    if (message[at] == channel) return message.Skip(at + 1).Take(6).ToArray();
                return null;
            };
            var after = sends.Skip(before).ToList();
            Assert.Contains(after, m => record(m, 3).All(b => b == 0xB3));
            Assert.Contains(after, m => record(m, 3).All(b => b == 0));
            Assert.DoesNotContain(after, m => record(m, 2).All(b => b == 0xB3));
            Assert.DoesNotContain(sends.Take(before), m => record(m, 3).All(b => b == 0xB3));
            Assert.DoesNotContain(bridge.Trace, t => t.StartsWith("identify:"));
        }

        // ---- 2. Light health ----

        [Fact]
        public void ALightRequestAfterAFailedOneConnectsAgain()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            var bridge = new FakeHue();
            var sync = Make(clock, frames, bridge);
            sync.RefreshHealth();
            sync.ChoreStep(CancellationToken.None);
            // The bridge drops out for one request, within the 30 s the area's lights are remembered.
            bridge.Down = true;
            sync.RefreshHealth();
            sync.ChoreStep(CancellationToken.None);
            bridge.Down = false;
            clock.Advance(5);
            sync.RefreshHealth();
            sync.ChoreStep(CancellationToken.None);
            Assert.Equal(2, bridge.Trace.Count(t => t == "health"));
        }

        [Fact]
        public void TheHealthReportHasStatesAndNamesButNoIdentities()
        {
            JArray Parse(string json) => JArray.Parse(json);
            var lights = Parse(@"[
                {""id"":""l1"",""owner"":{""rid"":""d1""},""metadata"":{""name"":""Lamp left""}},
                {""id"":""l2"",""owner"":{""rid"":""d2""},""metadata"":{""name"":""Strip""}}]");
            var devices = Parse(@"[
                {""id"":""d1"",""metadata"":{""name"":""Lamp left""},""product_data"":{""product_name"":""Hue Signe gradient floor""}},
                {""id"":""d2"",""metadata"":{""name"":""Strip""},""product_data"":{""product_name"":""Hue Play gradient lightstrip""}},
                {""id"":""d3"",""metadata"":{""name"":""Dimmer""}},
                {""id"":""db"",""metadata"":{""name"":""Bridge""},""services"":[{""rid"":""x"",""rtype"":""bridge""}],
                 ""product_data"":{""model_id"":""BSB003"",""product_name"":""Hue Bridge Pro"",""software_version"":""1.71.2071030000""}}]");
            var zigbee = Parse(@"[{""owner"":{""rid"":""d1""},""status"":""connected""},{""owner"":{""rid"":""d2""},""status"":""disconnected""}]");
            var updates = Parse(@"[{""owner"":{""rid"":""d1""},""state"":""ready_to_install""},{""owner"":{""rid"":""db""},""state"":""installing""}]");
            var power = Parse(@"[{""owner"":{""rid"":""d3""},""power_state"":{""battery_level"":12,""battery_state"":""low""}}]");
            JObject report = BridgeClient.HealthReport(new[] { "l1", "l2", null }, lights, devices, zigbee, updates, power);

            var expected = JObject.Parse(@"{
                ""lights"":[
                  {""index"":0,""name"":""Lamp left"",""product"":""Hue Signe gradient floor"",""link"":""ok"",""update"":""ready""},
                  {""index"":1,""name"":""Strip"",""product"":""Hue Play gradient lightstrip"",""link"":""lost"",""update"":""none""},
                  {""index"":2,""name"":""Light 3"",""product"":"""",""link"":""lost"",""update"":""none""}],
                ""accessories"":[{""name"":""Dimmer"",""battery"":12,""low"":true}],
                ""bridge"":{""update"":""installing"",""model"":""BSB003"",""product"":""Hue Bridge Pro"",""software"":""1.71.2071030000""}}");
            NativeOracle.EqualJson(expected, report);
        }

        [Fact]
        public void ScenesAreThoseThatSetAnAreaLightSortedByRoomAndName()
        {
            var scenes = JArray.Parse(@"[
                {""id"":""" + SceneId + @""",""metadata"":{""name"":""Relax""},""group"":{""rid"":""r1""},""actions"":[{""target"":{""rid"":""l1""}}]},
                {""id"":""5f0c7a61-5b2e-4d8e-9a3c-1e2f3a4b5c6d"",""metadata"":{""name"":""Bright""},""group"":{""rid"":""r1""},""actions"":[{""target"":{""rid"":""l2""}}]},
                {""id"":""6f0c7a61-5b2e-4d8e-9a3c-1e2f3a4b5c6d"",""metadata"":{""name"":""Kitchen""},""group"":{""rid"":""r2""},""actions"":[{""target"":{""rid"":""other""}}]},
                {""id"":""not-an-id"",""metadata"":{""name"":""Bad""},""actions"":[{""target"":{""rid"":""l1""}}]}]");
            var groups = new Dictionary<string, string> { ["r1"] = "Living room", ["r2"] = "Kitchen" };
            JArray found = BridgeClient.ScenesFor(scenes, groups, new[] { "l1", "l2" });
            Assert.Equal(new[] { "Bright", "Relax" }, found.Select(s => (string)s["name"]));
            Assert.All(found, s => Assert.Equal("Living room", (string)s["room"]));
        }

        [Fact]
        public void TheStatusCarriesTheNewChoicesAndReportsOnlyWhenKnown()
        {
            var pairs = new Dictionary<string, string>();
            PanelProtocol.WriteStatus((k, v) => pairs.Add(k, v), true, true, "resting", "Room", "", "", "",
                whenTvOff: "scene", tvOffScene: SceneId, tvOffSceneName: "Relax", whenStill: "candle",
                health: "{\"lights\":[]}", scenes: "[]");
            Assert.Equal("resting", pairs["state"]);
            Assert.Equal("scene", pairs["when_tv_off"]);
            Assert.Equal(SceneId, pairs["tv_off_scene"]);
            Assert.Equal("Relax", pairs["tv_off_scene_name"]);
            Assert.Equal("candle", pairs["when_still"]);
            Assert.Equal("{\"lights\":[]}", pairs["health"]);
            pairs.Clear();
            PanelProtocol.WriteStatus((k, v) => pairs.Add(k, v), true, true, "streaming", "Room", "", "", "", health: "");
            Assert.False(pairs.ContainsKey("health"));
            Assert.False(pairs.ContainsKey("tv_off_scene"));
        }

        // ---- What is sent to the bridge ----

        [Fact]
        public void LightRequestsUseTheClipV2Bodies()
        {
            var handler = new ScriptedHttp();
            var client = new BridgeClient(NativeOracle.Config().Bridge, handler);
            var token = CancellationToken.None;
            client.Identify("l1", token);
            client.Signal("l1", "alternating", 6000, new[] { new[] { 0.25, 0.09 }, new[] { 0.56, 0.42 } }, token);
            client.Signal("l1", "no_signal", 0, null, token);
            client.PlayEffect("l1", "candle", 54, token);
            client.ClearEffect("l1", token);
            client.Sunset("l1", TvOffActions.SunsetMs, token);
            client.RecallScene(SceneId, token);
            var expected = JArray.Parse(@"[
              {""method"":""PUT"",""path"":""/clip/v2/resource/light/l1"",""body"":{""identify"":{""action"":""identify""}}},
              {""method"":""PUT"",""path"":""/clip/v2/resource/light/l1"",""body"":{""signaling"":{""signal"":""alternating"",""duration"":6000,
                 ""colors"":[{""xy"":{""x"":0.25,""y"":0.09}},{""xy"":{""x"":0.56,""y"":0.42}}]}}},
              {""method"":""PUT"",""path"":""/clip/v2/resource/light/l1"",""body"":{""signaling"":{""signal"":""no_signal"",""duration"":0}}},
              {""method"":""PUT"",""path"":""/clip/v2/resource/light/l1"",""body"":{""on"":{""on"":true},""dimming"":{""brightness"":54.0},
                 ""effects_v2"":{""action"":{""effect"":""candle""}}}},
              {""method"":""PUT"",""path"":""/clip/v2/resource/light/l1"",""body"":{""effects_v2"":{""action"":{""effect"":""no_effect""}}}},
              {""method"":""PUT"",""path"":""/clip/v2/resource/light/l1"",""body"":{""timed_effects"":{""effect"":""sunset"",""duration"":1800000}}},
              {""method"":""PUT"",""path"":""/clip/v2/resource/scene/" + SceneId + @""",""body"":{""recall"":{""action"":""active""}}}]");
            NativeOracle.EqualJson(expected, new JArray(handler.Requests));
            Assert.All(handler.Authenticated, Assert.True);
        }

        [Fact]
        public void EachAreaLightIsFoundThroughItsEntertainmentService()
        {
            var area = JObject.Parse(@"{""channels"":[
                {""channel_id"":0,""members"":[{""service"":{""rid"":""e-strip""},""index"":0}]},
                {""channel_id"":1,""members"":[{""service"":{""rid"":""e-strip""},""index"":1},{""service"":{""rid"":""e-lamp""},""index"":0}]},
                {""channel_id"":2,""members"":[{""service"":{""rid"":""e-gone""},""index"":0}]}]}");
            var handler = new ScriptedHttp
            {
                Respond = _ => ScriptedHttp.Json(@"{""errors"":[],""data"":[
                    {""id"":""e-strip"",""renderer_reference"":{""rid"":""l-strip"",""rtype"":""light""}},
                    {""id"":""e-lamp"",""renderer_reference"":{""rid"":""l-lamp"",""rtype"":""light""}},
                    {""id"":""e-bridge"",""renderer"":false}]}")
            };
            var client = new BridgeClient(NativeOracle.Config().Bridge, handler);
            Assert.Equal(new[] { "l-strip", "l-lamp", null }, client.FixtureLights(area, CancellationToken.None));
        }

        [Fact]
        public void TheHighlightDrawsOnlyItsChannelsAndBlinks()
        {
            var control = new StreamControl(true);
            var encoder = new HueStreamEncoder(AreaId, new[] { 0, 1, 2 });
            byte[] message = encoder.EncodeBlack();
            Assert.Same(message, SenderLoop.WithHighlight(message, control, 0));
            control.Highlight(new[] { 1 }, 10, 12);
            byte[] lit = SenderLoop.WithHighlight(message, control, 10.1);
            byte[] dark = SenderLoop.WithHighlight(message, control, 10.3);
            int at = HueStreamEncoder.HeaderSize + HueStreamEncoder.ChannelRecordSize;
            Assert.All(lit.Skip(at + 1).Take(6), b => Assert.Equal(0xB3, b));
            Assert.All(lit.Skip(at - HueStreamEncoder.ChannelRecordSize + 1).Take(6), b => Assert.Equal(0, b));
            Assert.All(dark.Skip(at + 1).Take(6), b => Assert.Equal(0, b));
            Assert.Same(message, SenderLoop.WithHighlight(message, control, 12.1));
            Assert.All(message.Skip(HueStreamEncoder.HeaderSize).Where((b, i) => i % 7 != 0), b => Assert.Equal(0, b));
        }
    }
}
