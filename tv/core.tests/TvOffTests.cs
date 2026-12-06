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
    public class TvOffTests
    {
        sealed class Bridge : IBridgeClient
        {
            public readonly List<JArray> Restored = new List<JArray>();
            public void VerifyIdentity(CancellationToken token) { }
            public JArray Areas(CancellationToken token) { return new JArray(); }
            public JObject Area(string id, CancellationToken token)
            { return (JObject)NativeOracle.Data["parsed"][0]["area"].DeepClone(); }
            public IReadOnlyList<string> LightIdsFor(JObject area, CancellationToken token)
            { return new[] { "off", "white", "colour" }; }
            public IReadOnlyList<JObject> LightStates(IReadOnlyList<string> ids, CancellationToken token)
            { return NativeOracle.Data["states"].Cast<JObject>().Select(s => (JObject)s.DeepClone()).ToArray(); }
            public void SetTransitionTimeZero(IReadOnlyList<string> ids, CancellationToken token) { }
            public void SetStreaming(string id, bool start, CancellationToken token) { }
            public int RestoreLightStates(IReadOnlyList<JObject> states, CancellationToken token)
            { Restored.Add(new JArray(states.Select(s => s.DeepClone()))); return states.Count; }
            public void Dispose() { }
        }

        // Every light of the snapshot, switched off. Nothing else is sent, so the
        // bridge's own off transition applies and no colour is changed.
        static JArray AllOff => new JArray(NativeOracle.Data["states"]
            .Select(s => new JObject { ["id"] = s["id"].DeepClone(), ["on"] = false }));

        static NativeSyncService Make(VirtualClock clock, FrameMailbox frames, Bridge bridge, string whenTvOff,
            Action<RecordingDtls, NativeSyncService> afterSend = null, List<SyncConfiguration> saves = null)
        {
            var cfg = NativeOracle.Config();
            cfg.Bridge.HttpsPort = 12345;
            cfg.Output.IdleAfterSeconds = .3; cfg.Output.IdleFadeMs = 80; cfg.Output.ReleaseAfterIdleSeconds = .5;
            cfg.Tv.WhenTvOff = whenTvOff;
            NativeSyncService sync = null;
            sync = new NativeSyncService(cfg, frames, c => saves?.Add(SyncConfiguration.Parse(c.Serialize())), clock: clock,
                makeBridge: (_, trust) => bridge, connect: (_, token) =>
                {
                    var transport = new RecordingDtls(clock);
                    if (afterSend != null) transport.AfterSend = () => afterSend(transport, sync);
                    return transport;
                });
            return sync;
        }

        static void Publish(FrameMailbox frames, double at)
        { frames.Publish(1, 1, Enumerable.Repeat((byte)90, 12).ToArray(), at); }

        [Theory]
        [InlineData(TvOffActions.Off, true)]
        [InlineData(TvOffActions.Restore, false)]
        public void WhenTheTvReportsStandbyTheChosenActionIsAppliedAtOnce(string action, bool lightsOff)
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new Bridge();
            double standbyAt = -1;
            // The sampler keeps returning frames after the screen goes off, so
            // only the power state can end this session.
            var sync = Make(clock, frames, bridge, action, (transport, s) =>
            {
                Publish(frames, clock.Now);
                if (transport.Sends.Count == 5) { standbyAt = clock.Now; s.SetTvPower(false); }
            });
            Publish(frames, 0);
            clock.At(4, stop.Cancel);
            sync.Run(stop.Token);
            Assert.True(standbyAt > 0);
            Assert.Single(bridge.Restored);
            NativeOracle.EqualJson(lightsOff ? AllOff : NativeOracle.Data["states"], bridge.Restored[0]);
        }

        [Fact]
        public void NoSessionStartsWhileTheTvIsInStandbyAndSyncResumesWhenItIsOn()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new Bridge();
            int sessions = 0;
            var sync = Make(clock, frames, bridge, TvOffActions.Off, (transport, s) =>
            {
                Publish(frames, clock.Now);
                if (transport.Sends.Count == 1) sessions++;
                if (transport.Sends.Count == 5 && sessions == 1) s.SetTvPower(false);
                if (transport.Sends.Count == 5 && sessions == 2) stop.Cancel();
            });
            Publish(frames, 0);
            // Frames keep arriving through standby, as they do on the TV.
            for (double t = .5; t < 6; t += .5) { double at = t; clock.At(at, () => Publish(frames, at)); }
            clock.At(3, () => Assert.Equal(1, sessions));
            clock.At(3, () => sync.SetTvPower(true));
            clock.At(8, stop.Cancel);
            sync.Run(stop.Token);
            Assert.Equal(2, sessions);
            NativeOracle.EqualJson(AllOff, bridge.Restored[0]);
        }

        [Fact]
        public void ThePictureStoppingStillRestoresWhateverTheChoice()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            Publish(frames, 0);
            var bridge = new Bridge();
            var sync = Make(clock, frames, bridge, TvOffActions.Off);
            clock.At(3, stop.Cancel);
            sync.Run(stop.Token);
            Assert.Single(bridge.Restored);
            NativeOracle.EqualJson(NativeOracle.Data["states"], bridge.Restored[0]);
        }

        [Theory]
        [InlineData("{\"device\":{\"PowerState\":\"on\"}}", true)]
        [InlineData("{\"device\":{\"PowerState\":\"standby\"}}", false)]
        [InlineData("{\"device\":{\"PowerState\":\"sleeping\"}}", null)]
        [InlineData("{\"device\":{}}", null)]
        [InlineData("{\"name\":\"TV\"}", null)]
        [InlineData("not json", null)]
        public void ThePowerStateIsReadFromTheTvsDeviceApi(string reply, bool? on)
        {
            Assert.Equal(on, TvPower.Parse(reply));
        }

        [Fact]
        public void StopSyncAlwaysRestoresEvenWhenLightsShouldGoOffWithTheTv()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            Publish(frames, 0);
            var bridge = new Bridge();
            var sync = Make(clock, frames, bridge, TvOffActions.Off, (transport, s) => s.SetEnabled(false));
            clock.At(2, stop.Cancel);
            sync.Run(stop.Token);
            Assert.Single(bridge.Restored);
            NativeOracle.EqualJson(NativeOracle.Data["states"], bridge.Restored[0]);
        }

        [Theory]
        [InlineData(TvOffActions.Off, true)]
        [InlineData(TvOffActions.Restore, false)]
        public void AServiceShutdownWhileStreamingCountsAsTheTvTurningOff(string action, bool lightsOff)
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var bridge = new Bridge();
            // Keep the picture fresh so only the shutdown can end the session.
            var sync = Make(clock, frames, bridge, action, (transport, s) =>
            {
                Publish(frames, clock.Now);
                if (transport.Sends.Count == 5) stop.Cancel();
            });
            Publish(frames, 0);
            sync.Run(stop.Token);
            Assert.Single(bridge.Restored);
            NativeOracle.EqualJson(lightsOff ? AllOff : NativeOracle.Data["states"], bridge.Restored[0]);
        }

        [Fact]
        public void TheChoiceIsSavedAndUnknownNamesReadAsTheDefault()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            var saves = new List<SyncConfiguration>();
            var sync = Make(clock, frames, new Bridge(), TvOffActions.Restore, saves: saves);
            Assert.Equal(TvOffActions.Restore, sync.WhenTvOff);
            sync.SetWhenTvOff(TvOffActions.Off);
            sync.SetWhenTvOff(TvOffActions.Off); // unchanged: no second save
            Assert.Equal(TvOffActions.Off, sync.WhenTvOff);
            Assert.Single(saves);
            Assert.Equal(TvOffActions.Off, saves[0].Tv.WhenTvOff);
            Assert.Throws<ConfigurationException>(() => sync.SetWhenTvOff("sometimes"));
            Assert.Equal(TvOffActions.Off, sync.WhenTvOff);

            var cfg = NativeOracle.Config();
            var json = JObject.Parse(cfg.Serialize());
            json["tv"]["when_tv_off"] = "dim-slowly";
            Assert.Equal(TvOffActions.Off, SyncConfiguration.Parse(json.ToString()).Tv.WhenTvOff);
            json["tv"]["when_tv_off"] = "restore";
            Assert.Equal(TvOffActions.Restore, SyncConfiguration.Parse(json.ToString()).Tv.WhenTvOff);
        }

        [Fact]
        public void TheStatusCarriesTheChoiceAndLeavesItOutWhenUnknown()
        {
            var pairs = new Dictionary<string, string>();
            PanelProtocol.WriteStatus((k, v) => pairs.Add(k, v), true, true, "streaming", "Room", "", "", "",
                whenTvOff: TvOffActions.Off);
            Assert.Equal("off", pairs["when_tv_off"]);
            pairs.Clear();
            PanelProtocol.WriteStatus((k, v) => pairs.Add(k, v), true, true, "streaming", "Room", "", "", "");
            Assert.False(pairs.ContainsKey("when_tv_off"));
        }
    }
}
