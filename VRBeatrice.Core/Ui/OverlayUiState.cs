using VRBeatrice.Core.Audio;
using VRBeatrice.Core.Models;

namespace VRBeatrice.Core.Ui;

internal sealed class OverlayUiState
{
    private const int VisibleDeviceRows = 6;
    private readonly AudioSettingsStore _settingsStore = new();

    public OverlayView View { get; private set; } = OverlayView.Main;
    private OverlayView _viewBeforeDebug = OverlayView.Main;
    public SettingsTab SettingsTab { get; private set; } = SettingsTab.Audio;

    private MiniVstHostLog? _hostLog;
    public int HostLogScrollOffset { get; private set; }
    public bool HostLogStickToBottom { get; private set; } = true;

    public AudioPickerTarget PickerTarget { get; private set; } = AudioPickerTarget.Input;
    public AudioBackendKind DeviceFilter { get; private set; } = AudioBackendKind.Wasapi;
    public int DeviceScrollOffset { get; private set; }
    public int ModelScrollOffset { get; private set; }
    public IReadOnlyList<AudioDeviceInfo> Devices { get; private set; } = Array.Empty<AudioDeviceInfo>();
    public IReadOnlyList<SdWakaModel> Models { get; private set; } = Array.Empty<SdWakaModel>();
    public AudioDeviceSelection? SelectedInput { get; private set; }
    public AudioDeviceSelection? SelectedOutput { get; private set; }
    public string AsioInputChannels { get; set; } = AsioChannelListEditor.DefaultSelection;
    public string AsioOutputChannels { get; set; } = AsioChannelListEditor.DefaultSelection;
    public AsioDeviceCapabilities? AsioCapabilities { get; private set; }
    public int AsioInputChannelScroll { get; private set; }
    public int AsioOutputChannelScroll { get; private set; }
    public SdWakaModel? SelectedModel { get; private set; }

    /// <summary>MiniVSTHost running without Beatrice (verb only).</summary>
    public bool BeatriceBypassActive { get; private set; }

    public MiniVstHostLoadPhase MiniVstLoadPhase { get; private set; } = MiniVstHostLoadPhase.Idle;

    /// <summary>When true, reverb is active (Bypass 0); when false, bypassed (Bypass 1).</summary>
    public bool ReverbEnabled { get; private set; } = false;

    /// <summary>Wet/time amount 0..1, UI step 0.1.</summary>
    public float ReverbAmount { get; private set; } = 0.5f;

    public WasapiModeKind WasapiMode { get; private set; } = WasapiModeKind.Shared;

    public bool ShowWasapiModePicker =>
        DeviceFilter == AudioBackendKind.Wasapi && !UsesUnifiedAsioDevicePicker;

    public OverlayPlacementSettings Placement { get; private set; } = OverlayPlacementSettings.Default;

    /// <summary>False = discrete circular peek tile; true = full panel (+ settings / main).</summary>
    public bool PanelExpanded { get; private set; }

    /// <summary>0..1 dwell while gaze is locked on the peek dot.</summary>
    public float PeekGazeDwellProgress { get; private set; }

    /// <summary>True when head gaze and panel facing satisfy peek-open thresholds.</summary>
    public bool PeekGazeLocked { get; private set; }

    public event Action? Changed;
    public event Action<SdWakaModel>? ModelActivated;

    public event Action? BeatriceBypassActivated;

    public event Action? BeatriceBypassStopped;

    /// <summary>User pressed Add — host should launch the Beatrice editor flow.</summary>
    public event Action? ModelAddRequested;

    public event Action<SdWakaModel>? ModelAdded;

    /// <summary>Fired only for reverb toggle/amount edits (not every <see cref="Changed"/>).</summary>
    public event Action? ReverbControlChanged;

    public event Action? WristPlacementChanged;

    public static int VisibleDeviceRowsCount => VisibleDeviceRows;

    public static int VisibleHostLogRowsCount => OverlayUiRenderer.VisibleHostLogRows;

    public void AttachHostLog(MiniVstHostLog log) => _hostLog = log;

    public IReadOnlyList<MiniVstHostLogLine> HostLogLines =>
        _hostLog?.Snapshot() ?? Array.Empty<MiniVstHostLogLine>();

    public void SyncMiniVstHostPhase(MiniVstHostLoadPhase phase)
    {
        if (MiniVstLoadPhase == phase)
            return;

        MiniVstLoadPhase = phase;
        if (phase is MiniVstHostLoadPhase.Idle or MiniVstHostLoadPhase.Failed)
            BeatriceBypassActive = false;

        Changed?.Invoke();
    }

