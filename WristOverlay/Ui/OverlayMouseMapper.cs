namespace VRBeatrice.WristOverlay.Ui;

/// <summary>
/// OpenVR overlay mouse coords use GL space (origin bottom-left). GDI+ uses top-left.
/// </summary>
internal static class OverlayMouseMapper
{
    public static Point ToPixelCoordinates(float mouseX, float mouseY, int textureWidth, int textureHeight)
    {
        var pixelX = mouseX;
        var pixelY = mouseY;

        // Some runtimes report 0..1 even when MouseScale is set.
        if (pixelX >= 0f && pixelX <= 1f && pixelY >= 0f && pixelY <= 1f)
        {
            pixelX *= textureWidth;
            pixelY *= textureHeight;
        }

        var x = (int)Math.Clamp(Math.Round(pixelX), 0, textureWidth - 1);
        var y = (int)Math.Clamp(Math.Round(textureHeight - pixelY), 0, textureHeight - 1);
        return new Point(x, y);
    }
}
