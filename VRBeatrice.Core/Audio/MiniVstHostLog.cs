namespace VRBeatrice.Core.Audio;

/// <summary>Ring buffer of MiniVSTHost stdout/stderr lines for the debug overlay.</summary>
internal sealed class MiniVstHostLog
{
    private const int MaxLines = 800;
    private readonly object _gate = new();
    private readonly List<MiniVstHostLogLine> _lines = new();

    public event Action? LineAdded;

    public void Append(string stream, string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        lock (_gate)
        {
            _lines.Add(new MiniVstHostLogLine(DateTime.UtcNow, stream, text.TrimEnd()));
            if (_lines.Count > MaxLines)
                _lines.RemoveRange(0, _lines.Count - MaxLines);
        }

        LineAdded?.Invoke();
    }

    public IReadOnlyList<MiniVstHostLogLine> Snapshot()
    {
        lock (_gate)
            return _lines.ToArray();
    }

    public void Clear()
    {
        lock (_gate)
            _lines.Clear();

        LineAdded?.Invoke();
    }
}
