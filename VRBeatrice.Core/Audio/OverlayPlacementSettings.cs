namespace VRBeatrice.Core.Audio;

/// <summary>Wrist-relative transform for the panel (matches previous hard-coded defaults).</summary>
public sealed record OverlayPlacementSettings(float Xm, float Ym, float Zm, float PitchDeg, float YawDeg, float RollDeg)
{
    internal static OverlayPlacementSettings Default { get; } =
        new(-0.044f, 0.015f, -0.131f, 154f, 262f, 0f);

    /// <summary>Merge null migration with intrinsic defaults.</summary>
    internal static OverlayPlacementSettings Coalesce(OverlayPlacementSettings? s) =>
        (s ?? Default).Clamped();

    internal OverlayPlacementSettings Clamped()
    {
        static float ClampM(float v) => Math.Clamp(v, -0.85f, 0.85f);
        static float ClampDeg(float v) => Math.Clamp(v, -720f, 720f);

        return new OverlayPlacementSettings(
            ClampM(Xm),
            ClampM(Ym),
            ClampM(Zm),
            ClampDeg(PitchDeg),
            ClampDeg(YawDeg),
            ClampDeg(RollDeg));
    }
}
