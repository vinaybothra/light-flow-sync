using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using LightFlowSync.Panel;
using Tizen.Applications;

namespace LightFlowSync.Service
{
    /// <summary>
    /// The TV's own colour sampler in libvideoenhance: a few small blocks of
    /// the displayed picture, read as mean RGB. Used only while the full-frame
    /// capture call reports copy protection; see Sampler.Protected.cs.
    ///
    /// The interface and layouts follow the MIT-licensed tizen-os-ambilight
    /// service this project is adapted from. Measured on a 2022 Frame LS03B
    /// (Tizen 6.5): libvideoenhance.so exports the cs_ve_ names, reports 2
    /// slots of 16x16 pixels in a 3840x2160 space with a 20 ms settle time,
    /// and returns colours while secvideo_api_capture_screen returns -4.
    ///
    /// Out parameters go into a padded native buffer, not marshalled structs,
    /// so a larger firmware struct cannot overwrite managed memory.
    ///
    /// Until one whole pass has returned, a stored marker names each native
    /// call while it runs, with the app version, and is cleared as soon as the
    /// call returns. A marker still set at the next start means that call ended
    /// the service. The sampler is then left alone for a few starts (more after
    /// each further crash, up to a limit) and tried again, or at once after an
    /// update. A service that ends between calls, for example with sync off
    /// after the sampler loaded, leaves no marker and is not counted.
    ///
    /// Each reading carries a fourth value after R, G and B, which other
    /// projects on this interface name lowInputLagOnOff. Nonzero is taken to
    /// mean the TV's Game Mode (low input lag) picture path; that reading is
    /// not yet confirmed on a TV. Firmware that leaves the value out leaves
    /// the padded buffer's zero there.
    /// </summary>
    internal sealed class ColourSampler
    {
        [DllImport("libdl.so.2")] static extern IntPtr dlopen(string filename, int flags);
        [DllImport("libdl.so.2")] static extern IntPtr dlsym(IntPtr handle, string symbol);
        const int RTLD_NOW = 2;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int ConditionFunc(IntPtr info);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int PositionFunc(int slot, int x, int y);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int PixelFunc(int slot, IntPtr rgb);

        /// <summary>The native call in progress as "call@version", or "done".</summary>
        const string MarkerKey = "huesync.sampler.guard", Done = "done";
        /// <summary>The call that last ended the service, as "call@version".</summary>
        const string CrashKey = "huesync.sampler.crash";
        /// <summary>How many times in a row a call ended the service, and the starts left alone since.</summary>
        const string CrashesKey = "huesync.sampler.crashes", SkippedKey = "huesync.sampler.skipped_starts";
        /// <summary>Starts that leave the sampler alone per crash in a row, and at most.</summary>
        internal const int SkipStartsPerCrash = 3, MostSkippedStarts = 12;
        const string ConditionName = "_get_rgb_measure_condition", PositionName = "_set_rgb_measure_position",
            PixelName = "_get_rgb_measure_pixel";
        static readonly string[] Prefixes = { "ppi_ve", "ve", "cs_ve" };
        static readonly string[] FixedNames =
        {
            "/usr/lib/libvideoenhance.so.0.1", "/usr/lib/libvideoenhance.so.0",
            "/usr/lib/libvideoenhance.so", "libvideoenhance.so",
        };
        // Larger than any published layout of either out parameter.
        const int Pad = 256;
        /// <summary>
        /// The least wait between pointing a slot and reading it while the TV
        /// reports low input lag. A 2023 S90C showing a PS5 (which turns Game
        /// Mode on) returned stale blocks at the 20 ms it reports and steady ones
        /// at 35 ms (exzos28/tizen-os-ambilight pull request 33). On a
        /// sampler-only TV with a PS5, Light Flow Sync's lights flickered only with
        /// Game Mode on.
        /// </summary>
        internal const int LowInputLagSettleMs = 35;

        private readonly PositionFunc _position;
        private readonly PixelFunc _pixel;
        private readonly string _prefix;
        // One instance per process; the buffer lives as long as the service.
        private readonly IntPtr _buffer = Marshal.AllocHGlobal(Pad);
        private bool _proven;
        private readonly string _version;

        internal int Slots { get; }
        internal int BlockWidth { get; }
        internal int BlockHeight { get; }
        internal int FullWidth { get; }
        internal int FullHeight { get; }
        internal int DelayMs { get; }
        internal string Description { get; }
        /// <summary>The fourth value of the last successful reading; 0 until one.</summary>
        internal int LowInputLag { get; private set; }
        /// <summary>How long to wait between pointing a slot and reading it.</summary>
        internal int SettleMs { get { return LowInputLag != 0 ? Math.Max(DelayMs, LowInputLagSettleMs) : DelayMs; } }

