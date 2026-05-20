using System.Diagnostics;
using System.Text;
using VRBeatrice.Core;
using VRBeatrice.Core.Models;

namespace VRBeatrice.Core.Audio;

internal sealed class MiniVstHostLauncher : IDisposable
{
    private static MiniVstHostLauncher? _active;

    private readonly object _gate = new();
    private Process? _process;
    private EventHandler? _exitedHandler;
    private CancellationTokenSource? _readerCts;
    private bool _readyEmitted;
    private int? _addModelSlot;
    private string? _addModelPendingName;

    internal static string ChunkDirectory =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "VRBeatrice",
            "chunks");

    /// <summary>Fired on any <see cref="LoadPhase"/> change (may be from a background thread).</summary>
    public event Action? LoadStatusChanged;

    /// <summary>Fired after a new model chunk was saved and registered.</summary>
    public event Action<SdWakaModel>? ModelAdded;

    /// <summary>Fired when the user cancels the editor (<c>Save|slot|NaN</c>).</summary>
    public event Action? ModelAddCancelled;

    public MiniVstHostLoadPhase LoadPhase { get; private set; } = MiniVstHostLoadPhase.Idle;

    public MiniVstHostLog Log { get; } = new();

    public bool IsAddModelSession => _addModelSlot is not null;

    internal MiniVstHostLauncher() => _active = this;

    internal static void StopActiveOnProcessExit()
    {
        var launcher = Interlocked.Exchange(ref _active, null);
        launcher?.StopForShutdown();
    }

    internal static void ReleaseForAsioProbe()
    {
        var launcher = _active;
        if (launcher is null)
            return;

        lock (launcher._gate)
        {
            if (launcher._process is null)
                return;

            launcher.StopExistingUnlocked();
            launcher.ClearAddModelSessionUnlocked();
            launcher.SetPhase(MiniVstHostLoadPhase.Idle);
        }
    }

    internal static bool TryGetExePath(out string exePath)
    {
        exePath = Path.Combine(AppContext.BaseDirectory, "MiniVSTHost.exe");
        return File.Exists(exePath);
    }

    public void ActivateModel(SdWakaModel model, AudioSettings audio)
    {
        if (!TryGetExePath(out var exePath))
        {
            Console.Error.WriteLine("MiniVSTHost.exe not found next to this app ({0}).", AppContext.BaseDirectory);
            SetPhase(MiniVstHostLoadPhase.Failed);
            return;
        }

        if (audio.Input is null || audio.Output is null)
        {
            Console.Error.WriteLine("Select audio input and output in Settings before starting a model.");
            SetPhase(MiniVstHostLoadPhase.Failed);
            return;
        }

        try
        {
            ClearAddModelSession();
            var psi = BuildPlaybackStartInfo(model, audio, exePath);
            SetPhase(MiniVstHostLoadPhase.Loading);
            Launch(psi, showHostWindow: false);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Failed to launch MiniVSTHost: {0}", ex.Message);
            SetPhase(MiniVstHostLoadPhase.Failed);
        }
    }

    /// <summary>MiniVSTHost with verb only (no Beatrice plug-in or model chunk).</summary>
    public void ActivateBypass(AudioSettings audio)
    {
        if (!TryGetExePath(out var exePath))
        {
            Console.Error.WriteLine("MiniVSTHost.exe not found next to this app ({0}).", AppContext.BaseDirectory);
            SetPhase(MiniVstHostLoadPhase.Failed);
            return;
        }

        if (audio.Input is null || audio.Output is null)
        {
            Console.Error.WriteLine("Select audio input and output in Settings before starting bypass.");
            SetPhase(MiniVstHostLoadPhase.Failed);
            return;
        }

        try
        {
            ClearAddModelSession();
            var psi = BuildBypassPlaybackStartInfo(audio, exePath);
            SetPhase(MiniVstHostLoadPhase.Loading);
            Launch(psi, showHostWindow: false);
            Console.WriteLine("MiniVSTHost: bypass mode (verb only, no Beatrice).");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Failed to launch MiniVSTHost bypass: {0}", ex.Message);
            SetPhase(MiniVstHostLoadPhase.Failed);
        }
    }

    public void StopPlayback()
    {
        lock (_gate)
        {
            StopExistingUnlocked();
            ClearAddModelSessionUnlocked();
        }

        SetPhase(MiniVstHostLoadPhase.Idle);
    }

    public void BeginAddModel(AudioSettings audio, IReadOnlyList<SdWakaModel> existingModels)
    {
        if (!TryGetExePath(out var exePath))
        {
            Console.Error.WriteLine("MiniVSTHost.exe not found next to this app ({0}).", AppContext.BaseDirectory);
            SetPhase(MiniVstHostLoadPhase.Failed);
            return;
        }

        if (audio.Input is null || audio.Output is null)
        {
            Console.Error.WriteLine("Select audio input and output in Settings before adding a model.");
            SetPhase(MiniVstHostLoadPhase.Failed);
            return;
        }

        try
        {
            var slot = SdWakaSettingsLoader.AllocateNextSlot(existingModels);
            _addModelSlot = slot;
            _addModelPendingName = null;

            var psi = BuildAddModelStartInfo(audio, exePath);
            SetPhase(MiniVstHostLoadPhase.Loading);
            Launch(psi, showHostWindow: true);
            Console.WriteLine("Add model: allocated slot {0}, launching Beatrice editor host.", slot);
        }
        catch (Exception ex)
        {
            ClearAddModelSession();
            Console.Error.WriteLine("Failed to launch MiniVSTHost for add model: {0}", ex.Message);
            SetPhase(MiniVstHostLoadPhase.Failed);
        }
    }

    private void SetPhase(MiniVstHostLoadPhase phase)
    {
        lock (_gate)
        {
            if (LoadPhase == phase)
                return;
            LoadPhase = phase;
        }

        LoadStatusChanged?.Invoke();
    }

    private ProcessStartInfo BuildPlaybackStartInfo(SdWakaModel model, AudioSettings audio, string exePath)
    {
        var psi = CreateBaseStartInfo(exePath, showHostWindow: false);
        AppendAudioArguments(psi, audio);

        Directory.CreateDirectory(ChunkDirectory);
        var chunkFile = Path.Combine(ChunkDirectory, $"{model.OriginalSlot}.bin");

        psi.ArgumentList.Add("--plugin");
        psi.ArgumentList.Add(Path.Combine("plugins", "beatrice.vst3"));
        psi.ArgumentList.Add("--chunk");
        psi.ArgumentList.Add(chunkFile);
        psi.ArgumentList.Add("--plugin");
        psi.ArgumentList.Add(Path.Combine("plugins", "verb.vst3"));
        psi.ArgumentList.Add("--chunk");
        psi.ArgumentList.Add("verb.bin");
        AppendHostTuningArguments(psi);
        return psi;
    }

    private const float BypassPlaybackGain = 0.5f;

    private static ProcessStartInfo BuildBypassPlaybackStartInfo(AudioSettings audio, string exePath)
    {
        var psi = CreateBaseStartInfo(exePath, showHostWindow: false);
        AppendAudioArguments(psi, audio);
        psi.ArgumentList.Add("--plugin");
        psi.ArgumentList.Add(Path.Combine("plugins", "verb.vst3"));
        psi.ArgumentList.Add("--chunk");
        psi.ArgumentList.Add("verb.bin");
        AppendHostTuningArguments(psi, BypassPlaybackGain);
        return psi;
    }

    private ProcessStartInfo BuildAddModelStartInfo(AudioSettings audio, string exePath)
    {
        var psi = CreateBaseStartInfo(exePath, showHostWindow: true);
        AppendAudioArguments(psi, audio);
        psi.ArgumentList.Add("--plugin");
        psi.ArgumentList.Add(Path.Combine("plugins", "beatrice.vst3"));
        AppendHostTuningArguments(psi);
        return psi;
    }

    private static ProcessStartInfo CreateBaseStartInfo(string exePath, bool showHostWindow)
    {
        var baseDir = AppContext.BaseDirectory;
        var beatricePlugin = Path.Combine(baseDir, "plugins", "beatrice.vst3");
        if (!File.Exists(beatricePlugin) && !Directory.Exists(beatricePlugin))
            Console.Error.WriteLine("VST plug-in not found: {0}", beatricePlugin);

        return new ProcessStartInfo
        {
            FileName = exePath,
            WorkingDirectory = baseDir,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = !showHostWindow,
        };
    }

    private static void AppendAudioArguments(ProcessStartInfo psi, AudioSettings audio)
    {
        var inDev = audio.Input!;
        var outDev = audio.Output!;

        if (inDev.Backend != outDev.Backend)
        {
            throw new InvalidOperationException(
                "Input and output must use the same backend (both WASAPI or both ASIO).");
        }

        if (inDev.Backend == AudioBackendKind.Wasapi)
        {
            psi.ArgumentList.Add("--use-wasapi");
            psi.ArgumentList.Add("--wasapi-mode");
            psi.ArgumentList.Add(audio.WasapiMode.ToHostArgument());
            psi.ArgumentList.Add("--wasapi-in");
            psi.ArgumentList.Add(AudioDeviceName(inDev));
            psi.ArgumentList.Add("--wasapi-out");
            psi.ArgumentList.Add(AudioDeviceName(outDev));
        }
        else
        {
            psi.ArgumentList.Add("--asio-in");
            psi.ArgumentList.Add(AudioDeviceName(inDev));
            psi.ArgumentList.Add("--asio-out");
            psi.ArgumentList.Add(AudioDeviceName(outDev));
            psi.ArgumentList.Add("--in-ch");
            psi.ArgumentList.Add(audio.AsioChannelStringForHost(isInput: true));
            psi.ArgumentList.Add("--out-ch");
            psi.ArgumentList.Add(audio.AsioChannelStringForHost(isInput: false));
        }
    }

    private static void AppendHostTuningArguments(ProcessStartInfo psi, float gain = 1f)
    {
        psi.ArgumentList.Add("--sr");
        psi.ArgumentList.Add("48000");
        psi.ArgumentList.Add("--block");
        psi.ArgumentList.Add("512");
        psi.ArgumentList.Add("--gain");
        psi.ArgumentList.Add(gain.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
    }

    private static string AudioDeviceName(AudioDeviceSelection d)
    {
        var name = string.IsNullOrWhiteSpace(d.DisplayName) ? null : d.DisplayName.Trim();
        if (!string.IsNullOrEmpty(name))
            return name;

        var idFallback = string.IsNullOrWhiteSpace(d.DeviceId) ? string.Empty : d.DeviceId.Trim();
        return idFallback;
    }

    private void Launch(ProcessStartInfo psi, bool showHostWindow)
    {
        psi.CreateNoWindow = !showHostWindow;

        Process proc;
        lock (_gate)
        {
            StopExistingUnlocked();

            proc = Process.Start(psi)
                ?? throw new InvalidOperationException("Process.Start returned null.");
            _process = proc;
            _readyEmitted = false;

            _exitedHandler ??= (_, _) => HandleProcessExited();
            proc.EnableRaisingEvents = true;
            proc.Exited += _exitedHandler;
        }

        StartStreamReaders(proc);
        ProcessJobScope.TryAssignProcess(proc);

        var quoted = string.Join(" ", psi.ArgumentList.Select(QuoteArg));
        var launchLine = $"PID {proc.Id}: {Path.GetFileName(psi.FileName)} {quoted}";
        Console.WriteLine("MiniVSTHost {0}", launchLine);
        Log.Append("host", launchLine);
    }

    private void StartStreamReaders(Process proc)
    {
        _readerCts?.Cancel();
        _readerCts?.Dispose();
        _readerCts = new CancellationTokenSource();
        var token = _readerCts.Token;

        _ = Task.Run(() => ReadHostStream(proc.StandardOutput, "stdout", token), token);
        _ = Task.Run(() => ReadHostStream(proc.StandardError, "stderr", token), token);
    }

    private void ReadHostStream(StreamReader reader, string streamName, CancellationToken token)
    {
        var pending = new StringBuilder();
        var buffer = new char[512];

        try
        {
            while (!token.IsCancellationRequested)
            {
                var read = reader.Read(buffer, 0, buffer.Length);
                if (read <= 0)
                    break;

                pending.Append(buffer, 0, read);
                DrainHostText(pending, streamName, flushIncomplete: false);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("MiniVSTHost {0} read failed: {1}", streamName, ex.Message);
        }
        finally
        {
            DrainHostText(pending, streamName, flushIncomplete: true);
        }
    }

    private void DrainHostText(StringBuilder pending, string streamName, bool flushIncomplete)
    {
        while (TryTakeLine(pending, out var line))
            HandleHostText(line, streamName);

        if (!flushIncomplete || pending.Length == 0)
            return;

        var tail = pending.ToString();
        pending.Clear();
        Console.WriteLine("MiniVSTHost[{0}] tail: {1}", streamName, tail);
        HandleHostText(tail, streamName);
    }

    private static bool TryTakeLine(StringBuilder pending, out string line)
    {
        for (var i = 0; i < pending.Length; i++)
        {
            if (pending[i] is not ('\r' or '\n'))
                continue;

            line = pending.ToString(0, i).Trim();
            var remove = 1;
            if (pending[i] == '\r' && i + 1 < pending.Length && pending[i + 1] == '\n')
                remove = 2;

            pending.Remove(0, i + remove);
            return true;
        }

        line = string.Empty;
        return false;
    }

    private void HandleHostText(string text, string streamName)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        Log.Append(streamName, text);
        Console.WriteLine("MiniVSTHost[{0}]: {1}", streamName, text);

        foreach (var signal in MiniVstHostStdoutSignals.ParseChunk(text))
            DispatchHostSignal(signal);
    }

    private void DispatchHostSignal(MiniVstHostStdoutSignals.Signal signal)
    {
        switch (signal.Kind)
        {
            case MiniVstHostStdoutSignals.Kind.Ready:
                OnReadySignal();
                break;
            case MiniVstHostStdoutSignals.Kind.Save:
                if (MiniVstHostStdoutSignals.IsEditorCancelSave(signal.ModelName))
                    Console.WriteLine("MiniVSTHost signal: Save|{0}|NaN (cancel)", signal.Slot);
                else
                    Console.WriteLine("MiniVSTHost signal: Save|{0}|{1}", signal.Slot, signal.ModelName);
                OnSaveLine(signal.Slot, signal.ModelName!);
                break;
            case MiniVstHostStdoutSignals.Kind.Saved:
                Console.WriteLine("MiniVSTHost signal: Saved");
                OnSavedLine();
                break;
        }
    }

    private void OnReadySignal()
    {
        int? addSlot;
        var fire = false;

        lock (_gate)
        {
            if (_readyEmitted || _process is null)
                return;

            _readyEmitted = true;
            addSlot = _addModelSlot;
            fire = true;
        }

        if (!fire)
            return;

        if (addSlot is int slot)
        {
            SetPhase(MiniVstHostLoadPhase.AddingModel);
            MiniVstHostPipeClient.OpenModelEditor(slot);
            return;
        }

        SetPhase(MiniVstHostLoadPhase.Ready);
    }

    private void OnSaveLine(int slot, string modelName)
    {
        if (MiniVstHostStdoutSignals.IsEditorCancelSave(modelName))
        {
            Console.WriteLine("Add model: user cancelled editor for slot {0}.", slot);
            CancelAddModelSession();
            return;
        }

        int? expectedSlot;
        lock (_gate)
        {
            expectedSlot = _addModelSlot;
            if (expectedSlot is null)
            {
                Console.Error.WriteLine("Add model: Save|{0}|{1} ignored (no active add session).", slot, modelName);
                return;
            }

            if (slot != expectedSlot.Value)
            {
                Console.Error.WriteLine(
                    "Add model: ignoring Save|{0}|{1} (expected slot {2}).",
                    slot,
                    modelName,
                    expectedSlot.Value);
                return;
            }

            _addModelPendingName = modelName;
        }

        Directory.CreateDirectory(ChunkDirectory);
        var chunkPath = Path.Combine(ChunkDirectory, $"{slot}.bin");
        Console.WriteLine("Add model: Save received for slot {0} ({1}), requesting chunk → {2}", slot, modelName, chunkPath);
        MiniVstHostPipeClient.RequestSaveChunk(chunkPath);
    }

    private void OnSavedLine()
    {
        int slot;
        string name;

        lock (_gate)
        {
            if (_addModelSlot is not int s || string.IsNullOrWhiteSpace(_addModelPendingName))
            {
                Console.Error.WriteLine("Add model: unexpected Saved line (no pending save).");
                return;
            }

            slot = s;
            name = _addModelPendingName;
        }

        if (!TryCompleteAddModelAfterSaved(slot, name))
            SetPhase(MiniVstHostLoadPhase.Failed);
    }

    private bool TryCompleteAddModelAfterSaved(int slot, string name)
    {
        var chunkPath = Path.Combine(ChunkDirectory, $"{slot}.bin");
        if (!File.Exists(chunkPath))
            Console.Error.WriteLine("Add model: chunk not found at {0} after Saved.", chunkPath);

        if (!SdWakaSettingsLoader.TryAddModel(name, slot))
        {
            Console.Error.WriteLine("Add model: failed to register '{0}' in sd_waka_settings.json.", name);
            return false;
        }

        Console.WriteLine("Add model: completed slot {0} ({1}).", slot, name);
        var model = new SdWakaModel(name, slot);
        StopHostAfterAddCompleted();
        SetPhase(MiniVstHostLoadPhase.Idle);
        ModelAdded?.Invoke(model);
        return true;
    }

    private void CancelAddModelSession()
    {
        lock (_gate)
            ClearAddModelSessionUnlocked();

        StopHostAfterAddCompleted();
        SetPhase(MiniVstHostLoadPhase.Idle);
        ModelAddCancelled?.Invoke();
    }

    private void StopHostAfterAddCompleted()
    {
        lock (_gate)
            StopExistingUnlocked();
    }

    private void ClearAddModelSession() =>
        ClearAddModelSessionUnlocked();

    private void ClearAddModelSessionUnlocked()
    {
        _addModelSlot = null;
        _addModelPendingName = null;
    }

    private void HandleProcessExited()
    {
        bool wasReady;
        bool wasAdding;
        string? pendingName;
        int? pendingSlot;

        lock (_gate)
        {
            if (_process is null)
                return;

            var proc = _process;

            _readerCts?.Cancel();

            DetachHandlers(proc);

            wasReady = _readyEmitted;
            wasAdding = _addModelSlot is not null;
            pendingSlot = _addModelSlot;
            pendingName = _addModelPendingName;

            try
            {
                proc.Dispose();
            }
            catch
            {
            }

            var exitCode = proc.HasExited ? proc.ExitCode : -1;
            _process = null;
            _readyEmitted = false;
            ClearAddModelSessionUnlocked();
            Log.Append("host", $"Process exited (code {exitCode})");
        }

        // Host may exit right after printing Saved on the same stream as "0".
        if (pendingSlot is int slot
            && !string.IsNullOrWhiteSpace(pendingName)
            && TryCompleteAddModelAfterSaved(slot, pendingName))
            return;

        if (wasAdding && !wasReady)
            SetPhase(MiniVstHostLoadPhase.Failed);
        else
            SetPhase(wasReady ? MiniVstHostLoadPhase.Idle : MiniVstHostLoadPhase.Failed);
    }

    private void DetachHandlers(Process? proc)
    {
        if (proc is null)
            return;

        if (_exitedHandler is not null)
            proc.Exited -= _exitedHandler;
    }

    private static string QuoteArg(string a)
    {
        if (a.Contains('"'))
            return "\"" + a.Replace("\"", "\\\"") + "\"";

        return a.Contains(' ') ? "\"" + a + "\"" : a;
    }

    private void StopExistingUnlocked()
    {
        var proc = _process;
        if (proc is null)
            return;

        try
        {
            _readerCts?.Cancel();

            DetachHandlers(proc);

            if (!proc.HasExited)
            {
                proc.Kill(entireProcessTree: true);
                proc.WaitForExit(8000);
            }
        }
        catch (InvalidOperationException)
        {
        }
        finally
        {
            try
            {
                proc.Dispose();
            }
            catch
            {
            }

            _process = null;
            _readyEmitted = false;
        }
    }

    public void Dispose()
    {
        if (ReferenceEquals(_active, this))
            Interlocked.CompareExchange(ref _active, null, this);

        StopForShutdown();
    }

    private void StopForShutdown()
    {
        lock (_gate)
        {
            StopExistingUnlocked();
            ClearAddModelSessionUnlocked();
            LoadPhase = MiniVstHostLoadPhase.Idle;
        }

        LoadStatusChanged?.Invoke();
    }
}
