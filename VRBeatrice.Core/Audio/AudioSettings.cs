namespace VRBeatrice.Core.Audio;

internal sealed record AudioSettings(
    AudioDeviceSelection? Input,
    AudioDeviceSelection? Output,
    string? AsioInputChannels,
    string? AsioOutputChannels,
    OverlayPlacementSettings? OverlayPlacement = null,
    bool ReverbEnabled = false,
    float ReverbAmount = 0.5f,
    WasapiModeKind WasapiMode = WasapiModeKind.Shared)
{
    public static AudioSettings Empty { get; } = new(null, null, null, null, null);

    public AudioSettings Normalize() =>
        new(
            Input,
            Output,
            CoalesceChannels(AsioInputChannels),
            CoalesceChannels(AsioOutputChannels),
            OverlayPlacementSettings.Coalesce(OverlayPlacement),
            ReverbEnabled,
            ClampReverbAmount(ReverbAmount),
            WasapiMode);

    private static string? CoalesceChannels(string? channels) =>
        AsioChannelListEditor.Coalesce(channels);

    private static float ClampReverbAmount(float amount) =>
        Math.Clamp(MathF.Round(amount * 10f) / 10f, 0f, 1f);
}
