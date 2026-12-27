using System.Numerics;
using MSysEngineSharp.Frame;

namespace MSysEngineSharp.Actors;

/// <summary>How the tables of the game want a distance to be measured (engine::actor::DistanceType).</summary>
public enum DistanceType { EuclideanXYZ, EuclideanXZ, EuclideanXY, EuclideanYZ, ManhattanXYZ = 10, ManhattanXZ, ManhattanXY, ManhattanYZ, ChebyshevXYZ = 20, ChebyshevXZ, ChebyshevXY, ChebyshevYZ }

public static class DistanceTypes
{
    /// <summary>CheckDistance (0x7100b93eb0). The types XY and YZ are in the tables of the exe, but it measures all of those as <see cref="DistanceType.EuclideanXYZ"/>.</summary>
    public static bool IsWithin(this DistanceType type, float radius, Vector3 a, Vector3 b)
    {
        float x = Fz.F(a.X - b.X), y = Fz.F(a.Y - b.Y), z = Fz.F(a.Z - b.Z);
        return type switch
        {
            DistanceType.EuclideanXZ => Add(x * x, z * z) <= Fz.F(radius * radius),
            DistanceType.ManhattanXYZ => Add(Add(Math.Abs(x), Math.Abs(y)), Math.Abs(z)) <= radius,
            DistanceType.ManhattanXZ => Add(Math.Abs(x), Math.Abs(z)) <= radius,
            DistanceType.ChebyshevXYZ => Math.Max(Math.Max(Math.Abs(x), Math.Abs(y)), Math.Abs(z)) <= radius,
            DistanceType.ChebyshevXZ => Math.Max(Math.Abs(x), Math.Abs(z)) <= radius,
            _ => Add(Add(x * x, y * y), z * z) <= Fz.F(radius * radius),
        };
    }
    /// <summary>CalcDistance (0x710098ca30).</summary>
    public static float Between(this DistanceType type, Vector3 a, Vector3 b)
    {
        float x = Fz.F(a.X - b.X), y = Fz.F(a.Y - b.Y), z = Fz.F(a.Z - b.Z);
        return type switch
        {
            DistanceType.EuclideanXZ => MathF.Sqrt(Add(x * x, z * z)), DistanceType.ManhattanXYZ => Add(Add(Math.Abs(x), Math.Abs(y)), Math.Abs(z)), DistanceType.ManhattanXZ => Add(Math.Abs(x), Math.Abs(z)),
            DistanceType.ChebyshevXYZ => Math.Max(Math.Max(Math.Abs(x), Math.Abs(y)), Math.Abs(z)), DistanceType.ChebyshevXZ => Math.Max(Math.Abs(x), Math.Abs(z)), _ => MathF.Sqrt(Add(Add(x * x, y * y), z * z)),
        };
    }
    private static float Add(float p, float q) => Fz.F(Fz.F(p) + Fz.F(q));
}
