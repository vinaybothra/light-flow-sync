using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;
using LightFlowSync.Core;
using Xunit;

namespace LightFlowSync.Core.Tests
{
    /// <summary>The Advanced settings: defaults, the schedule's edges, each output pass, and bar detection.</summary>
    public class AdvancedTests
    {
        const string LightA = "11111111-1111-4111-8111-111111111111", LightB = "22222222-2222-4222-8222-222222222222";

        // ---- Settings ----

        [Fact]
        public void EveryAdvancedSettingStartsAtTheRecommendedChoiceAndUnknownNamesReadAsDefaults()
        {
            var tv = new TvSettings();
            Assert.Equal("full", tv.PictureShape);
            Assert.Equal("17:00", tv.ActiveFrom);
            Assert.Equal("18:00", tv.NightFrom);
            Assert.Equal("glow", tv.DarkScenes);
            Assert.Equal("on", tv.FlashLimit);
            Assert.Equal("off", tv.WhenTvOff);
            Assert.Equal("fire", tv.WhenStill);
            Assert.Empty(tv.LightLimits);

            var config = NativeOracle.Config();
            JObject json = JObject.Parse(config.Serialize());
            json["tv"]["picture_shape"] = "imax";
            json["tv"]["active_from"] = "16:00";
            json["tv"]["night_from"] = "17:00";
            json["tv"]["dark_scenes"] = "spooky";
            json["tv"]["flash_limit"] = "maybe";
            json["tv"]["light_limits"] = new JObject
            {
                [LightA] = new JObject { ["max"] = 60, ["min"] = 10 },
                [LightB] = new JObject { ["max"] = 50, ["min"] = 0 },     // not a menu choice
                ["not-an-id"] = new JObject { ["max"] = 40, ["min"] = 0 },
            };
            TvSettings loaded = SyncConfiguration.Parse(json.ToString()).Tv;
            Assert.Equal("full", loaded.PictureShape);
            Assert.Equal("17:00", loaded.ActiveFrom);
            Assert.Equal("18:00", loaded.NightFrom);
            Assert.Equal("glow", loaded.DarkScenes);
            Assert.Equal("on", loaded.FlashLimit);
            Assert.Equal(new[] { LightA }, loaded.LightLimits.Keys.ToArray());
            Assert.Equal(60, loaded.LimitOf(LightA.ToUpperInvariant()).Max);
            Assert.True(loaded.LimitOf(LightB).IsNone);
        }

        [Fact]
        public void ValidChoicesSurviveASaveAndReload()
        {
            var config = NativeOracle.Config();
            config.Tv.PictureShape = "four_three";
            config.Tv.ActiveFrom = "sunset";
            config.Tv.NightFrom = "00:00";
            config.Tv.DarkScenes = "glow";
            config.Tv.FlashLimit = "on";
            config.Tv.LightLimits = new Dictionary<string, LightLimitSetting> { [LightA] = new LightLimitSetting { Max = 20, Min = 20 } };
            TvSettings loaded = SyncConfiguration.Parse(config.Serialize()).Tv;
            Assert.Equal(new[] { "four_three", "sunset", "00:00", "glow", "on" },
                new[] { loaded.PictureShape, loaded.ActiveFrom, loaded.NightFrom, loaded.DarkScenes, loaded.FlashLimit });
            Assert.Equal(20, loaded.LimitOf(LightA).Min);
        }

        [Theory]
        [InlineData(100, 0, true)] [InlineData(40, 20, true)] [InlineData(20, 20, true)]
        [InlineData(20, 10 + 10 + 5, false)] [InlineData(90, 0, false)] [InlineData(60, 15, false)]
        public void OnlyTheMenusLimitsAreValid(int max, int min, bool valid) { Assert.Equal(valid, LightLimit.IsValid(max, min)); }

        // ---- Active hours and night comfort ----

        static DateTime At(int hour, int minute = 0) { return new DateTime(2026, 12, 4, hour, minute, 0); }

        [Theory]
        [InlineData("always", 12, 0, true)]
        [InlineData("18:00", 17, 59, false)]
        [InlineData("18:00", 18, 0, true)]
        [InlineData("18:00", 23, 59, true)]
        [InlineData("18:00", 0, 0, true)]
        [InlineData("18:00", 4, 59, true)]
        [InlineData("18:00", 5, 0, false)]
        [InlineData("17:00", 12, 0, false)]
        public void ActiveHoursRunFromTheStartUntilFiveInTheMorning(string from, int hour, int minute, bool open)
        { Assert.Equal(open, Advanced.IsOpen(At(hour, minute), from, null)); }

