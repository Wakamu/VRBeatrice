using System.Text.RegularExpressions;

namespace VRBeatrice.Core.Audio;

/// <summary>Lines MiniVSTHost prints to stdout/stderr (same channel as the startup <c>0</c>).</summary>
internal static partial class MiniVstHostStdoutSignals
{
    internal enum Kind
    {
        None,
        Ready,
        Save,
        Saved,
    }

    internal readonly record struct Signal(Kind Kind, int Slot = 0, string? ModelName = null);

    [GeneratedRegex(@"Save\|(\d+)\|([^\r\n]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SaveLineRegex();

    [GeneratedRegex(@"\bSaved\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SavedTokenRegex();

    public static IEnumerable<Signal> ParseLine(string? rawLine)
    {
        if (string.IsNullOrWhiteSpace(rawLine))
            yield break;

        var text = Normalize(rawLine);
        foreach (var signal in ParseNormalizedText(text))
            yield return signal;
    }

    public static IEnumerable<Signal> ParseChunk(string? data)
    {
        if (string.IsNullOrWhiteSpace(data))
            yield break;

        if (data.Contains('\n') || data.Contains('\r'))
        {
            foreach (var line in data.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                foreach (var signal in ParseLine(line))
                    yield return signal;
            }

            yield break;
        }

        foreach (var signal in ParseLine(data))
            yield return signal;
    }

    private static IEnumerable<Signal> ParseNormalizedText(string text)
    {
        if (text == "0")
            yield return new Signal(Kind.Ready);

        foreach (var save in ExtractSaveSignals(text))
            yield return save;

        if (SavedTokenRegex().IsMatch(text))
            yield return new Signal(Kind.Saved);
    }

    private static IEnumerable<Signal> ExtractSaveSignals(string text)
    {
        foreach (Match match in SaveLineRegex().Matches(text))
        {
            if (!int.TryParse(match.Groups[1].Value, out var slot))
                continue;

            var name = match.Groups[2].Value.Trim();
            if (string.IsNullOrWhiteSpace(name))
                continue;

            yield return new Signal(Kind.Save, slot, name);
        }
    }

    private static string Normalize(string text) =>
        text.Trim().TrimStart('\uFEFF');

    /// <summary>Editor cancel is reported as <c>Save|slot|NaN</c>.</summary>
    public static bool IsEditorCancelSave(string? modelName) =>
        string.Equals(modelName?.Trim(), "NaN", StringComparison.OrdinalIgnoreCase);
}
