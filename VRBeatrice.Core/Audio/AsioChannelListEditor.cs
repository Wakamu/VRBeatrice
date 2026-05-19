namespace VRBeatrice.Core.Audio;

/// <summary>Comma-separated 1-based channel indices for UI; 0-based list for MiniVSTHost.</summary>
internal static class AsioChannelListEditor
{
    public const int MinChannel = 1;
    public const string DefaultSelection = "1,2";

    public static IReadOnlyList<int> ParseSelected(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return Array.Empty<int>();

        var channels = new SortedSet<int>();
        foreach (var part in value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part, System.Globalization.NumberStyles.Integer, null, out var n))
                continue;

            if (n >= MinChannel)
                channels.Add(n);
        }

        return channels.ToArray();
    }

    public static string Format(IEnumerable<int> channels)
    {
        var list = channels
            .Where(c => c >= MinChannel)
            .Distinct()
            .OrderBy(c => c)
            .ToArray();

        return list.Length == 0 ? DefaultSelection : string.Join(",", list);
    }

    public static bool IsSelected(string? value, int channel) =>
        ParseSelected(value).Contains(channel);

    public static string Toggle(string? current, int channel, int maxChannel)
    {
        if (channel < MinChannel || channel > maxChannel)
            return Coalesce(current);

        var selected = new SortedSet<int>(ParseSelected(current));
        if (selected.Contains(channel))
        {
            if (selected.Count <= 1)
                return Format(selected);

            selected.Remove(channel);
        }
        else
        {
            selected.Add(channel);
        }

        return Format(selected);
    }

    public static string ClampToDevice(string? value, int maxChannel)
    {
        if (maxChannel <= 0)
            return DefaultSelection;

        var clamped = ParseSelected(value)
            .Where(c => c <= maxChannel)
            .ToArray();

        if (clamped.Length == 0)
            return Format(DefaultChannelsForCount(maxChannel));

        return Format(clamped);
    }

    /// <summary>UI is 1-based; MiniVSTHost expects 0-based indices.</summary>
    public static string ToHostChannelString(string? uiChannels)
    {
        var selected = ParseSelected(uiChannels);
        if (selected.Count == 0)
            return "0,1";

        return string.Join(",", selected.Select(c => (c - MinChannel).ToString()));
    }

    public static string Coalesce(string? value) =>
        string.IsNullOrWhiteSpace(value) ? DefaultSelection : value.Trim();

    private static IEnumerable<int> DefaultChannelsForCount(int maxChannel)
    {
        if (maxChannel >= 2)
        {
            yield return 1;
            yield return 2;
        }
        else if (maxChannel >= 1)
        {
            yield return 1;
        }
    }
}
