using System.Drawing;
using VRBeatrice.Core.Audio;

namespace VRBeatrice.Core.Ui;

internal sealed record HostLogDisplayRow(string Stream, string Text, bool IsContinuation);

internal static class HostLogLayout
{
    public static int CountDisplayRows(IReadOnlyList<MiniVstHostLogLine> lines, int wrapWidthPx, Font font) =>
        BuildDisplayRows(lines, wrapWidthPx, font).Count;

    public static List<HostLogDisplayRow> BuildDisplayRows(
        IReadOnlyList<MiniVstHostLogLine> lines,
        int wrapWidthPx,
        Font font)
    {
        var rows = new List<HostLogDisplayRow>();
        foreach (var line in lines)
        {
            var wrapped = Wrap(line.DisplayText, wrapWidthPx, font);
            for (var i = 0; i < wrapped.Count; i++)
            {
                var text = i == 0 ? wrapped[i] : "  " + wrapped[i];
                rows.Add(new HostLogDisplayRow(line.Stream, text, i > 0));
            }
        }

        return rows;
    }

    private static List<string> Wrap(string text, int maxWidthPx, Font font)
    {
        var result = new List<string>();
        if (string.IsNullOrEmpty(text))
        {
            result.Add(string.Empty);
            return result;
        }

        var remaining = text;
        while (remaining.Length > 0)
        {
            if (MeasureWidth(remaining, font) <= maxWidthPx)
            {
                result.Add(remaining);
                break;
            }

            var breakAt = FindBreakIndex(remaining, maxWidthPx, font);
            result.Add(remaining[..breakAt].TrimEnd());
            remaining = remaining[breakAt..].TrimStart();
        }

        return result;
    }

    private static int FindBreakIndex(string text, int maxWidthPx, Font font)
    {
        var fit = 0;
        for (var i = 1; i <= text.Length; i++)
        {
            if (MeasureWidth(text[..i], font) <= maxWidthPx)
                fit = i;
            else
                break;
        }

        if (fit <= 0)
            return 1;

        if (fit >= text.Length)
            return text.Length;

        var segment = text[..fit];
        var lastSpace = segment.LastIndexOf(' ');
        return lastSpace > 0 ? lastSpace : fit;
    }

    private static float MeasureWidth(string text, Font font)
    {
        using var bitmap = new Bitmap(1, 1);
        using var graphics = Graphics.FromImage(bitmap);
        return graphics.MeasureString(text, font).Width;
    }
}