        [Fact]
        public void SunsetUsesTheBridgesTimeAndAnUnknownSunsetNeverBlocksSync()
        {
            TimeSpan sunset = new TimeSpan(16, 42, 0);
            Assert.False(Advanced.IsOpen(At(16, 41), "sunset", sunset));
            Assert.True(Advanced.IsOpen(At(16, 42), "sunset", sunset));
            Assert.True(Advanced.IsOpen(At(12, 0), "sunset", null));
            Assert.Equal(sunset, Advanced.StartOf("sunset", sunset));
            Assert.Null(Advanced.StartOf("always", sunset));
        }

        [Theory]
        [InlineData("off", 23, false)]
        [InlineData("18:00", 17, false)]
        [InlineData("18:00", 18, true)]
        [InlineData("18:00", 0, true)]
        [InlineData("18:00", 6, false)]
        [InlineData("21:00", 20, false)]
        [InlineData("21:00", 21, true)]
        [InlineData("22:00", 21, false)]
        [InlineData("22:00", 22, true)]
        [InlineData("22:00", 3, true)]
        [InlineData("22:00", 6, false)]
        [InlineData("00:00", 23, false)]
        [InlineData("00:00", 0, true)]
        [InlineData("00:00", 5, true)]
        [InlineData("00:00", 6, false)]
        public void NightComfortRunsFromItsStartUntilSix(string from, int hour, bool on)
        { Assert.Equal(on, Advanced.NightActive(At(hour), from)); }

        [Fact]
        public void OnlyTheListedHoursAreValid()
        {
            Assert.True(Advanced.ActiveHours.IsValid("20:00"));
            Assert.False(Advanced.ActiveHours.IsValid("21:00"));
            Assert.False(Advanced.ActiveHours.IsValid("18:30"));
            Assert.True(Advanced.NightComfort.IsValid("23:00"));
            foreach (string h in new[] { "18:00", "19:00", "20:00", "21:00", "22:00", "00:00" }) Assert.True(Advanced.NightComfort.IsValid(h), h);
            Assert.False(Advanced.NightComfort.IsValid("17:00"));
            Assert.False(Advanced.NightComfort.IsValid("01:00"));
            Assert.False(Advanced.NightComfort.IsValid("1:00"));
            Assert.Equal(-1, Advanced.HourOf("24:00"));
        }

        [Fact]
        public void TheBridgesSunsetIsReadOnlyWhenItsLocationIsSet()
        {
            Assert.Equal(new TimeSpan(16, 5, 31), BridgeClient.ParseSunset(JArray.Parse(
                "[{\"is_configured\":true,\"sun_today\":{\"sunset_time\":\"16:05:31\",\"day_type\":\"normal_day\"}}]")));
            Assert.Null(BridgeClient.ParseSunset(JArray.Parse("[{\"is_configured\":false}]")));
            Assert.Null(BridgeClient.ParseSunset(JArray.Parse("[{\"is_configured\":true,\"sun_today\":{\"sunset_time\":\"late\"}}]")));
            Assert.Null(BridgeClient.ParseSunset(new JArray()));
        }

        // ---- Output passes ----

        static double[][] Grey(int channels, double linear)
        {
            double s = Colour.LinearToSrgb(linear);
            return Enumerable.Range(0, channels).Select(_ => new[] { s, s, s }).ToArray();
        }
        static double Peak(double[] srgb) { return srgb.Max(Colour.SrgbToLinear); }

        [Fact]
        public void WithEveryDefaultThePictureIsPassedThroughUntouched()
        {
            var shaper = new OutputShaper();
            double[][] picture = Grey(3, .5);
            Assert.Same(picture, shaper.Apply(picture, 0, 1, 1, "follow", false, false, null));
            Assert.Same(picture, shaper.Apply(picture, 0, 1, 1, "follow", false, false, new[] { LightLimit.None, LightLimit.None, LightLimit.None }));
        }

