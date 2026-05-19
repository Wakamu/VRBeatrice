using OVRSharp;
using Valve.VR;

namespace VRBeatrice.WristOverlay.Ui;

internal sealed class OverlayEventPump : IDisposable
{
    private readonly Overlay _overlay;
    private readonly Action<VREvent_t> _onEvent;
    private readonly CancellationTokenSource _cts = new();
    private Task? _task;

    public OverlayEventPump(Overlay overlay, Action<VREvent_t> onEvent)
    {
        _overlay = overlay;
        _onEvent = onEvent;
    }

    public void Start()
    {
        _task = Task.Run(PollLoop);
    }

    private void PollLoop()
    {
        var evt = new VREvent_t();
        var size = (uint)System.Runtime.InteropServices.Marshal.SizeOf<VREvent_t>();

        while (!_cts.IsCancellationRequested)
        {
            while (OpenVR.Overlay.PollNextOverlayEvent(_overlay.Handle, ref evt, size))
            {
                _onEvent(evt);
            }

            Thread.Sleep(10);
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        try
        {
            _task?.Wait(TimeSpan.FromSeconds(1));
        }
        catch (AggregateException)
        {
        }

        _cts.Dispose();
    }
}
