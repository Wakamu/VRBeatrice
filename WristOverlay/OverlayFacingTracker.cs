using System.Numerics;
using Valve.VR;
using VRBeatrice.Core.Audio;

namespace VRBeatrice.WristOverlay;

/// <summary>
/// Uses <see cref="IVRSystem.GetDeviceToAbsoluteTrackingPose"/>.
/// Two separate checks: gaze must point toward the wrist (cosine threshold), and the textured front must face the eyes (cosine &gt; 0, not the same angle threshold as gaze).
/// </summary>
internal readonly struct OverlayFacingScores
{
    /// <summary>Cosine between HMD forward and direction headset → overlay anchor.</summary>
    public float GazeTowardPanel { get; init; }

    /// <summary>
    /// Cosine between panel outward normal and overlay anchor → headset.
    /// Positive ⇒ textured front generally toward you; negative ⇒ back of the quad toward you.
    /// </summary>
    public float FrontTowardEyes { get; init; }
}

internal static class OverlayFacingTracker
{
    /// <summary>
    /// Overlay local axis that points toward the side that shows your texture (<see cref="OVRSharp.Overlay"/> / OpenVR tracked quad).
    /// OpenVR treats <c>+Z</c> as the viewer-facing plane for device-relative overlays; <c>-Z</c> inverts front vs back detection.
    /// </summary>
    private static readonly Vector3 OverlayForwardLocal =
        new Vector3(0f, 0f, 1f);

    internal static bool TryComputeFacingTowardHead(
        IReadOnlyList<TrackedDevicePose_t> renderPoses,
        uint wristDeviceIndex,
        OverlayPlacementSettings placement,
        out OverlayFacingScores scores)
    {
        scores = default;

        if (OpenVR.k_unTrackedDeviceIndexInvalid == wristDeviceIndex
            || wristDeviceIndex >= renderPoses.Count)
            return false;

        var hmdPose = renderPoses[(int)OpenVR.k_unTrackedDeviceIndex_Hmd];
        var wristPose = renderPoses[(int)wristDeviceIndex];

        // Compositor-only WaitGetPoses often leaves bPoseIsValid false for overlay apps; still use matrices when connected.
        if (!wristPose.bDeviceIsConnected)
            return false;

        var hmd = hmdPose.mDeviceToAbsoluteTracking;
        var wrist = wristPose.mDeviceToAbsoluteTracking;

        var eulerMat = OpenVrMath.FromEulerDegrees(placement.PitchDeg, placement.YawDeg, placement.RollDeg);
        var normalDevice = Vector3.Normalize(RotateByUpper3x3RowVector(eulerMat, OverlayForwardLocal));
        var normalWorld = Vector3.Normalize(RotateByDeviceRotation(wrist, normalDevice));

        var headWorld = Translation(hmd);
        var overlayWorld = OverlayOriginWorld(wrist, placement);
        var dirHeadFromOverlay = headWorld - overlayWorld;
        var len = dirHeadFromOverlay.Length();
        if (len < 1e-4f)
            return false;

        dirHeadFromOverlay /= len;
        var dirHeadToOverlay = Vector3.Negate(dirHeadFromOverlay);

        var headFwd = HeadForwardWorld(hmd);
        // Gaze: are you looking toward the wrist area?
        var gazeTowardPanel = Vector3.Dot(headFwd, dirHeadToOverlay);
        // Front vs back: outward normal dotted with overlay → eyes (not combined with gaze — oblique wrist poses stay “front” with small cos).
        var frontTowardEyes = Vector3.Dot(normalWorld, dirHeadFromOverlay);
        scores = new OverlayFacingScores
        {
            GazeTowardPanel = gazeTowardPanel,
            FrontTowardEyes = frontTowardEyes,
        };
        return true;
    }

    private static Vector3 Translation(HmdMatrix34_t m) => new(m.m3, m.m7, m.m11);

    /// <summary>OpenVR rigid basis: AZ column is local +Z in world; −Z is the HMD look direction.</summary>
    private static Vector3 HeadForwardWorld(HmdMatrix34_t deviceToAbsolute)
    {
        var az = new Vector3(deviceToAbsolute.m2, deviceToAbsolute.m6, deviceToAbsolute.m10);
        return Vector3.Normalize(Vector3.Negate(az));
    }

    /// <summary>Overlay anchor in world space using device pose + Xm/Ym/Zm in device-local space.</summary>
    private static Vector3 OverlayOriginWorld(HmdMatrix34_t wristDeviceToWorld, OverlayPlacementSettings p)
    {
        var ov = new Vector3(p.Xm, p.Ym, p.Zm);
        var t = Translation(wristDeviceToWorld);
        return t + RotateByDeviceRotation(wristDeviceToWorld, ov);
    }

    private static Vector3 RotateByDeviceRotation(HmdMatrix34_t m, Vector3 v)
    {
        var x = m.m0 * v.X + m.m4 * v.Y + m.m8 * v.Z;
        var y = m.m1 * v.X + m.m5 * v.Y + m.m9 * v.Z;
        var z = m.m2 * v.X + m.m6 * v.Y + m.m10 * v.Z;
        return new Vector3(x, y, z);
    }

    private static Vector3 RotateByUpper3x3RowVector(Matrix4x4 m, Vector3 v)
    {
        return new Vector3(
            v.X * m.M11 + v.Y * m.M12 + v.Z * m.M13,
            v.X * m.M21 + v.Y * m.M22 + v.Z * m.M23,
            v.X * m.M31 + v.Y * m.M32 + v.Z * m.M33);
    }
}
