using System.Buffers.Binary;
using MSysROMSharp.AI;

namespace MSysEngineSharp.AI;

/// <summary>Runs another file in a context of its own (ai::Element_ModuleCaller).</summary>
public class ModuleCallerNode(AIContext context, AINode data) : AIElement(context, data)
{
    private static readonly AIType[] PropertyOrder = [AIType.Int, AIType.Float, AIType.Bool, AIType.Vector3, AIType.String, AIType.Pointer], InputOrder = [AIType.Int, AIType.Float, AIType.Bool, AIType.String, AIType.Vector3, AIType.Pointer];
    private readonly List<(string Name, AIType Type, AIRef From)> _toBlackboard = []; private readonly List<(AICell To, AIRef From)> _links = [];
    private ulong _entered; private bool _broken;

    /// <summary>The module while it runs.</summary>
    public AIContext? Module { get; private set; }

    // parseParameters_ (0x71022d72a0)
    protected internal override void Parse()
    {
        _toBlackboard.Clear();
        foreach (var t in PropertyOrder) foreach (var p in Data.Properties) if (p.Type == t) _toBlackboard.Add((p.Name, t, Property(t, p.Name)));
        foreach (var t in InputOrder) { int k = 0; foreach (var i in Data.Inputs) if (i.Type == t) { var from = Input(i); if (GoesToBlackboard(t, k++)) _toBlackboard.Add((i.Name, t, from)); } }
    }

    // the exe tells by the number of the output, which MSysROMSharp does not give for an input without a connection
    private bool GoesToBlackboard(AIType type, int index)
    {
        var b = Context.File.Data.Span; int I(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadInt32LittleEndian(s[at..]); int t = (int)type, size = type == AIType.Vector3 ? 24 : type == AIType.Pointer ? 20 : 16;
        int parameters = I(b, 0x74 + 0x18 * I(b, 0xC) + 0x3c * Data.Index + 0x14), entry = I(b, I(b, 0x34) + 8 * t) + (I(b, parameters + 0x30 + 0x10 * t) + index) * size;
        return BinaryPrimitives.ReadInt16LittleEndian(b[(entry + (type == AIType.Pointer ? 10 : 6))..]) < -1;
    }

    protected override bool IsNoCalcChildren => true;

    // initializeModuleBlackboardInputs (0x71008cd2f0)
    private void Link(AIContext m) { _links.Clear(); foreach (var (name, type, from) in _toBlackboard) if (m.Blackboard.Target(type, name) is { } to) _links.Add((to, from)); Copy(); }
    private void Copy() { foreach (var (to, from) in _links) to.CopyFrom(from); }

    // enterImpl_ (0x7100da0d48)
    protected override void Enter(in AIStep step)
    {
        _entered = 0; if (Module != null) return;
        if ((Module = Context.Controller.FindFreeModule(Data.Name)) is not { } m) { _broken = true; return; }
        _broken = false; m.SetCaller(this); UpdateOutputs(m);
        if (m.Blackboard.Inherit(Context, m)) m.ParseAgain();
        Link(m); m.EnterCommand(step, 0);
    }

    // updateOutputs (0x71008ccea4): only those that something uses run
    private void UpdateOutputs(AIContext m)
    {
        m.OutputMask = 0;
        for (int k = 0; k < m.OutputNodes.Count; k++) if (m.OutputNodes[k] is ModuleOutputNode o && o.Connect(this) && k < 64) m.OutputMask |= 1ul << k;
    }

    // updateImpl_ (0x71008116c4)
    protected override void Update(in AIStep step)
    {
        if (_broken || Module is not { } m) return; Copy(); m.SetCaller(this); m.CalcCommand(step);
        if (!Has(AIElementFlags.HasTransitions) || !m.IsActive || m.Slots.Any(s => s.State == AISlotState.NextFrame)) return;
        if (m.Slots.FirstOrDefault(s => s.State == AISlotState.Running) is { Node: StateEndNode { Command: { Length: > 0 } command } }) Context.Transition(Data.Transitions.FirstOrDefault(t => t.Type == 0 && t.Name == command));
    }

    // leaveImpl_ (0x71022d78c4)
    protected override void Leave(in AIStep step)
    {
        if (_broken || Module is not { } m) return;
        m.SetCaller(this); m.Leave(step); for (int k = 0; k < m.Queries.Length; k++) m.Queries[k].Users = 0; m.SetCaller(null); Module = null;
    }

    // 0x7102a76748
    protected internal override AIResult GetResult() => _broken ? AIResult.Failure : Module?.GetResult() ?? AIResult.None;

    // what the module's nodes "ModuleChild" do with the children

    internal void EnterChild(byte index, AIElement by, in AIStep step)
    {
        Module!.UpdateOutput(step); if (ChildAt(index) is not { } c) return;
        c.DoEnter(step); by.Result = Ask(c); Child = index; _entered |= 1ul << (index & 63);
    }
    internal void UpdateChild(byte index, AIElement by, in AIStep step) { if (index == NoChild) return; Module!.UpdateOutput(step); if (ChildAt(index) is { } c) { c.DoUpdate(step); by.Result = Ask(c); } }
    internal void LeaveChild(byte index, AIElement by, in AIStep step) { if (WasEntered(index) && ChildAt(index) is { } c) { c.DoLeave(step); by.Result = Ask(c); Child = NoChild; } }
    internal bool WasEntered(byte index) => (_entered >> (index & 63) & 1) != 0;
}

/// <summary>A child of the module's caller (ai::Element_ModuleIF_Child).</summary>
public sealed class ModuleChildNode(AIContext context, AINode data) : AIElement(context, data)
{
    private string _name = ""; private bool _mayBeMissing; private ushort _change; private byte _index;
    protected internal override void Parse() { _name = Property(AIType.String, "Name").String; _mayBeMissing = Property(AIType.Bool, "IsAcceptNoConnect").Bool; }
    protected override bool IsNoCalcChildren => true;

