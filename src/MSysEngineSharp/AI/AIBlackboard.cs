using System.Buffers.Binary;
using MSysROMSharp.AI;

namespace MSysEngineSharp.AI;

/// <summary>
/// The blackboard of a file that runs (ai::Blackboard). An entry holds its own value, or it is linked: to the entry of the same name in an outer blackboard (that of the root file, or one that the controller was
/// given), to one of the module's caller, or to a value that several AIs share.
/// </summary>
public sealed class AIBlackboard
{
    private const uint Inherited = 0x00400000, OwnOnly = 0x00800000, FromFile = 0x80000000;       // of the word with the name

    private sealed class Entry
    {
        public required AIBlackboardEntry Data; public required uint Flags; public required AICell Own; public required object? Default;
        public (AIBlackboard Outer, int Index)? Outer; public (int Context, int Index)? Module; public AICell? Shared;
    }

    private readonly Entry[][] _entries = new Entry[6][];
    private readonly AIController _controller;
    public IReadOnlyList<AIBlackboard> Outer { get; }

    internal AIBlackboard(AIFile file, AIController controller, IReadOnlyList<AIBlackboard> outer)
    {
        _controller = controller; Outer = outer; var b = file.Data; int bb = I(b, 0x20);
        // the order in the file: strings, ints, floats, bools, vectors, pointers
        var words = file.Blackboard.Select((e, i) => (e, Flags: (uint)I(b, bb + 0x30 + 8 * i))).ToArray();
        // a bool takes four bytes in the file like every other value; AIBlackboardEntry.Default of MSysROMSharp (bce2d73) reads them one byte apart, so they are read here
        int bools = bb == 0 ? 0 : bb + 0x30 + (U(b, bb + 0x28) + U(b, bb + 0x2A)) * 8 + U(b, bb + 8 * 3 + 4);
        for (int t = 0; t < 6; t++) _entries[t] = words.Where(x => (int)x.e.Type == t).Select((x, i) => new Entry { Data = x.e, Flags = x.Flags, Own = new((AIType)t), Default = (AIType)t == AIType.Bool ? I(b, bools + 4 * i) != 0 : x.e.Default }).ToArray();
    }

    private static int U(ReadOnlyMemory<byte> b, int at) => BinaryPrimitives.ReadUInt16LittleEndian(b.Span[at..]);
    private static int I(ReadOnlyMemory<byte> b, int at) => BinaryPrimitives.ReadInt32LittleEndian(b.Span[at..]);

    /// <summary>initialize (0x71022cc4e8): the values of the file, then the links.</summary>
    internal void Initialize()
    {
        Reset();
        for (int t = 0; t < 6; t++)
            foreach (var e in _entries[t])
            {
                e.Outer = null; if ((e.Flags & (FromFile | OwnOnly | Inherited)) != 0) continue;
                foreach (var o in Outer) if (Array.FindIndex(o._entries[t], x => x.Data.Name == e.Data.Name && (x.Flags & (FromFile | OwnOnly | Inherited)) == 0) is var k and >= 0) { e.Outer = (o, k); break; }
            }
        // initializeDefaults (0x7100de8b98): entries with a file are shared by all that ask for the same name and file
        foreach (var l in _entries) foreach (var e in l) if (e.Outer == null && (e.Flags & FromFile) != 0) e.Shared = _controller.Shared?.Invoke(e.Data);
    }

    /// <summary>Gives all entries of its own the values of the file.</summary>
    public void Reset() { foreach (var l in _entries) foreach (var e in l) { if (e.Default != null) e.Own.Value = e.Default; else e.Own.Pointer = null; } }

    public int Count(AIType type) => _entries[(int)type].Length;
    public string Name(AIType type, int index) => _entries[(int)type][index].Data.Name;
    /// <summary>-1: none.</summary>
    public int Find(AIType type, string name) => Array.FindIndex(_entries[(int)type], e => e.Data.Name == name);

    /// <summary>Where the value of an entry is, after all links. A number that is too high takes the first entry, as in the exe.</summary>
    public AICell this[AIType type, int index]
    {
        get
        {
            var l = _entries[(int)type]; if (l.Length == 0) return new(type); var e = l[(uint)index < l.Length ? index : 0];
            return e.Outer is { } o ? o.Outer[type, o.Index] : e.Module is { } m ? _controller.Contexts[m.Context].Blackboard[type, m.Index] : e.Shared ?? e.Own;
        }
    }

    /// <summary>null: there is no such entry.</summary>
    public AICell? this[AIType type, string name] => Find(type, name) is var i and >= 0 ? this[type, i] : null;

    /// <summary>inheritModuleBlackboard (0x7100da1400): links the entries that belong to a caller, for the caller that enters the module now. A link that is not found again stays as it was.</summary>
    internal bool Inherit(AIContext caller, AIContext module)
    {
        if (module.CallerId == 0) return false; bool any = false;
        for (int t = 0; t < 6; t++) foreach (var e in _entries[t]) if ((e.Flags & Inherited) != 0 && FindInCallers(caller, module, (AIType)t, e.Data.Name) is { } found) { e.Module = found; any = true; }
        return any;
    }

    /// <summary>Context::getModuleBB...Index (0x7100da19c0 for ints): the outermost caller that has it wins.</summary>
    private static (int Context, int Index)? FindInCallers(AIContext context, AIContext module, AIType type, string name)
    {
        if (module.CallerId != context.OwnId && module.CallerId != context.CallerId && !context.File.Nodes.Any(n => n.Name == module.File.Name)) return null;
        if (context.Caller is { } c && c.Context.CallerId != 0 && FindInCallers(c.Context, module, type, name) is { } outer) return outer;
        int i = Array.FindIndex(context.Blackboard._entries[(int)type], e => (e.Flags & Inherited) != 0 && e.Data.Name == name);
        return i < 0 ? null : (context.Index, i);
    }
}
