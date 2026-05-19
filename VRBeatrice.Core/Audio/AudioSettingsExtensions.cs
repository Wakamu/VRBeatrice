namespace VRBeatrice.Core.Audio;

internal static class AudioSettingsExtensions
{
    /// <summary>0-based channel indices for <c>MiniVSTHost.exe</c> (<c>--in-ch</c> / <c>--out-ch</c>).</summary>
    public static string AsioChannelStringForHost(this AudioSettings settings, bool isInput)
    {
        var value = isInput ? settings.AsioInputChannels : settings.AsioOutputChannels;
        return AsioChannelListEditor.ToHostChannelString(value);
    }
}
