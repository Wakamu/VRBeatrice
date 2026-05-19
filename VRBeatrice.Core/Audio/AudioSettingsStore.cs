using System.Text.Json;
using System.Text.Json.Serialization;

namespace VRBeatrice.Core.Audio;

internal sealed class AudioSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly string _path;
    private readonly string _legacyInputPath;

    public AudioSettingsStore()
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VRBeatrice");
        Directory.CreateDirectory(folder);
        _path = Path.Combine(folder, "audio-settings.json");
        _legacyInputPath = Path.Combine(folder, "audio-input.json");
    }

    public AudioSettings Load()
    {
        if (File.Exists(_path))
        {
            try
            {
                var json = File.ReadAllText(_path);
                return (JsonSerializer.Deserialize<AudioSettings>(json, JsonOptions) ?? AudioSettings.Empty).Normalize();
            }
            catch (Exception)
            {
                return AudioSettings.Empty.Normalize();
            }
        }

        return LoadLegacyInputOnly();
    }

    public void Save(AudioSettings settings)
    {
        var json = JsonSerializer.Serialize(settings.Normalize(), JsonOptions);
        File.WriteAllText(_path, json);
    }

    private AudioSettings LoadLegacyInputOnly()
    {
        if (!File.Exists(_legacyInputPath))
            return AudioSettings.Empty.Normalize();

        try
        {
            var json = File.ReadAllText(_legacyInputPath);
            var legacy = JsonSerializer.Deserialize<LegacyAudioInputSelection>(json, JsonOptions);
            if (legacy is null)
                return AudioSettings.Empty.Normalize();

            var input = new AudioDeviceSelection(legacy.Backend, legacy.DeviceId, legacy.DisplayName);
            var settings = new AudioSettings(input, null, null, null).Normalize();
            Save(settings);
            return settings;
        }
        catch (Exception)
        {
            return AudioSettings.Empty.Normalize();
        }
    }

    private sealed record LegacyAudioInputSelection(
        AudioBackendKind Backend,
        string DeviceId,
        string DisplayName);
}
