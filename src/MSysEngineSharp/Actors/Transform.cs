using MSysROMSharp.Banc;
using System.Numerics;
using MSysEngineSharp.Frame;

namespace MSysEngineSharp.Actors;

/// <summary>Turned and moved: a 3x3 matrix and a position, in the order of the exe's Matrix34f (row by row, with the position at the end of each row).</summary>
public record struct Transform(float R00, float R01, float R02, float R10, float R11, float R12, float R20, float R21, float R22, Vector3 Position)
{
    private const float Epsilon = 1.1920929e-07f;

    public static Transform Identity { get; } = new(1, 0, 0, 0, 1, 0, 0, 0, 1, default);

    /// <summary>The same turn at another place.</summary>
    public readonly Transform At(Vector3 position) => this with { Position = position };

    /// <summary>Whether no number is further off than 2^-23.</summary>
    public readonly bool IsNear(in Transform o)
    {
        static bool N(float a, float b) => MathF.Abs(a - b) <= Epsilon;
        return N(R00, o.R00) && N(R01, o.R01) && N(R02, o.R02) && N(R10, o.R10) && N(R11, o.R11) && N(R12, o.R12) && N(R20, o.R20) && N(R21, o.R21) && N(R22, o.R22)
            && N(Position.X, o.Position.X) && N(Position.Y, o.Position.Y) && N(Position.Z, o.Position.Z);
    }

    // to a quaternion, by the largest of the four squares
    private readonly (float W, float X, float Y, float Z) ToQuaternion()
    {
        float xy = R00 + R11, w = (xy + R22 + 1f) * 0.25f, x = w - (R11 + R22) * 0.5f, y = w - (R00 + R22) * 0.5f, z = w - xy * 0.5f; float r, f;
        if (w > x && w > y && w > z) { r = MathF.Sqrt(w); f = 0.25f / r; return (r, f * (R21 - R12), f * (R02 - R20), f * (R10 - R01)); }
        if (!(w > x) && x > y && x > z) { r = MathF.Sqrt(x); f = 0.25f / r; return (f * (R21 - R12), r, f * (R01 + R10), f * (R02 + R20)); }
        if ((w > x ? !(w > y) : !(x > y)) && y > z) { r = MathF.Sqrt(y); f = 0.25f / r; return (f * (R02 - R20), f * (R10 + R01), r, f * (R12 + R21)); }
        r = MathF.Sqrt(z); f = 0.25f / r; return (f * (R10 - R01), f * (R20 + R02), f * (R21 + R12), r);
    }

    /// <summary>Matrix34CalcCommon::multiply (0x7100837ce0): the second one, seen from the first.</summary>
    public static Transform operator *(in Transform a, in Transform b)
    {
        static float S(float x, float bx, float y, float by, float z, float bz, float t) => Fz.Add(t, Fz.F(MathF.FusedMultiplyAdd(bz, z, Fz.F(MathF.FusedMultiplyAdd(by, y, Fz.Mul(bx, x))))));
        var p = b.Position; var t = a.Position;
        return new(S(a.R00, b.R00, a.R01, b.R10, a.R02, b.R20, 0), S(a.R00, b.R01, a.R01, b.R11, a.R02, b.R21, 0), S(a.R00, b.R02, a.R01, b.R12, a.R02, b.R22, 0),
            S(a.R10, b.R00, a.R11, b.R10, a.R12, b.R20, 0), S(a.R10, b.R01, a.R11, b.R11, a.R12, b.R21, 0), S(a.R10, b.R02, a.R11, b.R12, a.R12, b.R22, 0),
            S(a.R20, b.R00, a.R21, b.R10, a.R22, b.R20, 0), S(a.R20, b.R01, a.R21, b.R11, a.R22, b.R21, 0), S(a.R20, b.R02, a.R21, b.R12, a.R22, b.R22, 0),
            new(S(a.R00, p.X, a.R01, p.Y, a.R02, p.Z, t.X), S(a.R10, p.X, a.R11, p.Y, a.R12, p.Z, t.Y), S(a.R20, p.X, a.R21, p.Y, a.R22, p.Z, t.Z)));
    }
    /// <summary>The way back, as updatePhysicsPause (0x7100e49e1c) has it written out: only for a matrix that turns and moves.</summary>
    public readonly Transform Inverse
    {
        get
        {
            var t = Position; float S(float x, float y, float z) => -Fz.Add(Fz.Add(Fz.Mul(t.X, x), Fz.Mul(t.Y, y)), Fz.Mul(t.Z, z));
            return new(R00, R10, R20, R01, R11, R21, R02, R12, R22, new(S(R00, R10, R20), S(R01, R11, R21), S(R02, R12, R22)));
        }
    }

    /// <summary>
    /// 0x7100860160: how fast something turns that goes from one rotation to the other in this time, as an axis with the angle in radians per second for its length.
    /// The game takes the arc cosine from the math library of the console, which is not in the exe. Here it is that of .NET, so the last bits can differ.
    /// </summary>
    /// <param name="frames">In frames of 1/30 s.</param>
    /// <param name="from">Only the rotation counts.</param>
    /// <param name="to">Likewise.</param>
    public static Vector3 AngularVelocity(float frames, in Transform from, in Transform to)
    {
        var (w, x, y, z) = from.ToQuaternion(); var (tw, tx, ty, tz) = to.ToQuaternion();
        float n = z * z + (y * y + (x * x + w * w)); if (n > Epsilon) { n = 1f / n; (w, x, y, z) = (w * n, n * -x, n * -y, n * -z); } else (x, y, z) = (-x, -y, -z);
        float rw = tw * w - tx * x - ty * y - tz * z, rx = tx * w + tw * x + ty * z - tz * y, ry = tz * x + (ty * w + (tw * y - tx * z)), rz = tz * w + (tx * y + tw * z - ty * x);
        float length = MathF.Sqrt(rz * rz + (rw * rw + rx * rx + ry * ry)); if (length > Small) { length = 1f / length; (rw, rx, ry, rz) = (length * rw, length * rx, length * ry, length * rz); }
        if (rw < 0) (rw, rx, ry, rz) = (-rw, -rx, -ry, -rz);
        length = MathF.Sqrt(rz * rz + (ry * ry + rx * rx)); if (length <= Small) (rx, ry, rz) = (0, 0, 0); else { length = 1f / length; (rx, ry, rz) = (length * rx, length * ry, length * rz); }
        float speed = rw > 1f ? 0 : SdkMath.Acos(rw); speed = (speed + speed) * 30f / frames; return new(rx * speed, ry * speed, rz * speed);
    }
    private const float Small = 9.094947e-14f;
}
