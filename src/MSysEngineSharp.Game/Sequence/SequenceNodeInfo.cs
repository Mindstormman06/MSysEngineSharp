using System.Globalization;
using MSysEngineSharp.Modules;
using MSysROMSharp.AI;

namespace MSysEngineSharp.Game.Sequence;

/// <summary>When a node says that it is done. Never: it goes on as long as its parent lets it.</summary>
public enum SequenceDone { Never, AtEnter, InUpdate }
/// <summary>What is above a node in the exe. It says how often the node does its work.</summary>
public enum SequenceBase
{
    /// <summary>The node has steps of its own.</summary>
    Own,
    /// <summary>On entering (SeqOneShotBase 0x71028139c4).</summary>
    Once,
    /// <summary>On entering, and in each update but the first one (0x71019d2c5c, 0x71028139fc).</summary>
    Repeat,
    /// <summary>Likewise (engine::ai::OneShotBase 0x7102adbbb4, 0x7102adbc50).</summary>
    OneShot,
    /// <summary>Likewise. It always succeeds (engine::ai::QueryBase 0x7102adbc68, 0x7102adbce0).</summary>
    Query,
}

/// <param name="Kind">i: input, p: property, o: output, c: child.</param>
/// <param name="Offset">Where the exe keeps it in its object. -1: not known.</param>
public sealed record SequenceParameter(char Kind, AIType Type, string Name, int Offset);

/// <summary>A node type of the main sequence, as the exe has it.</summary>
/// <param name="Kind">O: does one thing, Q: asks for values, S: chooses a child, E: anything else.</param>
/// <param name="Calls">Some of what it calls in the exe.</param>
/// <param name="Action">The address of what it does (+0x110). 0: it has none.</param>
public sealed record SequenceNodeInfo(string Name, char Kind, SequenceDone Done, SequenceBase Base, bool CanFail, IReadOnlyList<SequenceParameter> Parameters, string Calls, ulong Action)
{
    /// <summary>All 442 of them.</summary>
    public static IReadOnlyDictionary<string, SequenceNodeInfo> All { get; } = ModuleTable.Lines(typeof(SequenceNodeInfo).Assembly, "SequenceNodes-1.2.1.txt").Select(Read).ToDictionary(n => n.Name);

    private static SequenceNodeInfo Read(string[] c) => new(c[0], c[1][0], c[2] switch { "enter" => SequenceDone.AtEnter, "update" => SequenceDone.InUpdate, _ => SequenceDone.Never },
        c[3] switch { "once" => SequenceBase.Once, "repeat" => SequenceBase.Repeat, "oneshot" => SequenceBase.OneShot, "query" => SequenceBase.Query, _ => SequenceBase.Own }, c[4] == "fails",
        c[5] == "-" ? [] : [.. c[5].Split(' ').Select(p => p.Split(':')).Select(p => new SequenceParameter(p[0][0], p[1] == "-" ? default : Enum.Parse<AIType>(p[1]), p[2], p[3] == "-" ? -1 : int.Parse(p[3], CultureInfo.InvariantCulture)))],
        c[6] == "-" ? "" : c[6].Replace(' ', ','), c[7] == "-" ? 0 : 0x7100000000 + ulong.Parse(c[7], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
}