    // 0x71022d9518
    protected override void Enter(in AIStep step)
    {
        if (Context.Caller is not { } c) return; if (_change != Context.Change) { _index = c.FindChild(_name); _change = Context.Change; }
        if (_index != NoChild) c.EnterChild(_index, this, step); else if (_mayBeMissing) Result = AIResult.Success;
    }
    protected override void Update(in AIStep step) => Context.Caller?.UpdateChild(_index, this, step);
    protected override void Leave(in AIStep step) { if (Context.Caller is not { } c) return; if (_index != NoChild) c.LeaveChild(_index, this, step); else if (_mayBeMissing) Result = AIResult.Success; }
    protected internal override AIResult GetResult() => Context.Caller is not { } c ? AIResult.Failure : _index == NoChild ? _mayBeMissing ? AIResult.Success : AIResult.None : c.WasEntered(_index) && c.ChildAt(_index) is { } n ? Ask(n) : AIResult.None;
}

/// <summary>An input of the module's caller (ai::Element_ModuleIF_Input_S32 and so on).</summary>
public sealed class ModuleInputNode(AIContext context, AINode data) : AIElement(context, data)
{
    private readonly AIType _type = TypeOf(data.Type - AINodeType.ModuleInputS32); private string _name = ""; private ushort _change; private AIRef? _from;
    internal static AIType TypeOf(int k) => k switch { 0 => AIType.Int, 1 => AIType.Float, 2 => AIType.Vector3, 3 => AIType.String, 4 => AIType.Bool, _ => AIType.Pointer };
    protected internal override void Parse() => _name = Property(AIType.String, "Name").String;

    protected override void Enter(in AIStep step)
    {
        if (Context.Caller is not { } c) return; if (_change != Context.Change) { _from = c.Input(_type, _name); _change = Context.Change; }
        Copy();
    }
    protected override void Update(in AIStep step) { if (Context.Caller != null) Copy(); }
    private void Copy() { if (_from is { } f && Data.Outputs.Count > 0) OutputAt(_type, 0).CopyFrom(f); }
}

/// <summary>An output of the module's caller (ai::Element_ModuleIF_Output_S32 and so on).</summary>
public sealed class ModuleOutputNode(AIContext context, AINode data) : AIElement(context, data)
{
    private readonly AIType _type = ModuleInputNode.TypeOf(data.Type - AINodeType.ModuleOutputS32); private string _name = ""; private ushort _change; private bool _parses, _isUsed; private AIRef _from; private AICell? _to;
    protected internal override void Parse() { _name = Property(AIType.String, "Name").String; _parses = true; }

    /// <summary>Finds the caller's output. False: nothing takes it, so this node does not run.</summary>
    internal bool Connect(ModuleCallerNode caller)
    {
        if (_change != Context.Change) { _to = caller.Output(_type, _name); _isUsed = _to != null && caller.Data.Outputs.First(o => o.Type == _type && o.Name == _name).Flag; _change = Context.Change; }
        return _isUsed;
    }

    protected override void Enter(in AIStep step) => Copy(true);
    protected override void Update(in AIStep step) => Copy(false);
    private void Copy(bool enters)
    {
        if (Context.Caller == null) return;
        if (_parses) { _from = Data.Inputs.FirstOrDefault(i => i.Type == _type) is { } i ? Input(i) : new(new AICell(_type)); Evaluate(enters); _parses = false; }
        _to?.CopyFrom(_from);
    }
}

/// <summary>The end of a module, with the name of the transition that its caller takes (ai::Element_StateEnd).</summary>
public sealed class StateEndNode(AIContext context, AINode data) : AIElement(context, data)
{
    private AIRef _command;
    protected internal override void Parse() => _command = Property(AIType.String, "TransitionCommand");
    protected override void Enter(in AIStep step) => Result = AIResult.Success;      // 0x7102a78318
    protected internal override bool IsStateEnd => true;
    public string Command => _command.String;
}