        [Fact]
        public void AMaxCapsOneLightAndKeepsItsHue()
        {
            var shaper = new OutputShaper();
            double[][] picture = { new[] { 1.0, Colour.LinearToSrgb(.5), 0 }, new[] { 1.0, 1.0, 1.0 } };
            double[][] shaped = shaper.Apply(picture, 0, 1, 1, "follow", false, false, new[] { new LightLimit(40, 0), LightLimit.None });
            Assert.Equal(.40, Colour.SrgbToLinear(shaped[0][0]), 3);
            Assert.Equal(.20, Colour.SrgbToLinear(shaped[0][1]), 3);   // same ratio as before
            Assert.Equal(0, shaped[0][2], 6);
            Assert.Equal(1, shaped[1][0], 6);                           // the other light is untouched
        }

        [Fact]
        public void AFloorRaisesADimLightAndABlackOneKeepsItsLastColour()
        {
            var shaper = new OutputShaper();
            var limits = new[] { new LightLimit(100, 10), new LightLimit(100, 20) };
            double[][] red = { new[] { Colour.LinearToSrgb(.5), 0, 0 }, new double[3] };
            double[][] first = shaper.Apply(red, 0, 1, 1, "follow", false, false, limits);
            // A light that has shown nothing yet glows warm white at its floor.
            Assert.Equal(.20, Peak(first[1]), 3);
            Assert.True(first[1][0] > first[1][2]);
            double[][] dark = shaper.Apply(new[] { new[] { Colour.LinearToSrgb(.02), 0, 0 }, new double[3] }, .04, 1, 1, "follow", false, false, limits);
            Assert.Equal(.10, Colour.SrgbToLinear(dark[0][0]), 3);
            double[][] black = shaper.Apply(new[] { new double[3], new double[3] }, .08, 1, 1, "follow", false, false, limits);
            Assert.Equal(.10, Colour.SrgbToLinear(black[0][0]), 3);   // still red, at the floor
            Assert.Equal(0, black[0][1], 6);
            // Once the picture has faded out (gain zero), no floor holds the lights on.
            double[][] faded = shaper.Apply(new[] { new double[3], new double[3] }, .12, 0, 1, "follow", false, false, limits);
            Assert.Equal(0, Peak(faded[0]), 6);
        }

        [Fact]
        public void GoDarkTurnsANearlyBlackLightOffWithHysteresis()
        {
            var shaper = new OutputShaper();
            Func<double, double, double> run = (linear, at) => Peak(shaper.Apply(Grey(1, linear), at, 1, 1, "dark", false, false, null)[0]);
            Assert.Equal(.05, run(.05, 0), 3);
            Assert.Equal(0, run(.019, .04));       // below 2 %: off
            Assert.Equal(0, run(.025, .08));       // between 2 and 3 %: stays off
            Assert.Equal(.035, run(.035, .12), 3); // above 3 %: back
            Assert.Equal(.025, run(.025, .16), 3); // and stays on until below 2 %
        }

        [Fact]
        public void GoDarkJudgesThePictureBeforeTheBrightnessLift()
        {
            // At Brightest (lift 25) a source peak of 1 % shows at about 20 %; it still counts as dark.
            double lift = 25, source = .01, shown = source * lift / (1 + (lift - 1) * source);
            Assert.Equal(source, OutputShaper.SourcePeak(shown, 1, lift), 6);
            var shaper = new OutputShaper();
            Assert.Equal(0, Peak(shaper.Apply(Grey(1, shown), 0, 1, lift, "dark", false, false, null)[0]));
        }

        [Fact]
        public void WarmGlowFadesInAfterHalfASecondOfDarkAndLeavesAtOnce()
        {
            var shaper = new OutputShaper();
            double[][] last = null;
            for (int i = 0; i <= 25; i++) last = shaper.Apply(Grey(2, .01), i * .04, 1, 1, "glow", false, false, null);
            // 0.5 s of dark, then a 400 ms fade: at 1.0 s it is fully the glow.
            Assert.Equal(OutputShaper.GlowLevel, Peak(last[0]), 3);
            Assert.True(last[0][0] > last[0][1] && last[0][1] > last[0][2], "2700 K: red over green over blue");
            double[][] early = new OutputShaper().Apply(Grey(2, .01), 0, 1, 1, "glow", false, false, null);
            Assert.Equal(.01, Peak(early[0]), 3);
            double[][] bright = shaper.Apply(Grey(2, .6), 1.04, 1, 1, "glow", false, false, null);
            Assert.Equal(.6, Peak(bright[0]), 3);
        }

