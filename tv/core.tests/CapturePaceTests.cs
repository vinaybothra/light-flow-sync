using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using LightFlowSync.Service;
using Xunit;

namespace LightFlowSync.Core.Tests
{
    /// <summary>
    /// Capture runs flat out only while the engine follows the picture; while
    /// it only waits for a picture to arrive it takes about one a second, and
    /// outside the active hours, in standby or with sync off it takes none.
    /// </summary>
    [Collection(SamplerState.Name)]
    public class CapturePaceTests
    {
        [Theory]
        [InlineData("streaming", "Full")]
        [InlineData("connecting", "Full")]
        [InlineData("resting", "Full")]       // watching for the picture to move again
        [InlineData("waiting", "Slow")]       // a session starts once a picture arrives
        [InlineData("busy", "Slow")]
        [InlineData("retrying", "Slow")]
        [InlineData("scheduled", "None")]     // outside the active hours
        [InlineData("restoring", "None")]
        [InlineData("off", "None")]
        [InlineData("error", "None")]
        [InlineData("stopped", "None")]
        [InlineData("setup", "None")]
        public void TheEngineStateSetsThePace(string state, string expected)
        {
            Assert.Equal(expected, CapturePace.For(true, state, true).ToString());
        }

        [Theory]
        [InlineData("streaming")]
        [InlineData("waiting")]
        public void NothingIsCapturedWithSyncOffOrTheTvInStandby(string state)
        {
            Assert.Equal(CaptureDemand.None, CapturePace.For(false, state, true));
            Assert.Equal(CaptureDemand.None, CapturePace.For(true, state, false));
        }

        [Fact]
        public void WhileWaitingTheFullFrameLoopTakesAboutOnePictureASecond()
        {
            ProtectedFallbackTests.Fresh(new ProtectedFallbackTests.FakeTv(), samplerPresent: false);
            var capture = new FullFrameLoopTests.FakeCapture();
            CaptureDemand demand = CaptureDemand.Slow;
            var run = FullFrameLoopTests.RunLoop(capture, null, capturing: r => demand, done: r => false, milliseconds: 3300);
            Assert.InRange(capture.Count, 3, 5);
            Assert.InRange(run.Captured, 3, 5);
        }

        [Fact]
        public void TheFullRateResumesAtOnceWhenTheEngineWantsIt()
        {
            ProtectedFallbackTests.Fresh(new ProtectedFallbackTests.FakeTv(), samplerPresent: false);
            var capture = new FullFrameLoopTests.FakeCapture();
            var clock = Stopwatch.StartNew();
            // Slow for the first picture, then full rate 200 ms into the slow wait.
            var run = FullFrameLoopTests.RunLoop(capture, null,
                capturing: r => clock.ElapsedMilliseconds < 200 ? CaptureDemand.Slow : CaptureDemand.Full,
                done: r => r.Captured >= 10, milliseconds: 5000);
            Assert.Equal(10, run.Captured);
            Assert.InRange(clock.ElapsedMilliseconds, 0, 900);
        }

        [Fact]
        public void WhileWaitingTheSamplerOnlyLoopTakesAboutOnePictureASecond()
        {
            var tv = new ProtectedFallbackTests.FakeTv();
            ProtectedFallbackTests.Fresh(tv);
            var run = ProtectedFallbackTests.SamplerOnly(tv, slow: true, milliseconds: 3300);
            Assert.InRange(run.Frames.Count, 3, 5);
        }
    }
}
