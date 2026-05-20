using VRBeatrice.Core.Audio;
using VRBeatrice.Core.Models;

namespace VRBeatrice.Core.Ui;

/// <summary>Shared UI + MiniVSTHost session for VR overlay and desktop window.</summary>
internal sealed class AppUiCoordinator : IDisposable
{
    private IReadOnlyList<UiHitRegion> _hitRegions = Array.Empty<UiHitRegion>();

    public OverlayUiState State { get; } = new();
    public MiniVstHostLauncher VstHost { get; } = new();
    public OverlayUiRenderer Renderer { get; } = new();

    public event Action? FrameInvalidated;
    public event Action? QuitRequested;

    public IReadOnlyList<UiHitRegion> HitRegions => _hitRegions;

    public void Start(AppUiStartOptions options)
    {
        State.Initialize();
        State.AttachHostLog(VstHost.Log);
        VstHost.Log.LineAdded += OnHostLogLineAdded;
        State.Changed += OnStateChanged;
        State.ModelActivated += OnModelActivated;
        State.BeatriceBypassActivated += OnBeatriceBypassActivated;
        State.BeatriceBypassStopped += OnBeatriceBypassStopped;
        State.ModelAddRequested += OnModelAddRequested;
        VstHost.ModelAdded += OnModelAdded;
        VstHost.ModelAddCancelled += OnModelAddCancelled;
        State.ReverbControlChanged += OnReverbControlChanged;
        VstHost.LoadStatusChanged += OnVstLoadStatusChanged;

        if (options.DesktopMode)
            State.ExpandPresentation();

        State.SyncMiniVstHostPhase(VstHost.LoadPhase);
        PushVerbPipeIfReady();

        options.OnStarted?.Invoke(this);
    }

    public (int Width, int Height) CurrentTextureSize =>
        State.View switch
        {
            OverlayView.Main => (OverlayUiRenderer.MainWidth, OverlayUiRenderer.MainHeight),
            OverlayView.Settings => (OverlayUiRenderer.SettingsWidth, OverlayUiRenderer.SettingsHeight),
            OverlayView.Debug => (OverlayUiRenderer.DebugWidth, OverlayUiRenderer.DebugHeight),
            _ => (OverlayUiRenderer.MainWidth, OverlayUiRenderer.MainHeight),
        };

    public Bitmap RenderFrame(OverlayUiHostActions hostActions)
    {
        var bitmap = Renderer.Render(State, hostActions);
        _hitRegions = Renderer.HitRegions;
        return bitmap;
    }

    public void HandleClick(Point point)
    {
        foreach (var region in HitRegions)
        {
            if (!region.Contains(point))
                continue;

            region.Invoke(point);
            return;
        }
    }

    public void ApplyMouseWheel(int wheelDelta)
    {
        if (!State.PanelExpanded)
            return;

        if (wheelDelta == 0)
            return;

        var steps = wheelDelta > 0 ? -1 : 1;
        State.ScrollByWheel(steps);
    }

    private void OnHostLogLineAdded() => State.OnHostLogLineAdded();

    private void OnStateChanged() => FrameInvalidated?.Invoke();

    private void OnVstLoadStatusChanged()
    {
        State.SyncMiniVstHostPhase(VstHost.LoadPhase);
        PushVerbPipeIfReady();

        if (VstHost.LoadPhase == MiniVstHostLoadPhase.AddingModel)
            State.NotifyModelAddSessionStarted();

        if (VstHost.LoadPhase == MiniVstHostLoadPhase.Failed)
            State.NotifyModelAddSessionEnded();

        FrameInvalidated?.Invoke();
    }

    private void OnReverbControlChanged() => PushVerbPipeIfReady();

    private void PushVerbPipeIfReady()
    {
        if (VstHost.LoadPhase != MiniVstHostLoadPhase.Ready || VstHost.IsAddModelSession)
            return;

        MiniVstHostPipeClient.PushVerbBypassAndTime(State.ReverbEnabled, State.ReverbAmount);
    }

    private void OnModelActivated(SdWakaModel model) =>
        VstHost.ActivateModel(model, State.CurrentAudioSettings());

    private void OnBeatriceBypassActivated() =>
        VstHost.ActivateBypass(State.CurrentAudioSettings());

    private void OnBeatriceBypassStopped() =>
        VstHost.StopPlayback();

    private void OnModelAddRequested() =>
        VstHost.BeginAddModel(State.CurrentAudioSettings(), State.Models);

    private void OnModelAdded(SdWakaModel model)
    {
        State.NotifyModelAddSessionEnded();
        State.OnModelAdded(model);
    }

    private void OnModelAddCancelled() => State.NotifyModelAddSessionEnded();

    public void RaiseQuit() => QuitRequested?.Invoke();

    public void Dispose()
    {
        State.Changed -= OnStateChanged;
        State.ModelActivated -= OnModelActivated;
        State.BeatriceBypassActivated -= OnBeatriceBypassActivated;
        State.BeatriceBypassStopped -= OnBeatriceBypassStopped;
        State.ModelAddRequested -= OnModelAddRequested;
        VstHost.ModelAdded -= OnModelAdded;
        VstHost.ModelAddCancelled -= OnModelAddCancelled;
        State.ReverbControlChanged -= OnReverbControlChanged;
        VstHost.LoadStatusChanged -= OnVstLoadStatusChanged;
        VstHost.Log.LineAdded -= OnHostLogLineAdded;
        VstHost.Dispose();
    }
}

internal sealed class AppUiStartOptions
{
    public bool DesktopMode { get; init; }
    public Action<AppUiCoordinator>? OnStarted { get; init; }
}