    public void Initialize()
    {
        var settings = _settingsStore.Load();
        SelectedInput = settings.Input;
        SelectedOutput = settings.Output;
        AsioInputChannels = AsioChannelListEditor.Coalesce(settings.AsioInputChannels);
        AsioOutputChannels = AsioChannelListEditor.Coalesce(settings.AsioOutputChannels);
        Placement = OverlayPlacementSettings.Coalesce(settings.OverlayPlacement);
        ReverbEnabled = settings.ReverbEnabled;
        ReverbAmount = settings.ReverbAmount;
        WasapiMode = settings.WasapiMode;
        Models = SdWakaSettingsLoader.LoadModels();
        Console.WriteLine("Loaded {0} model(s) from {1}", Models.Count, SdWakaSettingsLoader.SettingsPath);
        EnsureConsistentAudioBackends();
        DeviceFilter = SelectedInput?.Backend ?? SelectedOutput?.Backend ?? AudioBackendKind.Wasapi;
        RefreshAsioCapabilities();
        RefreshDevices();
    }

    public bool UsesUnifiedAsioDevicePicker => DeviceFilter == AudioBackendKind.Asio;

    public bool ShowAsioChannelRows =>
        UsesUnifiedAsioDevicePicker && SelectedInput?.Backend == AudioBackendKind.Asio;

    public bool IsAddingModel =>
        MiniVstLoadPhase == MiniVstHostLoadPhase.AddingModel
        || (_addModelRequested && MiniVstLoadPhase == MiniVstHostLoadPhase.Loading);

    private bool _addModelRequested;

    public bool CanAddModel =>
        SelectedInput is not null
        && SelectedOutput is not null
        && MiniVstLoadPhase is not MiniVstHostLoadPhase.Loading
        && MiniVstLoadPhase is not MiniVstHostLoadPhase.AddingModel;

    public void ToggleAsioInputChannel(int channel)
    {
        var max = AsioCapabilities?.InputChannelCount ?? 0;
        if (max <= 0)
            return;

        AsioInputChannels = AsioChannelListEditor.Toggle(AsioInputChannels, channel, max);
        PersistSettings();
        Changed?.Invoke();
    }

    public void ToggleAsioOutputChannel(int channel)
    {
        var max = AsioCapabilities?.OutputChannelCount ?? 0;
        if (max <= 0)
            return;

        AsioOutputChannels = AsioChannelListEditor.Toggle(AsioOutputChannels, channel, max);
        PersistSettings();
        Changed?.Invoke();
    }

    public void RequestChangeAsioDevice()
    {
        SelectedInput = null;
        SelectedOutput = null;
        AsioCapabilities = null;
        AsioInputChannelScroll = 0;
        AsioOutputChannelScroll = 0;
        Changed?.Invoke();
    }

    public void ScrollAsioInputChannelsBy(int deltaRows)
    {
        var maxScroll = AsioChannelMaxScroll(AsioCapabilities?.InputChannelCount ?? 0);
        var step = deltaRows * OverlayUiRenderer.AsioChannelColumns;
        AsioInputChannelScroll = SnapAsioChannelScroll(AsioInputChannelScroll + step, maxScroll);
        Changed?.Invoke();
    }

    public void ScrollAsioOutputChannelsBy(int deltaRows)
    {
        var maxScroll = AsioChannelMaxScroll(AsioCapabilities?.OutputChannelCount ?? 0);
        var step = deltaRows * OverlayUiRenderer.AsioChannelColumns;
        AsioOutputChannelScroll = SnapAsioChannelScroll(AsioOutputChannelScroll + step, maxScroll);
        Changed?.Invoke();
    }

    private static int SnapAsioChannelScroll(int offset, int maxScroll)
    {
        offset = Clamp(offset, maxScroll);
        if (offset == 0 || offset == maxScroll)
            return offset;

        var cols = OverlayUiRenderer.AsioChannelColumns;
        return (offset / cols) * cols;
    }

    public void ClampAsioInputChannelScroll(int maxScroll) =>
        AsioInputChannelScroll = SnapAsioChannelScroll(AsioInputChannelScroll, maxScroll);

    public void ClampAsioOutputChannelScroll(int maxScroll) =>
        AsioOutputChannelScroll = SnapAsioChannelScroll(AsioOutputChannelScroll, maxScroll);

    private static int AsioChannelMaxScroll(int channelCount)
    {
        var visibleSlots = OverlayUiRenderer.AsioChannelVisibleSlotsForSettingsPanel();
        return Math.Max(0, channelCount - visibleSlots);
    }

