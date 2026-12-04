using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using LightFlowSync.Service;
using Xunit;

namespace LightFlowSync.Core.Tests
{
    /// <summary>
    /// The full-frame capture loop, driven by a stand-in for the firmware's
    /// capture call. No vendor library is loaded.
    /// </summary>
    [Collection(SamplerState.Name)]
    public class FullFrameLoopTests
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;
        const int CopyProtected = -4;

        /// <summary>A mid-grey picture, or the result code <see cref="Result"/> gives for each call.</summary>
        internal sealed class FakeCapture : IFrameCapture
        {
            public Func<int, int> Result = call => 0;
            public readonly List<long> Calls = new List<long>();
            public int Width { get; private set; }
            public int Height { get; private set; }
            public int Format { get; private set; }

            public int Capture(int width, int height)
            {
                int ret;
                lock (Calls) { Calls.Add(Stopwatch.GetTimestamp()); ret = Result(Calls.Count - 1); }
                Width = width; Height = height; Format = 0;
                return ret;
            }

            public void CopyTo(byte[] y, byte[] uv)
            {
                for (int i = 0; i < y.Length; i++) y[i] = 126;
                for (int i = 0; i < uv.Length; i++) uv[i] = 128;
            }

            public int Count { get { lock (Calls) return Calls.Count; } }

            /// Milliseconds between call i-1 and call i.
            public double Gap(int i) { lock (Calls) return (Calls[i] - Calls[i - 1]) * 1000.0 / Stopwatch.Frequency; }
        }

        internal sealed class Published
        {
            public int Captured, Sampled;
            public readonly List<int> SetsAtSampledFrame = new List<int>();
            public readonly List<string> Log = new List<string>();
        }

        /// <summary>Runs the loop until <paramref name="done"/> or the time is up.</summary>
        internal static Published RunLoop(FakeCapture capture, ProtectedFallbackTests.FakeTv tv, Func<Published, bool> capturing,
            Func<Published, bool> done, int milliseconds, CaptureHealth health = null)
        {
            return RunLoop(capture, tv, r => capturing(r) ? CaptureDemand.Full : CaptureDemand.None, done, milliseconds, health);
        }

        internal static Published RunLoop(FakeCapture capture, ProtectedFallbackTests.FakeTv tv, Func<Published, CaptureDemand> capturing,
            Func<Published, bool> done, int milliseconds, CaptureHealth health = null)
        {
            var result = new Published();
            using (var cancel = new CancellationTokenSource(milliseconds))
            {
                Func<int, int, byte[], ColourPalette[], byte[], double, double, bool, bool> publish =
                    (h, v, packet, palettes, raw, started, returned, hasBottom) =>
                    {
                        // With a sampler stand-in every picture is copy-protected, so every frame is sampled.
                        if (tv != null)
                        {
                            result.Sampled++;
                            result.SetsAtSampledFrame.Add(tv.Sets);
                        }
                        else result.Captured++;
                        if (done(result)) cancel.Cancel();
                        return true;
                    };
                Action<string, string> log = (kind, message) => { lock (result.Log) result.Log.Add(kind + ": " + message); };
                Func<CaptureDemand> shouldCapture = () => capturing(result);
                Func<bool> gatherPalette = () => false;
                typeof(Sampler).GetMethod("RunFullFrame", Any).Invoke(null, new object[]
                    { capture, publish, log, cancel.Token, shouldCapture, gatherPalette, health });
            }
            return result;
        }

        static void Fresh(ProtectedFallbackTests.FakeTv tv, bool samplerPresent = true)
        {
            ProtectedFallbackTests.Fresh(tv, samplerPresent);
            typeof(Sampler).GetMethod("Start", Any).Invoke(null, new object[] { null, null });
        }

