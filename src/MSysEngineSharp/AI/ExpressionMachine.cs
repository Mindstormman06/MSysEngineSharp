using System.Buffers.Binary;
using System.Numerics;
using MSysROMSharp.AI;
using MSysEngineSharp.Frame;

namespace MSysEngineSharp.AI;

/// <summary>What the exe's parts of an expression can reach (the last argument of its functions).</summary>
public readonly struct ExpressionCall(AIContext context, bool enters)
{
    public AIContext Context { get; } = context;
    public AIBlackboard Blackboard => Context.Blackboard;
    public AIController Controller => Context.Controller;
    public bool Enters { get; } = enters;
}

/// <summary>
/// The working memory of the expressions of a file. Arguments and results of functions are in it one after the other. AppMain (0x7100e7ac68) has the processor take numbers under 2^-126 as 0, going in and
/// coming out of every sum; what is only copied keeps its bits (GetInt and SetInt).
/// </summary>
public sealed class ExpressionMemory(int size)
{
    private readonly byte[] _bytes = new byte[size]; private readonly Dictionary<int, string> _strings = [];
    public int GetInt(int at) => BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(at));
    public void SetInt(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(_bytes.AsSpan(at), value);
    public float GetFloat(int at) => Fz.F(BitConverter.Int32BitsToSingle(GetInt(at)));
    public void SetFloat(int at, float value) => SetInt(at, BitConverter.SingleToInt32Bits(Fz.F(value)));
    /// <summary>Four bytes, as they are.</summary>
    public void Copy(int to, int from) => SetInt(to, GetInt(from));
    public bool GetBool(int at) => _bytes[at] != 0;
    public void SetBool(int at, bool value) => _bytes[at] = value ? (byte)1 : (byte)0;
    public Vector3 GetVector(int at) => new(GetFloat(at), GetFloat(at + 4), GetFloat(at + 8));
    public void SetVector(int at, Vector3 v) { SetFloat(at, v.X); SetFloat(at + 4, v.Y); SetFloat(at + 8, v.Z); }
    public string GetString(int at) => _strings.GetValueOrDefault(at, "");
    public void SetString(int at, string value) => _strings[at] = value;
}

/// <summary>Runs expressions (expr::evaluateExpression 0x7100ab3550) on the working memory of one file.</summary>
public sealed class ExpressionMachine
{
    private const int Bool = 2, Int = 3, Float = 4, String = 5, Vector = 6;
    private const byte Immediate = 0, Text = 1, Work = 2, Constant = 3, Out = 5, In = 6, Storage = 7, BlackboardOut = 9, BlackboardIn = 10;
    private readonly AIContext _context; private readonly ExpressionMemory _work; private readonly byte[] _constants; private readonly ExpressionFunction?[] _functions; private readonly int _texts;

    internal ExpressionMachine(AIContext context)
    {
        _context = context; var file = context.File; var x = file.Expressions; if (x == null) { _work = new(0); _constants = []; _functions = []; return; }
        int start = BinaryPrimitives.ReadInt32LittleEndian(file.Data.Span[0x44..]);
        _work = new(BinaryPrimitives.ReadInt32LittleEndian(file.Data.Span[(start + 8)..]) + 64); _constants = [.. x.Constants.Span, .. new byte[16]]; _texts = start + BinaryPrimitives.ReadInt32LittleEndian(file.Data.Span[(start + 0x28)..]);
        _functions = x.Signatures.Select(s => context.Controller.Functions.GetValueOrDefault(s)).ToArray();
    }

