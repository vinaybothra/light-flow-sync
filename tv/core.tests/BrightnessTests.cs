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
    /// <summary>
    /// The brightness levels are TV behaviour with no Python counterpart, so
    /// these tests state the contract directly: Standard changes nothing, Dim
    /// scales linear light, and the brighter levels lift dark colours by a
    /// bounded factor without clipping or changing hue. Expected values are
    /// worked out here from the documented formula, not by calling the code
    /// under test.
    /// </summary>
    public class BrightnessTests
    {
        private static readonly Channel[] OneLight = { new Channel(0, 0, 1, 0) };
        private static readonly string[] Lifted = { BrightnessLevels.Bright, BrightnessLevels.Brighter, BrightnessLevels.Brightest };
        private static byte[] Solid(byte value) { return Enumerable.Repeat(value, 12).ToArray(); }

        // Independent copies of the sRGB transfer functions and the lift.
        private static double ToLinear(double v) { return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
        private static double ToSrgb(double v) { return v <= 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1.0 / 2.4) - 0.055; }
        private static double LiftedPeak(double peak, double lift) { return peak * lift / (1 + (lift - 1) * peak); }
        private static int Wire(double linear) { return (int)(ToSrgb(Math.Min(1, linear)) * 65535.0 + 0.5); }

        private static int[] Rgb16(RecordingDtls transport, int index)
        {
            string message = (string)transport.Sends[index]["message"];
            return Enumerable.Range(0, 3).Select(k => Convert.ToInt32(message.Substring(106 + k * 4, 4), 16)).ToArray();
        }

        [Fact]
        public void FiveLevelsAreOfferedDimmestFirstAndStandardIsTheDefault()
        {
            Assert.Equal(new[] { "dim", "standard", "bright", "brighter", "brightest" }, BrightnessLevels.All);
            Assert.Equal(BrightnessLevels.Standard, BrightnessLevels.Default);
            Assert.All(BrightnessLevels.All, level => Assert.True(BrightnessLevels.IsValid(level)));
            Assert.Equal(BrightnessLevels.All.Length, BrightnessLevels.All.Select(BrightnessLevels.Label).Distinct().Count());
            foreach (string invalid in new[] { null, "", "Standard", "max", "100" }) Assert.False(BrightnessLevels.IsValid(invalid));
            // A caller cannot reorder or replace the levels for everyone else.
            BrightnessLevels.All[0] = "changed";
            Assert.Equal(BrightnessLevels.Dim, BrightnessLevels.All[0]);
        }

        [Fact]
        public void StandardIsExactlyTheMeasuredColour()
        {
            Assert.Equal(1.0, BrightnessLevels.Scale(BrightnessLevels.Standard));
            Assert.Equal(1.0, BrightnessLevels.Lift(BrightnessLevels.Standard));
            var random = new Random(7);
            for (int i = 0; i < 2000; i++)
            {
                double r = random.NextDouble(), g = random.NextDouble(), b = random.NextDouble();
                double r2 = r, g2 = g, b2 = b;
                BrightnessLevels.Apply(ref r2, ref g2, ref b2, 1.0, 1.0);
                // Bit-for-bit: this is what keeps the Python packet fixtures valid.
                Assert.Equal(BitConverter.DoubleToInt64Bits(r), BitConverter.DoubleToInt64Bits(r2));
                Assert.Equal(BitConverter.DoubleToInt64Bits(g), BitConverter.DoubleToInt64Bits(g2));
                Assert.Equal(BitConverter.DoubleToInt64Bits(b), BitConverter.DoubleToInt64Bits(b2));
            }
        }

        [Fact]
        public void EachLevelIsBrighterThanTheOneBeforeForAnyColourBelowFull()
        {
            foreach (double peak in new[] { .001, .01, .05, .2, .5, .9 })
            {
                double previous = -1;
                foreach (string level in BrightnessLevels.All)
                {
                    double r = peak, g = peak * .5, b = peak * .25;
                    BrightnessLevels.Apply(ref r, ref g, ref b, BrightnessLevels.Scale(level), BrightnessLevels.Lift(level));
                    Assert.True(r > previous, level + " at " + peak);
                    previous = r;
                }
            }
            Assert.True(BrightnessLevels.Scale(BrightnessLevels.Dim) < 1);
            Assert.All(Lifted, level => Assert.Equal(1.0, BrightnessLevels.Scale(level)));
            Assert.All(new[] { BrightnessLevels.Dim, BrightnessLevels.Standard }, level => Assert.Equal(1.0, BrightnessLevels.Lift(level)));
        }

        [Fact]
        public void ALiftKeepsHueAndSaturationNeverClipsAndNeverDarkens()
        {
            var random = new Random(11);
            foreach (string level in Lifted)
            {
                double lift = BrightnessLevels.Lift(level);
                for (int i = 0; i < 2000; i++)
                {
                    // Squaring favours the dark colours the lift acts on most.
                    double r = Math.Pow(random.NextDouble(), 2), g = Math.Pow(random.NextDouble(), 2), b = Math.Pow(random.NextDouble(), 2);
                    double peak = Math.Max(r, Math.Max(g, b));
                    double r2 = r, g2 = g, b2 = b;
                    BrightnessLevels.Apply(ref r2, ref g2, ref b2, 1.0, lift);
                    double peak2 = Math.Max(r2, Math.Max(g2, b2));
                    Assert.Equal(LiftedPeak(peak, lift), peak2, 12);
                    Assert.InRange(peak2, peak, 1.0);
                    Assert.True(peak2 <= peak * lift * (1 + 1e-12));
                    // One factor for all three components: the ratios survive.
                    Assert.Equal(r / peak, r2 / peak2, 12);
                    Assert.Equal(g / peak, g2 / peak2, 12);
                    Assert.Equal(b / peak, b2 / peak2, 12);
                }
            }
        }

        [Theory]
        [InlineData(BrightnessLevels.Bright)]
        [InlineData(BrightnessLevels.Brighter)]
        [InlineData(BrightnessLevels.Brightest)]
        public void ALiftIsStrongestInTheDarkFadesOutTowardFullAndLeavesBlackBlack(string level)
        {
            double lift = BrightnessLevels.Lift(level);
            Assert.True(lift > 1);
            Assert.Equal(0.0, BrightnessLevels.Curve(0, lift));
            Assert.Equal(1.0, BrightnessLevels.Curve(1, lift), 12);
            // Near black the factor approaches the level's limit without passing it.
            Assert.InRange(BrightnessLevels.Curve(1e-6, lift) / 1e-6, lift * .999, lift);
            double previous = 0, previousFactor = double.MaxValue;
            for (int i = 1; i <= 1000; i++)
            {
                double peak = i / 1000.0, lifted = BrightnessLevels.Curve(peak, lift);
                Assert.True(lifted > previous);                       // never reverses the picture's order
                Assert.True(lifted / peak <= previousFactor + 1e-12); // the lift only eases off
                previous = lifted; previousFactor = lifted / peak;
            }
            double r = 0, g = 0, b = 0;
            BrightnessLevels.Apply(ref r, ref g, ref b, 1.0, lift);
            Assert.Equal(new[] { 0.0, 0.0, 0.0 }, new[] { r, g, b });
        }

        [Fact]
        public void TheScaleFollowsTheLiftSoAFadeStillEndsAtBlack()
        {
            double r = .02, g = .01, b = .005;
            BrightnessLevels.Apply(ref r, ref g, ref b, 0.0, BrightnessLevels.Lift(BrightnessLevels.Brightest));
            Assert.Equal(new[] { 0.0, 0.0, 0.0 }, new[] { r, g, b });
            r = .02; g = .01; b = .005;
            BrightnessLevels.Apply(ref r, ref g, ref b, 0.5, 4.0);
            Assert.Equal(LiftedPeak(.02, 4) * .5, r, 15);
        }

        [Fact]
        public void EveryMappingPathAppliesTheSameLiftToItsOwnStandardResult()
        {
            byte[][] zones = { new byte[] { 40, 20, 10 }, new byte[] { 10, 60, 30 }, new byte[] { 5, 5, 90 }, new byte[] { 0, 0, 0 } };
            var map = new ZoneMap(new[] { new Channel(0, -.5, 1, .5), new Channel(1, .5, 1, -.5) }, 1, 1);
            using var mailbox = new FrameMailbox();
            mailbox.Publish(1, 1, zones.SelectMany(z => z).ToArray(), 0, repair: false,
                palettes: zones.Select(z => ColourComparisonTests.Palette((z[0], z[1], z[2], 1))).ToArray());
            foreach (string level in BrightnessLevels.All)
            {
                double scale = BrightnessLevels.Scale(level), lift = BrightnessLevels.Lift(level);
                var averageStandard = map.Apply(zones);
                var average = map.Apply(zones, scale, lift);
                var dominantStandard = new DominantColourMap(map).Apply(mailbox.Latest);
                var dominant = new DominantColourMap(map).Apply(mailbox.Latest, scale, true, lift);
                var clockedStandard = new OutputColourResponse().Apply(averageStandard, true, 0, 1);
                var clocked = new OutputColourResponse().Apply(averageStandard, true, 0, scale, lift);
                foreach (var pair in new[] { (averageStandard, average), (dominantStandard, dominant), (clockedStandard, clocked) })
                    for (int c = 0; c < 2; c++)
                    {
                        double[] linear = pair.Item1[c].Select(ToLinear).ToArray();
                        double peak = linear.Max(), factor = peak > 0 ? LiftedPeak(peak, lift) / peak * scale : scale;
                        for (int k = 0; k < 3; k++)
                            Assert.Equal(ToSrgb(linear[k] * factor), pair.Item2[c][k], 9);
                    }
            }
        }

        [Fact]
        public void ALiftChangesOnlyWhatIsReturnedNeverTheSmoothingState()
        {
            // Two followers and two selectors see the same captures. One is read
            // lifted throughout; reading it unlifted at the end must match the other.
            double[][] Target(double v) { return new[] { new[] { v, v * .6, v * .2 } }; }
            var plain = new OutputColourResponse(); var lifted = new OutputColourResponse();
            double[][] a = null, b = null;
            for (int tick = 0; tick < 40; tick++)
            {
                double now = tick * .04; bool fresh = tick % 3 == 0;
                double[][] target = Target(.05 + .9 * ((tick / 9) % 2));
                a = plain.Apply(target, fresh, now, 1);
                b = lifted.Apply(target, fresh, now, 1, tick < 39 ? 25 : 1);
            }
            Assert.Equal(a[0], b[0]);

            using var mailbox = new FrameMailbox();
            var map = new ZoneMap(OneLight, 1, 1);
            var first = new DominantColourMap(map); var second = new DominantColourMap(map);
            double[] x = null, y = null;
            for (int i = 0; i < 12; i++)
            {
                mailbox.Publish(1, 1, Solid(90), i * .07, palettes: Enumerable.Repeat(
                    ColourComparisonTests.Palette(((byte)(20 + i * 15), 10, (byte)(200 - i * 15), 1)), 4).ToArray());
                x = first.Apply(mailbox.Latest)[0];
                y = second.Apply(mailbox.Latest, 1, true, i < 11 ? 10 : 1)[0];
            }
            Assert.Equal(x, y);
        }

        [Theory]
        [InlineData(ResponseModes.Current)]
        [InlineData(ResponseModes.Direct)]
        [InlineData(ResponseModes.OutputClocked)]
        [InlineData(ResponseModes.Fast)]
        public void ALevelChosenDuringAStreamAppliesToLaterPacketsInEveryResponseMode(string mode)
        {
            using var frames = new FrameMailbox();
            var clock = new VirtualClock();
            var control = new StreamControl(true, responseMode: mode);
            Assert.Equal(BrightnessLevels.Standard, control.Brightness);
            // A steady dark-orange picture; fresh captures keep the idle fade away.
            byte[] picture = Enumerable.Range(0, 4).SelectMany(_ => new byte[] { 90, 45, 10 }).ToArray();
            for (int i = 0; i < 12; i++)
            {
                double at = i * .07;
                clock.At(at, () => frames.Publish(1, 1, picture, at, false, rawRgb: picture));
            }
            clock.At(.3, () => { control.SetBrightness(BrightnessLevels.Bright); frames.Wake(); });
            clock.At(.55, () => { control.SetBrightness(BrightnessLevels.Dim); frames.Wake(); });
            clock.Advance(0);
            var transport = new RecordingDtls(clock);
            transport.AfterSend = () => { if (clock.Now >= .75) control.SetEnabled(false); };
            var cfg = NativeOracle.Config();
            new SenderLoop(clock).Run(transport, frames, OneLight, cfg.Area.Id, cfg.Output, control, CancellationToken.None);

            double[] linear = { ToLinear(90 / 255.0), ToLinear(45 / 255.0), ToLinear(10 / 255.0) };
            double bright = LiftedPeak(linear[0], 4) / linear[0];
            int seen = 0;
            for (int i = 0; i < transport.Sends.Count; i++)
            {
                double at = (double)transport.Sends[i]["at"];
                double factor = at < .3 ? 1 : at < .55 ? bright : .5;
                if (at >= .3) seen |= at < .55 ? 1 : 2;
                int[] sent = Rgb16(transport, i);
                for (int k = 0; k < 3; k++) Assert.InRange(sent[k], Wire(linear[k] * factor) - 1, Wire(linear[k] * factor) + 1);
            }
            Assert.Equal(3, seen); // packets were sent at both later levels
            Assert.Equal(new[] { 90 * 257, 45 * 257, 10 * 257 }, Rgb16(transport, 0));
        }

        [Fact]
        public void AControlWithNoChoiceSendsTheSameBytesAsStandard()
        {
            string[] Run(StreamControl control)
            {
                using var frames = new FrameMailbox();
                var clock = new VirtualClock();
                for (int i = 0; i < 8; i++)
                {
                    double at = i * .07; byte value = (byte)(20 + i * 30);
                    clock.At(at, () => frames.Publish(1, 1, Solid(value), at, false, rawRgb: Solid((byte)(value + 5))));
                }
                clock.Advance(0);
                var transport = new RecordingDtls(clock);
                transport.AfterSend = () => { if (clock.Now >= .6) control.SetEnabled(false); };
                var cfg = NativeOracle.Config();
                new SenderLoop(clock).Run(transport, frames, OneLight, cfg.Area.Id, cfg.Output, control, CancellationToken.None);
                return transport.Sends.Select(s => (string)s["message"]).ToArray();
            }
            foreach (string mode in new[] { ResponseModes.Current, ResponseModes.OutputClocked })
            {
                string[] unchosen = Run(new StreamControl(true, responseMode: mode));
                Assert.True(unchosen.Length > 5);
                Assert.Equal(unchosen, Run(new StreamControl(true, responseMode: mode, brightness: BrightnessLevels.Standard)));
                Assert.NotEqual(unchosen, Run(new StreamControl(true, responseMode: mode, brightness: BrightnessLevels.Brightest)));
            }
        }

        [Fact]
        public void TheBrightestLevelStillFadesToBlackWhenThePictureStops()
        {
            using var frames = new FrameMailbox();
            var clock = new VirtualClock();
            var control = new StreamControl(true, brightness: BrightnessLevels.Brightest);
            frames.Publish(1, 1, Solid(40), 0, false);
            var transport = new RecordingDtls(clock);
            transport.AfterSend = () => { if (clock.Now >= 4.3) control.SetEnabled(false); };
            var cfg = NativeOracle.Config();
            Assert.Equal(3, cfg.Output.IdleAfterSeconds); Assert.Equal(1000, cfg.Output.IdleFadeMs);
            new SenderLoop(clock).Run(transport, frames, OneLight, cfg.Area.Id, cfg.Output, control, CancellationToken.None);

            double lifted = LiftedPeak(ToLinear(40 / 255.0), BrightnessLevels.Lift(BrightnessLevels.Brightest));
            Assert.True(lifted > 10 * ToLinear(40 / 255.0)); // a dark picture, strongly lifted
            bool sawHalf = false;
            for (int i = 0; i < transport.Sends.Count; i++)
            {
                double at = (double)transport.Sends[i]["at"], fade = at <= 3 ? 1 : at >= 4 ? 0 : 1 - (at - 3);
                int expected = Wire(lifted * fade);
                Assert.InRange(Rgb16(transport, i)[0], expected - 1, expected + 1);
                sawHalf |= fade > .4 && fade < .6;
            }
            Assert.True(sawHalf);
            Assert.Equal(new[] { 0, 0, 0 }, Rgb16(transport, transport.Sends.Count - 1));
        }

        [Fact]
        public void SavedSettingsFromBeforeTheLevelsExistedLoadAsStandard()
        {
            JObject json = JObject.Parse(NativeOracle.Config().Serialize());
            Assert.Equal("standard", (string)json["tv"]["brightness"]);
            ((JObject)json["tv"]).Remove("brightness");
            var loaded = SyncConfiguration.Parse(json.ToString());
            Assert.Equal(BrightnessLevels.Standard, loaded.Tv.Brightness);
            // The Python master scale is a separate, older setting and keeps its key.
            Assert.Equal(1.0, (double)json["output"]["brightness"]);
        }

        [Theory]
        [InlineData("blinding")]
        [InlineData("")]
        [InlineData("Bright")]
        [InlineData(null)]
        public void ALevelThisVersionDoesNotKnowLoadsAsStandardInsteadOfInvalidatingThePairing(string value)
        {
            // For example a name saved by a later version, then a downgrade. The
            // pairing must stay loadable: a TV that cannot load it cannot reset it.
            JObject json = JObject.Parse(NativeOracle.Config().Serialize());
            json["tv"]["brightness"] = value;
            var loaded = SyncConfiguration.Parse(json.ToString());
            Assert.Equal(BrightnessLevels.Standard, loaded.Tv.Brightness);
            Assert.Equal("standard", (string)JObject.Parse(loaded.Serialize())["tv"]["brightness"]);
            using var frames = new FrameMailbox();
            Assert.Equal(BrightnessLevels.Standard, new NativeSyncService(loaded, frames, _ => { }).Control.Brightness);

            var record = new PairingRecord();
            JObject saved = JObject.FromObject(record);
            saved["Configuration"]["tv"]["brightness"] = value;
            string stored = saved.ToString();
            Assert.Equal(BrightnessLevels.Standard, new PairingStore(() => stored, s => stored = s).Load().Configuration.Tv.Brightness);

            // A request from the menu is still checked: nothing unknown is ever applied.
            Assert.Throws<ConfigurationException>(() => new StreamControl(true, brightness: value));
            var control = new StreamControl(true);
            Assert.Throws<ConfigurationException>(() => control.SetBrightness(value));
            Assert.Equal(BrightnessLevels.Standard, control.Brightness);
        }
    }
}
