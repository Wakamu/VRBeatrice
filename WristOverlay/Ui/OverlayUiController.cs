using System.Diagnostics;
using OVRSharp;
using Valve.VR;
using VRBeatrice.Core.Audio;
using VRBeatrice.Core.Models;
using VRBeatrice.Core.Ui;
using VRBeatrice.WristOverlay.Gpu;

namespace VRBeatrice.WristOverlay.Ui;

internal sealed class OverlayUiController : IDisposable
{
    private const float MinGazeTowardPanelDot = 0.26f;
    private const float MinFrontTowardEyesDot = 0f;
    private const float AutoCollapseAfterSeconds = 0.35f;
    private const float PeekExpandAfterSeconds = 2f;
    private const float PeekExpandMinGazeTowardPanelDot = 0.92f;
    private const float PeekExpandMinFrontTowardEyesDot = 0.72f;
    private const float ModelScrollMagnitudeFloor = 0.068f;
    private const float ModelStickCommitFraction = 0.80f;
    private const float ModelStickReleaseFraction = 0.50f;
    private const float ModelScrollPeakHalfLifeSeconds = 4f;
    private const double ModelSmoothQuietAfterWeakMilliseconds = 72;
    private const double ModelSmoothGateStuckMilliseconds = 380;

    private readonly bool _preferGpuTexture =
        !string.Equals(Environment.GetEnvironmentVariable("VRBEATRICE_OVERLAY_GPU"), "0", StringComparison.OrdinalIgnoreCase);

    private bool? _lastInteractionExpanded;
    private float _lastWidthInMeters = -1f;
    private HmdVector2_t _lastMouseScale;

    private readonly Overlay _overlay;
    private readonly AppUiCoordinator _app = new();
    private readonly OverlayEventPump _eventPump;
    private readonly string _texturePathA;
    private readonly string _texturePathB;
    private int _pngSlot;
    private readonly OverlayD3D11Texture _gpuTexture = new();
    private bool _loggedGpuTextureFallback;
    private readonly object _sync = new();
    private CancellationTokenSource? _cts;
    private bool _dirty = true;
    private Point? _lastMousePosition;
    private bool _loggedFirstClick;
    private float _secondsNotFacing;
    private float _peekStareAccumSeconds;
    private bool _modelSmoothPagingGateOpen = true;
    private DateTime _lastModelSmoothWeakUtc;
    private DateTime _modelSmoothGateClosedUtc;
    private float _modelScrollMagnitudePeak;
    private readonly Stopwatch _frameSw = Stopwatch.StartNew();
    private readonly TrackedDevicePose_t[] _trackingPoses =
        new TrackedDevicePose_t[OpenVR.k_unMaxTrackedDeviceCount];

    private OverlayUiHostActions _hostActions = null!;

    public event Action? QuitRequested;

    public OverlayUiController(Overlay overlay)
    {
        _overlay = overlay;
        var temp = Path.GetTempPath();
        _texturePathA = Path.Combine(temp, "vrbeatrice-overlay-a.png");
        _texturePathB = Path.Combine(temp, "vrbeatrice-overlay-b.png");
        _eventPump = new OverlayEventPump(overlay, HandleOverlayEvent);
        _hostActions = new OverlayUiHostActions(
            () => _app.RaiseQuit(),
            () => _app.State.CollapsePresentation());
    }

    public OverlayPlacementSettings CurrentPlacement => _app.State.Placement;

    public void Start()
    {
        _app.QuitRequested += () => QuitRequested?.Invoke();
        _app.FrameInvalidated += OnFrameInvalidated;
        _app.Start(new AppUiStartOptions { DesktopMode = false });
        _app.State.WristPlacementChanged += ApplyWristPose;
        _app.VstHost.LoadStatusChanged += OnVrVstLoadStatusChanged;

        RequestOverlayUpload();

        _cts = new CancellationTokenSource();
        _ = Task.Run(() => RenderLoop(_cts.Token));
        _eventPump.Start();
    }

    private void OnVrVstLoadStatusChanged()
    {
        if (_app.VstHost.LoadPhase == MiniVstHostLoadPhase.Ready
            && !_app.VstHost.IsAddModelSession
            && _cts is not null)
            _ = ResyncVerbBypassAfterMiniVstHostReadyAsync(_cts.Token);

        RequestOverlayUpload();
    }

    private async Task ResyncVerbBypassAfterMiniVstHostReadyAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(280, cancellationToken).ConfigureAwait(false);
            MiniVstHostPipeClient.PushVerbBypassAndTime(_app.State.ReverbEnabled, _app.State.ReverbAmount);
            await Task.Delay(520, cancellationToken).ConfigureAwait(false);
            MiniVstHostPipeClient.PushVerbBypassAndTime(_app.State.ReverbEnabled, _app.State.ReverbAmount);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void OnFrameInvalidated() => MarkDirty();