    public void ExpandPresentation()
    {
        PanelExpanded = true;
        ResetPeekGazeFeedback();
        Changed?.Invoke();
    }

    public void CollapsePresentation()
    {
        PanelExpanded = false;
        ResetPeekGazeFeedback();
        Changed?.Invoke();
    }

    public void SyncPeekGazeFeedback(float dwellProgress, bool gazeLocked)
    {
        var progress = Math.Clamp(dwellProgress, 0f, 1f);
        if (PeekGazeLocked == gazeLocked && Math.Abs(PeekGazeDwellProgress - progress) < 0.008f)
            return;

        PeekGazeLocked = gazeLocked;
        PeekGazeDwellProgress = progress;
        Changed?.Invoke();
    }

    private void ResetPeekGazeFeedback()
    {
        PeekGazeLocked = false;
        PeekGazeDwellProgress = 0f;
    }

    private void PersistSettings() =>
        _settingsStore.Save(CurrentAudioSettings());

    public AudioSettings CurrentAudioSettings() =>
        new AudioSettings(
                SelectedInput,
                SelectedOutput,
                AsioInputChannels,
                AsioOutputChannels,
                Placement,
                ReverbEnabled,
                ReverbAmount,
                WasapiMode)
            .Normalize();

    public void SetWasapiMode(WasapiModeKind mode)
    {
        if (WasapiMode == mode)
            return;

        WasapiMode = mode;
        PersistSettings();
        Changed?.Invoke();
    }

    public void RequestOpenSettings()
    {
        View = OverlayView.Settings;
        SettingsTab = SettingsTab.Audio;
        PickerTarget = AudioPickerTarget.Input;
        DeviceScrollOffset = 0;
        RefreshDevices();
    }

    public void SetSettingsTab(SettingsTab tab)
    {
        if (SettingsTab == tab)
            return;

        SettingsTab = tab;
        if (tab == SettingsTab.Audio)
            RefreshDevices();
        else
            Changed?.Invoke();
    }

    public void RequestCloseSettings()
    {
        View = OverlayView.Main;
        Changed?.Invoke();
    }

    public void RequestOpenDebug()
    {
        _viewBeforeDebug = View is OverlayView.Debug ? _viewBeforeDebug : View;
        View = OverlayView.Debug;
        SnapHostLogToBottom();
        Changed?.Invoke();
    }

    public void RequestCloseDebug()
    {
        View = _viewBeforeDebug;
        Changed?.Invoke();
    }

    public void ClearHostLog()
    {
        _hostLog?.Clear();
        HostLogScrollOffset = 0;
        HostLogStickToBottom = true;
        Changed?.Invoke();
    }

    public void OnHostLogLineAdded()
    {
        if (HostLogStickToBottom)
            SnapHostLogToBottom();

        if (View == OverlayView.Debug)
            Changed?.Invoke();
    }

    public void ScrollHostLogBy(int delta)
    {
        var maxScroll = Math.Max(0, HostLogDisplayRowCount() - VisibleHostLogRowsCount);
        HostLogScrollOffset = Clamp(HostLogScrollOffset + delta, maxScroll);
        HostLogStickToBottom = HostLogScrollOffset >= maxScroll;
        Changed?.Invoke();
    }

    public void ClampHostLogScroll(int maxScroll)
    {
        HostLogScrollOffset = Clamp(HostLogScrollOffset, maxScroll);
        HostLogStickToBottom = HostLogScrollOffset >= maxScroll;
    }

    private void SnapHostLogToBottom()
    {
        var maxScroll = Math.Max(0, HostLogDisplayRowCount() - VisibleHostLogRowsCount);
        HostLogScrollOffset = maxScroll;
        HostLogStickToBottom = true;
    }

    private int HostLogDisplayRowCount() =>
        HostLogLayout.CountDisplayRows(
            HostLogLines,
            OverlayUiRenderer.HostLogWrapWidthPx,
            OverlayUiRenderer.HostLogMeasureFont);

    public void SetPickerTarget(AudioPickerTarget target)
    {
        PickerTarget = target;
        DeviceScrollOffset = 0;
        RefreshDevices();
    }

    public void SetDeviceFilter(AudioBackendKind filter)
    {
        ClearSelectionsOnOtherBackend(filter);
        DeviceFilter = filter;
        DeviceScrollOffset = 0;
        if (filter == AudioBackendKind.Asio)
            RefreshAsioCapabilities();

        RefreshDevices();
    }

