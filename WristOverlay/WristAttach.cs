using System.Numerics;
using OVRSharp;
using VRBeatrice.Core.Audio;

namespace VRBeatrice.WristOverlay;

internal static class WristAttach
{
    public static Overlay.TrackedDeviceRole ResolveHandRole()
    {
        var hand = Environment.GetEnvironmentVariable("VRBEATRICE_HAND");
        return string.Equals(hand, "left", StringComparison.OrdinalIgnoreCase)
            ? Overlay.TrackedDeviceRole.LeftHand
            : Overlay.TrackedDeviceRole.RightHand;
    }

    public static void Apply(Overlay overlay, OverlayPlacementSettings placement)
    {
        var p = placement.Clamped();
        var translation = Matrix4x4.CreateTranslation(p.Xm, p.Ym, p.Zm);
        var rotation = OpenVrMath.FromEulerDegrees(p.PitchDeg, p.YawDeg, p.RollDeg);

        overlay.Transform = OpenVrMath.ToHmdMatrix34(rotation * translation);
        overlay.TrackedDevice = ResolveHandRole();
    }
}
