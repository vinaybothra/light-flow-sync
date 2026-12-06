using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;
using LightFlowSync.Core;
using LightFlowSync.Panel;
using Xunit;

namespace LightFlowSync.Core.Tests
{
    public partial class HueExtrasTests
    {
        /// <summary>A wall clock that starts at a given time of day and follows the virtual clock.</summary>
        sealed class FakeWall : IWallClock
        {
            private readonly VirtualClock _clock; private readonly DateTime _start;
            public FakeWall(VirtualClock clock, int hour, int minute) { _clock = clock; _start = new DateTime(2026, 12, 4, hour, minute, 0); }
            public DateTime LocalNow { get { return _start.AddSeconds(_clock.Now); } }
        }

        [Fact]
        public void SwitchingSyncOffWhileItWaitsForAPictureShowsOff()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new FakeHue();
            var sync = Make(clock, frames, bridge);
            string waiting = null, off = null, again = null;
            clock.At(2, () => waiting = sync.State);
            clock.At(3, () => sync.SetEnabled(false));
            clock.At(4, () => off = sync.State);
            clock.At(5, () => sync.SetEnabled(true));
            clock.At(6, () => again = sync.State);
            clock.At(7, stop.Cancel);
            sync.Run(stop.Token);

            Assert.Equal("waiting", waiting);
            Assert.Equal("off", off);
            Assert.Equal("waiting", again);
            Assert.Empty(bridge.Trace);
        }

        [Fact]
        public void StoppingWhileTheMenuHoldsTheLightsThenStartingAgainWaitsForAPicture()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new FakeHue();
            bool capturing = true;
            byte[] picture = Picture(90);
            var sync = Make(clock, frames, bridge, afterSend: (transport, s) => { if (capturing) Publish(frames, picture, clock.Now); });
            Publish(frames, picture, 0);
            string streaming = null, off = null, again = null;
            clock.At(5, () => { streaming = sync.State; sync.Hold(8); });
            clock.At(6, () => sync.SetEnabled(false));
            clock.At(8, () => { off = sync.State; capturing = false; });
            clock.At(9, () => sync.SetEnabled(true));
            clock.At(11, () => again = sync.State);
            clock.At(12, stop.Cancel);
            sync.Run(stop.Token);

