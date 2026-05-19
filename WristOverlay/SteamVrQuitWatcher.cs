using System.Diagnostics;
using System.Runtime.InteropServices;
using Valve.VR;

namespace VRBeatrice.WristOverlay;

/// <summary>
/// Exits when SteamVR asks <b>this</b> overlay process to quit.
/// Does not treat <see cref="EVREventType.VREvent_ProcessQuit"/> as shutdown — that fires when any VR game exits.
/// </summary>
internal sealed class SteamVrQuitWatcher : IDisposable
{
    private readonly ManualResetEventSlim _exitRequested;
    private readonly uint _ownProcessId = (uint)Environment.ProcessId;
    private CancellationTokenSource? _cts;
    private Task? _task;

    internal SteamVrQuitWatcher(ManualResetEventSlim exitRequested) =>
        _exitRequested = exitRequested;

    internal void Start()
    {
        _cts = new CancellationTokenSource();
        _task = Task.Run(() => PollLoop(_cts.Token));
    }

    private void PollLoop(CancellationToken token)
    {
        var evt = new VREvent_t();
        var size = (uint)Marshal.SizeOf<VREvent_t>();

        while (!token.IsCancellationRequested)
        {
            try
            {
                if (OpenVR.System is null)
                    break;

                while (OpenVR.System.PollNextEvent(ref evt, size))
                {
                    if (!ShouldExitForEvent(evt))
                        continue;

                    Trace.WriteLine(
                        $"SteamVR requested this overlay to quit (VREvent_Quit, pid={evt.data.process.pid}); exiting WristOverlay.");
                    _exitRequested.Set();
                    return;
                }
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"SteamVrQuitWatcher: {ex.Message}");
            }

            Thread.Sleep(50);
        }
    }

    private bool ShouldExitForEvent(VREvent_t evt)
    {
        if ((EVREventType)evt.eventType != EVREventType.VREvent_Quit)
            return false;

        var pid = evt.data.process.pid;
        return pid == 0 || pid == _ownProcessId;
    }

    public void Dispose()
    {
        _cts?.Cancel();
        try
        {
            _task?.Wait(TimeSpan.FromSeconds(1));
        }
        catch (AggregateException)
        {
        }

        _cts?.Dispose();
        _cts = null;
    }
}
