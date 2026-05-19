using System.Diagnostics;
using System.Runtime.InteropServices;
using OVRSharp;
using Valve.VR;
using VRBeatrice.Core.Ui;
using VRBeatrice.WristOverlay.Ui;

namespace VRBeatrice.WristOverlay;

internal sealed class WristOverlayHost : IDisposable
{
    private const string OverlayKey = "vrbeatrice.hello_wrist";
    private const string OverlayName = "VRBeatrice Hello Wrist";
    /// <summary>Must match <c>app_key</c> in the shipped <c>app.vrmanifest</c> file.</summary>
    internal const string ManifestAppKey = "vrbeatrice.wristoverlay";

    private Application? _application;
    private Overlay? _overlay;
    private OverlayUiController? _ui;
    private readonly ManualResetEventSlim _exitRequested = new(false);

    public void Run()
    {
        try
        {
            _application = new Application(Application.ApplicationType.Overlay);
        }
        catch (Exception ex)
        {
            ShowErrorDialog(
                "VRBeatrice — SteamVR",
                $"Could not connect to SteamVR.\r\n\r\n{ex.Message}\r\n\r\nStart SteamVR, then run this app again.");
            return;
        }

        RegisterManifestIfPresent();

        using var steamQuit = new SteamVrQuitWatcher(_exitRequested);
        steamQuit.Start();

        try
        {
            CreateAndShowOverlay();
            _exitRequested.Wait();
        }
        finally
        {
            // Normal quit, SteamVR shutdown, or ProcessExit — stop MiniVSTHost if still running.
            if (_ui is not null)
            {
                _ui.QuitRequested -= OnQuitRequested;
                _ui.Dispose();
                _ui = null;
            }
        }
    }

    private void RegisterManifestIfPresent()
    {
        var manifestPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "app.vrmanifest"));
        if (!File.Exists(manifestPath) || OpenVR.Applications is null)
            return;

        var error = OpenVR.Applications.AddApplicationManifest(manifestPath, false);
        if (error != EVRApplicationError.None)
        {
            Trace.WriteLine($"Manifest registration returned {error} (restart SteamVR if needed).");
            return;
        }

        Trace.WriteLine(
            $"Registered {ManifestAppKey} with SteamVR. If it is missing from Startup Overlays, restart SteamVR once.");
    }

    private void CreateAndShowOverlay()
    {
        _overlay = new Overlay(OverlayKey, OverlayName, dashboardOverlay: false)
        {
            WidthInMeters = OverlayUiRenderer.PeekWidthMeters,
            Alpha = 1f,
        };

        _overlay.SetFlag(VROverlayFlags.NoDashboardTab, true);

        _ui = new OverlayUiController(_overlay);
        _ui.QuitRequested += OnQuitRequested;
        _ui.Start();

        WaitForController();
        WristAttach.Apply(_overlay, _ui!.CurrentPlacement);
        _ui.SynchronizePeekPresentationBeforeShow();
        _overlay.Show();
        _ui.EnableInteraction();
    }

    private void OnQuitRequested() => _exitRequested.Set();

    private static void WaitForController()
    {
        var role = WristAttach.ResolveHandRole();
        var controllerRole = (ETrackedControllerRole)role;

        while (true)
        {
            var index = OpenVR.System.GetTrackedDeviceIndexForControllerRole(controllerRole);
            if (index != OpenVR.k_unTrackedDeviceIndexInvalid
                && OpenVR.System.IsTrackedDeviceConnected(index))
            {
                return;
            }

            Thread.Sleep(1000);
        }
    }

    public void Dispose()
    {
        _ui = null;

        _overlay?.Hide();
        _overlay?.Destroy();
        _overlay = null;

        _application?.Shutdown();
        _application = null;

        _exitRequested.Dispose();
    }

    private const uint MbIconerror = 0x00000010;

    private static void ShowErrorDialog(string title, string message) =>
        _ = MessageBoxW(0, message, title, MbIconerror);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MessageBoxW(nint hwnd, string text, string caption, uint type);
}
