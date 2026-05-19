using System.Windows;
using VRBeatrice.Core;
using VRBeatrice.Core.Audio;

namespace VRBeatrice.Desktop;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        if (!AppInstanceGate.TryAcquire())
        {
            AppInstanceGate.ShowAlreadyRunningMessage();
            Shutdown();
            return;
        }

        ProcessJobScope.EnableKillOnClose();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => MiniVstHostLauncher.StopActiveOnProcessExit();

        base.OnStartup(e);
    }
}