        private ColourSampler(string prefix, PositionFunc position, PixelFunc pixel, int slots, int blockWidth,
            int blockHeight, int delay, int fullWidth, int fullHeight, string description, string version = null)
        {
            _prefix = prefix; _position = position; _pixel = pixel; _version = version ?? PanelProtocol.Version;
            Slots = slots; BlockWidth = Math.Max(1, blockWidth); BlockHeight = Math.Max(1, blockHeight);
            FullWidth = fullWidth; FullHeight = fullHeight;
            DelayMs = Math.Max(10, Math.Min(delay, 100));
            Description = description;
        }

        /// <summary>
        /// The dynamic loader: dlopen and dlsym on the TV, a stand-in in tests,
        /// which hand over managed callbacks as function pointers.
        /// </summary>
        internal sealed class NativeLoader
        {
            internal Func<IEnumerable<string>> List = ListLibraries;
            internal Func<string, IntPtr> Open = path => dlopen(path, RTLD_NOW);
            internal Func<IntPtr, string, IntPtr> Symbol = (lib, name) => dlsym(lib, name);
        }

        /// <summary>Null when this TV has no usable sampler; status says why.</summary>
        internal static ColourSampler Load(out string status, NativeLoader loader = null)
        {
            string version = PanelProtocol.Version;
            try
            {
                if (!MayTry(version, out status)) return null;
                return LoadGuarded(out status, loader ?? new NativeLoader(), version);
            }
            catch (Exception ex)
            {
                // The service survived, so the marker must not read as a crash.
                Mark(Done);
                status = "stopped while loading (" + ex.GetType().Name + ")";
                return null;
            }
        }

        /// <summary>
        /// Whether this start may try the sampler, from what earlier starts left
        /// behind. A marker still naming a call is counted as a crash first.
        /// </summary>
        private static bool MayTry(string version, out string status)
        {
            string marker, crash;
            int crashes, skipped;
            try
            {
                marker = Preference.Contains(MarkerKey) ? Preference.Get<string>(MarkerKey) : null;
                crash = Preference.Contains(CrashKey) ? Preference.Get<string>(CrashKey) : null;
                crashes = Preference.Contains(CrashesKey) ? Preference.Get<int>(CrashesKey) : 0;
                skipped = Preference.Contains(SkippedKey) ? Preference.Get<int>(SkippedKey) : 0;
            }
            catch (Exception) { status = "its crash marker could not be read"; return false; }

            if (marker != null && marker != Done)
            {
                // A guarded call was running when the service ended.
                crash = marker;
                crashes = Math.Max(0, crashes) + 1;
                skipped = 0;
                if (!Mark(Done) || !Store(crash, crashes, skipped)) { status = "its crash marker could not be written"; return false; }
            }
            status = "";
            if (crashes <= 0 || crash == null) return true;

            string call = crash, crashedIn = null;
            int at = crash.LastIndexOf('@');
            if (at >= 0) { call = crash.Substring(0, at); crashedIn = crash.Substring(at + 1); }
            // Another version, or a marker from before versions were stored: an
            // update may have changed either side, so try again now.
            if (crashedIn != version) { Store(null, 0, 0); return true; }

            int wait = Math.Min(SkipStartsPerCrash * crashes, MostSkippedStarts);
            if (skipped >= wait)
            {
                // Keep the count, so another crash waits longer.
                Store(crash, crashes, 0);
                return true;
            }
            Store(crash, crashes, skipped + 1);
            status = "an earlier attempt ended the service at \"" + call + "\" (" + crashes + (crashes == 1 ? " time" : " times")
                + " in a row); trying again after " + (wait - skipped) + " more " + (wait - skipped == 1 ? "start" : "starts")
                + " or an update";
            return false;
        }

        private static bool Store(string crash, int crashes, int skipped)
        {
            try
            {
                if (crash == null) Preference.Remove(CrashKey); else Preference.Set(CrashKey, crash);
                Preference.Set(CrashesKey, crashes);
                Preference.Set(SkippedKey, skipped);
                return true;
            }
            catch (Exception) { return false; }
        }

