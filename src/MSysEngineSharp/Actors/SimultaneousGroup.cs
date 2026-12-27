using MSysROMSharp.Actor;
using MSysEngineSharp.Processes;

namespace MSysEngineSharp.Actors;

/// <summary>Actors of a map that begin in the same frame, and only when all of them can (+0xe0 of a PreActor).</summary>
public sealed class SimultaneousGroup(IReadOnlyList<PreActor> members)
{
    // what is out of use, or bit 21, does not hold up the others
    private const PreActorFlags Out = (PreActorFlags)0x800681, Ignored = (PreActorFlags)(1 << 21);
    // +0x28: the frame, and in bit 31 the result in it
    private uint _checked; internal uint Checked => _checked;

    /// <summary>+0x8, +0x10.</summary>
    public IReadOnlyList<PreActor> Members { get; } = members;
    /// <summary>+0x2c, bit 0: some of them are not there yet.</summary>
    public bool Waits { get; internal set; }

    /// <summary>+0x2d, and +0x2c, bit 2: how soon the map wants them, and whether some of them share an AI.</summary>
    public ActorCreatePriority CreatePriority { get; init; } = ActorCreatePriority.Normal; public bool HasAIGroup { get; init; }
    /// <summary>+0x2e, bit 0: their actors were not asked for yet.</summary>
    public bool IsNew { get; internal set; }
    /// <summary>+0x2c, bit 1.</summary>
    public bool Stays { get; internal set; }

    // of the actor, only one that the process manager still works with
    private static ActorBase? ActorOf(PreActor p) => (p.ActorMark & 1) == 0 && p.Actor is { State: >= ProcessState.Initialized and <= ProcessState.Sleep } a ? a : null;

    /// <summary>In isIgnitable (0x7102455fa8). The first actor that asks in a frame works it out for all of them.</summary>
    internal bool CanBegin(uint frame)
    {
        if (_checked != 0 && ((_checked ^ frame) & 0x7fffffff) == 0) return _checked >> 31 != 0;
        bool missing = false, begins = false, wanted = false, goes = false, near = true;
        foreach (var p in Members)
        {
            bool ignored = (p.Flags & (Out | Ignored)) != 0;
            if (ActorOf(p) is not { } a) { if (!ignored && (p.Actor != null || !p.Has(PreActorFlags.ActorReady))) missing = true; continue; }
            if (p.AIGroup is { } ai) near = ai.Step > AIGroupStep.Made;               // of the last one
            goes |= a.Has(ProcessFlags.Delete);
            if (a.IsPresenceKnown) wanted |= a.IsPresentBefore; else if (!ignored && a.State != ProcessState.Calc) begins = true;
        }
        bool can = Members.Count != 0 && !missing && !begins && wanted && !goes && near;
        if (missing || begins) Waits = true; else if (can) Waits = false;
        _checked = (can ? 0x80000000 : 0) | frame & 0x7fffffff; return can;
    }

    /// <summary>In getDeleteReason (0x7100755e38): one that never calculated goes when all of them are far away or gone.</summary>
    internal bool IsAllFar(uint frame) => Members.All(p => p.Actor is not { } a ? !p.Has((PreActorFlags)(1 << 18)) : (p.ActorMark & 1) != 0 || a.State is ProcessState.Delete or ProcessState.Finalizing or >= ProcessState.Finalized || ActorOf(p)?.FarDelete.IsFar(frame) == true);
}
