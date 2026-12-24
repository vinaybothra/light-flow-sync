using System.Collections.Generic;
using LightFlowSync.Panel;
using LightFlowSync.Service;
using Tizen.Applications;
using Xunit;

namespace LightFlowSync.Core.Tests
{
    /// <summary>
    /// The guard around the TV's full-frame capture call. A fault inside that
    /// call ends the service and no catch can stop it, so a start that follows
    /// one must leave the capture alone instead of ending the same way again.
    /// </summary>
    [Collection(SamplerState.Name)]
    public class CaptureCrashGuardTests
    {
        const string Prefix = "test.capture", Marker = Prefix + ".guard";
        static readonly string[] Keys = { Marker, Prefix + ".crash", Prefix + ".crashes", Prefix + ".skipped_starts" };
        const string LoopMarker = "lightflow.capture.guard";
        static readonly string[] LoopKeys = { LoopMarker, "lightflow.capture.crash", "lightflow.capture.crashes", "lightflow.capture.skipped_starts" };

        static void Clear() { foreach (string key in Keys) Preference.Remove(key); foreach (string key in LoopKeys) Preference.Remove(key); }
        static string Marked(string key = Marker) { return Preference.Contains(key) ? Preference.Get<string>(key) : null; }

        [Fact]
        public void AFirstStartMayUseTheCapture()
        {
            Clear();
            Assert.True(new CrashGuard(Prefix).MayTry("1.0.0", out string status));
            Assert.Equal("", status);
        }

        [Fact]
        public void ACallThatReturnsLeavesNoCrashBehind()
        {
            Clear();
            var guard = new CrashGuard(Prefix);
            Assert.True(guard.Enter("capture", "1.0.0"));
            Assert.Equal("capture@1.0.0", Marked());
            guard.Leave();
            Assert.Equal("done", Marked());
            Assert.True(new CrashGuard(Prefix).MayTry("1.0.0", out _));
        }

        [Fact]
        public void AStartAfterACallThatEndedTheServiceLeavesTheCaptureAloneAndSaysWhy()
        {
            Clear();
            new CrashGuard(Prefix).Enter("capture", "1.0.0");   // the service ended inside the call

            Assert.False(new CrashGuard(Prefix).MayTry("1.0.0", out string status));
            Assert.Contains("ended the service at \"capture\" (1 time in a row)", status);
            Assert.Contains("after 3 more starts or an update", status);
            Assert.Equal("done", Marked());
        }

        [Fact]
        public void TheCaptureIsTriedAgainAfterThreeStartsAndWaitsLongerAfterASecondCrash()
        {
            Clear();
            new CrashGuard(Prefix).Enter("capture", "1.0.0");
            for (int start = 0; start < CrashGuard.SkipStartsPerCrash; start++)
                Assert.False(new CrashGuard(Prefix).MayTry("1.0.0", out _));
            var retry = new CrashGuard(Prefix);
            Assert.True(retry.MayTry("1.0.0", out _));

            retry.Enter("capture", "1.0.0");                    // and it ends the service again
            for (int start = 0; start < CrashGuard.SkipStartsPerCrash * 2; start++)
                Assert.False(new CrashGuard(Prefix).MayTry("1.0.0", out string status));
            Assert.True(new CrashGuard(Prefix).MayTry("1.0.0", out _));
        }

        [Fact]
        public void AnUpdateTriesTheCaptureAgainAtOnce()
        {
            Clear();
            new CrashGuard(Prefix).Enter("capture", "1.0.0");
            Assert.True(new CrashGuard(Prefix).MayTry("1.0.1", out string status));
            Assert.Equal("", status);
            Assert.True(new CrashGuard(Prefix).MayTry("1.0.1", out _));
        }

        [Fact]
        public void ACaptureThatHasWorkedForgetsEarlierCrashes()
        {
            Clear();
            new CrashGuard(Prefix).Enter("capture", "1.0.0");
            for (int start = 0; start <= CrashGuard.SkipStartsPerCrash; start++) new CrashGuard(Prefix).MayTry("1.0.0", out _);
            var guard = new CrashGuard(Prefix);
            guard.Proven();
            Assert.False(Preference.Contains(Prefix + ".crash"));
            Assert.Equal(0, Preference.Get<int>(Prefix + ".crashes"));
        }

        [Fact]
        public void TheLoopNamesItsFirstCaptureCallsAndStopsOnceFramesHaveArrived()
        {
            Clear();
            ProtectedFallbackTests.Fresh(new ProtectedFallbackTests.FakeTv(), samplerPresent: false);
            ProtectedFallbackTests.Field("_captureProven", false);
            ProtectedFallbackTests.Field("_guardedCalls", 0);
            ProtectedFallbackTests.Field("_provingFrames", 0);
            var during = new List<string>();
            var capture = new FullFrameLoopTests.FakeCapture();
            capture.Result = call => { during.Add(Marked(LoopMarker)); return 0; };

            FullFrameLoopTests.RunLoop(capture, null, p => true, p => p.Captured >= 8, 5000);

            Assert.True(during.Count >= 8);
            // Named while each of the first five calls runs, then trusted.
            for (int call = 0; call < 5; call++) Assert.Equal("capture@" + PanelProtocol.Version, during[call]);
            Assert.Equal("done", during[5]);
            Assert.Equal("done", Marked(LoopMarker));
        }
    }
}
