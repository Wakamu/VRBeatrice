using System.Runtime.InteropServices;

namespace VRBeatrice.Core;

/// <summary>Only one VRBeatrice process (desktop or wrist overlay) at a time.</summary>
public static class AppInstanceGate
{
    private const string MutexName = @"Local\VRBeatrice.SingleInstance";
    private const uint MbIconWarning = 0x00000030;

    private static Mutex? _mutex;
    private static bool _ownsMutex;
    private static bool _exitHandlerRegistered;

    public static bool TryAcquire()
    {
        if (_ownsMutex)
            return true;

        try
        {
            _mutex = new Mutex(initiallyOwned: true, name: MutexName, out var createdNew);
            if (!createdNew)
            {
                _mutex.Dispose();
                _mutex = null;
                return false;
            }

            MarkOwned();
            return true;
        }
        catch (AbandonedMutexException ex)
        {
            _mutex = ex.Mutex;
            MarkOwned();
            return true;
        }
    }

    public static void Release()
    {
        if (!_ownsMutex || _mutex is null)
            return;

        try
        {
            _mutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
        }

        _mutex.Dispose();
        _mutex = null;
        _ownsMutex = false;
    }

    public static void ShowAlreadyRunningMessage() =>
        _ = MessageBoxW(
            IntPtr.Zero,
            "VRBeatrice is already running.\r\n\r\n"
            + "Close the wrist overlay or desktop app before starting the other one.",
            "VRBeatrice",
            MbIconWarning);

    private static void MarkOwned()
    {
        _ownsMutex = true;
        if (_exitHandlerRegistered)
            return;

        _exitHandlerRegistered = true;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Release();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MessageBoxW(IntPtr hwnd, string text, string caption, uint type);
}
