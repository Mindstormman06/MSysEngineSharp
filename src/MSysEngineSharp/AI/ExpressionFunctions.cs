using MSysROMSharp.Banc;
using System.Numerics;
using MSysROMSharp.AI;
using MSysEngineSharp.Frame;

namespace MSysEngineSharp.AI;

/// <summary>A function that expressions can call. Its arguments are one after the other from <paramref name="at"/> on, and so is its result.</summary>
public delegate void ExpressionFunction(ExpressionMemory memory, int at, ExpressionCall call);

/// <summary>
/// The functions that the exe registers for expressions (as::ExpressionMgr::initialize 0x7100faadfc and as::RegisterCallbacks 0x7100f5c7b4), by the text that the files name them with.
/// Sin, Cos, Tan, Asin, Acos, Atan, Atan2, Exp, Log and Pow are functions of the console's system and not of the exe; here they are those of .NET, so the last bit can differ.
/// </summary>
public static class ExpressionFunctions
{
    public static IReadOnlyDictionary<string, ExpressionFunction> All { get; } = Make();

    private static Dictionary<string, ExpressionFunction> Make()
    {
        var f = new Dictionary<string, ExpressionFunction>
        {
            ["CastIntToFloat( Float, Int )"] = (m, a, _) => m.SetFloat(a, m.GetInt(a)), ["CastFloatToInt( Int, Float )"] = (m, a, _) => m.SetInt(a, (int)m.GetFloat(a)),
            ["ClampMinMax( Int, Int, Int, Int )"] = (m, a, _) => { int low = m.GetInt(a), v = m.GetInt(a + 4), high = m.GetInt(a + 8); m.SetInt(a, v < low ? low : v > high ? high : v); },
            ["ClampMinMax( Float, Float, Float, Float )"] = (m, a, _) => { float low = m.GetFloat(a), v = m.GetFloat(a + 4), high = m.GetFloat(a + 8); m.Copy(a, v < low ? a : v > high ? a + 8 : a + 4); },
            ["Min( Int, Int, Int )"] = (m, a, _) => m.SetInt(a, Math.Min(m.GetInt(a), m.GetInt(a + 4))), ["Max( Int, Int, Int )"] = (m, a, _) => m.SetInt(a, Math.Max(m.GetInt(a), m.GetInt(a + 4))),
            ["Min( Float, Float, Float )"] = (m, a, _) => m.Copy(a, m.GetFloat(a) < m.GetFloat(a + 4) ? a : a + 4), ["Max( Float, Float, Float )"] = (m, a, _) => m.Copy(a, m.GetFloat(a) > m.GetFloat(a + 4) ? a : a + 4),
            ["Abs( Int, Int )"] = (m, a, _) => { int x = m.GetInt(a); m.SetInt(a, x < 0 ? unchecked(-x) : x); }, ["Abs( Float, Float )"] = (m, a, _) => { if (!(m.GetFloat(a) >= 0)) m.SetInt(a, m.GetInt(a) ^ int.MinValue); },
            ["GetRand( Int, Int )"] = (m, a, c) => m.SetInt(a, (int)c.Controller.Random.GetU32((uint)m.GetInt(a))), ["GetRand( Float, Float )"] = (m, a, c) => m.SetFloat(a, c.Controller.Random.GetF32() * m.GetFloat(a)),
            // nothing between them: the first one, and no random number is taken
            ["GetRandRange( Int, Int, Int )"] = (m, a, c) => { int low = m.GetInt(a), high = m.GetInt(a + 4); if (high >= low) m.SetInt(a, low + (int)c.Controller.Random.GetU32((uint)(high - low))); },
            ["GetRandRange( Float, Float, Float )"] = (m, a, c) => { float low = m.GetFloat(a), high = m.GetFloat(a + 4); if (high >= low) m.SetFloat(a, (high - low) * c.Controller.Random.GetF32() + low); },
            ["EqualsEpsilon( Bool, Float, Float, Float )"] = (m, a, _) => m.SetBool(a, IsNear(m.GetFloat(a), m.GetFloat(a + 4), m.GetFloat(a + 8))),
            ["(Vector3F).EqualsEpsilon( Bool, Vector3F, Float )"] = (m, a, _) => { Vector3 x = m.GetVector(a), y = m.GetVector(a + 12); float e = m.GetFloat(a + 24); m.SetBool(a, IsNear(x.X, y.X, e) && IsNear(x.Y, y.Y, e) && IsNear(x.Z, y.Z, e)); },
            ["Normalize( Vector3F, Vector3F )"] = Normalize, ["(Vector3F).Normalized( Vector3F )"] = Normalize,
            ["Lerp( Vector3F, Vector3F, Vector3F, Float )"] = (m, a, _) => { Vector3 x = m.GetVector(a), y = m.GetVector(a + 12); float t = m.GetFloat(a + 24); m.SetVector(a, new(L(x.X, y.X, t), L(x.Y, y.Y, t), L(x.Z, y.Z, t))); },
            ["GetX( Float, Vector3F )"] = (_, _, _) => { }, ["GetY( Float, Vector3F )"] = (m, a, _) => m.SetInt(a, m.GetInt(a + 4)), ["GetZ( Float, Vector3F )"] = (m, a, _) => m.SetInt(a, m.GetInt(a + 8)),
            ["SetX( Vector3F, Vector3F, Float )"] = (m, a, _) => m.SetInt(a, m.GetInt(a + 12)), ["SetY( Vector3F, Vector3F, Float )"] = (m, a, _) => m.SetInt(a + 4, m.GetInt(a + 12)), ["SetZ( Vector3F, Vector3F, Float )"] = (m, a, _) => m.SetInt(a + 8, m.GetInt(a + 12)),
            ["Chase( Float, Float, Float, Float )"] = (m, a, _) =>
            {
                float v = m.GetFloat(a), to = m.GetFloat(a + 4), step = m.GetFloat(a + 8);
                if (v < to) { step += v; if (step < v || step >= to) m.Copy(a, a + 4); else m.SetFloat(a, step); } else if (v > to) { step = v - step; if (v < step || step <= to) m.Copy(a, a + 4); else m.SetFloat(a, step); }
            },
            ["(Vector3F).Cross( Vector3F, Vector3F )"] = (m, a, _) => m.SetVector(a, Cross(m.GetVector(a), m.GetVector(a + 12))),
            ["(Vector3F).CalcAngle( Float, Vector3F )"] = (m, a, _) => { Vector3 x = m.GetVector(a), y = m.GetVector(a + 12); m.SetFloat(a, SdkMath.Atan2(MathF.Sqrt(Dot(Cross(x, y), Cross(x, y))), Dot(x, y))); },
            ["StepRate( Float )"] = (m, a, c) => m.SetFloat(a, c.Controller.Frames), ["IsEnter( Bool )"] = (m, a, c) => m.SetInt(a, c.Enters ? 1 : 0),
            ["GetBBCodeBool( Bool, Int )"] = (m, a, c) => m.SetBool(a, c.Blackboard[AIType.Bool, m.GetInt(a)].Bool), ["GetBBCodeInt( Int, Int )"] = (m, a, c) => m.SetInt(a, c.Blackboard[AIType.Int, m.GetInt(a)].Int),
            ["GetBBCodeFloat( Float, Int )"] = (m, a, c) => m.SetFloat(a, c.Blackboard[AIType.Float, m.GetInt(a)].Float), ["GetBBCodeString( String, Int )"] = (m, a, c) => m.SetString(a, c.Blackboard[AIType.String, m.GetInt(a)].String),
            ["GetBBCodeVector3F( Vector3F, Int )"] = (m, a, c) => m.SetVector(a, c.Blackboard[AIType.Vector3, m.GetInt(a)].Vector),
            // by name, which no file of the game uses: 0 if there is none. The name lies at the next multiple of 8
            ["GetBB( Bool, String )"] = (m, a, c) => m.SetInt(a, c.Blackboard[AIType.Bool, m.GetString(a + 7 & ~7)]?.Bool == true ? 1 : 0), ["GetBB( Int, String )"] = (m, a, c) => m.SetInt(a, c.Blackboard[AIType.Int, m.GetString(a + 7 & ~7)]?.Int ?? 0),
            ["GetBB( Float, String )"] = (m, a, c) => m.SetFloat(a, c.Blackboard[AIType.Float, m.GetString(a + 7 & ~7)]?.Float ?? 0), ["GetBB( String, String )"] = (m, a, c) => m.SetString(a, c.Blackboard[AIType.String, m.GetString(a + 7 & ~7)]?.String ?? ""),
            ["GetBB( Vector3F, String )"] = (m, a, c) => m.SetVector(a, c.Blackboard[AIType.Vector3, m.GetString(a + 7 & ~7)]?.Vector ?? default),
            // of the actor whose AI this is; without one nothing is written
            ["Actor.Pos( Vector3F )"] = (m, a, c) => { if (c.Controller.Actor is { } x) m.SetVector(a, x.Transform.Position); }, ["Actor.HomePos( Vector3F )"] = (m, a, c) => { if (c.Controller.Actor is { } x) m.SetVector(a, x.HomeNow.Position); },
            ["Actor.Right( Vector3F )"] = (m, a, c) => { if (c.Controller.Actor is { } x) m.SetVector(a, new(x.Transform.R00, x.Transform.R10, x.Transform.R20)); }, ["Actor.Up( Vector3F )"] = (m, a, c) => { if (c.Controller.Actor is { } x) m.SetVector(a, new(x.Transform.R01, x.Transform.R11, x.Transform.R21)); },
            ["Actor.Forward( Vector3F )"] = (m, a, c) => { if (c.Controller.Actor is { } x) m.SetVector(a, new(x.Transform.R02, x.Transform.R12, x.Transform.R22)); },
        };
        foreach (string t in new[] { "Bool", "Int", "Float", "String", "Vector3F" }) f[$"GetBB{t}( {t}, String )"] = f[$"GetBB( {t}, String )"];
        f["Cast( Float, Int )"] = f["CastIntToFloat( Float, Int )"]; f["Cast( Int, Float )"] = f["CastFloatToInt( Int, Float )"];
        One("Sqrt", x => MathF.Sqrt(N(x))); One("Exp", x => SdkMath.Exp(x)); One("Log", x => SdkMath.Log(x)); One("Log2", x => SdkMath.Log(x) * 1.442695f); One("Log10", x => SdkMath.Log10(x));
        One("Sin", x => SdkMath.Sin(x)); One("Cos", x => SdkMath.Cos(x)); One("Tan", x => SdkMath.Tan(x)); One("Atan", x => SdkMath.Atan(x));
        One("Asin", x => x < -1 ? -MathF.PI / 2 : x > 1 ? MathF.PI / 2 : SdkMath.Asin(x)); One("Acos", x => x < -1 ? MathF.PI : x > 1 ? 0 : SdkMath.Acos(x));
        f["Pow( Float, Float, Float )"] = (m, a, _) => m.SetInt(a, BitConverter.SingleToInt32Bits(SdkMath.Pow(BitConverter.Int32BitsToSingle(m.GetInt(a)), BitConverter.Int32BitsToSingle(m.GetInt(a + 4)))));
        Of("Length", v => MathF.Sqrt(Dot(v, v))); Of("LengthXZ", v => MathF.Sqrt(Flat(v))); Of("SquaredLength", v => Dot(v, v)); Of("SquaredLengthXZ", Flat);
        Two("Distance", (a, b) => MathF.Sqrt(Dot(a - b, a - b))); Two("SquaredDistance", (a, b) => Dot(a - b, a - b)); Two("Dot", Dot);
        Two("DistanceXZ", (a, b) => MathF.Sqrt(Flat(a - b))); Two("SquaredDistanceXZ", (a, b) => Flat(a - b));
        return f;

        void One(string name, Func<float, float> g) => f[$"{name}( Float, Float )"] = (m, a, _) => m.SetInt(a, BitConverter.SingleToInt32Bits(g(BitConverter.Int32BitsToSingle(m.GetInt(a)))));        // as it lies there: the console's functions deal with tiny numbers themselves
        void Of(string name, Func<Vector3, float> g) => f[$"(Vector3F).{name}( Float )"] = (m, a, _) => m.SetFloat(a, g(m.GetVector(a)));
        void Two(string name, Func<Vector3, Vector3, float> g) => f[$"(Vector3F).{name}( Float, Vector3F )"] = (m, a, _) => m.SetFloat(a, g(m.GetVector(a), m.GetVector(a + 12)));
    }

