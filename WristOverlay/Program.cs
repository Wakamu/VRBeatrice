using VRBeatrice.Core;
using VRBeatrice.Core.Audio;

namespace VRBeatrice.WristOverlay;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        if (!AppInstanceGate.TryAcquire())
        {
            AppInstanceGate.ShowAlreadyRunningMessage();
            return;
        }

        ProcessJobScope.EnableKillOnClose();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => MiniVstHostLauncher.StopActiveOnProcessExit();

        using var host = new WristOverlayHost();
        host.Run();
    }
}
