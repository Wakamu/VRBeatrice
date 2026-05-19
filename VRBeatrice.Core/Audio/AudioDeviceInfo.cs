namespace VRBeatrice.Core.Audio;

internal sealed record AudioDeviceInfo(
    AudioBackendKind Backend,
    string Id,
    string DisplayName)
{
    public string BackendLabel => Backend switch
    {
        AudioBackendKind.Wasapi => "WASAPI",
        AudioBackendKind.Asio => "ASIO",
        _ => Backend.ToString(),
    };
}