    // one place that an instruction names, for the time of the instruction
    private readonly ref struct Place(ExpressionMachine m, byte kind, int offset, AIExpressionItem? item, AIElement? node, int type)
    {
        private AIRef Cell => kind switch
        {
            Out => new(item!.Output, offset / 4), In => item!.Input is { } r ? new(r.Cell, r.Part + offset / 4) : new(new AICell(AIType.Vector3), offset / 4),
            _ => type == Float && (offset & 0x8000) != 0 ? new(Entry(AIType.Vector3, offset & 0xff), (offset >> 8 & 0x7f) / 4) : new(Entry(AIParameters.OutputTypes[type], offset)),
        };
        // for a node of the kind Expression, places 9 and 10 are its own outputs and inputs, otherwise the blackboard
        private AICell Entry(AIType t, int index) => node is ExpressionNode e ? kind == BlackboardOut ? e.OutputAt(t, index) : e.InputAt(t, index).Cell : m._context.Blackboard[t, index];

        private int Word(int at) => kind switch
        {
            Work => m._work.GetInt(offset + at), Constant => BinaryPrimitives.ReadInt32LittleEndian(m._constants.AsSpan(offset + at)), Storage => BinaryPrimitives.ReadInt32LittleEndian(item!.Storage.AsSpan(offset + at)),
            _ => Cell is var c ? BitConverter.SingleToInt32Bits(c.Cell.GetFloat(c.Part + at / 4)) : 0,
        };
        private void Word(int at, int v)
        {
            if (kind == Work) m._work.SetInt(offset + at, v); else if (kind == Storage) BinaryPrimitives.WriteInt32LittleEndian(item!.Storage.AsSpan(offset + at), v);
            else { var c = Cell; c.Cell.SetFloat(c.Part + at / 4, BitConverter.Int32BitsToSingle(v)); }
        }

        public int AsInt { get => kind == Immediate ? offset : Word(0); set => Word(0, value); }
        public float AsFloat { get => kind == Immediate ? offset : BitConverter.Int32BitsToSingle(Word(0)); set => Word(0, BitConverter.SingleToInt32Bits(value)); }
        public bool AsBool
        {
            get => kind == Immediate ? offset != 0 : kind == Constant ? m._constants[offset] != 0 : kind == Storage ? item!.Storage[offset] != 0 : kind == Work ? m._work.GetBool(offset) : (byte)Word(0) != 0;
            set { if (kind == Work) m._work.SetBool(offset, value); else if (kind == Storage) item!.Storage[offset] = value ? (byte)1 : (byte)0; else Cell.Cell.Bool = value; }
        }
        public Vector3 AsVector { get => new(BitConverter.Int32BitsToSingle(Word(0)), BitConverter.Int32BitsToSingle(Word(4)), BitConverter.Int32BitsToSingle(Word(8))); set { for (int k = 0; k < 3; k++) Word(4 * k, BitConverter.SingleToInt32Bits(value[k])); } }
        // what sums take and give
        public float Number { get => Fz.F(AsFloat); set => AsFloat = Fz.F(value); }
        public Vector3 Numbers { get => NoTiny(AsVector); set => AsVector = NoTiny(value); }
        private static Vector3 NoTiny(Vector3 v) => new(Fz.F(v.X), Fz.F(v.Y), Fz.F(v.Z));
        public string AsString { get => kind == Text ? m.TextAt(offset) : kind == Work ? m._work.GetString(offset) : Cell.String; set { if (kind == Work) m._work.SetString(offset, value); else Cell.Cell.String = value; } }
    }

    private string TextAt(int offset) { var s = _context.File.Data.Span[(_texts + offset)..]; return System.Text.Encoding.UTF8.GetString(s[..s.IndexOf((byte)0)]); }