    public void EnableInteraction()
    {
        _lastMouseScale = default;
        _lastWidthInMeters = -1f;
        UpdateMouseScaleIfChanged();
        _lastInteractionExpanded = null;
        ApplyOverlayInteractionForPresentation();
    }

    public float WidthInMeters =>
        !_app.State.PanelExpanded
            ? OverlayUiRenderer.PeekWidthMeters
            : _app.State.View == OverlayView.Settings
                ? OverlayUiRenderer.SettingsWidthMeters
                : _app.State.View == OverlayView.Debug
                    ? OverlayUiRenderer.DebugWidthMeters
                    : OverlayUiRenderer.MainWidthMeters;

    private void ApplyOverlayInteractionForPresentation()
    {
        var expanded = _app.State.PanelExpanded;
        if (_lastInteractionExpanded == expanded)
            return;

        _lastInteractionExpanded = expanded;

        if (!expanded)
        {
            _overlay.SetFlag(VROverlayFlags.MakeOverlaysInteractiveIfVisible, false);
            _overlay.SetFlag(VROverlayFlags.SendVRSmoothScrollEvents, false);
            _overlay.InputMethod = VROverlayInputMethod.None;
            return;
        }

        _overlay.SetFlag(VROverlayFlags.MakeOverlaysInteractiveIfVisible, true);
        _overlay.SetFlag(VROverlayFlags.SendVRSmoothScrollEvents, true);
        _overlay.InputMethod = VROverlayInputMethod.Mouse;
    }

    private (int width, int height) TextureSize
    {
        get
        {
            if (!_app.State.PanelExpanded)
                return (OverlayUiRenderer.PeekTextureSize, OverlayUiRenderer.PeekTextureSize);

            return _app.CurrentTextureSize;
        }
    }

    private void UpdateMouseScaleIfChanged()
    {
        var (width, height) = TextureSize;
        if (_lastMouseScale.v0 == width && _lastMouseScale.v1 == height)
            return;

        _lastMouseScale = new HmdVector2_t { v0 = width, v1 = height };
        _overlay.MouseScale = _lastMouseScale;
    }

    private void UpdateWidthInMetersIfChanged()
    {
        var w = WidthInMeters;
        if (Math.Abs(w - _lastWidthInMeters) < 1e-6f)
            return;

        _lastWidthInMeters = w;
        _overlay.WidthInMeters = w;
    }

    private void MarkDirty()
    {
        lock (_sync)
            _dirty = true;
    }

    private void RequestOverlayUpload()
    {
        MarkDirty();
        UploadIfDirty();
    }

    private void ApplyWristPose() => WristAttach.Apply(_overlay, _app.State.Placement);

    private void UploadIfDirty()
    {
        lock (_sync)
        {
            if (!_dirty)
                return;

            _dirty = false;

            using var bitmap = _app.RenderFrame(_hostActions);
            if (_preferGpuTexture)
            {
                try
                {
                    _gpuTexture.EnsureCapacity(bitmap.Width, bitmap.Height);
                    _gpuTexture.UploadFromBitmap(bitmap);
                    _overlay.SetTexture(_gpuTexture.ToOpenVRTexture());
                    _gpuTexture.FlushGpu();
                }
                catch (Exception ex)
                {
                    if (!_loggedGpuTextureFallback)
                    {
                        _loggedGpuTextureFallback = true;
                        Console.Error.WriteLine(
                            "Overlay: GPU texture upload unavailable; using PNG file fallback. ({0})",
                            ex.Message);
                    }

                    SubmitOverlayFromPng(bitmap);
                }
            }
            else
                SubmitOverlayFromPng(bitmap);

            UpdateWidthInMetersIfChanged();
            UpdateMouseScaleIfChanged();
            ApplyOverlayInteractionForPresentation();
        }
    }

    internal void SynchronizePeekPresentationBeforeShow()
    {
        _app.State.CollapsePresentation();
        UploadIfDirty();
    }

    private async Task RenderLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            ExpireModelSmoothPagingGate();
            var dt = Math.Min((float)_frameSw.Elapsed.TotalSeconds, 0.25f);
            _frameSw.Restart();
            DecayModelScrollMagnitudePeak(dt);
            TickPeekExpandByGaze(dt);
            TickAutoCollapse(dt);
            UploadIfDirty();

