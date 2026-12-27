using System.Numerics;
using MSysEngineSharp.AI;
using MSysROMSharp.AI;

namespace MSysEngineSharp.Game.Sequence;

/// <summary>
/// A node of the main sequence. When it does its work and when it is done, the exe's classes say (<see cref="SequenceNodeInfo"/>). What the work is, <see cref="SequenceNodes"/> says.
/// </summary>
public class SequenceNode : AIElement
{
    /// <summary>What a node does. null: it says nothing about being done. True: success, false: failure.</summary>
    internal delegate bool? Work(SequenceNode node);
    private readonly Dictionary<string, AIRef> _in = []; private readonly Dictionary<string, AICell?> _out = []; private readonly Work? _enter, _update; private readonly Action<SequenceNode>? _leave; private readonly bool _repeats;

    internal SequenceNode(AIContext context, AINode data, SequenceNodeInfo info, MainSequence sequence, Work? enter, Work? update = null, Action<SequenceNode>? leave = null) : base(context, data)
    {
        Info = info; Sequence = sequence; _enter = enter; _update = update; _leave = leave;
        // initializeParametersImpl_ of the two (0x71010b56ac, 0x7100e8e954)
        _repeats = info.Base switch { SequenceBase.OneShot => Property(AIType.Bool, "ExecuteEveryFrame").Cell.Bool, SequenceBase.Query => !Property(AIType.Bool, "OutputOnlyOnEnter").Cell.Bool, SequenceBase.Repeat => true, _ => false };
    }

    public SequenceNodeInfo Info { get; }
    public MainSequence Sequence { get; }
    /// <summary>What it keeps while it runs.</summary>
    internal object? State;
    /// <summary>The time of this step, in frames of 1/30 s.</summary>
    internal float Frames { get; private set; }

    protected internal override void Parse()
    {
        foreach (var p in Info.Parameters)
        {
            if (p.Kind == 'i') _in[p.Name] = Input(p.Type, p.Name); else if (p.Kind == 'p') _in[p.Name] = Property(p.Type, p.Name); else if (p.Kind == 'o') _out[p.Name] = Output(p.Type, p.Name);
        }
        if (Info.Name == "SeqQueryCalcStringHashMurMur3" && Bool("IsCalcHashOnInit")) State = MSysROMSharp.Hashing.Murmur3.Hash(Text("String"));
    }

    internal bool Bool(string name) => _in[name].Cell.Bool;
    internal int Int(string name) => _in[name].Int;
    internal float Float(string name) => _in[name].Float;
    internal string Text(string name) => _in[name].String;
    internal Vector3 Vector(string name) => _in[name].Cell.Vector;
    internal object? Pointer(string name) => _in[name].Pointer;
    internal void Set(string name, bool v) { if (_out[name] is { } c) c.Bool = v; }
    internal void Set(string name, int v) { if (_out[name] is { } c) c.Int = v; }
    internal void Set(string name, float v) { if (_out[name] is { } c) c.Float = v; }
    internal void Set(string name, string v) { if (_out[name] is { } c) c.String = v; }
    internal void Set(string name, Vector3 v) { if (_out[name] is { } c) c.Vector = v; }
    // the exe writes a pointer only if the file marks the output (0x710122b410 and its callers)
    internal void SetPointer(string name, object? v) { if (_out[name] is { } c && Data.Outputs.Any(o => o.Name == name && o.Type == AIType.Pointer && o.Flag)) c.Pointer = v; }
    internal void Choose(string child) => TrySetChild(FindChild(child));

    // for tools/MSysEngineSharp.Verify --steps
    internal void Put(string name, AICell cell) => _in[name] = new(cell);
    internal void Check(in AIStep step, bool enters) { if (enters) Enter(step); else { if ((Skips & 4) == 0) Update(step); Flags |= AIElementFlags.Updated; } }

    internal void ClearForCheck() => Result = default;
    internal void CheckLeave(in AIStep step) => Leave(step);

    private void Do(Work? work) { if (work?.Invoke(this) is { } done) Result = done ? AIResult.Success : AIResult.Failure; }

    internal bool WasUpdated => Has(AIElementFlags.Updated);

    protected override void Enter(in AIStep step)
    {
        Frames = step.Frames; Do(_enter);
        if (Info.Base == SequenceBase.Query) { if (!_repeats) SkipOwnUpdates(); Result = AIResult.Success; }
        else if (Info.Base == SequenceBase.OneShot && !_repeats) SkipOwnUpdates();
    }

    protected override void Leave(in AIStep step) => _leave?.Invoke(this);

    protected override void Update(in AIStep step)
    {
        Frames = step.Frames;
        if (Info.Base == SequenceBase.Own) Do(_update); else if (_repeats && Has(AIElementFlags.Updated)) Do(_enter);
    }
}
