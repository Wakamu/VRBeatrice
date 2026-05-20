using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using VRBeatrice.Core.Audio;
using VRBeatrice.Core.Models;

namespace VRBeatrice.Core.Ui;

internal sealed class OverlayUiRenderer
{
    public const int MainWidth = 512;
    public const int MainHeight = 640;
    public const int SettingsWidth = 512;
    public const int SettingsHeight = 640;
    public const int DebugWidth = SettingsWidth;
    public const int DebugHeight = SettingsHeight;
    public const int VisibleHostLogRows = 26;
    /// <summary>Inner text width inside the debug log inset (panel − side margins − scroll column).</summary>
    public const int HostLogWrapWidthPx = DebugWidth - 24 - 80 - 16;
    public const float MainWidthMeters = 0.17f;
    public const float SettingsWidthMeters = 0.17f;
    public const float DebugWidthMeters = SettingsWidthMeters;
    public const int PeekTextureSize = 256;
    public const float PeekWidthMeters = 0.038f;

    public const int ModelColumns = 2;
    public const int VisibleModelRows = 10;

    private static int VisibleDeviceRows => OverlayUiState.VisibleDeviceRowsCount;
    private const int DeviceRowHeight = 40;
    private const int AudioLayoutShiftY = 30;
    private const int AudioBackendFilterY = 78 + AudioLayoutShiftY;
    private const int WasapiModeRowHeight = 34;
    private const int AudioPickerTabsY = AudioBackendFilterY + 34;
    private const int AsioChannelsLabelY = AudioBackendFilterY + 34;
    private const int DeviceListHeaderYWasapi = AudioPickerTabsY + 36;
    private const int DeviceListTopYWasapi = DeviceListHeaderYWasapi + 24;
    private const int DeviceListHeaderYAsioPending = AudioBackendFilterY + 36;
    private const int DeviceListTopYAsioPending = DeviceListHeaderYAsioPending + 24;
    public const int AsioChannelColumns = 2;
    private const int AsioChannelRowHeight = 24;
    private const int AsioChannelCheckboxSize = 18;
    private const int AsioChannelSectionGap = 10;
    private const int AsioChannelFooterReserve = 84;
    private const int AsioChannelSectionTitleHeight = 22;
    private const int AsioChannelListVerticalPad = 10;
    private const int ModelButtonHeight = 34;
    private const int ModelGridGap = 6;
    private const int ModelGridTop = 164;
    private const int HostLogRowHeight = 17;
    private const int HostLogListTop = 88;