        [Fact]
        public void ABlackScreenHoldsTheLastColoursThenFadesThemOut()
        {
            var shaper = new OutputShaper();
            Func<double, double, double> run = (linear, at) => Peak(shaper.Apply(Grey(2, linear), at, 1, 1, "dark", false, false, null)[0]);
            Assert.Equal(.5, run(.5, 0), 3);
            Assert.Equal(.5, run(0, .04), 3);                  // black: the last colours stay
            Assert.Equal(.5, run(0, .04 + .74), 3);            // for 0.75 s
            Assert.Equal(.25, run(0, .04 + .75 + 1.0), 2);     // then fade over 2 s, in linear light
            Assert.Equal(0, run(0, .04 + .75 + 2.0 + .04));    // and are off
            Assert.Equal(0, run(0, 4));
        }

        [Fact]
        public void ABlackScreenInGlowFadesFromTheLastColoursIntoTheGlowWithoutADip()
        {
            var shaper = new OutputShaper();
            shaper.Apply(Grey(2, .5), 0, 1, 1, "glow", false, false, null);
            double low = 1, last = 0;
            for (int i = 1; i <= 100; i++)
            {
                last = Peak(shaper.Apply(Grey(2, 0), i * .04, 1, 1, "glow", false, false, null)[0]);
                low = Math.Min(low, last);
            }
            Assert.True(low >= OutputShaper.GlowLevel - .002, "never darker than the glow on the way: " + low);
            Assert.Equal(OutputShaper.GlowLevel, last, 3);
        }

        [Fact]
        public void AShortBlackBetweenScenesKeepsTheColoursAndThePictureReturnsAtOnce()
        {
            var shaper = new OutputShaper();
            shaper.Apply(Grey(1, .4), 0, 1, 1, "glow", false, false, null);
            for (int i = 1; i <= 8; i++) Assert.Equal(.4, Peak(shaper.Apply(Grey(1, 0), i * .04, 1, 1, "glow", false, false, null)[0]), 3);
            Assert.Equal(.7, Peak(shaper.Apply(Grey(1, .7), .40, 1, 1, "glow", false, false, null)[0]), 3);
        }

        [Fact]
        public void FollowAndAFadedOutPictureAreNeverHeld()
        {
            var follow = new OutputShaper();
            follow.Apply(Grey(1, .5), 0, 1, 1, "follow", true, false, null);
            Assert.Equal(0, Peak(follow.Apply(Grey(1, 0), .04, 1, 1, "follow", true, false, null)[0]));
            // No picture for a while: the sender's gain has reached zero, and the lights go dark.
            var faded = new OutputShaper();
            faded.Apply(Grey(1, .5), 0, 1, 1, "dark", false, false, null);
            Assert.Equal(0, Peak(faded.Apply(Grey(1, 0), .04, 0, 1, "dark", false, false, null)[0]));
        }

        [Fact]
        public void AClockedResponseIsJudgedBlackOnThePictureItselfNotOnTheFollower()
        {
            var shaper = new OutputShaper();
            shaper.Apply(Grey(1, .3), 0, 1, 1, "dark", false, false, null, source: Grey(1, .3));
            // The follower is still on its way down when the picture is already black.
            Assert.Equal(.3, Peak(shaper.Apply(Grey(1, .2), .04, 1, 1, "dark", false, false, null, source: Grey(1, 0))[0]), 3);
        }

        [Fact]
        public void TheFlashLimiterSpreadsASuddenScreenWideRiseButNotFallsOrOrdinaryChanges()
        {
            var shaper = new OutputShaper();
            double Mean(double[][] c) => c.Average(x => Peak(x));
            for (int i = 0; i < 10; i++) shaper.Apply(Grey(4, .05), i * .04, 1, 1, "follow", true, false, null);
            double[][] flash = shaper.Apply(Grey(4, 1), .40, 1, 1, "follow", true, false, null);
            Assert.True(Mean(flash) < .2, "the first frame of a flash is held back");
            double at = .40, shown = 0;
            while (at < .40 + .5) { at += .04; shown = Mean(shaper.Apply(Grey(4, 1), at, 1, 1, "follow", true, false, null)); if (shown >= .99) break; }
            Assert.InRange(at - .40, .30, .48);   // reaches the picture in about 400 ms
            // A fall is never slowed.
            Assert.Equal(.05, Mean(shaper.Apply(Grey(4, .05), at + .04, 1, 1, "follow", true, false, null)), 3);
            // A gentle rise (0.3 in 120 ms) is not a flash.
            var calm = new OutputShaper();
            calm.Apply(Grey(4, .1), 0, 1, 1, "follow", true, false, null);
            Assert.Equal(.4, Mean(calm.Apply(Grey(4, .4), .04, 1, 1, "follow", true, false, null)), 3);
        }