            await Task.Delay(16, token);
        }
    }

    private void DecayModelScrollMagnitudePeak(float dt)
    {
        if (_app.State.View != OverlayView.Main || !_app.State.PanelExpanded)
        {
            _modelScrollMagnitudePeak = 0f;
            return;
        }

        if (_modelScrollMagnitudePeak <= 0f)
            return;

        var k = MathF.Pow(0.5f, dt / ModelScrollPeakHalfLifeSeconds);
        _modelScrollMagnitudePeak *= k;
    }

    private void ExpireModelSmoothPagingGate()
    {
        if (_app.State.View != OverlayView.Main || !_app.State.PanelExpanded)
        {
            _modelSmoothPagingGateOpen = true;
            return;
        }

        if (_modelSmoothPagingGateOpen)
            return;

        var now = DateTime.UtcNow;

        if (_lastModelSmoothWeakUtc == DateTime.MinValue)
            return;

        if ((now - _lastModelSmoothWeakUtc).TotalMilliseconds >= ModelSmoothQuietAfterWeakMilliseconds)
            _modelSmoothPagingGateOpen = true;

        if ((now - _modelSmoothGateClosedUtc).TotalMilliseconds >= ModelSmoothGateStuckMilliseconds)
            _modelSmoothPagingGateOpen = true;
    }

    private void TickPeekExpandByGaze(float deltaSeconds)
    {
        if (_app.State.PanelExpanded)
        {
            _peekStareAccumSeconds = 0f;
            _app.State.SyncPeekGazeFeedback(0f, gazeLocked: false);
            return;
        }

        try
        {
            if (OpenVR.System is null)
                return;

            OpenVR.System.GetDeviceToAbsoluteTrackingPose(
                ETrackingUniverseOrigin.TrackingUniverseStanding,
                0f,
                _trackingPoses);

            var wristIdx = ResolveWristDeviceIndex();
            if (wristIdx == OpenVR.k_unTrackedDeviceIndexInvalid)
            {
                _peekStareAccumSeconds = 0f;
                _app.State.SyncPeekGazeFeedback(0f, gazeLocked: false);
                return;
            }

            if (!OverlayFacingTracker.TryComputeFacingTowardHead(_trackingPoses, wristIdx, _app.State.Placement, out var facing))
            {
                _peekStareAccumSeconds = 0f;
                _app.State.SyncPeekGazeFeedback(0f, gazeLocked: false);
                return;
            }

            var gazeLocked = facing.GazeTowardPanel >= PeekExpandMinGazeTowardPanelDot
                && facing.FrontTowardEyes >= PeekExpandMinFrontTowardEyesDot;

            if (gazeLocked)
            {
                _peekStareAccumSeconds += deltaSeconds;
                var progress = Math.Min(1f, _peekStareAccumSeconds / PeekExpandAfterSeconds);
                _app.State.SyncPeekGazeFeedback(progress, gazeLocked: true);

                if (_peekStareAccumSeconds < PeekExpandAfterSeconds)
                    return;

                _peekStareAccumSeconds = 0f;
                _app.State.ExpandPresentation();
            }
            else
            {
                _peekStareAccumSeconds = 0f;
                _app.State.SyncPeekGazeFeedback(0f, gazeLocked: false);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Peek gaze dwell: {0}", ex.Message);
        }
    }

    private void TickAutoCollapse(float deltaSeconds)
    {
        if (!_app.State.PanelExpanded)
        {
            _secondsNotFacing = 0f;
            return;
        }

        try
        {
            if (OpenVR.System is null)
                return;

            OpenVR.System.GetDeviceToAbsoluteTrackingPose(
                ETrackingUniverseOrigin.TrackingUniverseStanding,
                0f,
                _trackingPoses);

            var wristIdx = ResolveWristDeviceIndex();
            if (wristIdx == OpenVR.k_unTrackedDeviceIndexInvalid)
                return;

            if (!OverlayFacingTracker.TryComputeFacingTowardHead(_trackingPoses, wristIdx, _app.State.Placement, out var facing))
                return;

            if (facing.GazeTowardPanel >= MinGazeTowardPanelDot
                && facing.FrontTowardEyes >= MinFrontTowardEyesDot)
            {
                _secondsNotFacing = 0f;
                return;
            }

            _secondsNotFacing += deltaSeconds;
            if (_secondsNotFacing < AutoCollapseAfterSeconds)
                return;

            _secondsNotFacing = 0f;
            _peekStareAccumSeconds = 0f;
            _app.State.CollapsePresentation();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Facing / pose tick: {0}", ex.Message);
        }
    }

    private static uint ResolveWristDeviceIndex()
    {
        var role = WristAttach.ResolveHandRole() == Overlay.TrackedDeviceRole.LeftHand
            ? ETrackedControllerRole.LeftHand
            : ETrackedControllerRole.RightHand;

        return OpenVR.System!.GetTrackedDeviceIndexForControllerRole(role);
    }

    private void SubmitOverlayFromPng(Bitmap bitmap)
    {
        var path = _pngSlot == 0 ? _texturePathA : _texturePathB;
        _pngSlot ^= 1;

        var tempPath = path + ".tmp";
        bitmap.Save(tempPath, System.Drawing.Imaging.ImageFormat.Png);
        File.Move(tempPath, path, overwrite: true);
        _overlay.SetTextureFromFile(path);
    }

    private void HandleOverlayEvent(VREvent_t evt)
    {
        var eventType = (EVREventType)evt.eventType;
        var (width, height) = TextureSize;

        switch (eventType)
        {
            case EVREventType.VREvent_MouseMove:
                _lastMousePosition = OverlayMouseMapper.ToPixelCoordinates(
                    evt.data.mouse.x,
                    evt.data.mouse.y,
                    width,
                    height);
                break;

            case EVREventType.VREvent_MouseButtonDown:
            case EVREventType.VREvent_MouseButtonUp:
                var clickPoint = _lastMousePosition
                    ?? OverlayMouseMapper.ToPixelCoordinates(evt.data.mouse.x, evt.data.mouse.y, width, height);

                if (eventType == EVREventType.VREvent_MouseButtonDown)
                    HandleClick(clickPoint);
                break;

            case EVREventType.VREvent_ScrollSmooth:
                ApplySmoothScroll(evt.data.scroll);
                break;

            case EVREventType.VREvent_ScrollDiscrete:
                ApplyDiscreteScroll(evt.data.scroll);
                break;
        }
    }

    private static float EffectiveVerticalScroll(in VREvent_Scroll_t scroll)
    {
        var ax = MathF.Abs(scroll.xdelta);
        var ay = MathF.Abs(scroll.ydelta);
        if (ax < 1e-8f && ay < 1e-8f)
            return 0f;

        const float horizontalDominanceMargin = 0.028f;
        return ay + horizontalDominanceMargin >= ax ? scroll.ydelta : scroll.xdelta;
    }

    private void ApplyDiscreteScroll(VREvent_Scroll_t scroll)
    {
        if (!_app.State.PanelExpanded)
            return;

        var delta = EffectiveVerticalScroll(scroll);
        if (MathF.Abs(delta) < 1e-8f)
            return;

        _app.State.ScrollByWheel(delta > 0 ? -1 : 1);
    }

    private void ApplySmoothScroll(VREvent_Scroll_t scroll)
    {
        if (!_app.State.PanelExpanded)
            return;

        if (_app.State.View != OverlayView.Main)
        {
            ApplyDiscreteScroll(scroll);
            return;
        }

        var delta = EffectiveVerticalScroll(scroll);
        var absD = MathF.Abs(delta);

        var reference = MathF.Max(ModelScrollMagnitudeFloor, _modelScrollMagnitudePeak);
        var strongPush = absD >= ModelStickCommitFraction * reference;
        var weakRelease = absD <= ModelStickReleaseFraction * reference;

        _modelScrollMagnitudePeak = MathF.Max(_modelScrollMagnitudePeak, absD);

        if (weakRelease)
            _lastModelSmoothWeakUtc = DateTime.UtcNow;

        ExpireModelSmoothPagingGate();

        if (!_modelSmoothPagingGateOpen)
            return;

        if (!strongPush)
            return;

        _modelSmoothPagingGateOpen = false;
        _modelSmoothGateClosedUtc = DateTime.UtcNow;
        _lastModelSmoothWeakUtc = DateTime.MinValue;
        _app.State.ScrollModelsBy(delta > 0 ? -1 : 1);
    }

    private void HandleClick(Point point)
    {
        if (!_loggedFirstClick)
        {
            _loggedFirstClick = true;
            Console.WriteLine("Overlay click at ({0}, {1}) — {2} hit region(s).", point.X, point.Y, _app.HitRegions.Count);
        }

        foreach (var region in _app.HitRegions)
        {
            if (!region.Contains(point))
                continue;

            Console.WriteLine("Activated UI: {0}", region.Id);
            _secondsNotFacing = 0f;
            region.Invoke(point);
            return;
        }

        Console.WriteLine("Click missed all controls (try aiming the laser at the Settings button).");
    }

    public void Dispose()
    {
        _app.State.WristPlacementChanged -= ApplyWristPose;
        _app.VstHost.LoadStatusChanged -= OnVrVstLoadStatusChanged;
        _app.Dispose();
        _cts?.Cancel();
        _cts?.Dispose();
        _eventPump.Dispose();
        _gpuTexture.Dispose();

        foreach (var path in new[] { _texturePathA, _texturePathB })
        {
            if (!File.Exists(path))
                continue;

            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
            }
        }
    }
}
