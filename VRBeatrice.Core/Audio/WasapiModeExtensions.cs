namespace VRBeatrice.Core.Audio;

internal static class WasapiModeExtensions
{
    public static string ToHostArgument(this WasapiModeKind mode) => mode switch
    {
        WasapiModeKind.Shared => "shared",
        WasapiModeKind.Exclusive => "exclusive",
        WasapiModeKind.LowLatency => "low-latency",
        _ => "shared",
    };

    public static string Label(this WasapiModeKind mode) => mode switch
    {
        WasapiModeKind.Shared => "Shared",
        WasapiModeKind.Exclusive => "Exclusive",
        WasapiModeKind.LowLatency => "Low latency",
        _ => mode.ToString(),
    };
}
