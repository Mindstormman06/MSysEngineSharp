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

    // 0x710471b9a0 and what follows: one place for all blackboards. Nothing writes there
    private static readonly AICell[] Nothing = Enum.GetValues<AIType>().Select(t => new AICell(t)).ToArray();
    private readonly Entry[][] _entries = new Entry[6][];
    private readonly AIController _controller;
    public IReadOnlyList<AIBlackboard> Outer { get; }

    internal AIBlackboard(AIFile file, AIController controller, IReadOnlyList<AIBlackboard> outer)
    {
        _controller = controller; Outer = outer; var b = file.Data; int bb = I(b, 0x20);
        // the order in the file: strings, ints, floats, bools, vectors, pointers
        var words = file.Blackboard.Select((e, i) => (e, Flags: (uint)I(b, bb + 0x30 + 8 * i))).ToArray();
        for (int t = 0; t < 6; t++) _entries[t] = words.Where(x => (int)x.e.Type == t).Select(x => new Entry { Data = x.e, Flags = x.Flags, Own = new((AIType)t), Default = x.e.Default }).ToArray();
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
        // without anything to ask they keep the value of the file. If it is asked and has no such value, it is 0 or an empty text
        foreach (var l in _entries) foreach (var e in l)
            if (e.Outer == null && (e.Flags & FromFile) != 0 && _controller.Shared is { } ask) { e.Shared = ask(e.Data) ?? (e.Own.Type == AIType.String ? e.Own : Nothing[(int)e.Own.Type]); if (e.Shared == e.Own) e.Own.String = ""; }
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

    /// <summary>
    /// Where a value is written (set...ByIndex, 0x7100803208 for floats). Links count as for reading, but a shared value cannot be changed from here: what is written goes into the entry itself, where nobody reads it.
    /// </summary>
    public AICell Target(AIType type, int index)
    {
        var l = _entries[(int)type]; if (l.Length == 0) return new(type); var e = l[(uint)index < l.Length ? index : 0];
        return e.Outer is { } o ? o.Outer.Target(type, o.Index) : e.Module is { } m ? _controller.Contexts[m.Context].Blackboard.Target(type, m.Index) : e.Own;
    }
    /// <summary>set...ByKey (0x71022cda44 for floats). null: there is no such entry.</summary>
    public AICell? Target(AIType type, string name) => Find(type, name) is var i and >= 0 ? Target(type, i) : null;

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
