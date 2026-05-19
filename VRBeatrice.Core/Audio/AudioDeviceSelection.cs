namespace VRBeatrice.Core.Audio;

internal sealed record AudioDeviceSelection(
    AudioBackendKind Backend,
    string DeviceId,
    string DisplayName)
{
    public string BackendLabel => Backend switch
    {
        AudioBackendKind.Wasapi => "WASAPI",
        AudioBackendKind.Asio => "ASIO",
        _ => Backend.ToString(),
    };
}