    public void RefreshDevices()
    {
        var direction = UsesUnifiedAsioDevicePicker
            ? AudioDeviceDirection.Output
            : PickerTarget == AudioPickerTarget.Input
                ? AudioDeviceDirection.Input
                : AudioDeviceDirection.Output;

        Devices = AudioDeviceCatalog.ListDevices(direction, DeviceFilter);
        if (SelectedInput?.Backend == AudioBackendKind.Asio)
            RefreshAsioCapabilities();

        Changed?.Invoke();
    }

    public void SelectDevice(AudioDeviceInfo device)
    {
        DeviceFilter = device.Backend;
        var selection = new AudioDeviceSelection(device.Backend, device.Id, device.DisplayName);

        if (device.Backend == AudioBackendKind.Asio)
        {
            SelectedInput = selection;
            SelectedOutput = selection;
            AsioInputChannelScroll = 0;
            AsioOutputChannelScroll = 0;
            RefreshAsioCapabilities();
        }
        else
        {
            if (PickerTarget == AudioPickerTarget.Input)
            {
                if (SelectedOutput?.Backend is { } outBackend && outBackend != device.Backend)
                    SelectedOutput = null;
                SelectedInput = selection;
            }
            else
            {
                if (SelectedInput?.Backend is { } inBackend && inBackend != device.Backend)
                    SelectedInput = null;
                SelectedOutput = selection;
            }
        }

        PersistSettings();
        Changed?.Invoke();
    }

    private void ClearSelectionsOnOtherBackend(AudioBackendKind backend)
    {
        if (SelectedInput?.Backend is { } inBackend && inBackend != backend)
            SelectedInput = null;

        if (SelectedOutput?.Backend is { } outBackend && outBackend != backend)
            SelectedOutput = null;

        if (backend != AudioBackendKind.Asio)
            AsioCapabilities = null;
    }

    private void RefreshAsioCapabilities()
    {
        if (SelectedInput?.Backend != AudioBackendKind.Asio)
        {
            AsioCapabilities = null;
            return;
        }

        AsioCapabilities = AsioDeviceCapabilities.TryQuery(SelectedInput.DeviceId);
        if (AsioCapabilities is null)
            return;

        AsioInputChannels = AsioChannelListEditor.ClampToDevice(
            AsioInputChannels,
            AsioCapabilities.InputChannelCount);
        AsioOutputChannels = AsioChannelListEditor.ClampToDevice(
            AsioOutputChannels,
            AsioCapabilities.OutputChannelCount);
    }

    private void EnsureConsistentAudioBackends()
    {
        if (SelectedInput?.Backend is not { } inBackend
            || SelectedOutput?.Backend is not { } outBackend
            || inBackend == outBackend)
            return;

        Console.WriteLine(
            "Audio settings had mixed backends ({0} in, {1} out); clearing output.",
            inBackend,
            outBackend);
        SelectedOutput = null;
        PersistSettings();
    }

    public void ReloadModels()
    {
        Models = SdWakaSettingsLoader.LoadModels();
        Changed?.Invoke();
    }

    public void RequestAddModel()
    {
        if (!CanAddModel)
            return;

        _addModelRequested = true;
        ModelAddRequested?.Invoke();
    }

    public void NotifyModelAddSessionStarted()
    {
        _addModelRequested = false;
        Changed?.Invoke();
    }

    public void NotifyModelAddSessionEnded()
    {
        _addModelRequested = false;
        Changed?.Invoke();
    }

    public void OnModelAdded(SdWakaModel model)
    {
        ReloadModels();
        SelectedModel = model;
        ModelAdded?.Invoke(model);
        Changed?.Invoke();
    }

    public void SelectModel(SdWakaModel model)
    {
        if (IsAddingModel)
            return;

        BeatriceBypassActive = false;
        SelectedModel = model;
        Console.WriteLine("Selected model: {0} (slot {1})", model.Name, model.OriginalSlot);
        ModelActivated?.Invoke(model);
        Changed?.Invoke();
    }

    public void ToggleBeatriceBypass()
    {
        if (IsAddingModel)
            return;

        if (BeatriceBypassActive)
        {
            BeatriceBypassActive = false;
            Console.WriteLine("Beatrice bypass: off — stopping MiniVSTHost.");
            BeatriceBypassStopped?.Invoke();
        }
        else
        {
            BeatriceBypassActive = true;
            SelectedModel = null;
            Console.WriteLine("Beatrice bypass: on — MiniVSTHost without Beatrice.");
            BeatriceBypassActivated?.Invoke();
        }

        Changed?.Invoke();
    }