        private static ColourSampler LoadGuarded(out string status, NativeLoader loader, string version)
        {
            var candidates = new List<string>(loader.List());

            IntPtr lib = IntPtr.Zero;
            string used = null;
            foreach (string path in candidates)
            {
                if (!Mark("dlopen " + Path.GetFileName(path) + "@" + version)) { status = "its crash marker could not be written"; return null; }
                lib = loader.Open(path);
                Mark(Done);
                if (lib != IntPtr.Zero) { used = path; break; }
            }
            if (lib == IntPtr.Zero)
            {
                status = "libvideoenhance did not load (" + candidates.Count + " names tried)";
                return null;
            }

            string prefix = null;
            IntPtr condition = IntPtr.Zero, position = IntPtr.Zero, pixel = IntPtr.Zero;
            var exported = new StringBuilder();
            foreach (string candidate in Prefixes)
            {
                IntPtr c = loader.Symbol(lib, candidate + ConditionName), s = loader.Symbol(lib, candidate + PositionName),
                    g = loader.Symbol(lib, candidate + PixelName);
                exported.Append(' ').Append(candidate).Append('=').Append(c != IntPtr.Zero ? '1' : '0')
                    .Append(s != IntPtr.Zero ? '1' : '0').Append(g != IntPtr.Zero ? '1' : '0');
                if (prefix == null && c != IntPtr.Zero && s != IntPtr.Zero && g != IntPtr.Zero)
                { prefix = candidate; condition = c; position = s; pixel = g; }
            }
            if (prefix == null)
            {
                status = Path.GetFileName(used) + " does not export the sampler (cond/set/get" + exported + ")";
                return null;
            }

            IntPtr buffer = Marshal.AllocHGlobal(Pad);
            try
            {
                Zero(buffer);
                var read = (ConditionFunc)Marshal.GetDelegateForFunctionPointer(condition, typeof(ConditionFunc));
                if (!Mark(prefix + ConditionName + "@" + version)) { status = "its crash marker could not be written"; return null; }
                int ret;
                try { ret = read(buffer); }
                finally { Mark(Done); }
                int slots = Marshal.ReadInt32(buffer, 0), blockWidth = Marshal.ReadInt32(buffer, 4),
                    blockHeight = Marshal.ReadInt32(buffer, 8), delay = Marshal.ReadInt32(buffer, 12),
                    fullWidth = Marshal.ReadInt32(buffer, 16), fullHeight = Marshal.ReadInt32(buffer, 20);
                string description = Path.GetFileName(used) + " " + prefix + " slots=" + slots + " block=" + blockWidth + "x"
                    + blockHeight + " full=" + fullWidth + "x" + fullHeight + " delay=" + delay + "ms";
                if (ret != 0 || slots < 1 || slots > 64 || fullWidth < 16 || fullWidth > 8192
                    || fullHeight < 16 || fullHeight > 8192)
                {
                    status = "condition not usable (ret=" + ret + " " + description + ")";
                    return null;
                }
                status = description;
                return new ColourSampler(prefix,
                    (PositionFunc)Marshal.GetDelegateForFunctionPointer(position, typeof(PositionFunc)),
                    (PixelFunc)Marshal.GetDelegateForFunctionPointer(pixel, typeof(PixelFunc)),
                    slots, blockWidth, blockHeight, delay, fullWidth, fullHeight, description, version);
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        /// <summary>Libraries named libvideoenhance*.so* in /usr/lib, then the fixed names.</summary>
        private static IEnumerable<string> ListLibraries()
        {
            var candidates = new List<string>();
            try
            {
                if (Directory.Exists("/usr/lib"))
                {
                    string[] found = Directory.GetFiles("/usr/lib", "libvideoenhance*");
                    Array.Sort(found, StringComparer.Ordinal);
                    foreach (string path in found)
                        if (path.IndexOf(".so", StringComparison.Ordinal) >= 0) candidates.Add(path);
                }
            }
            catch (Exception) { /* Listing may be denied; the fixed names below still apply. */ }
            foreach (string name in FixedNames) if (!candidates.Contains(name)) candidates.Add(name);
            return candidates;
        }

        /// <summary>Points one slot at a block, in the sampler's own coordinates.</summary>
        internal int Set(int slot, int x, int y)
        {
            if (_proven) return _position(slot, x, y);
            Mark(_prefix + PositionName + "@" + _version);
            try { return _position(slot, x, y); }
            finally { Mark(Done); }
        }

        /// <summary>
        /// Reads one slot as 8-bit RGB. The interface reports 10-bit means.
        /// A successful read also updates <see cref="LowInputLag"/>.
        /// </summary>
        internal int Get(int slot, out int r, out int g, out int b)
        {
            Zero(_buffer);
            int ret;
            if (_proven) ret = _pixel(slot, _buffer);
            else
            {
                Mark(_prefix + PixelName + "@" + _version);
                try { ret = _pixel(slot, _buffer); }
                finally { Mark(Done); }
            }
            r = Clamp(Marshal.ReadInt32(_buffer, 0)) >> 2;
            g = Clamp(Marshal.ReadInt32(_buffer, 4)) >> 2;
            b = Clamp(Marshal.ReadInt32(_buffer, 8)) >> 2;
            if (ret == 0) LowInputLag = Marshal.ReadInt32(_buffer, 12);
            return ret;
        }

        /// <summary>
        /// Call after the first whole pass has returned: later calls are not
        /// marked, and earlier crashes are forgotten.
        /// </summary>
        internal void Proven()
        {
            if (_proven) return;
            _proven = true;
            Mark(Done);
            Store(null, 0, 0);
        }

        private static bool Mark(string step)
        {
            try { Preference.Set(MarkerKey, step); return true; }
            catch (Exception) { return false; }
        }

        private static void Zero(IntPtr buffer) { for (int i = 0; i < Pad; i += 4) Marshal.WriteInt32(buffer, i, 0); }
        private static int Clamp(int value) { return value < 0 ? 0 : value > 1023 ? 1023 : value; }
    }
}
