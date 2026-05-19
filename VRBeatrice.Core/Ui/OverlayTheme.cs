namespace VRBeatrice.Core.Ui;

internal static class OverlayTheme
{
    /// <summary>Deep “void” backdrop (purple-tinted, not teal).</summary>
    public static readonly Color Background = Color.FromArgb(22, 14, 36);

    public static readonly Color PanelFill = Color.FromArgb(235, 42, 30, 64);
    public static readonly Color PanelBorder = Color.FromArgb(255, 168, 132, 255);

    /// <summary>Warm snowy lavender for primary labels.</summary>
    public static readonly Color TextPrimary = Color.FromArgb(255, 248, 244, 255);

    /// <summary>Dusty mauve for secondary UI copy.</summary>
    public static readonly Color TextMuted = Color.FromArgb(210, 158, 140, 198);

    public static readonly Color Accent = Color.FromArgb(255, 200, 150, 255);

    /// <summary>stderr / warning lines in the debug log.</summary>
    public static readonly Color TextWarning = Color.FromArgb(255, 255, 168, 140);

    public static readonly Color ButtonFill = Color.FromArgb(255, 50, 36, 84);
    public static readonly Color ButtonHover = Color.FromArgb(255, 64, 46, 102);
    public static readonly Color ButtonActive = Color.FromArgb(255, 78, 52, 128);

    public static readonly Color RowFill = Color.FromArgb(220, 38, 28, 60);
    public static readonly Color RowSelected = Color.FromArgb(255, 72, 42, 108);

    public static readonly Color PeekCircleFill = Color.FromArgb(210, 54, 40, 90);
    public static readonly Color PeekInnerGlow = Color.FromArgb(120, 172, 128, 255);
    public static readonly Color PeekGazeActiveFill = Color.FromArgb(235, 88, 52, 140);
    public static readonly Color PeekGazeAura = Color.FromArgb(180, 200, 150, 255);
    public static readonly Color PeekGazeRingTrack = Color.FromArgb(90, 80, 60, 110);
    public static readonly Color InsetBarFill = Color.FromArgb(180, 34, 24, 52);
}