        [Fact]
        public void AfterAPauseAProtectedPictureIsReadWholeAgainBeforeItsFirstFrame()
        {
            var tv = new ProtectedFallbackTests.FakeTv();
            Fresh(tv);
            var capture = new FakeCapture { Result = call => CopyProtected };
            long pausedAt = 0;
            int sampledAtPause = -1, setsAtResume = -1;
            Published run = RunLoop(capture, tv, capturing: r =>
            {
                if (r.Sampled < 3 || setsAtResume >= 0) return true;
                if (pausedAt == 0) { pausedAt = Stopwatch.GetTimestamp(); sampledAtPause = r.Sampled; }
                if ((Stopwatch.GetTimestamp() - pausedAt) * 1000 / Stopwatch.Frequency < 300) return false;
                setsAtResume = tv.Sets;
                return true;
            }, done: r => setsAtResume >= 0 && r.Sampled > sampledAtPause, milliseconds: 10000);

            Assert.True(setsAtResume >= 0, "never resumed");
            Assert.Equal(sampledAtPause + 1, run.Sampled);
            // Colours from before the pause are not reused: all 16 points are read again.
            Assert.Equal(setsAtResume + 16, run.SetsAtSampledFrame.Last());
        }

        [Fact]
        public void PersistentCaptureFailuresBackOffToAboutASecond()
        {
            Fresh(new ProtectedFallbackTests.FakeTv(), samplerPresent: false);
            var capture = new FakeCapture { Result = call => -1 };
            RunLoop(capture, tv: null, capturing: r => true, done: r => false, milliseconds: 3500);

            // At the frame pace this would be about a hundred calls.
            Assert.InRange(capture.Count, 5, 15);
            Assert.InRange(capture.Gap(capture.Count - 1), 900, 1300);
        }

        [Fact]
        public void ACopyProtectedPictureWithoutASamplerAlsoBacksOff()
        {
            Fresh(new ProtectedFallbackTests.FakeTv(), samplerPresent: false);
            var capture = new FakeCapture { Result = call => CopyProtected };
            RunLoop(capture, null, capturing: r => true, done: r => false, milliseconds: 3500);
            Assert.InRange(capture.Count, 5, 15);
        }

        [Fact]
        public void WithNeitherLibraryCaptureIsGivenUpForTheProcessAndLoggedOnce()
        {
            // This host has neither the capture library nor (here) a sampler.
            Fresh(new ProtectedFallbackTests.FakeTv(), samplerPresent: false);
            var log = new List<string>();
            var health = new CaptureHealth();
            Func<int, int, byte[], ColourPalette[], byte[], double, double, bool, bool> publish =
                (h, v, packet, palettes, raw, started, returned, hasBottom) => true;
            try
            {
                for (int run = 0; run < 3; run++)
                {
                    var clock = Stopwatch.StartNew();
                    Sampler.Run(publish, (kind, message) => log.Add(kind + ": " + message), CancellationToken.None,
                        () => CaptureDemand.Full, () => false, health);
                    Assert.InRange(clock.ElapsedMilliseconds, 0, 1000);
                }
                Assert.True((bool)typeof(Sampler).GetProperty("CaptureMissing", Any).GetValue(null));
                Assert.Single(log, line => line.Contains("color sampler unavailable"));
                Assert.Single(log, line => line.Contains("no full-frame capture:"));
                Assert.Equal(CaptureHealth.Unavailable, health.Status);
            }
            finally { ProtectedFallbackTests.Field("_captureMissing", false); }
        }

        [Fact]
        public void A64BitProcessDoesNotCallTheCaptureLibrary()
        {
            // The capture call's info struct holds 32-bit pointers at fixed offsets.
            Assert.Equal(8, IntPtr.Size);
            Assert.Null(NativeFrameCapture.Load(64, 36, out string status));
            Assert.Contains("64-bit process", status);
        }

        [Fact]
        public void AnAcceptedFrameRestoresTheFramePace()
        {
            Fresh(new ProtectedFallbackTests.FakeTv(), samplerPresent: false);
            // Twelve failures, then a picture.
            var capture = new FakeCapture { Result = call => call < 12 ? -1 : 0 };
            Published run = RunLoop(capture, null, capturing: r => true, done: r => r.Captured >= 10, milliseconds: 20000);
            Assert.Equal(10, run.Captured);
            int last = capture.Count - 1;
            Assert.InRange(capture.Gap(last), 0, 200);
        }
    }
}