        [Fact]
        public void NightComfortDimsByFortyPercentAndTurnsTheFlashLimiterOn()
        {
            var shaper = new OutputShaper();
            Assert.Equal(.3, Peak(shaper.Apply(Grey(1, .5), 0, 1, 1, "follow", false, true, null)[0]), 3);
            for (int i = 1; i < 5; i++) shaper.Apply(Grey(1, .02), i * .04, 1, 1, "follow", false, true, null);
            Assert.True(Peak(shaper.Apply(Grey(1, 1), .24, 1, 1, "follow", false, true, null)[0]) < .3);
        }

        static double[] Linear(double[] srgb) { return srgb.Select(Colour.SrgbToLinear).ToArray(); }
        static double[][] Lin(params double[][] linear) { return linear.Select(x => x.Select(Colour.LinearToSrgb).ToArray()).ToArray(); }

        [Fact]
        public void NightComfortTurnsWhiteIntoWarmWhiteAtTheSameBrightnessPeak()
        {
            double[] white = Linear(new OutputShaper().Apply(Lin(new[] { .5, .5, .5 }), 0, 1, 1, "follow", false, true, null)[0]);
            // 2700 K at the dimmed peak (0.5 × 0.6).
            Assert.Equal(.3, white[0], 3);
            Assert.Equal(.3 * .397, white[1], 3);
            Assert.Equal(.3 * .0953, white[2], 3);
        }

        [Fact]
        public void NightComfortLeavesStrongColoursAndBlackAlone()
        {
            double[][] shaped = new OutputShaper().Apply(Lin(new[] { 1, .004, .002 }, new[] { .003, .01, .8 }, new[] { 0.0, 0, 0 }),
                0, 1, 1, "follow", false, true, null).Select(Linear).ToArray();
            // Dimmed by night comfort, and otherwise within 0.002 of the colour they were.
            double[][] dimmed = { new[] { .6, .0024, .0012 }, new[] { .0018, .006, .48 } };
            for (int i = 0; i < 2; i++)
                for (int k = 0; k < 3; k++) Assert.InRange(shaped[i][k], dimmed[i][k] - .002, dimmed[i][k] + .002);
            Assert.Equal(new[] { 0.0, 0, 0 }, shaped[2]);
        }

        [Fact]
        public void NightComfortWarmsAPaleColourByHowWhiteItIs()
        {
            // Pale peach, like a misty film scene: smallest over largest is 0.7.
            double[] peach = Linear(new OutputShaper().Apply(Lin(new[] { 1, .8, .7 }), 0, 1, 1, "follow", false, true, null)[0]);
            Assert.Equal(.6, peach[0], 3);
            Assert.Equal(.6 * (.8 + (.397 - .8) * .7), peach[1], 3);
            Assert.Equal(.6 * (.7 + (.0953 - .7) * .7), peach[2], 3);
        }

        [Fact]
        public void NightComfortFadesInAndOutOverAMinuteWhileStreaming()
        {
            var shaper = new OutputShaper();
            double[][] white = Lin(new[] { .5, .5, .5 });
            Assert.Equal(.5, Linear(shaper.Apply(white, 0, 1, 1, "follow", false, false, null)[0])[2], 3);
            // It comes on mid-film: halfway after 30 s, all the way after 60 s
            // (the first picture after the picture passed untouched only starts the clock).
            double[] half = null;
            for (int t = 1; t <= 31; t++) half = Linear(shaper.Apply(white, t, 1, 1, "follow", false, true, null)[0]);
            Assert.Equal(.5 * .8, half[0], 3);
            Assert.Equal(.4 * (1 + (.0953 - 1) * .5), half[2], 3);
            double[] full = null;
            for (int t = 32; t <= 61; t++) full = Linear(shaper.Apply(white, t, 1, 1, "follow", false, true, null)[0]);
            Assert.Equal(.3 * .0953, full[2], 3);
            // It goes off the same way, and then the picture passes untouched.
            double[] going = null;
            for (int t = 62; t <= 91; t++) going = Linear(shaper.Apply(white, t, 1, 1, "follow", false, false, null)[0]);
            Assert.InRange(going[0], .38, .42);
            double[][] after = null;
            for (int t = 92; t <= 125; t++) after = shaper.Apply(white, t, 1, 1, "follow", false, false, null);
            Assert.Same(white, after);
        }

