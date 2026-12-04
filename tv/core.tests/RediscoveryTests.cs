using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;
using LightFlowSync.Core;
using Xunit;

namespace LightFlowSync.Core.Tests
{
    /// <summary>Finding the bridge again after its address changed, without trusting whatever answers.</summary>
    public class RediscoveryTests
    {
        const string Saved = "192.0.2.10", Moved = "192.0.2.20", Stranger = "192.0.2.30";

        /// <summary>The home network: where the bridge is now, and what answers elsewhere.</summary>
        sealed class Network
        {
            public string BridgeAt = Saved;
            /// <summary>Addresses where some other device answers HTTPS.</summary>
            public readonly HashSet<string> Others = new HashSet<string>();
            public readonly List<string> Trace = new List<string>();
            public readonly List<bool> Lookups = new List<bool>();
            public Func<bool, string> Discovers = cloud => null;
        }

        sealed class Bridge : IBridgeClient
        {
            private readonly string _ip; private readonly Network _net;
            public Bridge(string ip, Network net) { _ip = ip; _net = net; }
            private void Reach()
            {
                if (_ip == _net.BridgeAt) return;
                if (_net.Others.Contains(_ip)) throw new BridgeMovedException("The address belongs to a different Hue bridge.");
                throw new BridgeConnectionException("Could not reach the bridge over HTTPS.");
            }
            public void VerifyIdentity(CancellationToken token) { _net.Trace.Add("verify:" + _ip); Reach(); }
            public JArray Areas(CancellationToken token) { Reach(); return new JArray(); }
            public JObject Area(string id, CancellationToken token) { Reach(); return (JObject)NativeOracle.Data["parsed"][0]["area"].DeepClone(); }
            public IReadOnlyList<string> LightIdsFor(JObject area, CancellationToken token) { return new[] { "off", "white", "colour" }; }
            public IReadOnlyList<JObject> LightStates(IReadOnlyList<string> ids, CancellationToken token)
            { Reach(); return NativeOracle.Data["states"].Cast<JObject>().Select(s => (JObject)s.DeepClone()).ToArray(); }
            public void SetTransitionTimeZero(IReadOnlyList<string> ids, CancellationToken token) { }
            public void SetStreaming(string id, bool start, CancellationToken token) { Reach(); _net.Trace.Add((start ? "start:" : "stop:") + _ip); }
            public int RestoreLightStates(IReadOnlyList<JObject> states, CancellationToken token) { Reach(); return states.Count; }
            public void Dispose() { }
        }

        static NativeSyncService Make(VirtualClock clock, FrameMailbox frames, Network net, Action<SyncConfiguration> save,
            Action<SyncConfiguration> edit = null)
        {
            var cfg = NativeOracle.Config();
            cfg.Bridge.Ip = Saved;
            edit?.Invoke(cfg);
            return new NativeSyncService(cfg, frames, save, clock: clock,
                makeBridge: (settings, trust) => new Bridge(settings.Ip, net),
                connect: (_, token) => new RecordingDtls(clock),
                discover: (id, cloud, token) => { net.Lookups.Add(cloud); return net.Discovers(cloud); });
        }

        static void Publish(FrameMailbox frames, double at) { frames.Publish(1, 1, Enumerable.Repeat((byte)90, 12).ToArray(), at); }

        static void Feed(VirtualClock clock, FrameMailbox frames, double until)
        { for (double t = 0; t <= until; t += 1) { double at = t; clock.At(at, () => Publish(frames, at)); } }

        [Fact]
        public void ABridgeIsFoundAgainWhenAnotherDeviceNowAnswersAtItsAddress()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var net = new Network { BridgeAt = Moved, Discovers = cloud => Moved };
            net.Others.Add(Saved);
            var saved = new List<string>();
            var sync = Make(clock, frames, net, c => saved.Add(c.Bridge.Ip));
            Feed(clock, frames, 10);
            string state = null;
            clock.At(8, () => state = sync.State);
            clock.At(10, stop.Cancel);
            sync.Run(stop.Token);

            Assert.Equal("streaming", state);
            Assert.Equal(new[] { Moved }, saved);
            Assert.Contains("start:" + Moved, net.Trace);
            Assert.DoesNotContain("start:" + Saved, net.Trace);
        }

