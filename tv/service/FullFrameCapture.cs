using System;
using System.Runtime.InteropServices;

namespace LightFlowSync.Service
{
    /// <summary>
    /// A full-frame picture source: the firmware's capture library on the TV,
    /// a stand-in in the tests.
    /// </summary>
    internal interface IFrameCapture
    {
        /// <summary>Asks for one frame of the given size. 0 is success; the firmware's own codes otherwise.</summary>
        int Capture(int width, int height);
        /// <summary>The size and format the last call reported.</summary>
        int Width { get; }
        int Height { get; }
        int Format { get; }
        /// <summary>Copies the last frame's Y and interleaved UV planes; only after an accepted call.</summary>
        void CopyTo(byte[] y, byte[] uv);
    }

    /// <summary>
    /// The firmware's full-frame capture:
    ///   /usr/lib/libsec-video-capture.so.0
    ///   int secvideo_api_capture_screen(int w, int h, Info_t *info)  -> 0 on success
    ///   Info_t { ySize, uvSize, width, height, *pImageY, *pImageUV, colorFormat, _, mode }
    ///   colorFormat 0 = YUV420, chroma is NV12 (interleaved UV).
    /// It works for built-in apps and for HDCP-protected HDMI sources alike.
    ///
    /// Info_t holds 32-bit pointers at fixed offsets, so the call is only made
    /// from a 32-bit process; elsewhere the colour sampler is the only source.
    /// </summary>
    internal sealed class NativeFrameCapture : IFrameCapture, IDisposable
    {
        [DllImport("libdl.so.2")] static extern IntPtr dlopen(string filename, int flags);
        [DllImport("libdl.so.2")] static extern IntPtr dlsym(IntPtr handle, string symbol);
        const int RTLD_NOW = 2;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int CaptureScreenFunc(int w, int h, IntPtr info);

        static readonly string[] LibPaths =
        {
            "/usr/lib/libsec-video-capture.so.0",
            "/usr/lib/libsec-video-capture.so.0.1.0",
        };
        const string EntryPoint = "secvideo_api_capture_screen";

        // Info_t field offsets, in bytes, for 4-byte ints and pointers.
        const int InfoYSize = 0, InfoUvSize = 4, InfoWidth = 8, InfoHeight = 12, InfoYPlane = 16, InfoUvPlane = 20, InfoFormat = 24;
        /// <summary>
        /// Room for Info_t, zeroed before every call. The struct's published layout is
        /// 23 ints, but its size differs between TV years and the firmware writes all
        /// of its own: a block this large cannot be overrun by any of them.
        /// </summary>
        const int InfoSize = 4096;
        /// <summary>
        /// The largest frame the buffers hold. Firmware that ignores the requested
        /// size and writes a full HD frame must not run past the end of them; the
        /// result gate then refuses the frame.
        /// </summary>
        const int LargestWidth = 1920, LargestHeight = 1080;
        /// <summary>The pointer size Info_t's offsets assume.</summary>
        internal const int PointerSize = 4;

        private readonly CaptureScreenFunc _capture;
        private readonly int _requested, _capacity;
        private IntPtr _y, _uv, _info;

        public int Width { get; private set; }
        public int Height { get; private set; }
        public int Format { get; private set; }

        private NativeFrameCapture(CaptureScreenFunc capture, int width, int height)
        {
            _capture = capture;
            _requested = width * height;
            _capacity = Math.Max(_requested, LargestWidth * LargestHeight);
            try
            {
                // Each successful allocation is freed by Dispose even if a later one fails.
                _y = Marshal.AllocHGlobal(_capacity);
                _uv = Marshal.AllocHGlobal(_capacity / 2);
                _info = Marshal.AllocHGlobal(InfoSize);
            }
            catch { Dispose(); throw; }
        }

        /// <summary>
        /// The capture call with buffers for width x height frames, or null
        /// when this process cannot use it; <paramref name="status"/> says which
        /// library is used or why there is none.
        /// </summary>
        internal static NativeFrameCapture Load(int width, int height, out string status)
        {
            if (IntPtr.Size != PointerSize)
            {
                // Logged once by the caller; the colour sampler is then the only source.
                status = IntPtr.Size * 8 + "-bit process; the capture call's info struct holds 32-bit pointers";
                return null;
            }
            IntPtr lib = IntPtr.Zero, fn;
            string used = null;
            try
            {
                foreach (string path in LibPaths)
                {
                    lib = dlopen(path, RTLD_NOW);
                    if (lib != IntPtr.Zero) { used = path; break; }
                }
                if (lib == IntPtr.Zero) { status = "libsec-video-capture not loadable"; return null; }
                fn = dlsym(lib, EntryPoint);
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
            {
                status = "the loader is missing (" + ex.GetType().Name + ")";
                return null;
            }
            if (fn == IntPtr.Zero) { status = EntryPoint + " not exported"; return null; }
            status = used;
            return new NativeFrameCapture((CaptureScreenFunc)Marshal.GetDelegateForFunctionPointer(fn, typeof(CaptureScreenFunc)),
                width, height);
        }

        public int Capture(int width, int height)
        {
            if (width <= 0 || height <= 0 || width * height > _requested) throw new ArgumentOutOfRangeException(nameof(width));
            for (int i = 0; i < InfoSize; i += 4) Marshal.WriteInt32(_info, i, 0);
            Marshal.WriteInt32(_info, InfoYSize, width * height);
            Marshal.WriteInt32(_info, InfoUvSize, width * height / 2);
            Marshal.WriteInt32(_info, InfoWidth, width);
            Marshal.WriteInt32(_info, InfoHeight, height);
            Marshal.WriteInt32(_info, InfoYPlane, _y.ToInt32());
            Marshal.WriteInt32(_info, InfoUvPlane, _uv.ToInt32());
            int ret = _capture(width, height, _info);
            Width = Marshal.ReadInt32(_info, InfoWidth);
            Height = Marshal.ReadInt32(_info, InfoHeight);
            Format = Marshal.ReadInt32(_info, InfoFormat);
            return ret;
        }

        public void CopyTo(byte[] y, byte[] uv)
        {
            int size = Width * Height;
            if (size <= 0 || size > _capacity || size > y.Length || size / 2 > uv.Length) throw new InvalidOperationException("frame size");
            Marshal.Copy(_y, y, 0, size);
            Marshal.Copy(_uv, uv, 0, size / 2);
        }

        public void Dispose()
        {
            if (_y != IntPtr.Zero) { Marshal.FreeHGlobal(_y); _y = IntPtr.Zero; }
            if (_uv != IntPtr.Zero) { Marshal.FreeHGlobal(_uv); _uv = IntPtr.Zero; }
            if (_info != IntPtr.Zero) { Marshal.FreeHGlobal(_info); _info = IntPtr.Zero; }
        }
    }
}