        [Fact]
        public void ThePassesRunInOrderSoTheFloorWinsOverNightComfortAndGoDark()
        {
            var shaper = new OutputShaper();
            double[][] shaped = shaper.Apply(Grey(1, .01), 0, 1, 1, "dark", false, true, new[] { new LightLimit(100, 5) });
            Assert.Equal(.05, Peak(shaped[0]), 3);
        }

        // ---- The sender ----

        [Fact]
        public void TheSenderCapsOneLightAndPreviewsALimitOnlyOnTheHeldScene()
        {
            var clock = new VirtualClock();
            using (var mailbox = new FrameMailbox())
            {
                mailbox.Publish(1, 1, Enumerable.Repeat((byte)255, 12).ToArray(), 0);
                var control = new StreamControl(true, responseMode: ResponseModes.Current);
                control.SetLightLimits(new Dictionary<string, LightLimit> { [LightA] = new LightLimit(40, 0) });
                var transport = new RecordingDtls(clock);
                transport.AfterSend = () =>
                {
                    // The menu opens (the lights hold), then its picker previews a limit for B.
                    if (transport.Sends.Count == 2) control.Hold(clock.Now, 10);
                    if (transport.Sends.Count == 3) control.PreviewLightLimit(LightB, new LightLimit(20, 0));
                    if (transport.Sends.Count == 5) control.SetEnabled(false);
                };
                var cfg = NativeOracle.Config();
                var channels = new[] { new Channel(0, -1, 1, 0, light: LightA), new Channel(1, 1, 1, 0, light: LightB) };
                new SenderLoop(clock).Run(transport, mailbox, channels, cfg.Area.Id, cfg.Output, control, CancellationToken.None);
                double[] live = Peaks((string)transport.Sends[1]["message"]);
                Assert.Equal(.40, live[0], 2);
                Assert.Equal(1, live[1], 2);
                double[] held = Peaks((string)transport.Sends[4]["message"]);
                Assert.Equal(.40, held[0], 2);
                Assert.Equal(.20, held[1], 2);        // held for the menu: the picker's preview shows
            }
        }