    public int ModelGridItemCount() => Models.Count + 1;

    public void ToggleReverb()
    {
        ReverbEnabled = !ReverbEnabled;
        PersistSettings();
        Changed?.Invoke();
        ReverbControlChanged?.Invoke();
    }

    /// <param name="normalized">0..1 from slider geometry; snapped to 0.1 steps.</param>
    public void SetReverbAmountFromNormalized(float normalized)
    {
        var snapped = SnapReverbAmount(Math.Clamp(normalized, 0f, 1f));
        if (Math.Abs(snapped - ReverbAmount) < 0.001f)
            return;

        ReverbAmount = snapped;
        PersistSettings();
        Changed?.Invoke();
        ReverbControlChanged?.Invoke();
    }

    public void BumpReverbAmount(float delta)
    {
        var snapped = SnapReverbAmount(Math.Clamp(ReverbAmount + delta, 0f, 1f));
        if (Math.Abs(snapped - ReverbAmount) < 0.001f)
            return;

        ReverbAmount = snapped;
        PersistSettings();
        Changed?.Invoke();
        ReverbControlChanged?.Invoke();
    }

    private static float SnapReverbAmount(float value) => MathF.Round(value * 10f) / 10f;

    public void ResetWristPanelPlacementToDefaults()
    {
        Placement = OverlayPlacementSettings.Default.Clamped();
        PersistSettings();
        Changed?.Invoke();
        WristPlacementChanged?.Invoke();
    }

    public void BumpPlacementXm(float deltaMm) =>
        SetPlacement(Placement with { Xm = Placement.Xm + deltaMm / 1000f });

    public void BumpPlacementYm(float deltaMm) =>
        SetPlacement(Placement with { Ym = Placement.Ym + deltaMm / 1000f });

    public void BumpPlacementZm(float deltaMm) =>
        SetPlacement(Placement with { Zm = Placement.Zm + deltaMm / 1000f });

    public void BumpPlacementPitch(float deltaDeg) =>
        SetPlacement(Placement with { PitchDeg = Placement.PitchDeg + deltaDeg });

    public void BumpPlacementYaw(float deltaDeg) =>
        SetPlacement(Placement with { YawDeg = Placement.YawDeg + deltaDeg });

    public void BumpPlacementRoll(float deltaDeg) =>
        SetPlacement(Placement with { RollDeg = Placement.RollDeg + deltaDeg });

    private void SetPlacement(OverlayPlacementSettings next)
    {
        Placement = next.Clamped();
        PersistSettings();
        Changed?.Invoke();
        WristPlacementChanged?.Invoke();
    }

    public AudioDeviceSelection? SelectedForCurrentPicker() =>
        UsesUnifiedAsioDevicePicker
            ? SelectedInput
            : PickerTarget == AudioPickerTarget.Input
                ? SelectedInput
                : SelectedOutput;

    public void ScrollDevicesBy(int delta)
    {
        DeviceScrollOffset = Clamp(DeviceScrollOffset + delta, Math.Max(0, Devices.Count - VisibleDeviceRows));
        Changed?.Invoke();
    }

    public void ScrollModelsBy(int delta)
    {
        ModelScrollOffset = Clamp(ModelScrollOffset + delta, Math.Max(0, ModelPageCount() - 1));
        Changed?.Invoke();
    }

    public void ScrollByWheel(float scrollDelta)
    {
        if (!PanelExpanded)
            return;

        var steps = scrollDelta > 0 ? -1 : 1;
        if (View == OverlayView.Debug)
            ScrollHostLogBy(steps);
        else if (View == OverlayView.Settings && SettingsTab == SettingsTab.Audio)
        {
            if (ShowAsioChannelRows)
                ScrollAsioInputChannelsBy(steps);
            else
                ScrollDevicesBy(steps);
        }
        else if (View == OverlayView.Main)
            ScrollModelsBy(steps);
    }

    public void ClampDeviceScroll(int maxScroll) => DeviceScrollOffset = Clamp(DeviceScrollOffset, maxScroll);

    public void ClampModelScroll(int maxPage) => ModelScrollOffset = Clamp(ModelScrollOffset, maxPage);

    public int ModelPageCount()
    {
        var perPage = OverlayUiRenderer.ModelColumns * OverlayUiRenderer.VisibleModelRows;
        var total = ModelGridItemCount();
        if (total <= 0 || perPage <= 0)
            return 1;

        return (int)Math.Ceiling(total / (double)perPage);
    }

    private static int Clamp(int offset, int maxScroll) => Math.Clamp(offset, 0, maxScroll);
}
