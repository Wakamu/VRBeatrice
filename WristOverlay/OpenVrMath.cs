using System.Numerics;
using Valve.VR;

namespace VRBeatrice.WristOverlay;

internal static class OpenVrMath
{
    /// <summary>
    /// Converts a <see cref="Matrix4x4"/> (<c>System.Numerics</c>, row-vector: <c>p' = p * M</c>, translation row <c>M41–M43</c>)
    /// to OpenVR <see cref="HmdMatrix34_t"/> (column-vector math: mathematical columns AX,AY,AZ and translation; memory row-major —
    /// see Valve OpenVR wiki <c>Matrix-Usage-Example</c>). Transposes the 3×3 and moves translation into <c>m[0..2][3]</c>.
    /// </summary>
    public static HmdMatrix34_t ToHmdMatrix34(Matrix4x4 matrix) => new()
    {
        m0 = matrix.M11,
        m1 = matrix.M21,
        m2 = matrix.M31,
        m3 = matrix.M41,
        m4 = matrix.M12,
        m5 = matrix.M22,
        m6 = matrix.M32,
        m7 = matrix.M42,
        m8 = matrix.M13,
        m9 = matrix.M23,
        m10 = matrix.M33,
        m11 = matrix.M43,
    };

    public static Matrix4x4 FromEulerDegrees(float pitchX, float yawY, float rollZ)
    {
        var radians = new Vector3(
            DegreesToRadians(pitchX),
            DegreesToRadians(yawY),
            DegreesToRadians(rollZ));

        return Matrix4x4.CreateRotationX(radians.X)
             * Matrix4x4.CreateRotationY(radians.Y)
             * Matrix4x4.CreateRotationZ(radians.Z);
    }

    private static float DegreesToRadians(float degrees) => degrees * (MathF.PI / 180f);
}