        [Fact]
        public void AFoundAddressMustPassThePinnedIdentityBeforeItIsSaved()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            // The bridge is gone; discovery offers a device that is not it.
            var net = new Network { BridgeAt = null, Discovers = cloud => Stranger };
            net.Others.Add(Stranger);
            var saved = new List<string>();
            var sync = Make(clock, frames, net, c => saved.Add(c.Bridge.Ip));
            Feed(clock, frames, 10);
            string state = null;
            clock.At(8, () => state = sync.State);
            clock.At(10, stop.Cancel);
            sync.Run(stop.Token);

            Assert.Equal("retrying", state);
            Assert.Empty(saved);
            Assert.Contains("verify:" + Stranger, net.Trace);
            Assert.DoesNotContain(net.Trace, t => t.StartsWith("start:"));
        }

        [Fact]
        public void AFoundAddressThatCannotBeSavedIsAWarningAndSyncCarriesOn()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var net = new Network { BridgeAt = Moved, Discovers = cloud => Moved };
            var sync = Make(clock, frames, net, c => throw new InvalidOperationException("storage full"));
            Feed(clock, frames, 10);
            string state = null;
            clock.At(8, () => state = sync.State);
            clock.At(10, stop.Cancel);
            sync.Run(stop.Token);

            Assert.Equal("streaming", state);
            Assert.Equal("", sync.Error);
            Assert.Contains("address", sync.SettingsWarning);
        }

        [Fact]
        public void ACertificatePinThatChangedAtTheRightBridgeStaysFatal()
        {
            var clock = new VirtualClock();
            using var frames = new FrameMailbox();
            var net = new Network { Discovers = cloud => Moved };
            var sync = new NativeSyncService(NativeOracle.Config(), frames, _ => { }, clock: clock,
                makeBridge: (settings, trust) => new PinChanged(),
                discover: (id, cloud, token) => { net.Lookups.Add(cloud); return Moved; });
            Publish(frames, 0);
            sync.Run(CancellationToken.None);
            Assert.Equal("error", sync.State);
            Assert.Empty(net.Lookups);
        }

        sealed class PinChanged : IBridgeClient
        {
            public void VerifyIdentity(CancellationToken token)
            { throw new BridgeIdentityException("Bridge certificate changed. Pair again if the bridge was replaced or reset."); }
            public JArray Areas(CancellationToken token) { throw new InvalidOperationException(); }
            public JObject Area(string id, CancellationToken token) { throw new InvalidOperationException(); }
            public IReadOnlyList<string> LightIdsFor(JObject area, CancellationToken token) { throw new InvalidOperationException(); }
            public IReadOnlyList<JObject> LightStates(IReadOnlyList<string> ids, CancellationToken token) { throw new InvalidOperationException(); }
            public void SetTransitionTimeZero(IReadOnlyList<string> ids, CancellationToken token) { }
            public void SetStreaming(string id, bool start, CancellationToken token) { }
            public int RestoreLightStates(IReadOnlyList<JObject> states, CancellationToken token) { return 0; }
            public void Dispose() { }
        }

        [Fact]
        public void ReconnectingAsksTheLocalNetworkEveryTimeAndTheCloudAtMostOnceAnHour()
        {
            var clock = new VirtualClock(4000);
            using var frames = new FrameMailbox();
            using var stop = new CancellationTokenSource();
            var net = new Network { BridgeAt = null };
            // A picture that stays current, so every attempt is a reconnect.
            var sync = Make(clock, frames, net, _ => { }, c => c.Output.IdleAfterSeconds = 10000);
            Publish(frames, 0);
            int atHalfHour = 0;
            clock.At(1800, () => atHalfHour = net.Lookups.Count(cloud => cloud));
            clock.At(3700, stop.Cancel);
            sync.Run(stop.Token);

            int local = net.Lookups.Count(cloud => !cloud), viaCloud = net.Lookups.Count(cloud => cloud);
            Assert.Equal(1, atHalfHour);
            Assert.Equal(2, viaCloud);
            // Every attempt looked on the local network; the backoff ends at 30 s.
            Assert.True(local > 100, "local lookups: " + local);
        }
    }
}