            Assert.Equal("streaming", streaming);
            Assert.Equal("off", off);
            Assert.Equal("waiting", again);
        }

        [Fact]
        public void OutsideTheActiveHoursSyncWaitsWithoutTouchingTheLightsThenStartsOnTime()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new FakeHue();
            byte[] picture = Picture(90);
            // 17:59:50, with sync from 18:00.
            var sync = Make(clock, frames, bridge, c => c.Tv.ActiveFrom = "18:00",
                (transport, s) => Publish(frames, picture, clock.Now), new FakeWall(clock, 17, 59) );
            clock.Advance(50);
            Publish(frames, picture, clock.Now);
            string before = null, after = null, starts = null;
            clock.At(55, () => { before = sync.State; starts = sync.SyncStarts; Publish(frames, picture, clock.Now); });
            clock.At(61, () => Publish(frames, picture, clock.Now));
            clock.At(65, () => after = sync.State);
            clock.At(66, stop.Cancel);
            sync.Run(stop.Token);

            Assert.Equal("scheduled", before);
            Assert.Equal("18:00", starts);
            Assert.Equal("streaming", after);
            // Nothing was read or written before the window opened.
            Assert.Equal("snapshot", bridge.Trace.First());
        }

        [Fact]
        public void WhenTheActiveHoursEndTheSessionEndsAndTheLightsAreRestored()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new FakeHue();
            byte[] picture = Picture(90);
            // 04:59 with sync from 18:00 (until 05:00), and the TV-off choice that must not apply.
            var sync = Make(clock, frames, bridge, c => { c.Tv.ActiveFrom = "18:00"; c.Tv.WhenTvOff = "off"; },
                (transport, s) => Publish(frames, picture, clock.Now), new FakeWall(clock, 4, 59));
            Publish(frames, picture, 0);
            string during = null, afterwards = null;
            clock.At(50, () => during = sync.State);
            clock.At(70, () => { afterwards = sync.State; Publish(frames, picture, clock.Now); });
            clock.At(75, stop.Cancel);
            sync.Run(stop.Token);

            Assert.Equal("streaming", during);
            Assert.Equal("scheduled", afterwards);
            Assert.Single(bridge.Restored);
            // Restored to how they were, not switched off: the TV is still on.
            NativeOracle.EqualJson(NativeOracle.Data["states"], bridge.Restored[0]);
            Assert.Single(bridge.Trace, "start");
        }

        [Fact]
        public void WhenTheActiveHoursEndDuringAStillEffectTheEffectStopsAndTheLightsAreRestored()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new FakeHue();
            byte[] picture = Picture(90);
            // A still picture from 04:59: the effect starts, then 05:00 closes the window.
            var sync = Make(clock, frames, bridge, c => { c.Tv.ActiveFrom = "18:00"; c.Tv.WhenStill = "candle"; },
                (transport, s) => Publish(frames, picture, clock.Now), new FakeWall(clock, 4, 59));
            Publish(frames, picture, 0);
            string resting = null, afterwards = null;
            clock.At(40, () => resting = sync.State);
            clock.At(75, () => afterwards = sync.State);
            clock.At(80, stop.Cancel);
            sync.Run(stop.Token);

            Assert.Equal("resting", resting);
            Assert.Equal("scheduled", afterwards);
            Assert.Single(bridge.Restored);
            NativeOracle.EqualJson(NativeOracle.Data["states"], bridge.Restored[0]);
            Assert.True(bridge.Trace.IndexOf("restore") > bridge.Trace.IndexOf("effect:candle:white:54"));
        }

        [Fact]
        public void NightComfortFollowsTheWallClockWhileStreaming()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new FakeHue();
            byte[] picture = Picture(200);
            var sync = Make(clock, frames, bridge, c => c.Tv.NightFrom = "23:00",
                (transport, s) => Publish(frames, picture, clock.Now), new FakeWall(clock, 22, 59));
            Publish(frames, picture, 0);
            bool before = true, after = false;
            clock.At(30, () => before = sync.NightActive);
            clock.At(70, () => after = sync.NightActive);
            clock.At(71, stop.Cancel);
            sync.Run(stop.Token);
            Assert.False(before);
            Assert.True(after);
        }

        [Fact]
        public void SunsetComesFromTheBridgeAndCannotBeChosenWithoutIt()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            var bridge = new FakeHue();
            var sync = Make(clock, frames, bridge, wall: new FakeWall(clock, 12, 0));
            Assert.False(sync.SunsetRead);
            sync.ChoreStep(CancellationToken.None);
            Assert.True(sync.SunsetRead);
            Assert.False(sync.SunsetKnown);
            Assert.Throws<ConfigurationException>(() => sync.SetActiveFrom("sunset"));

            bridge.SunsetTime = new TimeSpan(16, 42, 10);
            clock.Advance(61);   // a failed or empty read is tried again after a minute
            sync.ChoreStep(CancellationToken.None);
            Assert.True(sync.SunsetKnown);
            sync.SetActiveFrom("sunset");
            Assert.Equal("16:42", sync.SyncStarts);
            Assert.False(sync.UpdateSchedule(true));
        }

        static JObject AreaWithIds()
        {
            var area = (JObject)NativeOracle.Data["parsed"][0]["area"].DeepClone();
            var ids = new Dictionary<string, string>();
            foreach (JToken member in area["channels"].SelectMany(c => c["members"]))
            {
                string rid = (string)member["service"]["rid"];
                if (!ids.ContainsKey(rid)) ids[rid] = Guid.NewGuid().ToString("D");
                member["service"]["rid"] = ids[rid];
            }
            return area;
        }

        [Fact]
        public void ALightLimitIsSavedByTheLightsIdAndReportedByItsIndex()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            JObject area = AreaWithIds();
            var bridge = new FakeHue { AreaReply = () => (JObject)area.DeepClone(), AreasReply = () => new JArray(area.DeepClone()) };
            var saved = new List<SyncConfiguration>();
            var cfg = NativeOracle.Config();
            var sync = new NativeSyncService(cfg, frames, c => saved.Add(SyncConfiguration.Parse(c.Serialize())), clock: clock,
                makeBridge: (_, trust) => bridge, background: work => work());
            Assert.Throws<ConfigurationException>(() => sync.SetLightLimit("1:60:10"));   // the area list is not read yet
            sync.RefreshAreas(CancellationToken.None);
            Assert.Equal("[]", sync.LightLimitsJson);
            sync.SetLightLimit("1:60:10");
            Assert.Equal("[{\"index\":1,\"max\":60,\"min\":10}]", sync.LightLimitsJson);
            string service = EntertainmentArea.ServicesOf(area, BridgeClient.ParseChannels(area).OrderBy(c => c.ChannelId).ToArray())[1];
            Assert.Equal(60, saved.Last().Tv.LimitOf(service).Max);
            // Every channel of that light, and no other, gets the limit.
            Channel[] channels = BridgeClient.ParseChannels(area);
            LightLimit[] limits = sync.Control.LimitsFor(channels, false);
            for (int i = 0; i < channels.Length; i++)
                Assert.Equal(channels[i].Light == service ? 60 : 100, limits[i].Max);
            sync.SetLightLimit("1:100:0");
            Assert.Equal("[]", sync.LightLimitsJson);
            Assert.Empty(saved.Last().Tv.LightLimits);
            Assert.Throws<ConfigurationException>(() => sync.SetLightLimit("1:50:0"));
            Assert.Throws<ConfigurationException>(() => sync.SetLightLimit("9:60:0"));
            Assert.Throws<ConfigurationException>(() => sync.SetLightLimit("1:20:40"));
        }

        [Fact]
        public void TheAdvancedChoicesAreSavedAndReported()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            var saved = new List<SyncConfiguration>();
            var sync = new NativeSyncService(NativeOracle.Config(), frames, c => saved.Add(SyncConfiguration.Parse(c.Serialize())), clock: clock,
                makeBridge: (_, trust) => new FakeHue(), background: work => work(), wall: new FakeWall(clock, 12, 0));
            sync.SetPictureShape("cinema");
            sync.SetActiveFrom("19:00");
            sync.SetNightFrom("22:00");
            sync.SetDarkScenes("glow");
            sync.SetFlashLimit("on");
            TvSettings tv = saved.Last().Tv;
            Assert.Equal(new[] { "cinema", "19:00", "22:00", "glow", "on" }, new[] { tv.PictureShape, tv.ActiveFrom, tv.NightFrom, tv.DarkScenes, tv.FlashLimit });
            Assert.Equal("glow", sync.Control.DarkScenes);
            Assert.True(sync.Control.FlashLimit);
            Assert.Throws<ConfigurationException>(() => sync.SetPictureShape("imax"));
            Assert.Throws<ConfigurationException>(() => sync.SetActiveFrom("21:00"));
            Assert.Throws<ConfigurationException>(() => sync.SetNightFrom("01:00"));
            Assert.Throws<ConfigurationException>(() => sync.SetDarkScenes("night"));
            Assert.Throws<ConfigurationException>(() => sync.SetFlashLimit("yes"));

            var pairs = new Dictionary<string, string>();
            PanelProtocol.WriteStatus((k, v) => pairs.Add(k, v), true, false, "scheduled", "Room", "", "", "",
                pictureShape: sync.PictureShape, activeFrom: sync.ActiveFrom, nightFrom: sync.NightFrom, darkScenes: sync.DarkScenes,
                flashLimit: sync.FlashLimit, lightLimits: "[]", sunsetKnown: false, shapeDetected: "cinema", syncStarts: sync.SyncStarts,
                nightActive: true);
            Assert.Equal("cinema", pairs["picture_shape"]);
            Assert.Equal("19:00", pairs["active_from"]);
            Assert.Equal("22:00", pairs["night_from"]);
            Assert.Equal("glow", pairs["dark_scenes"]);
            Assert.Equal("on", pairs["flash_limit"]);
            Assert.Equal("[]", pairs["light_limits"]);
            Assert.Equal("false", pairs["sunset_known"]);
            Assert.Equal("cinema", pairs["shape_detected"]);
            Assert.Equal("19:00", pairs["sync_starts"]);
            Assert.Equal("true", pairs["night_active"]);
            Assert.Equal("scheduled", pairs["state"]);

            var plain = new Dictionary<string, string>();
            PanelProtocol.WriteStatus((k, v) => plain.Add(k, v), true, false, "waiting", "Room", "", "", "");
            Assert.DoesNotContain("sunset_known", plain.Keys);
            Assert.DoesNotContain("night_active", plain.Keys);
        }

        // ---- Reconnecting on its own ----

        [Fact]
        public void ABridgeThatDropsOutEndsTheSessionAndSyncComesBackWithTheFirstSnapshot()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new FakeHue();
            byte[] picture = Picture(120);
            var sync = Make(clock, frames, bridge);
            for (int t = 0; t <= 95; t++) { double at = t; clock.At(at, () => Publish(frames, picture, at)); }
            string lost = null, back = null;
            clock.At(10, () => bridge.Down = true);       // a reboot, or the Wi-Fi gone
            clock.At(45, () => lost = sync.State);
            clock.At(50, () => bridge.Down = false);
            clock.At(90, () => back = sync.State);
            clock.At(95, stop.Cancel);
            sync.Run(stop.Token);

            Assert.Equal("retrying", lost);
            Assert.Equal("streaming", back);
            Assert.Equal(2, bridge.Trace.Count(t => t == "start"));
            // The lights could not be given back while it was gone, so the first
            // snapshot is kept: sync's own colours are never taken for the owner's.
            Assert.Single(bridge.Trace, "snapshot");
            Assert.Single(bridge.Restored);
            NativeOracle.EqualJson(NativeOracle.Data["states"], bridge.Restored[0]);
        }

        [Fact]
        public void LightsThatCouldNotBeGivenBackAfterAnEffectKeepTheFirstSnapshot()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new FakeHue();
            byte[] picture = Picture(90);
            var sync = Make(clock, frames, bridge, c => c.Tv.WhenStill = "candle",
                (transport, s) => Publish(frames, picture, clock.Now));
            Publish(frames, picture, 0);
            string resting = null;
            // The effect plays; then sync is stopped while the bridge is out of reach.
            clock.At(35, () => { resting = sync.State; bridge.Down = true; sync.SetEnabled(false); });
            clock.At(40, () => { bridge.Down = false; picture = Picture(200); Publish(frames, picture, 40); sync.SetEnabled(true); });
            clock.At(45, stop.Cancel);
            sync.Run(stop.Token);

            Assert.Equal("resting", resting);
            Assert.Contains("unreachable", bridge.Trace);
            Assert.Equal(2, bridge.Trace.Count(t => t == "start"));
            // The effect was never taken for the owner's own light state.
            Assert.Single(bridge.Trace, "snapshot");
            NativeOracle.EqualJson(NativeOracle.Data["states"], bridge.Restored.Last());
        }

        [Fact]
        public void TheTvOffChoiceAppliesAfterTheRoomWasChangedWhileIdle()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var first = (JObject)NativeOracle.Data["parsed"][0]["area"].DeepClone();
            first["metadata"] = new JObject { ["name"] = "Upstairs" };
            var second = (JObject)first.DeepClone();
            second["id"] = "00000000-0000-0000-0000-000000000099";
            second["metadata"] = new JObject { ["name"] = "Downstairs" };
            var bridge = new FakeHue { AreasReply = () => new JArray(first.DeepClone(), second.DeepClone()) };
            var sync = Make(clock, frames, bridge, c => c.Tv.WhenTvOff = TvOffActions.Off,
                (transport, s) => Publish(frames, Picture(90), clock.Now));
            sync.RefreshAreas(CancellationToken.None);
            // No picture yet: the room is changed while sync waits, then the TV is used and turned off.
            clock.At(1, () => sync.SelectArea((string)second["id"]));
            clock.At(2, () => Publish(frames, Picture(90), 2));
            string state = null;
            clock.At(4, () => state = sync.State);
            clock.At(5, () => sync.SetTvPower(false));
            clock.At(6, stop.Cancel);
            sync.Run(stop.Token);

            Assert.Equal("streaming", state);
            Assert.Equal((string)second["id"], sync.AreaId);
            Assert.True(bridge.Restored.Single().All(s => (bool)s["on"] == false));
        }

        [Fact]
        public void ARefusedKeyStopsSyncWithAPlainMessageInsteadOfRetrying()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            int reads = 0;
            var bridge = new FakeHue { AreaReply = () => { reads++; throw new BridgeAccessException(); } };
            var sync = Make(clock, frames, bridge);
            Publish(frames, Picture(90), 0);
            sync.Run(CancellationToken.None);
            Assert.Equal("error", sync.State);
            Assert.Contains("Pair it again", sync.Error);
            Assert.Equal(1, reads);
        }

        [Fact]
        public void AMissingRoomWaitsForANewChoiceInsteadOfRetrying()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var first = (JObject)NativeOracle.Data["parsed"][0]["area"].DeepClone();
            var second = (JObject)first.DeepClone();
            second["id"] = "00000000-0000-0000-0000-000000000099";
            bool gone = true;
            int reads = 0;
            var bridge = new FakeHue
            {
                AreasReply = () => new JArray(first.DeepClone(), second.DeepClone()),
                AreaReply = () => { reads++; return gone ? throw new AreaMissingException() : (JObject)second.DeepClone(); }
            };
            var sync = Make(clock, frames, bridge, null, (transport, s) => Publish(frames, Picture(90), clock.Now));
            sync.RefreshAreas(CancellationToken.None);
            for (int t = 0; t <= 20; t++) { double at = t; clock.At(at, () => Publish(frames, Picture(90), at)); }
            string missing = null, error = null, after = null;
            int readsBefore = 0;
            clock.At(8, () => { missing = sync.State; error = sync.Error; readsBefore = reads; });
            clock.At(9, () => { gone = false; sync.SelectArea((string)second["id"]); });
            clock.At(14, () => after = sync.State);
            clock.At(15, stop.Cancel);
            sync.Run(stop.Token);

            Assert.Equal("error", missing);
            Assert.Contains("Choose a room again", error);
            Assert.Equal(1, readsBefore);
            Assert.Equal("streaming", after);
        }

        [Fact]
        public void APictureThatStopsComingIsNotTakenForAStillPicture()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new FakeHue();
            var sync = Make(clock, frames, bridge, c => c.Tv.WhenStill = "candle");
            // The same picture for 5 s, then capture stalls: no new frame at all.
            for (int t = 0; t <= 5; t++) { double at = t; clock.At(at, () => Publish(frames, Picture(90), at)); }
            string state = null;
            clock.At(40, () => state = sync.State);
            clock.At(41, stop.Cancel);
            sync.Run(stop.Token);

            Assert.Equal("streaming", state);
            Assert.DoesNotContain(bridge.Trace, t => t.StartsWith("effect:"));
        }

        [Fact]
        public void TheLatencyMeterReportsCaptureWaitAndSkippedFrames()
        {
            var meter = new LatencyMeter();
            Assert.Equal("", meter.Json(0));
            for (int i = 0; i < 25; i++)
            {
                double at = i * .04;
                var frame = new EdgeFrame(1, 1, new byte[12], at, i, captureReturnedAt: at + .030);
                meter.Sent(at + .050, frame, i % 5 == 4 ? 1 : 0);
            }
            JObject json = JObject.Parse(meter.Json(1));
            Assert.Equal(50, (int)json["total_ms"]);
            Assert.Equal(30, (int)json["capture_ms"]);
            Assert.Equal(20, (int)json["wait_ms"]);
            Assert.Equal(5, (int)json["skipped"]);
            Assert.Equal(17, (int)json["skipped_pct"]);   // 5 of 30 captures
            Assert.Equal("", meter.Json(20));               // nothing in the last 10 s
        }

        // ---- Dimmer switches ----

        [Fact]
        public void DimmerSwitchesCanBeTurnedOnAndOffAndTheListSaysWhichSteerSync()
        {
            const string Lounge = "aaaaaaaa-0000-4000-8000-000000000001", Bedroom = "aaaaaaaa-0000-4000-8000-000000000002";
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            var bridge = new FakeHue
            {
                Switches = JArray.Parse(@"[{""id"":""" + Lounge + @""",""name"":""Lounge"",""other_room"":false,""battery"":80,""low"":false},
                                          {""id"":""" + Bedroom + @""",""name"":""Bedroom"",""other_room"":true}]")
            };
            var sync = Make(clock, frames, bridge);
            Assert.Throws<ConfigurationException>(() => sync.SetDimmerSwitch(Lounge + ":off"));   // not listed yet
            sync.RefreshHealth();
            sync.ChoreStep(CancellationToken.None);
            Assert.DoesNotContain("switches", sync.HealthJson);

            JArray Shown() => JArray.Parse(sync.SwitchesJson);
            Assert.Equal(new[] { true, false }, Shown().Select(s => (bool)s["on"]));
            Assert.Null(Shown()[0]["other_room"]);
            Assert.Equal(80, (int)Shown()[0]["battery"]);

            sync.SetDimmerSwitch(Bedroom + ":on");
            Assert.Equal(new[] { true, true }, Shown().Select(s => (bool)s["on"]));
            sync.SetDimmerSwitch(Lounge.ToUpperInvariant() + ":off");
            Assert.Equal(new[] { false, true }, Shown().Select(s => (bool)s["on"]));
            sync.StepDimmer(-1);
            Assert.Equal(80, sync.DimmerLevel);
            // Back to its default.
            sync.SetDimmerSwitch(Bedroom + ":off");
            Assert.Equal(new[] { false, false }, Shown().Select(s => (bool)s["on"]));
            Assert.Equal(100, sync.DimmerLevel);   // no switch steers sync: the level goes back to full

            sync.SetDimmerSwitch(Lounge + ":on," + Bedroom + ":on");
            Assert.Equal(new[] { true, true }, Shown().Select(s => (bool)s["on"]));
            Assert.Throws<ConfigurationException>(() => sync.SetDimmerSwitch(Lounge + ":maybe"));
            Assert.Throws<ConfigurationException>(() => sync.SetDimmerSwitch("dddddddd-0000-4000-8000-000000000009:on"));
        }

        [Fact]
        public void ChoosingABrightnessSetsTheDimmerBackToFull()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            var sync = Make(clock, frames, new FakeHue());
            sync.StepDimmer(-1); sync.StepDimmer(-1);
            Assert.Equal(60, sync.DimmerLevel);
            // A new level: the dimmer step no longer holds the lights at a fraction of it.
            sync.SetBrightness(BrightnessLevels.Dim);
            Assert.Equal(100, sync.DimmerLevel);
            Assert.Equal(BrightnessLevels.Dim, sync.Control.Brightness);
            // The same level again still counts as the latest word.
            sync.StepDimmer(-1);
            Assert.Equal(80, sync.DimmerLevel);
            sync.SetBrightness(BrightnessLevels.Dim);
            Assert.Equal(100, sync.DimmerLevel);
            Assert.Throws<ConfigurationException>(() => sync.SetBrightness("blinding"));
        }
    }
}
