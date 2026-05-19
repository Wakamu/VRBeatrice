using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace VRBeatrice.Core.Audio;

/// <summary>Runs ASIO COM probes on a dedicated STA thread with a message HWND.</summary>
internal static class AsioProbeRunner
{
    private static readonly object Gate = new();
    private static Thread? _staThread;
    private static BlockingCollection<Action>? _queue;
    private static IntPtr _hwnd;
    private static Exception? _threadStartError;

    public static T Invoke<T>(Func<T> func)
    {
        EnsureStarted();

        if (_threadStartError is not null)
            throw _threadStartError;

        if (Thread.CurrentThread == _staThread)
            return func();

        T? result = default;
        Exception? error = null;
        using var done = new ManualResetEventSlim(false);

        _queue!.Add(() =>
        {
            try
            {
                PumpMessages();
                result = func();
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                done.Set();
            }
        });

        done.Wait();
        if (error is not null)
            throw error;

        return result!;
    }

    private static void EnsureStarted()
    {
        if (_queue is not null)
            return;

        lock (Gate)
        {
            if (_queue is not null)
                return;

            using var ready = new ManualResetEventSlim(false);

            _staThread = new Thread(() =>
            {
                try
                {
                    _hwnd = NativeMessageHwnd.Create();
                    _queue = new BlockingCollection<Action>();
                    ready.Set();

                    foreach (var work in _queue.GetConsumingEnumerable())
                        work();
                }
                catch (Exception ex)
                {
                    _threadStartError = ex;
                    ready.Set();
                }
            })
            {
                IsBackground = true,
                Name = "VRBeatrice.AsioProbe",
            };

            _staThread.SetApartmentState(ApartmentState.STA);
            _staThread.Start();
            ready.Wait();
        }
    }

    internal static IntPtr MessageWindowHandle
    {
        get
        {
            EnsureStarted();
            return _hwnd;
        }
    }

    private static void PumpMessages()
    {
        while (PeekMessageW(out var msg, _hwnd, 0, 0, PmRemove))
            _ = DispatchMessageW(ref msg);
    }

    private const uint PmRemove = 0x0001;

    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    private static class NativeMessageHwnd
    {
        private const int HwndMessage = -3;
        private static WndProcDelegate? _wndProc;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WndClass
        {
            public uint style;
            public IntPtr lpfnWndProc;
            public int cbClsExtra;
            public int cbWndExtra;
            public IntPtr hInstance;
            public IntPtr hIcon;
            public IntPtr hCursor;
            public IntPtr hbrBackground;
            public IntPtr lpszMenuName;
            public string lpszClassName;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern ushort RegisterClassW(ref WndClass lpWndClass);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateWindowExW(
            int dwExStyle,
            string lpClassName,
            string? lpWindowName,
            int dwStyle,
            int x,
            int y,
            int nWidth,
            int nHeight,
            IntPtr hWndParent,
            IntPtr hMenu,
            IntPtr hInstance,
            IntPtr lpParam);

        [DllImport("user32.dll")]
        private static extern IntPtr DefWindowProcW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        public static IntPtr Create()
        {
            _wndProc ??= DefWindowProcShim;
            var hInstance = Marshal.GetHINSTANCE(typeof(NativeMessageHwnd).Module);
            var className = "VRBeatriceAsioProbe";
            var wc = new WndClass
            {
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
                hInstance = hInstance,
                lpszClassName = className,
            };

            _ = RegisterClassW(ref wc);

            var hwnd = CreateWindowExW(
                0,
                className,
                null!,
                0,
                0,
                0,
                0,
                0,
                (IntPtr)HwndMessage,
                IntPtr.Zero,
                hInstance,
                IntPtr.Zero);

            if (hwnd == IntPtr.Zero)
                throw new InvalidOperationException(
                    $"Failed to create ASIO probe window (Win32 error {Marshal.GetLastWin32Error()}).");

            return hwnd;
        }

        private static IntPtr DefWindowProcShim(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam) =>
            DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int pt_x;
        public int pt_y;
    }

    [DllImport("user32.dll")]
    private static extern bool PeekMessageW(out Msg lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessageW(ref Msg lpMsg);
}
