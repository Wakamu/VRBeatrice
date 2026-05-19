using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace VRBeatrice.Core.Ui;

internal static class OverlayDrawing
{
    public static void DrawPanel(Graphics graphics, Rectangle bounds, int radius = 16)
    {
        using var fill = new SolidBrush(OverlayTheme.PanelFill);
        using var border = new Pen(OverlayTheme.PanelBorder, 2f);
        graphics.FillRoundedRectangle(fill, bounds, radius);
        graphics.DrawRoundedRectangle(border, bounds, radius);
    }

    public static void DrawButton(
        Graphics graphics,
        Rectangle bounds,
        string label,
        Font font,
        bool pressed = false,
        bool active = false)
    {
        var fillColor = pressed
            ? OverlayTheme.ButtonActive
            : active
                ? OverlayTheme.ButtonActive
                : OverlayTheme.ButtonFill;

        using var fill = new SolidBrush(fillColor);
        using var border = new Pen(OverlayTheme.PanelBorder, 1.5f);
        graphics.FillRoundedRectangle(fill, bounds, 10);
        graphics.DrawRoundedRectangle(border, bounds, 10);

        using var brush = new SolidBrush(OverlayTheme.TextPrimary);
        var format = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
        };
        graphics.DrawString(label, font, brush, bounds, format);
    }

    public static void DrawCheckbox(
        Graphics graphics,
        Rectangle box,
        bool isChecked,
        string label,
        Font font,
        Color textColor,
        int labelMaxWidth)
    {
        using (var fill = new SolidBrush(OverlayTheme.ButtonFill))
            graphics.FillRoundedRectangle(fill, box, 4);
        using (var border = new Pen(OverlayTheme.PanelBorder, 1.5f))
            graphics.DrawRoundedRectangle(border, box, 4);

        if (isChecked)
        {
            using var checkPen = new Pen(OverlayTheme.Accent, 2f);
            graphics.DrawLine(checkPen, box.Left + 4, box.Top + box.Height / 2, box.Left + box.Width / 2 - 1, box.Bottom - 4);
            graphics.DrawLine(checkPen, box.Left + box.Width / 2 - 1, box.Bottom - 4, box.Right - 3, box.Top + 3);
        }

        var labelBounds = new Rectangle(box.Right + 6, box.Y - 1, Math.Max(24, labelMaxWidth), box.Height + 2);
        DrawLabel(graphics, label, font, labelBounds, textColor);
    }

    public static void DrawLabel(
        Graphics graphics,
        string text,
        Font font,
        Rectangle bounds,
        Color color,
        bool center = false,
        bool ellipsis = true)
    {
        using var brush = new SolidBrush(color);
        var format = new StringFormat
        {
            Alignment = center ? StringAlignment.Center : StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            Trimming = ellipsis ? StringTrimming.EllipsisCharacter : StringTrimming.None,
        };
        graphics.DrawString(text, font, brush, bounds, format);
    }

    public static void FillRoundedRectangle(this Graphics graphics, Brush brush, Rectangle bounds, int radius)
    {
        using var path = RoundedRect(bounds, radius);
        graphics.FillPath(brush, path);
    }

    public static void DrawRoundedRectangle(this Graphics graphics, Pen pen, Rectangle bounds, int radius)
    {
        using var path = RoundedRect(bounds, radius);
        graphics.DrawPath(pen, path);
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        var diameter = radius * 2;
        var arc = new Rectangle(bounds.Location, new Size(diameter, diameter));

        path.AddArc(arc, 180, 90);
        arc.X = bounds.Right - diameter;
        path.AddArc(arc, 270, 90);
        arc.Y = bounds.Bottom - diameter;
        path.AddArc(arc, 0, 90);
        arc.X = bounds.Left;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }
}
