using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using LightFlowSync.Panel;
using LightFlowSync.Service;
using Tizen.Applications;
using Xunit;

namespace LightFlowSync.Core.Tests
{
    /// <summary>
    /// The colour sampler's crash guard, driven through the shipped loader with
    /// stand-in native functions. A guarded call that ends the service must not
    /// lock the sampler out for good, and a service that ends between calls must
    /// not look like one that crashed inside one.
    /// </summary>
    [Collection(SamplerState.Name)]
    public class ColourSamplerGuardTests
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;
        internal const string Marker = "huesync.sampler.guard";
        internal static readonly string[] Keys = { Marker, "huesync.sampler.crash", "huesync.sampler.crashes", "huesync.sampler.skipped_starts" };

        internal static void Clear() { foreach (string key in Keys) Preference.Remove(key); }

        static string Marked() { return Preference.Contains(Marker) ? Preference.Get<string>(Marker) : null; }

        /// <summary>libvideoenhance as a 2022 TV reports it, with managed stand-ins for its calls.</summary>
        sealed class FakeLibrary
        {
            public readonly List<string> MarkedDuringCalls = new List<string>();
            public bool ThrowOnSet;
            readonly List<Delegate> _alive = new List<Delegate>();
            readonly Dictionary<string, IntPtr> _symbols = new Dictionary<string, IntPtr>();

            public FakeLibrary()
            {
                Type type = typeof(ColourSampler);
                Add("cs_ve_get_rgb_measure_condition", type.GetNestedType("ConditionFunc", Any), nameof(Condition));
                Add("cs_ve_set_rgb_measure_position", type.GetNestedType("PositionFunc", Any), nameof(Position));
                Add("cs_ve_get_rgb_measure_pixel", type.GetNestedType("PixelFunc", Any), nameof(Pixel));
            }

            void Add(string name, Type delegateType, string method)
            {
                Delegate call = Delegate.CreateDelegate(delegateType, this, method);
                _alive.Add(call);
                _symbols[name] = Marshal.GetFunctionPointerForDelegate(call);
            }

            public ColourSampler.NativeLoader Loader()
            {
                return new ColourSampler.NativeLoader
                {
                    List = () => new[] { "/usr/lib/libvideoenhance.so" },
                    Open = path => (IntPtr)1,
                    Symbol = (lib, name) => _symbols.TryGetValue(name, out IntPtr fn) ? fn : IntPtr.Zero,
                };
            }

            int Condition(IntPtr info)
            {
                MarkedDuringCalls.Add(Marked());
                int[] values = { 2, 16, 16, 20, 3840, 2160 };
                for (int i = 0; i < values.Length; i++) Marshal.WriteInt32(info, i * 4, values[i]);
                return 0;
            }

            int Position(int slot, int x, int y)
            {
                MarkedDuringCalls.Add(Marked());
                if (ThrowOnSet) throw new InvalidOperationException("stand-in call failed");
                return 0;
            }

            int Pixel(int slot, IntPtr rgb)
            {
                MarkedDuringCalls.Add(Marked());
                for (int channel = 0; channel < 4; channel++) Marshal.WriteInt32(rgb, channel * 4, 512);
                return 0;
            }
        }

        [Fact]
        public void ASamplerThatLoadedButNeverSampledIsUsedAgainAfterARestart()
        {
            var library = new FakeLibrary();
            Clear();
            try
            {
                Assert.NotNull(ColourSampler.Load(out _, library.Loader()));
                // The service ends here, with sync off, before any reading. The next start:
                Assert.NotNull(ColourSampler.Load(out string status, library.Loader()));
                Assert.DoesNotContain("ended the service", status);
                Assert.Equal("done", Marked());
            }
            finally { Clear(); }
        }