        [Fact]
        public void PicturesTakenWhileTheMenuHoldsTheLightsAreNotCountedAsDropped()
        {
            var clock = new VirtualClock();
            using (var mailbox = new FrameMailbox())
            {
                byte[] grey = Enumerable.Repeat((byte)128, 12).ToArray();
                mailbox.Publish(1, 1, grey, clock.Now);
                var control = new StreamControl(true, responseMode: ResponseModes.Current);
                var meter = new LatencyMeter();
                var transport = new RecordingDtls(clock);
                transport.AfterSend = () =>
                {
                    int n = transport.Sends.Count;
                    if (n == 2)
                    {
                        // The menu holds the lights while 40 pictures arrive.
                        control.Hold(clock.Now, .5);
                        for (int i = 0; i < 40; i++) mailbox.Publish(1, 1, grey, clock.Now);
                    }
                    // Back to live: two pictures arrive between packets, so one is dropped.
                    if (n == 30) { mailbox.Publish(1, 1, grey, clock.Now); mailbox.Publish(1, 1, grey, clock.Now); }
                    if (n == 32) control.SetEnabled(false);
                };
                var cfg = NativeOracle.Config();
                var channels = new[] { new Channel(0, -1, 1, 0, light: LightA) };
                new SenderLoop(clock).Run(transport, mailbox, channels, cfg.Area.Id, cfg.Output, control, CancellationToken.None, latency: meter);
                var json = Newtonsoft.Json.Linq.JObject.Parse(meter.Json(clock.Now));
                Assert.Equal(1, (int)json["skipped_total"]);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheFlashLimiterSlowsAFlashThroughTheFastResponse(bool limit)
        {
            // As on the TV: the Fast response smooths the picture before the limiter sees it.
            var clock = new VirtualClock();
            using (var mailbox = new FrameMailbox())
            {
                byte[] dim = Enumerable.Repeat((byte)111, 12).ToArray(), white = Enumerable.Repeat((byte)238, 12).ToArray();
                mailbox.Publish(1, 1, dim, clock.Now);
                var control = new StreamControl(true, responseMode: ResponseModes.Fast);
                control.SetFlashLimit(limit);
                var transport = new RecordingDtls(clock);
                double flashAt = double.NaN;
                transport.AfterSend = () =>
                {
                    int n = transport.Sends.Count;
                    if (n == 25) { mailbox.Publish(1, 1, white, clock.Now); flashAt = clock.Now; }
                    if (n == 60) control.SetEnabled(false);
                };
                var cfg = NativeOracle.Config();
                var channels = new[] { new Channel(0, -1, 1, 0, light: LightA) };
                new SenderLoop(clock).Run(transport, mailbox, channels, cfg.Area.Id, cfg.Output, control, CancellationToken.None);
                double full = Peaks((string)transport.Sends[59]["message"])[0];
                // Packets after the flash until the light is within 5 % of the white it settles at.
                int packets = Enumerable.Range(25, 34).First(i => Peaks((string)transport.Sends[i]["message"])[0] >= full * .95) - 25;
                if (limit) Assert.InRange(packets, 8, 12);   // spread over about 400 ms
                else Assert.InRange(packets, 1, 4);
            }
        }

        static double[] Peaks(string hex)
        {
            byte[] message = Convert.FromHexString(hex);
            var peaks = new List<double>();
            for (int at = HueStreamEncoder.HeaderSize; at + HueStreamEncoder.ChannelRecordSize <= message.Length; at += HueStreamEncoder.ChannelRecordSize)
            {
                double peak = 0;
                for (int k = 0; k < 3; k++) peak = Math.Max(peak, Colour.SrgbToLinear(((message[at + 1 + 2 * k] << 8) | message[at + 2 + 2 * k]) / 65535.0));
                peaks.Add(peak);
            }
            return peaks.ToArray();
        }

        // ---- Bars ----

        [Fact]
        public void BarsCountOnlyAfterThreeSecondsAndClearAfterOne()
        {
            var bars = new BarDetector();
            Assert.False(bars.Feed(true, 2, 120, 0));
            Assert.False(bars.Feed(true, 2, 120, 2));
            Assert.True(bars.Feed(true, 2, 120, 3));
            Assert.Equal("four_three", bars.Detected);
            Assert.False(bars.Feed(true, 90, 120, 10));
            Assert.True(bars.Feed(true, 90, 120, 11));
            Assert.Equal("full", bars.Detected);
        }

        [Fact]
        public void ADarkSceneIsNeverTakenForBarsAndDoesNotClearThem()
        {
            var bars = new BarDetector();
            for (int t = 0; t < 10; t++) Assert.False(bars.Feed(false, 1, 3, t));   // black at both probes
            Assert.Equal("full", bars.Detected);
            bars.Feed(false, 1, 100, 10); bars.Feed(false, 1, 100, 14);
            Assert.Equal("cinema", bars.Detected);
            for (int t = 15; t < 25; t++) bars.Feed(false, 1, 2, t);                // a dark scene inside the bars
            Assert.Equal("cinema", bars.Detected);
            // Lit only now and then at the outer probe: the timer restarts each time it goes back.
            bars.Feed(false, 50, 100, 30); bars.Feed(false, 1, 100, 30.5); bars.Feed(false, 50, 100, 31);
            Assert.Equal("cinema", bars.Detected);
        }

        [Fact]
        public void SidesAndTopAndBottomAreJudgedApart()
        {
            var bars = new BarDetector();
            bars.Feed(true, 1, 100, 0); bars.Feed(true, 1, 100, 4);
            bars.Feed(false, 1, 100, 0); bars.Feed(false, 1, 100, 4);
            Assert.Equal("boxed", bars.Detected);
            bars.Feed(false, 80, 100, 5); bars.Feed(false, 80, 100, 6);
            Assert.Equal("four_three", bars.Detected);
        }
    }
}