    internal void Run(IReadOnlyList<AIInstruction> code, AIExpressionItem? item, bool enters, AIElement? node = null)
    {
        for (int pc = 0; (uint)pc < code.Count;)
        {
            var i = code[pc]; Place d = new(this, i.DestinationPlace, i.Destination, item, node, i.Type), s = new(this, i.SourcePlace, i.Source, item, node, i.Type); pc++;
            switch (i.OpCode)
            {
                case 1: return;
                case 2:
                    switch (i.Type) { case Bool: d.AsBool = s.AsBool; break; case Int: d.AsInt = s.AsInt; break; case Float: d.AsFloat = s.AsFloat; break; case String: d.AsString = s.AsString; break; case Vector: d.AsVector = s.AsVector; break; }
                    break;
                case 3: if (i.Type == Int) d.AsInt = -d.AsInt; else if (i.Type == Float) d.Number = -d.Number; else d.Numbers = -d.Numbers; break;
                case 4: d.AsBool = !d.AsBool; break;
                case 5: if (i.Type == Int) d.AsInt += s.AsInt; else if (i.Type == Float) d.Number += s.Number; else d.Numbers += s.Numbers; break;
                case 6: if (i.Type == Int) d.AsInt -= s.AsInt; else if (i.Type == Float) d.Number -= s.Number; else d.Numbers -= s.Numbers; break;
                case 7: if (i.Type == Int) d.AsInt *= s.AsInt; else d.Number *= s.Number; break;
                case 8: if (i.Type == Int) d.AsInt = Divide(d.AsInt, s.AsInt); else d.Number /= s.Number; break;
                case 9: { int a = d.AsInt, b = s.AsInt; d.AsInt = a - Divide(a, b) * b; } break;
                case 0xA: d.AsInt++; break;
                case 0xB: d.AsInt--; break;
                case 0xC: d.Numbers *= new Place(this, i.SourcePlace, i.Source, item, node, Float).Number; break;
                case 0xD: d.Numbers *= 1 / new Place(this, i.SourcePlace, i.Source, item, node, Float).Number; break;
                case 0xE: d.AsInt <<= s.AsInt; break;
                case 0xF: d.AsInt >>= s.AsInt; break;
                // what compares writes a bool where the first number was
                case 0x10: d.AsBool = i.Type == Int ? d.AsInt < s.AsInt : d.Number < s.Number; break;
                case 0x11: d.AsBool = i.Type == Int ? d.AsInt <= s.AsInt : d.Number <= s.Number; break;
                case 0x12: d.AsBool = i.Type == Int ? d.AsInt > s.AsInt : d.Number > s.Number; break;
                case 0x13: d.AsBool = i.Type == Int ? d.AsInt >= s.AsInt : d.Number >= s.Number; break;
                case 0x14: d.AsBool = AreEqual(i.Type, d, s); break;
                case 0x15: d.AsBool = !AreEqual(i.Type, d, s); break;
                case 0x16: d.AsInt &= s.AsInt; break;
                case 0x17: d.AsInt ^= s.AsInt; break;
                case 0x18: d.AsInt |= s.AsInt; break;
                case 0x19: { bool b = s.AsBool; d.AsBool = d.AsBool && b; } break;
                case 0x1A: { bool b = s.AsBool; d.AsBool = d.AsBool || b; } break;
                case 0x1B: Call(i, enters); break;
                case 0x1C: if (i.DestinationPlace == Immediate ? i.Source == 0 : !d.AsBool) pc = i.Source; break;
                case 0x1D: pc = i.Source; break;
            }
        }
    }

    // as the processor does: by 0 is 0
    private static int Divide(int a, int b) => b == 0 ? 0 : b == -1 ? unchecked(-a) : a / b;
    private static bool AreEqual(int type, Place a, Place b) => type switch { Bool => a.AsBool == b.AsBool, Int => a.AsInt == b.AsInt, Float => a.Number == b.Number, String => a.AsString == b.AsString, _ => a.Numbers == b.Numbers };

    private void Call(AIInstruction i, bool enters)
    {
        int k = (uint)i.Call < _functions.Length ? i.Call : 0;
        if (_functions[k] is { } f) f(_work, i.DestinationPlace | i.SourcePlace << 8, new(_context, enters)); else _context.Controller.Report($"AI: the expression function {_context.File.Expressions!.Signatures[k]}");
    }
}
