using System.Numerics;
using MSysROMSharp.AI;

namespace MSysEngineSharp.AI;

/// <summary>
/// A place in memory that holds one AI value: the output of a node, an entry of a blackboard, a constant of a file. Inputs do not copy, they look at such a place. Numbers are kept as words, because
/// expressions and inputs also look at one component of a vector.
/// </summary>
public sealed class AICell(AIType type)
{
    private readonly uint[] _words = new uint[3];
    public AIType Type { get; } = type;
    public int Int { get => (int)_words[0]; set => _words[0] = (uint)value; }
    public bool Bool { get => (byte)_words[0] != 0; set => _words[0] = value ? 1u : 0u; }
    public float Float { get => GetFloat(0); set => SetFloat(0, value); }
    public Vector3 Vector { get => new(GetFloat(0), GetFloat(1), GetFloat(2)); set { SetFloat(0, value.X); SetFloat(1, value.Y); SetFloat(2, value.Z); } }
    public string String { get; set; } = "";
    public object? Pointer { get; set; }

    public float GetFloat(int part) => BitConverter.UInt32BitsToSingle(_words[part]);
    public void SetFloat(int part, float value) => _words[part] = BitConverter.SingleToUInt32Bits(value);

    /// <summary>int, bool, float, string or Vector3; for pointers what they point to.</summary>
    public object? Value
    {
        get => Type switch { AIType.Int => Int, AIType.Bool => Bool, AIType.Float => Float, AIType.String => String, AIType.Vector3 => Vector, _ => Pointer };
        set
        {
            switch (Type)
            {
                case AIType.Int: Int = (int)value!; break;
                case AIType.Bool: Bool = (bool)value!; break;
                case AIType.Float: Float = (float)value!; break;
                case AIType.String: String = (string)value!; break;
                case AIType.Vector3: Vector = (Vector3)value!; break;
                default: Pointer = value; break;
            }
        }
    }

    public void CopyFrom(in AIRef from)
    {
        switch (Type)
        {
            case AIType.Float: Float = from.Float; break;
            case AIType.String: String = from.String; break;
            case AIType.Pointer: Pointer = from.Pointer; break;
            default: from.Cell._words.CopyTo(_words, 0); break;
        }
    }

    internal static AICell Of(AIType type, object? value) { var c = new AICell(type); if (value != null) c.Value = value; return c; }
    public override string ToString() => $"{Value}";
}

/// <summary>What a parameter of a node looks at: a value, or one component of a vector (0 to 2) as a float.</summary>
public readonly record struct AIRef(AICell Cell, int Part = 0)
{
    public int Int => Cell.Int;
    public bool Bool => Cell.Bool;
    public float Float => Cell.GetFloat(Part);
    public string String => Cell.String;
    public Vector3 Vector => Cell.Vector;
    public object? Pointer => Cell.Pointer;
}