    // written out, so that the sums are made in the exe's order
    private static float Dot(Vector3 a, Vector3 b) => N(N(N(a.X * b.X) + N(a.Y * b.Y)) + N(a.Z * b.Z));
    private static float N(float f) => Fz.F(f);
    private static float L(float x, float y, float t) => x + N(t * N(y - x));
    private static float Flat(Vector3 v) => N(N(v.X * v.X) + N(v.Z * v.Z));
    private static Vector3 Cross(Vector3 a, Vector3 b) => new(N(a.Y * b.Z) - N(a.Z * b.Y), N(a.Z * b.X) - N(b.Z * a.X), N(b.Y * a.X) - N(a.Y * b.X));
    private static bool IsNear(float a, float b, float e) => a - b >= -e && a - b <= e;

    /// <summary>sead::Vector3f::normalize (0x7100ded784).</summary>
    private static void Normalize(ExpressionMemory m, int at, ExpressionCall _)
    {
        var v = m.GetVector(at); float l = MathF.Sqrt(Dot(v, v));
        if (l <= 9.094947e-14f) { m.SetVector(at, default); return; }
        if (float.IsPositiveInfinity(l)) { float k = BitConverter.UInt32BitsToSingle(0x1f13cd3b); v = new(v.X * k, v.Y * k, v.Z * k); l = MathF.Sqrt(Dot(v, v)); }
        l = 1 / l; m.SetVector(at, new(l * v.X, l * v.Y, l * v.Z));
    }
}