    private readonly Font _titleFont = new("Segoe UI", 22f, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _bodyFont = new("Segoe UI", 15f, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font _smallFont = new("Segoe UI", 13f, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font _buttonFont = new("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _modelButtonFont = new("Segoe UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _monoFont = new(FontFamily.GenericMonospace, 11f, FontStyle.Regular, GraphicsUnit.Pixel);

    /// <summary>Same spec as <see cref="_monoFont"/> for scroll/layout math outside render.</summary>
    public static Font HostLogMeasureFont { get; } =
        new(FontFamily.GenericMonospace, 11f, FontStyle.Regular, GraphicsUnit.Pixel);

    public IReadOnlyList<UiHitRegion> HitRegions { get; private set; } = Array.Empty<UiHitRegion>();

    public Bitmap Render(OverlayUiState state, OverlayUiHostActions hostActions)
    {
        var regions = new List<UiHitRegion>();

        if (!state.PanelExpanded)
            return RenderPeek(state, regions);

        Bitmap bitmap;
        Graphics graphics;

        if (state.View == OverlayView.Main)
        {
            bitmap = new Bitmap(MainWidth, MainHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            graphics = Graphics.FromImage(bitmap);
            DrawMain(graphics, state, regions, hostActions);
        }
        else if (state.View == OverlayView.Debug)
        {
            bitmap = new Bitmap(DebugWidth, DebugHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            graphics = Graphics.FromImage(bitmap);
            DrawDebug(graphics, state, regions, hostActions);
        }
        else
        {
            bitmap = new Bitmap(SettingsWidth, SettingsHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            graphics = Graphics.FromImage(bitmap);
            DrawSettings(graphics, state, regions, hostActions);
        }

        graphics.Flush(FlushIntention.Flush);
        graphics.Dispose();
        HitRegions = regions;
        return bitmap;
    }

    private Bitmap RenderPeek(OverlayUiState state, List<UiHitRegion> regions)
    {
        var bitmap = new Bitmap(PeekTextureSize, PeekTextureSize, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        graphics.Clear(Color.FromArgb(0, 0, 0, 0));

        var cx = PeekTextureSize / 2f;
        var cy = PeekTextureSize / 2f;
        const int radius = 44;
        var progress = state.PeekGazeLocked ? state.PeekGazeDwellProgress : 0f;

        if (state.PeekGazeLocked)
            DrawPeekGazeAura(graphics, cx, cy, radius, progress);

        var ringRect = new RectangleF(cx - radius - 10, cy - radius - 10, (radius + 10) * 2, (radius + 10) * 2);
        if (state.PeekGazeLocked)
            DrawPeekDwellRing(graphics, ringRect, progress);

        var fillColor = state.PeekGazeLocked
            ? LerpColor(OverlayTheme.PeekCircleFill, OverlayTheme.PeekGazeActiveFill, 0.35f + progress * 0.65f)
            : OverlayTheme.PeekCircleFill;
        var rimColor = state.PeekGazeLocked
            ? LerpColor(OverlayTheme.PanelBorder, OverlayTheme.PeekGazeAura, 0.4f + progress * 0.6f)
            : OverlayTheme.PanelBorder;

        using (var path = new GraphicsPath())
        {
            path.AddEllipse(cx - radius, cy - radius, radius * 2, radius * 2);
            using var fill = new SolidBrush(fillColor);
            graphics.FillPath(fill, path);
            using var rim = new Pen(rimColor, state.PeekGazeLocked ? 3f : 2.5f);
            graphics.DrawPath(rim, path);
        }

        var innerAlpha = state.PeekGazeLocked
            ? (int)(120 + 135 * progress)
            : 120;
        using (var inner = new SolidBrush(Color.FromArgb(innerAlpha, OverlayTheme.PeekInnerGlow.R, OverlayTheme.PeekInnerGlow.G, OverlayTheme.PeekInnerGlow.B)))
        {
            var innerSize = state.PeekGazeLocked ? 32 + (int)(8 * progress) : 32;
            graphics.FillEllipse(inner, (int)(cx - innerSize / 2f), (int)(cy - innerSize / 2f), innerSize, innerSize);
        }

        var label = new Rectangle(0, PeekTextureSize / 2 + 18, PeekTextureSize, 40);
        var labelColor = state.PeekGazeLocked
            ? LerpColor(OverlayTheme.TextMuted, OverlayTheme.Accent, 0.5f + progress * 0.5f)
            : OverlayTheme.Accent;
        OverlayDrawing.DrawLabel(
            graphics,
            "Look",
            _smallFont,
            label,
            labelColor,
            center: true);

        graphics.Flush(FlushIntention.Flush);

        HitRegions = regions;
        return bitmap;
    }

    private static void DrawPeekGazeAura(Graphics graphics, float cx, float cy, int radius, float progress)
    {
        for (var layer = 0; layer < 3; layer++)
        {
            var expand = 6f + layer * 7f + progress * 10f;
            var alpha = (int)((40 + layer * 28) * (0.35f + progress * 0.65f));
            var auraRadius = radius + expand;
            var rect = new RectangleF(cx - auraRadius, cy - auraRadius, auraRadius * 2, auraRadius * 2);
            using var brush = new SolidBrush(Color.FromArgb(alpha, OverlayTheme.PeekGazeAura.R, OverlayTheme.PeekGazeAura.G, OverlayTheme.PeekGazeAura.B));
            graphics.FillEllipse(brush, rect);
        }
    }

    private static void DrawPeekDwellRing(Graphics graphics, RectangleF bounds, float progress)
    {
        using (var track = new Pen(OverlayTheme.PeekGazeRingTrack, 4f) { LineJoin = LineJoin.Round })
            graphics.DrawArc(track, bounds, 0f, 360f);

        if (progress <= 0.001f)
            return;

        using var arc = new Pen(OverlayTheme.PeekGazeAura, 4.5f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        graphics.DrawArc(arc, bounds, -90f, 360f * progress);
    }

    private static Color LerpColor(Color from, Color to, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)(from.A + (to.A - from.A) * t),
            (int)(from.R + (to.R - from.R) * t),
            (int)(from.G + (to.G - from.G) * t),
            (int)(from.B + (to.B - from.B) * t));
    }

    private void DrawMain(Graphics graphics, OverlayUiState state, List<UiHitRegion> regions, OverlayUiHostActions hostActions)
    {
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        graphics.Clear(OverlayTheme.Background);

        var panel = new Rectangle(12, 12, MainWidth - 24, MainHeight - 24);
        OverlayDrawing.DrawPanel(graphics, panel, 14);

        var header = new Rectangle(panel.X + 16, panel.Y + 12, panel.Width - 220, 28);
        OverlayDrawing.DrawLabel(graphics, "Models", _titleFont, header, OverlayTheme.TextPrimary);

        var addButton = new Rectangle(panel.Right - 370, panel.Y + 10, 72, 30);
        OverlayDrawing.DrawButton(graphics, addButton, "Add", _buttonFont, active: false);
        if (state.CanAddModel)
            regions.Add(new UiHitRegion("model-add", Rectangle.Inflate(addButton, 4, 4), () => state.RequestAddModel()));

        var debugButton = new Rectangle(panel.Right - 290, panel.Y + 10, 72, 30);
        OverlayDrawing.DrawButton(graphics, debugButton, "Debug", _buttonFont);
        regions.Add(new UiHitRegion("open-debug", Rectangle.Inflate(debugButton, 4, 4), () => state.RequestOpenDebug()));

        var hideButton = new Rectangle(panel.Right - 210, panel.Y + 10, 76, 30);
        OverlayDrawing.DrawButton(graphics, hideButton, "Hide", _buttonFont);
        regions.Add(new UiHitRegion("presentation-hide", Rectangle.Inflate(hideButton, 4, 4), hostActions.RequestHide));

        var settingsButton = new Rectangle(panel.Right - 126, panel.Y + 10, 96, 30);
        OverlayDrawing.DrawButton(graphics, settingsButton, "Settings", _buttonFont);
        regions.Add(new UiHitRegion("open-settings", Rectangle.Inflate(settingsButton, 6, 6), () => state.RequestOpenSettings()));

        var subtitle = new Rectangle(panel.X + 16, panel.Y + 42, panel.Width - 32, 20);
        var modelSummary = state.BeatriceBypassActive
            ? "Active: [Bypass] (verb only)"
            : state.SelectedModel is null
                ? $"{state.Models.Count} model(s)"
                : $"Active: {state.SelectedModel.Name} (slot {state.SelectedModel.OriginalSlot})";
        OverlayDrawing.DrawLabel(graphics, modelSummary, _smallFont, subtitle, OverlayTheme.TextMuted);

        var vstRect = new Rectangle(panel.X + 16, panel.Y + 62, panel.Width - 32, 28);
        var (vstLine, vstColor) = FormatVstHostStatus(state);
        OverlayDrawing.DrawLabel(graphics, vstLine, _smallFont, vstRect, vstColor);

        DrawReverbSection(graphics, state, panel, regions);

        DrawModelGrid(graphics, state, panel, regions);

        var footer = new Rectangle(panel.X + 16, panel.Bottom - 36, panel.Width - 80, 28);
        OverlayDrawing.DrawLabel(
            graphics,
            $"In: {ShortName(state.SelectedInput?.DisplayName)}  Out: {ShortName(state.SelectedOutput?.DisplayName)}",
            _smallFont,
            footer,
            OverlayTheme.Accent);

        var scrollUp = new Rectangle(panel.Right - 52, panel.Y + ModelGridTop + 4, 36, 28);
        var scrollDown = new Rectangle(
            panel.Right - 52,
            panel.Y + ModelGridTop + 4 + (VisibleModelRows - 1) * (ModelButtonHeight + ModelGridGap) + 6,
            36,
            28);
        OverlayDrawing.DrawButton(graphics, scrollUp, "^", _buttonFont);
        OverlayDrawing.DrawButton(graphics, scrollDown, "v", _buttonFont);
        regions.Add(new UiHitRegion("model-scroll-up", scrollUp, () => state.ScrollModelsBy(-1)));
        regions.Add(new UiHitRegion("model-scroll-down", scrollDown, () => state.ScrollModelsBy(1)));
    }

    private static string ShortName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "—";

        return name.Length <= 14 ? name : name[..11] + "...";
    }

    private void DrawReverbSection(Graphics graphics, OverlayUiState state, Rectangle panel, List<UiHitRegion> regions)
    {
        var labelRect = new Rectangle(panel.X + 16, panel.Y + 94, 72, 28);
        OverlayDrawing.DrawLabel(graphics, "Reverb", _smallFont, labelRect, OverlayTheme.TextPrimary);

        var toggleBounds = new Rectangle(panel.X + 92, panel.Y + 92, 108, 30);
        var toggleCaption = state.ReverbEnabled ? "On" : "Off";
        OverlayDrawing.DrawButton(graphics, toggleBounds, toggleCaption, _buttonFont, active: state.ReverbEnabled);
        regions.Add(new UiHitRegion("reverb-toggle", toggleBounds, () => state.ToggleReverb()));

        var rowY = panel.Y + 126;
        var rowLeft = panel.X + 16;
        var rowRight = panel.Right - 16;

        var minusBounds = new Rectangle(rowLeft, rowY, 30, 28);
        var plusBounds = new Rectangle(rowRight - 30, rowY, 30, 28);
        var valueBounds = new Rectangle(plusBounds.Left - 44, rowY, 40, 28);
        var trackBounds = new Rectangle(
            minusBounds.Right + 6,
            rowY + 5,
            Math.Max(80, valueBounds.Left - minusBounds.Right - 12),
            18);

        OverlayDrawing.DrawButton(graphics, minusBounds, "-", _buttonFont);
        regions.Add(new UiHitRegion("reverb-amt-minus", minusBounds, () => state.BumpReverbAmount(-0.1f)));

        OverlayDrawing.DrawButton(graphics, plusBounds, "+", _buttonFont);
        regions.Add(new UiHitRegion("reverb-amt-plus", plusBounds, () => state.BumpReverbAmount(0.1f)));

        using (var trackFill = new SolidBrush(OverlayTheme.ButtonFill))
            graphics.FillRoundedRectangle(trackFill, trackBounds, 6);
        using (var trackBorder = new Pen(OverlayTheme.PanelBorder, 1f))
            graphics.DrawRoundedRectangle(trackBorder, trackBounds, 6);

        var fillWidth = (int)Math.Round(trackBounds.Width * state.ReverbAmount);
        if (fillWidth > 0)
        {
            var fillRect = new Rectangle(trackBounds.X, trackBounds.Y, fillWidth, trackBounds.Height);
            using var fill = new SolidBrush(OverlayTheme.Accent);
            graphics.FillRoundedRectangle(fill, fillRect, 6);
        }

        var thumbWidth = 8;
        var thumbX = trackBounds.X + (int)Math.Round((trackBounds.Width - thumbWidth) * state.ReverbAmount);
        var thumbRect = new Rectangle(thumbX, trackBounds.Y - 2, thumbWidth, trackBounds.Height + 4);
        using (var thumbBrush = new SolidBrush(OverlayTheme.TextPrimary))
            graphics.FillRoundedRectangle(thumbBrush, thumbRect, 4);

        var amtText = state.ReverbAmount.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        using (var fill = new SolidBrush(OverlayTheme.ButtonFill))
            graphics.FillRoundedRectangle(fill, valueBounds, 8);
        using (var border = new Pen(OverlayTheme.PanelBorder, 1f))
            graphics.DrawRoundedRectangle(border, valueBounds, 8);
        OverlayDrawing.DrawLabel(graphics, amtText, _smallFont, valueBounds, OverlayTheme.TextMuted, center: true);

        regions.Add(
            new UiHitRegion(
                "reverb-amt-slider",
                trackBounds,
                p =>
                {
                    var t = (p.X - trackBounds.Left) / (float)trackBounds.Width;
                    state.SetReverbAmountFromNormalized(t);
                }));
    }

    private static (string Line, Color Color) FormatVstHostStatus(OverlayUiState state) =>
        state.MiniVstLoadPhase switch
        {
            MiniVstHostLoadPhase.Idle =>
                ("MiniVST: idle", OverlayTheme.TextMuted),
            MiniVstHostLoadPhase.Loading when state.IsAddingModel =>
                ("MiniVST: starting editor…", Color.FromArgb(255, 250, 204, 21)),
            MiniVstHostLoadPhase.Loading =>
                ("MiniVST: loading… (waiting for host \"0\")", Color.FromArgb(255, 250, 204, 21)),
            MiniVstHostLoadPhase.Ready =>
                ("MiniVST: ready — plug-ins loaded", Color.FromArgb(255, 74, 222, 128)),
            MiniVstHostLoadPhase.AddingModel =>
                ("MiniVST: add model — edit in host window, then Save", Color.FromArgb(255, 250, 204, 21)),
            MiniVstHostLoadPhase.Failed =>
                ("MiniVST: not ready — host exited or launch failed", Color.FromArgb(255, 251, 113, 133)),
            _ => ("", OverlayTheme.TextMuted),
        };

    private void DrawModelGrid(Graphics graphics, OverlayUiState state, Rectangle panel, List<UiHitRegion> regions)
    {
        var gridBounds = new Rectangle(
            panel.X + 16,
            panel.Y + ModelGridTop,
            panel.Width - 80,
            VisibleModelRows * (ModelButtonHeight + ModelGridGap) + 8);

        using (var fill = new SolidBrush(OverlayTheme.InsetBarFill))
        {
            graphics.FillRoundedRectangle(fill, gridBounds, 10);
        }

        var totalItems = state.ModelGridItemCount();
        var perPage = ModelColumns * VisibleModelRows;
        state.ClampModelScroll(Math.Max(0, state.ModelPageCount() - 1));
        var startIndex = state.ModelScrollOffset * perPage;

        var columnWidth = (gridBounds.Width - ModelGridGap * (ModelColumns + 1)) / ModelColumns;

        for (var slot = 0; slot < perPage; slot++)
        {
            var index = startIndex + slot;
            if (index >= totalItems)
                break;

            var col = slot % ModelColumns;
            var row = slot / ModelColumns;

            var bounds = new Rectangle(
                gridBounds.X + ModelGridGap + col * (columnWidth + ModelGridGap),
                gridBounds.Y + ModelGridGap + row * (ModelButtonHeight + ModelGridGap),
                columnWidth,
                ModelButtonHeight);

            if (index < state.Models.Count)
            {
                var model = state.Models[index];
                var selected = !state.BeatriceBypassActive
                    && state.SelectedModel?.OriginalSlot == model.OriginalSlot
                    && state.SelectedModel?.Name == model.Name;

                OverlayDrawing.DrawButton(graphics, bounds, model.Name, _modelButtonFont, active: selected);
                regions.Add(new UiHitRegion($"model-{model.OriginalSlot}", bounds, () => state.SelectModel(model)));
            }
            else
            {
                const string bypassLabel = "[Bypass]";
                OverlayDrawing.DrawButton(
                    graphics,
                    bounds,
                    bypassLabel,
                    _modelButtonFont,
                    active: state.BeatriceBypassActive);
                regions.Add(new UiHitRegion("model-bypass", bounds, () => state.ToggleBeatriceBypass()));
            }
        }
    }

    private static string FormatSelection(string label, AudioDeviceSelection? selection) =>
        selection is null
            ? $"{label}: not set"
            : $"{label}: [{selection.BackendLabel}] {selection.DisplayName}";

    private void DrawDebug(Graphics graphics, OverlayUiState state, List<UiHitRegion> regions, OverlayUiHostActions hostActions)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        graphics.Clear(OverlayTheme.Background);

        var panel = new Rectangle(12, 12, DebugWidth - 24, DebugHeight - 24);
        OverlayDrawing.DrawPanel(graphics, panel, 14);

        var header = new Rectangle(panel.X + 16, panel.Y + 12, panel.Width - 32, 28);
        OverlayDrawing.DrawLabel(graphics, "Debug — MiniVSTHost", _bodyFont, header, OverlayTheme.TextPrimary);

        var backButton = new Rectangle(panel.X + 16, panel.Y + 44, 72, 28);
        OverlayDrawing.DrawButton(graphics, backButton, "Back", _buttonFont);
        regions.Add(new UiHitRegion("debug-back", backButton, () => state.RequestCloseDebug()));

        var hideButton = new Rectangle(panel.X + 96, panel.Y + 44, 76, 28);
        OverlayDrawing.DrawButton(graphics, hideButton, "Hide", _buttonFont);
        regions.Add(new UiHitRegion("presentation-hide-debug", Rectangle.Inflate(hideButton, 3, 3), hostActions.RequestHide));

        var clearButton = new Rectangle(panel.Right - 88, panel.Y + 44, 80, 28);
        OverlayDrawing.DrawButton(graphics, clearButton, "Clear", _buttonFont);
        regions.Add(new UiHitRegion("debug-clear", clearButton, () => state.ClearHostLog()));

        var hint = new Rectangle(panel.X + 16, panel.Y + 72, panel.Width - 32, 18);
        OverlayDrawing.DrawLabel(
            graphics,
            "stdout / stderr / host events (newest at bottom)",
            _smallFont,
            hint,
            OverlayTheme.TextMuted);

        DrawHostLogList(graphics, state, panel, regions);

        var footer = new Rectangle(panel.X + 16, panel.Bottom - 28, panel.Width - 80, 22);
        var (vstLine, vstColor) = FormatVstHostStatus(state);
        var lineCount = state.HostLogLines.Count;
        OverlayDrawing.DrawLabel(
            graphics,
            $"{lineCount} line(s)  |  {vstLine}",
            _smallFont,
            footer,
            vstColor);
    }

    private void DrawHostLogList(Graphics graphics, OverlayUiState state, Rectangle panel, List<UiHitRegion> regions)
    {
        var listTop = panel.Y + HostLogListTop;
        var listBounds = new Rectangle(
            panel.X + 16,
            listTop,
            panel.Width - 80,
            VisibleHostLogRows * HostLogRowHeight + 8);

        using (var fill = new SolidBrush(OverlayTheme.InsetBarFill))
            graphics.FillRoundedRectangle(fill, listBounds, 10);

        var lines = state.HostLogLines;
        var displayRows = lines.Count == 0
            ? new List<HostLogDisplayRow>()
            : HostLogLayout.BuildDisplayRows(lines, HostLogWrapWidthPx, _monoFont);
        var maxScroll = Math.Max(0, displayRows.Count - VisibleHostLogRows);
        state.ClampHostLogScroll(maxScroll);

        if (lines.Count == 0)
        {
            var emptyRect = new Rectangle(listBounds.X + 12, listBounds.Y + 12, listBounds.Width - 24, listBounds.Height - 24);
            OverlayDrawing.DrawLabel(
                graphics,
                "No MiniVSTHost output yet. Start a model or add flow to see logs here.",
                _smallFont,
                emptyRect,
                OverlayTheme.TextMuted);
        }
        else
        {
            for (var row = 0; row < VisibleHostLogRows; row++)
            {
                var index = state.HostLogScrollOffset + row;
                if (index >= displayRows.Count)
                    break;

                var displayRow = displayRows[index];
                var rowBounds = new Rectangle(
                    listBounds.X + 8,
                    listBounds.Y + 6 + row * HostLogRowHeight,
                    listBounds.Width - 16,
                    HostLogRowHeight - 2);

                var color = displayRow.Stream switch
                {
                    "stderr" => OverlayTheme.TextWarning,
                    "host" => OverlayTheme.Accent,
                    _ => displayRow.IsContinuation ? OverlayTheme.TextMuted : OverlayTheme.TextPrimary,
                };
                OverlayDrawing.DrawLabel(graphics, displayRow.Text, _monoFont, rowBounds, color, ellipsis: false);
            }
        }

        var scrollUp = new Rectangle(panel.Right - 52, listTop + 8, 36, 28);
        var scrollDown = new Rectangle(
            panel.Right - 52,
            listTop + 8 + (VisibleHostLogRows - 1) * HostLogRowHeight + 10,
            36,
            28);
        OverlayDrawing.DrawButton(graphics, scrollUp, "^", _buttonFont);
        OverlayDrawing.DrawButton(graphics, scrollDown, "v", _buttonFont);
        regions.Add(new UiHitRegion("debug-scroll-up", scrollUp, () => state.ScrollHostLogBy(-1)));
        regions.Add(new UiHitRegion("debug-scroll-down", scrollDown, () => state.ScrollHostLogBy(1)));
    }

    private void DrawSettings(Graphics graphics, OverlayUiState state, List<UiHitRegion> regions, OverlayUiHostActions hostActions)
    {
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        graphics.Clear(OverlayTheme.Background);

        var panel = new Rectangle(12, 12, SettingsWidth - 24, SettingsHeight - 24);
        OverlayDrawing.DrawPanel(graphics, panel, 14);

        var headerTitle = state.SettingsTab == SettingsTab.Audio
            ? "Settings — Audio"
            : "Settings — Wrist panel";
        var header = new Rectangle(panel.X + 16, panel.Y + 12, panel.Width - 32, 28);
        OverlayDrawing.DrawLabel(graphics, headerTitle, _bodyFont, header, OverlayTheme.TextPrimary);

        var backButton = new Rectangle(panel.X + 16, panel.Y + 44, 72, 28);
        OverlayDrawing.DrawButton(graphics, backButton, "Back", _buttonFont);
        regions.Add(new UiHitRegion("back", backButton, () => state.RequestCloseSettings()));

        var hideButton = new Rectangle(panel.X + 96, panel.Y + 44, 76, 28);
        OverlayDrawing.DrawButton(graphics, hideButton, "Hide", _buttonFont);
        regions.Add(new UiHitRegion("presentation-hide-settings", Rectangle.Inflate(hideButton, 3, 3), hostActions.RequestHide));

        var debugButton = new Rectangle(panel.X + 178, panel.Y + 44, 72, 28);
        OverlayDrawing.DrawButton(graphics, debugButton, "Debug", _buttonFont);
        regions.Add(new UiHitRegion("open-debug-settings", debugButton, () => state.RequestOpenDebug()));

        var quitAppButton = new Rectangle(panel.Right - 182, panel.Y + 44, 86, 28);
        OverlayDrawing.DrawButton(graphics, quitAppButton, "Quit app", _buttonFont);
        regions.Add(new UiHitRegion("quit-app", Rectangle.Inflate(quitAppButton, 2, 2), hostActions.RequestQuit));

        if (state.SettingsTab == SettingsTab.Audio)
        {
            var refreshButton = new Rectangle(panel.Right - 88, panel.Y + 44, 80, 28);
            OverlayDrawing.DrawButton(graphics, refreshButton, "Refresh", _buttonFont);
            regions.Add(new UiHitRegion("refresh", refreshButton, () => state.RefreshDevices()));
        }

        DrawSettingsSubTabs(graphics, state, panel, regions);

        if (state.SettingsTab == SettingsTab.Audio)
        {
            DrawFilterButtons(graphics, state, panel, regions);
            if (state.ShowWasapiModePicker)
                DrawWasapiModeButtons(graphics, state, panel, regions);
            if (!state.UsesUnifiedAsioDevicePicker)
                DrawPickerTabs(graphics, state, panel, regions);

            var asioMode = state.UsesUnifiedAsioDevicePicker;

            if (state.ShowAsioChannelRows)
            {
                DrawAsioChannelPicker(graphics, state, panel, regions);
            }
            else
            {
                var (listHeaderY, listTopY) = GetAudioDeviceListLayout(state);

                var listHeader = new Rectangle(panel.X + 16, panel.Y + listHeaderY, panel.Width - 32, 20);
                var filterLabel = AudioBackendFilterExtensions.Label(state.DeviceFilter);
                var listTitle = asioMode
                    ? $"ASIO devices ({filterLabel})"
                    : $"{(state.PickerTarget == AudioPickerTarget.Input ? "Input" : "Output")} devices ({filterLabel})";
                OverlayDrawing.DrawLabel(
                    graphics,
                    listTitle,
                    _smallFont,
                    listHeader,
                    OverlayTheme.TextMuted);

                var backendHint = new Rectangle(panel.X + 16, panel.Y + listHeaderY + 18, panel.Width - 32, 18);
                var hintText = asioMode
                    ? "Select a driver below; channel checkboxes appear after selection."
                    : "Same backend for in+out. WASAPI/ASIO filter or a new pick clears the other side.";
                OverlayDrawing.DrawLabel(
                    graphics,
                    hintText,
                    _smallFont,
                    backendHint,
                    OverlayTheme.TextMuted);

                DrawDeviceList(graphics, state, panel, regions);

                var scrollUp = new Rectangle(panel.Right - 52, panel.Y + listTopY + 8, 36, 28);
                var scrollDown = new Rectangle(
                    panel.Right - 52,
                    panel.Y + listTopY + 8 + (VisibleDeviceRows - 1) * DeviceRowHeight + 10,
                    36,
                    28);
                OverlayDrawing.DrawButton(graphics, scrollUp, "^", _buttonFont);
                OverlayDrawing.DrawButton(graphics, scrollDown, "v", _buttonFont);
                regions.Add(new UiHitRegion("scroll-up", scrollUp, () => state.ScrollDevicesBy(-1)));
                regions.Add(new UiHitRegion("scroll-down", scrollDown, () => state.ScrollDevicesBy(1)));
            }

            var footer = new Rectangle(panel.X + 16, panel.Bottom - 52, panel.Width - 32, 44);
            var selected = state.SelectedForCurrentPicker();
            var footerText = selected is null
                ? asioMode ? "ASIO device: none" : $"{(state.PickerTarget == AudioPickerTarget.Input ? "Input" : "Output")} selected: none"
                : asioMode
                    ? $"ASIO: [{selected.BackendLabel}] {selected.DisplayName}"
                    : $"{(state.PickerTarget == AudioPickerTarget.Input ? "Input" : "Output")}: [{selected.BackendLabel}] {selected.DisplayName}";
            OverlayDrawing.DrawLabel(graphics, footerText, _smallFont, footer, OverlayTheme.Accent);

            var pairFooter = new Rectangle(panel.X + 16, panel.Bottom - 28, panel.Width - 32, 22);
            OverlayDrawing.DrawLabel(
                graphics,
                FormatAudioPairSummary(state),
                _smallFont,
                pairFooter,
                OverlayTheme.TextMuted);
        }
        else
        {
            DrawWristPanelPlacement(graphics, state, panel, regions);
        }
    }

    private void DrawSettingsSubTabs(Graphics graphics, OverlayUiState state, Rectangle panel, List<UiHitRegion> regions)
    {
        var y = panel.Y + 74;
        var pair = new (string Label, SettingsTab Tab)[]
        {
            ("Audio", SettingsTab.Audio),
            ("Wrist panel", SettingsTab.WristPanel),
        };

        var x = panel.X + 16;
        foreach (var (label, tab) in pair)
        {
            var bounds = new Rectangle(x, y, 132, 26);
            var active = state.SettingsTab == tab;
            OverlayDrawing.DrawButton(graphics, bounds, label, _buttonFont, active: active);
            regions.Add(new UiHitRegion($"settings-tab-{tab}", bounds, () => state.SetSettingsTab(tab)));
            x += 136;
        }
    }

    private void DrawWristPanelPlacement(Graphics graphics, OverlayUiState state, Rectangle panel, List<UiHitRegion> regions)
    {
        var reset = new Rectangle(panel.Right - 124, panel.Y + 106, 108, 28);
        OverlayDrawing.DrawButton(graphics, reset, "Defaults", _buttonFont);
        regions.Add(new UiHitRegion("placement-defaults", reset, () => state.ResetWristPanelPlacementToDefaults()));

        var hint = new Rectangle(panel.X + 16, panel.Y + 106, reset.Left - panel.X - 24, 40);
        OverlayDrawing.DrawLabel(
            graphics,
            "Fine-tune pose vs tracked wrist. Saved next to audio settings (overlayPlacement). Position: ±18 / ±3 mm. Rotation: ±10 / ±1°.",
            _smallFont,
            hint,
            OverlayTheme.TextMuted);

        const float coarseMm = 18f;
        const float fineMm = 3f;
        const float coarseDeg = 10f;
        const float fineDeg = 1f;

        var rowY = panel.Y + 154;
        var gap = 32;
        static string FDeg(float deg) => deg.ToString("0.0", CultureInfo.InvariantCulture) + '\u00B0';

        var p = state.Placement;
        DrawPlacementMmRow(graphics, panel, regions, ref rowY, "Px mm", $"{RoundMm(p.Xm)}", "pl-x", coarseMm, fineMm, state.BumpPlacementXm, gap);
        DrawPlacementMmRow(graphics, panel, regions, ref rowY, "Py mm", $"{RoundMm(p.Ym)}", "pl-y", coarseMm, fineMm, state.BumpPlacementYm, gap);
        DrawPlacementMmRow(graphics, panel, regions, ref rowY, "Pz mm", $"{RoundMm(p.Zm)}", "pl-z", coarseMm, fineMm, state.BumpPlacementZm, gap);
        DrawPlacementMmRow(graphics, panel, regions, ref rowY, "Pitch", FDeg(p.PitchDeg), "pl-pitch", coarseDeg, fineDeg, state.BumpPlacementPitch, gap);
        DrawPlacementMmRow(graphics, panel, regions, ref rowY, "Yaw", FDeg(p.YawDeg), "pl-yaw", coarseDeg, fineDeg, state.BumpPlacementYaw, gap);
        DrawPlacementMmRow(graphics, panel, regions, ref rowY, "Roll", FDeg(p.RollDeg), "pl-roll", coarseDeg, fineDeg, state.BumpPlacementRoll, gap);
    }

    private static int RoundMm(float meters) => (int)Math.Round(meters * 1000f, MidpointRounding.AwayFromZero);

    private void DrawPlacementMmRow(
        Graphics graphics,
        Rectangle panel,
        List<UiHitRegion> regions,
        ref int rowY,
        string title,
        string valueDisplay,
        string regionPrefix,
        float coarseMag,
        float fineMag,
        Action<float> bumpSigned,
        int rowGap)
    {
        OverlayDrawing.DrawLabel(
            graphics,
            title,
            _smallFont,
            new Rectangle(panel.X + 16, rowY + 3, 64, 22),
            OverlayTheme.TextPrimary);

        DrawPlacementBumpCluster(
            graphics,
            panel.X + 84,
            rowY,
            regionPrefix,
            valueDisplay,
            coarseMag,
            fineMag,
            bumpSigned,
            regions);
        rowY += rowGap;
    }

    private void DrawPlacementBumpCluster(
        Graphics graphics,
        int x,
        int y,
        string regionPrefix,
        string valueDisplay,
        float coarseMag,
        float fineMag,
        Action<float> bumpSigned,
        List<UiHitRegion> regions)
    {
        static void Btn(Graphics g, Rectangle r, string lbl, Font f) =>
            OverlayDrawing.DrawButton(g, r, lbl, f);

        var cx = x;

        var coarseLo = new Rectangle(cx, y, 36, 26);
        Btn(graphics, coarseLo, "≪", _smallFont);
        regions.Add(new UiHitRegion($"{regionPrefix}-coarse-", coarseLo, () => bumpSigned(-coarseMag)));
        cx += coarseLo.Width + 1;

        var fineLo = new Rectangle(cx, y, 30, 26);
        Btn(graphics, fineLo, "-", _buttonFont);
        regions.Add(new UiHitRegion($"{regionPrefix}-fine-", fineLo, () => bumpSigned(-fineMag)));
        cx += fineLo.Width + 1;

        var val = new Rectangle(cx, y, 48, 26);
        using (var fill = new SolidBrush(OverlayTheme.ButtonFill))
            graphics.FillRoundedRectangle(fill, val, 8);
        using (var border = new Pen(OverlayTheme.PanelBorder, 1.5f))
            graphics.DrawRoundedRectangle(border, val, 8);
        OverlayDrawing.DrawLabel(
            graphics,
            valueDisplay,
            _buttonFont,
            val,
            OverlayTheme.TextPrimary,
            center: true);
        cx += val.Width + 1;

        var fineHi = new Rectangle(cx, y, 30, 26);
        Btn(graphics, fineHi, "+", _buttonFont);
        regions.Add(new UiHitRegion($"{regionPrefix}-fine+", fineHi, () => bumpSigned(+fineMag)));
        cx += fineHi.Width + 1;

        var coarseHi = new Rectangle(cx, y, 36, 26);
        Btn(graphics, coarseHi, "≫", _smallFont);
        regions.Add(new UiHitRegion($"{regionPrefix}-coarse+", coarseHi, () => bumpSigned(+coarseMag)));
    }

    private void DrawWasapiModeButtons(Graphics graphics, OverlayUiState state, Rectangle panel, List<UiHitRegion> regions)
    {
        var y = panel.Y + AudioBackendFilterY + 34;
        var labelRect = new Rectangle(panel.X + 16, y, 108, 26);
        OverlayDrawing.DrawLabel(graphics, "WASAPI mode", _smallFont, labelRect, OverlayTheme.TextMuted);

        var modes = new (string Label, WasapiModeKind Mode)[]
        {
            ("Shared", WasapiModeKind.Shared),
            ("Exclusive", WasapiModeKind.Exclusive),
            ("Low lat.", WasapiModeKind.LowLatency),
        };

        var x = panel.X + 128;
        foreach (var (label, mode) in modes)
        {
            var bounds = new Rectangle(x, y, 100, 26);
            var active = state.WasapiMode == mode;
            OverlayDrawing.DrawButton(graphics, bounds, label, _buttonFont, active: active);
            regions.Add(new UiHitRegion($"wasapi-mode-{label}", bounds, () => state.SetWasapiMode(mode)));
            x += 106;
        }
    }

    private void DrawPickerTabs(Graphics graphics, OverlayUiState state, Rectangle panel, List<UiHitRegion> regions)
    {
        var y = panel.Y + AudioPickerTabsY + (state.ShowWasapiModePicker ? WasapiModeRowHeight : 0);
        var tabs = new (string Label, AudioPickerTarget Target)[]
        {
            ("Input", AudioPickerTarget.Input),
            ("Output", AudioPickerTarget.Output),
        };

        var x = panel.X + 16;
        foreach (var (label, target) in tabs)
        {
            var bounds = new Rectangle(x, y, 100, 28);
            var active = state.PickerTarget == target;
            OverlayDrawing.DrawButton(graphics, bounds, label, _buttonFont, active: active);
            regions.Add(new UiHitRegion($"picker-{label}", bounds, () => state.SetPickerTarget(target)));
            x += 106;
        }
    }

    private static string FormatAudioPairSummary(OverlayUiState state)
    {
        static string Side(string label, AudioDeviceSelection? s) =>
            s is null ? $"{label}: —" : $"{label}: {s.BackendLabel}";

        var pair = $"{Side("In", state.SelectedInput)}  |  {Side("Out", state.SelectedOutput)}";
        if (state.SelectedInput?.Backend == AudioBackendKind.Wasapi
            && state.SelectedOutput?.Backend == AudioBackendKind.Wasapi)
            return $"{pair}  |  Mode: {state.WasapiMode.Label()}";

        return pair;
    }

    private void DrawFilterButtons(Graphics graphics, OverlayUiState state, Rectangle panel, List<UiHitRegion> regions)
    {
        var y = panel.Y + AudioBackendFilterY;

        var filters = new (string Label, AudioBackendKind Filter)[]
        {
            ("WASAPI", AudioBackendKind.Wasapi),
            ("ASIO", AudioBackendKind.Asio),
        };

        var x = panel.X + 16;
        foreach (var (label, filter) in filters)
        {
            var bounds = new Rectangle(x, y, 88, 26);
            var active = state.DeviceFilter == filter;
            OverlayDrawing.DrawButton(graphics, bounds, label, _buttonFont, active: active);
            regions.Add(new UiHitRegion($"filter-{label}", bounds, () => state.SetDeviceFilter(filter)));
            x += 94;
        }
    }

    private void DrawAsioChannelPicker(Graphics graphics, OverlayUiState state, Rectangle panel, List<UiHitRegion> regions)
    {
        var caps = state.AsioCapabilities;
        var top = panel.Y + AsioChannelsLabelY;

        OverlayDrawing.DrawLabel(
            graphics,
            "ASIO channels — check all inputs/outputs to use",
            _smallFont,
            new Rectangle(panel.X + 16, top, panel.Width - 180, 22),
            OverlayTheme.TextMuted);

        var changeDevice = new Rectangle(panel.Right - 148, top - 2, 132, 26);
        OverlayDrawing.DrawButton(graphics, changeDevice, "Change device", _buttonFont);
        regions.Add(new UiHitRegion("asio-change-device", changeDevice, state.RequestChangeAsioDevice));

        if (caps is null)
        {
            OverlayDrawing.DrawLabel(
                graphics,
                "Could not read channels for this driver. Check the console log, ensure no other app holds ASIO, then try Refresh.",
                _smallFont,
                new Rectangle(panel.X + 16, top + 30, panel.Width - 32, 40),
                OverlayTheme.TextMuted);
            return;
        }

        var contentTop = top + 30;
        var sectionHeight = (panel.Bottom - AsioChannelFooterReserve - contentTop - AsioChannelSectionGap) / 2;
        var inputSection = new Rectangle(panel.X + 16, contentTop, panel.Width - 72, sectionHeight);
        var outputSection = new Rectangle(
            panel.X + 16,
            contentTop + sectionHeight + AsioChannelSectionGap,
            panel.Width - 72,
            sectionHeight);

        DrawAsioChannelSection(
            graphics,
            inputSection,
            title: $"Input channels ({caps.InputChannelCount})",
            regionPrefix: "asio-in",
            channelCount: caps.InputChannelCount,
            channelNames: caps.InputChannelNames,
            selectedChannels: state.AsioInputChannels,
            scrollOffset: state.AsioInputChannelScroll,
            toggle: state.ToggleAsioInputChannel,
            scrollBy: state.ScrollAsioInputChannelsBy,
            clampScroll: state.ClampAsioInputChannelScroll,
            regions);

        DrawAsioChannelSection(
            graphics,
            outputSection,
            title: $"Output channels ({caps.OutputChannelCount})",
            regionPrefix: "asio-out",
            channelCount: caps.OutputChannelCount,
            channelNames: caps.OutputChannelNames,
            selectedChannels: state.AsioOutputChannels,
            scrollOffset: state.AsioOutputChannelScroll,
            toggle: state.ToggleAsioOutputChannel,
            scrollBy: state.ScrollAsioOutputChannelsBy,
            clampScroll: state.ClampAsioOutputChannelScroll,
            regions);
    }

    private void DrawAsioChannelSection(
        Graphics graphics,
        Rectangle section,
        string title,
        string regionPrefix,
        int channelCount,
        IReadOnlyList<string> channelNames,
        string selectedChannels,
        int scrollOffset,
        Action<int> toggle,
        Action<int> scrollBy,
        Action<int> clampScroll,
        List<UiHitRegion> regions)
    {
        OverlayDrawing.DrawLabel(
            graphics,
            title,
            _smallFont,
            new Rectangle(section.X, section.Y, section.Width, 20),
            OverlayTheme.TextPrimary);

        var listBounds = new Rectangle(
            section.X,
            section.Y + AsioChannelSectionTitleHeight,
            section.Width,
            section.Height - AsioChannelSectionTitleHeight);

        using (var fill = new SolidBrush(OverlayTheme.InsetBarFill))
            graphics.FillRoundedRectangle(fill, listBounds, 8);

        if (channelCount <= 0)
        {
            OverlayDrawing.DrawLabel(
                graphics,
                "No channels reported.",
                _smallFont,
                new Rectangle(listBounds.X + 10, listBounds.Y + 10, listBounds.Width - 20, 20),
                OverlayTheme.TextMuted);
            return;
        }

        var visibleRows = VisibleRowsForListHeight(listBounds.Height);
        var visibleSlots = AsioChannelColumns * visibleRows;
        var maxScroll = Math.Max(0, channelCount - visibleSlots);
        clampScroll(maxScroll);

        var columnWidth = (listBounds.Width - 16) / AsioChannelColumns;
        var startIndex = scrollOffset;

        for (var slot = 0; slot < visibleSlots; slot++)
        {
            var channelIndex = startIndex + slot;
            if (channelIndex >= channelCount)
                break;

            var channelNumber = channelIndex + 1;
            var col = slot % AsioChannelColumns;
            var row = slot / AsioChannelColumns;
            var rowBounds = new Rectangle(
                listBounds.X + 8 + col * columnWidth,
                listBounds.Y + 6 + row * AsioChannelRowHeight,
                columnWidth - 8,
                AsioChannelRowHeight - 2);

            var checkbox = new Rectangle(rowBounds.X, rowBounds.Y + 2, AsioChannelCheckboxSize, AsioChannelCheckboxSize);
            var channelName = channelIndex < channelNames.Count
                ? channelNames[channelIndex]
                : $"Channel {channelNumber}";
            var labelMaxWidth = rowBounds.Width - checkbox.Width - 10;
            var label = TruncateChannelLabel($"{channelNumber}: {channelName}", labelMaxWidth);
            var isChecked = AsioChannelListEditor.IsSelected(selectedChannels, channelNumber);

            OverlayDrawing.DrawCheckbox(
                graphics,
                checkbox,
                isChecked,
                label,
                _smallFont,
                OverlayTheme.TextPrimary,
                labelMaxWidth);

            regions.Add(new UiHitRegion(
                $"{regionPrefix}-ch-{channelNumber}",
                Rectangle.Union(checkbox, new Rectangle(checkbox.Right, checkbox.Y, rowBounds.Width - checkbox.Width, checkbox.Height)),
                () => toggle(channelNumber)));
        }

        var scrollUp = new Rectangle(listBounds.Right + 8, listBounds.Y + 8, 36, 28);
        var scrollDown = new Rectangle(
            listBounds.Right + 8,
            listBounds.Bottom - 36,
            36,
            28);
        OverlayDrawing.DrawButton(graphics, scrollUp, "^", _buttonFont);
        OverlayDrawing.DrawButton(graphics, scrollDown, "v", _buttonFont);
        regions.Add(new UiHitRegion($"{regionPrefix}-scroll-up", scrollUp, () => scrollBy(-1)));
        regions.Add(new UiHitRegion($"{regionPrefix}-scroll-down", scrollDown, () => scrollBy(1)));
    }

    internal static int AsioChannelVisibleSlotsForSettingsPanel()
    {
        const int panelInset = 12;
        var panelY = panelInset;
        var panelBottom = panelInset + (SettingsHeight - 24);
        var contentTop = panelY + AsioChannelsLabelY + 30;
        var sectionHeight = (panelBottom - AsioChannelFooterReserve - contentTop - AsioChannelSectionGap) / 2;
        var listHeight = sectionHeight - AsioChannelSectionTitleHeight;
        return AsioChannelColumns * VisibleRowsForListHeight(listHeight);
    }

    private static int VisibleRowsForListHeight(int listHeight) =>
        Math.Max(1, (listHeight - AsioChannelListVerticalPad) / AsioChannelRowHeight);

    private static string TruncateChannelLabel(string text, int maxWidthPx)
    {
        var maxChars = Math.Max(8, maxWidthPx / 7);
        if (text.Length <= maxChars)
            return text;

        return text[..(maxChars - 1)] + "…";
    }

    private static (int HeaderY, int TopY) GetAudioDeviceListLayout(OverlayUiState state)
    {
        if (state.UsesUnifiedAsioDevicePicker)
            return (DeviceListHeaderYAsioPending, DeviceListTopYAsioPending);

        var extra = state.ShowWasapiModePicker ? WasapiModeRowHeight : 0;
        return (DeviceListHeaderYWasapi + extra, DeviceListTopYWasapi + extra);
    }

    private void DrawDeviceList(Graphics graphics, OverlayUiState state, Rectangle panel, List<UiHitRegion> regions)
    {
        var (_, listTopY) = GetAudioDeviceListLayout(state);

        var listBounds = new Rectangle(
            panel.X + 16,
            panel.Y + listTopY - 20,
            panel.Width - 80,
            VisibleDeviceRows * DeviceRowHeight + 8);

        using (var fill = new SolidBrush(OverlayTheme.InsetBarFill))
        {
            graphics.FillRoundedRectangle(fill, listBounds, 10);
        }

        if (state.Devices.Count == 0)
        {
            var emptyRect = new Rectangle(listBounds.X + 12, listBounds.Y + 12, listBounds.Width - 24, listBounds.Height - 24);
            OverlayDrawing.DrawLabel(graphics, "No devices found for this filter.", _smallFont, emptyRect, OverlayTheme.TextMuted);
            return;
        }

        var maxScroll = Math.Max(0, state.Devices.Count - VisibleDeviceRows);
        state.ClampDeviceScroll(maxScroll);

        var selected = state.SelectedForCurrentPicker();

        for (var row = 0; row < VisibleDeviceRows; row++)
        {
            var index = state.DeviceScrollOffset + row;
            if (index >= state.Devices.Count)
                break;

            var device = state.Devices[index];
            var rowBounds = new Rectangle(
                listBounds.X + 8,
                listBounds.Y + 6 + row * DeviceRowHeight,
                listBounds.Width - 16,
                DeviceRowHeight - 4);

            var isSelected = selected?.DeviceId == device.Id && selected?.Backend == device.Backend;

            using (var fill = new SolidBrush(isSelected ? OverlayTheme.RowSelected : OverlayTheme.RowFill))
            {
                graphics.FillRoundedRectangle(fill, rowBounds, 8);
            }

            var nameRect = new Rectangle(rowBounds.X + 10, rowBounds.Y + 4, rowBounds.Width - 90, 18);
            var tagRect = new Rectangle(rowBounds.Right - 78, rowBounds.Y + 10, 68, 18);
            OverlayDrawing.DrawLabel(graphics, device.DisplayName, _smallFont, nameRect, OverlayTheme.TextPrimary);
            OverlayDrawing.DrawLabel(graphics, device.BackendLabel, _smallFont, tagRect, OverlayTheme.TextMuted, center: true);

            regions.Add(new UiHitRegion($"device-{index}", rowBounds, () => state.SelectDevice(device)));
        }
    }
}

internal static class AudioBackendFilterExtensions
{
    public static string Label(AudioBackendKind filter) => filter switch
    {
        AudioBackendKind.Wasapi => "WASAPI",
        AudioBackendKind.Asio => "ASIO",
        _ => filter.ToString()!,
    };
}
