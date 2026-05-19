namespace VRBeatrice.Core.Audio;

internal sealed record MiniVstHostLogLine(DateTime Utc, string Stream, string Text)
{
    public string DisplayText => $"[{Utc.ToLocalTime():HH:mm:ss}] [{Stream}] {Text}";
}
