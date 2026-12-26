namespace MSysEngineSharp.Frame;

/// <summary>Calculates as the threads of the game do: a number below 2^-126 counts as 0, going in and coming out.</summary>
internal static class Fz
{
    public static float F(float v) => MathF.Abs(v) < 1.17549435e-38f ? MathF.CopySign(0, v) : v;
    public static float Mul(float a, float b) => F(F(a) * F(b));
    public static float Add(float a, float b) => F(F(a) + F(b));
    public static float Div(float a, float b) => F(F(a) / F(b));
    public static float Bits(uint v) => BitConverter.UInt32BitsToSingle(v);
}