        [Fact]
        public void EachGuardedCallIsMarkedWhileItRunsAndClearedWhenItReturns()
        {
            var library = new FakeLibrary();
            Clear();
            try
            {
                ColourSampler sampler = ColourSampler.Load(out _, library.Loader());
                Assert.Equal("done", Marked());
                Assert.Equal(0, sampler.Set(0, 10, 10));
                Assert.Equal("done", Marked());
                Assert.Equal(0, sampler.Get(0, out _, out _, out _));
                Assert.Equal("done", Marked());
                string version = "@" + PanelProtocol.Version;
                Assert.Equal(new[] { "cs_ve_get_rgb_measure_condition" + version, "cs_ve_set_rgb_measure_position" + version,
                    "cs_ve_get_rgb_measure_pixel" + version }, library.MarkedDuringCalls);

                // A whole pass has returned: later calls are no longer marked.
                sampler.Proven();
                sampler.Set(1, 20, 20);
                Assert.Equal("done", library.MarkedDuringCalls[library.MarkedDuringCalls.Count - 1]);
            }
            finally { Clear(); }
        }

        [Fact]
        public void ACallThatThrowsDoesNotLookLikeACrash()
        {
            var library = new FakeLibrary { ThrowOnSet = true };
            Clear();
            try
            {
                ColourSampler sampler = ColourSampler.Load(out _, library.Loader());
                Assert.Throws<InvalidOperationException>(() => sampler.Set(0, 0, 0));
                Assert.Equal("done", Marked());
                Assert.NotNull(ColourSampler.Load(out _, library.Loader()));
            }
            finally { Clear(); }
        }

        [Fact]
        public void ACallThatEndedTheServiceIsLeftAloneForAFewStartsThenTriedAgain()
        {
            var library = new FakeLibrary();
            Clear();
            try
            {
                Preference.Set(Marker, "cs_ve_get_rgb_measure_pixel@" + PanelProtocol.Version);
                for (int start = 0; start < ColourSampler.SkipStartsPerCrash; start++)
                {
                    Assert.Null(ColourSampler.Load(out string status, library.Loader()));
                    Assert.Contains("ended the service at \"cs_ve_get_rgb_measure_pixel\"", status);
                    Assert.Contains("trying again after " + (ColourSampler.SkipStartsPerCrash - start) + " more", status);
                }
                Assert.Empty(library.MarkedDuringCalls);
                Assert.NotNull(ColourSampler.Load(out _, library.Loader()));
            }
            finally { Clear(); }
        }

        [Fact]
        public void EachFurtherCrashWaitsLongerUpToALimit()
        {
            var library = new FakeLibrary();
            Clear();
            try
            {
                int Skipped()
                {
                    int starts = 0;
                    while (starts < 100 && ColourSampler.Load(out _, library.Loader()) == null) starts++;
                    return starts;
                }
                var waits = new List<int>();
                for (int crash = 0; crash < 6; crash++)
                {
                    Preference.Set(Marker, "cs_ve_get_rgb_measure_pixel@" + PanelProtocol.Version);
                    waits.Add(Skipped());
                }
                int step = ColourSampler.SkipStartsPerCrash, most = ColourSampler.MostSkippedStarts;
                Assert.Equal(new[] { step, 2 * step, 3 * step, Math.Min(4 * step, most), Math.Min(5 * step, most), most }, waits);
            }
            finally { Clear(); }
        }

        [Fact]
        public void AWholePassForgetsEarlierCrashes()
        {
            var library = new FakeLibrary();
            Clear();
            try
            {
                Preference.Set(Marker, "cs_ve_get_rgb_measure_pixel@" + PanelProtocol.Version);
                ColourSampler sampler = null;
                for (int start = 0; sampler == null && start < 100; start++) sampler = ColourSampler.Load(out _, library.Loader());
                sampler.Proven();
                // The next crash waits as long as a first one.
                Preference.Set(Marker, "cs_ve_get_rgb_measure_pixel@" + PanelProtocol.Version);
                int starts = 0;
                while (starts < 100 && ColourSampler.Load(out _, library.Loader()) == null) starts++;
                Assert.Equal(ColourSampler.SkipStartsPerCrash, starts);
            }
            finally { Clear(); }
        }

        [Theory]
        [InlineData("cs_ve_get_rgb_measure_pixel@0.0.1")]   // the crash was in another version
        [InlineData("cs_ve_get_rgb_measure_pixel")]         // a marker from before versions were recorded
        public void AfterAnUpdateTheSamplerIsTriedAtOnce(string marker)
        {
            var library = new FakeLibrary();
            Clear();
            try
            {
                Preference.Set(Marker, marker);
                Assert.NotNull(ColourSampler.Load(out _, library.Loader()));
            }
            finally { Clear(); }
        }
    }
}
