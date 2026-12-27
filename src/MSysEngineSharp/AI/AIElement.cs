using MSysROMSharp.AI;

namespace MSysEngineSharp.AI;

/// <summary>What a node says about itself (Element::getResult). The numbers are the exe's.</summary>
public enum AIResult { None, Busy, Success, Failure }

/// <param name="Frames">The time that this step takes, in frames of 1/30 s.</param>
/// <param name="Seconds">The same in seconds.</param>
/// <param name="NoQueries">The nodes that this one asks for values are left out.</param>
/// <param name="SameChild">A parent takes the same child again.</param>
public readonly record struct AIStep(float Frames, float Seconds, bool NoQueries = false, bool SameChild = false);

[Flags]
public enum AIElementFlags : uint
{
    Entered = 1, Updated = 2, Initialized = 4, ChildFailed = 8, UpdatesAgain = 0x10, IsRunning = 0x20, HasAttachments = 0x40, HasQueries = 0x80, HasTransitions = 0x100,
    /// <summary>Takes over the result of its child after each step.</summary>
    TakesChildResult = 0x1000,
    /// <summary>Does not choose a child by itself.</summary>
    NoChildSelecting = 0x2000,
    /// <summary>The child it wanted is cut off by a replacement of the file.</summary>
    ChildIsCutOff = 0x20000000,
}

/// <summary>A node that runs (ai::Element and ai::Node). Classes of the game derive from it and are made by <see cref="IAINodeFactory"/>.</summary>
public abstract class AIElement : AIParameters
{
    public const byte NoChild = 0xff;
    private readonly List<AICell>[] _outputs; private readonly (int Slot, AIElement? Node)[] _children; private readonly int[] _attachments, _queries;

    protected AIElement(AIContext context, AINode data) : base(context)
    {
        Data = data; _outputs = Enumerable.Range(0, 6).Select(t => data.Outputs.Where(o => (int)o.Type == t).Select(_ => new AICell((AIType)t)).ToList()).ToArray(); _children = new (int, AIElement?)[data.Children.Count]; _attachments = context.AttachmentSlots(data); _queries = context.QuerySlots(data);
        if (data.Attachments.Count > 0) Flags |= AIElementFlags.HasAttachments; if (data.Queries.Count > 0) Flags |= AIElementFlags.HasQueries; if (data.Transitions.Count > 0) Flags |= AIElementFlags.HasTransitions;
    }

    /// <summary>What the file says about it.</summary>
    public AINode Data { get; }
    public AIElementFlags Flags { get; protected internal set; }
    /// <summary>The result that was asked for last.</summary>
    public AIResult Result { get; protected internal set; }
    /// <summary>What DoUpdate leaves out (+0x1f). 1: all, 2: the nodes it asks for values, 4: itself, 8: its attachments, 16: its transitions, 32: its children.</summary>
    public byte Skips { get; private set; }
    /// <summary>The number of the child that runs, or <see cref="NoChild"/>.</summary>
    public byte Child { get; internal set; } = NoChild;
    protected bool Has(AIElementFlags f) => (Flags & f) != 0;
    private void Set(AIElementFlags f, bool on) => Flags = on ? Flags | f : Flags & ~f;

    private protected void SkipOwnUpdates()
    {
        bool c = Data.Children.Count == 0, a = !Has(AIElementFlags.HasAttachments), t = !Has(AIElementFlags.HasTransitions);
        Skips = (byte)(6 | (a ? 8 : 0) | (t ? 16 : 0) | (c ? 32 : 0) | (c && a && t ? 1 : 0));
    }

    // ---- what a class of its own fills in

    /// <summary>+0xc0: finds the inputs, properties and outputs. It comes again when the node's module gets its blackboard from another caller.</summary>
    protected internal virtual void Parse() { }
    /// <summary>+0xc8.</summary>
    protected virtual void Enter(in AIStep step) { }
    /// <summary>+0xd0: in each frame, before the child.</summary>
    protected virtual void Update(in AIStep step) { }
    /// <summary>+0xd8.</summary>
    protected virtual void Leave(in AIStep step) { }
    /// <summary>+0x78.</summary>
    protected internal virtual AIResult GetResult() => Result;
    /// <summary>+0x58: a transition to it does not enter it.</summary>
    protected internal virtual bool IsDisableEnterInRootUpdate => false;
    /// <summary>+0x70.</summary>
    protected internal virtual bool IsStateEnd => false;
    /// <summary>+0xa8: it steps its children itself.</summary>
    protected virtual bool IsNoCalcChildren => false;
    /// <summary>+0xa0: after the child.</summary>
    protected virtual void UpdateUpdateStatus() { }
    /// <summary>+0x80: at the end of the frame, if it has transitions.</summary>
    protected virtual void UpdateRoot() => UpdateActiveNode(false, false);

    // ---- parameters. A name that is not there gives zero, like the exe's own zero values.

    public AIRef Property(AIType type, string name) => Data.Properties.FirstOrDefault(p => p.Type == type && p.Name == name) is { } p ? Resolve(name, type, true, p.Flags, p.Value) : new(new AICell(type));

    /// <summary>Element::parseInput (0x71007e1170 for floats). For an input that takes several outputs use <see cref="Inputs"/>.</summary>
    public AIRef Input(AIType type, string name) => Data.Inputs.FirstOrDefault(i => i.Type == type && i.Name == name) is { } i ? Input(i) : new(new AICell(type));

    internal AIRef Input(AIInput i)
    {
        if (i.IsMultiple) return new(new AICell(i.Type));
        if (i.Connections.Count == 0) return Own(i, i.Flags);
        return Connected(i, i.Connections[0], i.Flags);
    }

    /// <summary>All outputs that an input takes.</summary>
    public IReadOnlyList<AIRef> Inputs(AIType type, string name) => Data.Inputs.FirstOrDefault(i => i.Type == type && i.Name == name) is not { } i ? [] : i.IsMultiple ? i.Connections.Select(c => Connected(i, c, c.Flags)).ToList() : [Input(i)];

    // the value of the input itself; an expression gets it too
    private AIRef Own(AIInput i, AIValueFlags flags) => Resolve(i.Name, i.Type, false, flags, i.Default, flags.Source == AIValueSource.Expression ? new(AICell.Of(i.Type, i.Default)) : null);

    private AIRef Connected(AIInput i, AIConnection c, AIValueFlags flags)
    {
        // what a root file would get from its caller is the input's own value
        if (Context.Index == 0 && (uint)c.Node < Context.File.Nodes.Count && Context.File.Nodes[c.Node].Type is >= AINodeType.ModuleInputS32 and <= AINodeType.ModuleInputPointer) return Own(i, flags.Source == AIValueSource.Expression ? flags : default);
        bool expression = flags.Source == AIValueSource.Expression; var from = expression ? OutputTypes[Context.File.Expressions!.All[flags.Index].InputType] : i.Type;
        var cell = (uint)c.Node < Context.Elements.Count && Context.Elements[c.Node] is { } n && c.Output < n._outputs[(int)from].Count ? n._outputs[(int)from][c.Output] : new(from);
        return expression ? Resolve(i.Name, i.Type, false, flags, null, new(cell)) : new(cell);
    }

    /// <summary>Element::parseOutput. null: it has no such output.</summary>
    public AICell? Output(AIType type, string name) { int k = 0; foreach (var o in Data.Outputs) if (o.Type == type) { if (o.Name == name) return _outputs[(int)type][k]; k++; } return null; }
    /// <summary>By its number among those of its type.</summary>
    public AICell OutputAt(AIType type, int index) => _outputs[(int)type][index < _outputs[(int)type].Count ? index : 0];
    /// <summary>Node::parseInlineChildNode: the number of the link with this name, or <see cref="NoChild"/>.</summary>
    public byte FindChild(string name) { for (int k = 0; k < Data.Children.Count; k++) if (Data.Children[k].Name == name) return (byte)k; return NoChild; }
    public AIElement? ChildAt(int index) => (uint)index < Data.Children.Count && Data.Children[index].Node is var n and >= 0 && n < Context.Elements.Count ? Context.Elements[n] : null;

    // ---- the parts that are the same for all

    /// <summary>Asks a node for its result, and notes it there.</summary>
    protected internal static AIResult Ask(AIElement e) => e.Result = e.GetResult();
    private void TakeResult(AIElement child) { if (Has(AIElementFlags.TakesChildResult)) Set(AIElementFlags.ChildFailed, Ask(child) == AIResult.Failure); }

    /// <summary>Node::doEnter (0x710078849c).</summary>
    public void DoEnter(in AIStep step)
    {
        Result = AIResult.None; Flags &= ~(AIElementFlags.Entered | AIElementFlags.Updated | AIElementFlags.ChildFailed);
        if (Has(AIElementFlags.HasQueries) && !step.NoQueries) EnterQueries(step);
        Evaluate(true); Enter(step);
        foreach (int k in _attachments) { ref var a = ref Context.Attachments[k]; if (a.Users++ == 0 && a.Attachment is { } x) { x.Node = this; x.Evaluate(true); x.Enter(step); } }
        Flags |= AIElementFlags.Entered | AIElementFlags.IsRunning;
    }

    /// <summary>Element::doUpdate (0x710074ff2c).</summary>
    public void DoUpdate(in AIStep step)
    {
        if ((Skips & 1) != 0) return;
        if (Has(AIElementFlags.HasQueries) && (Skips & 2) == 0 && !step.NoQueries)
            foreach (int k in _queries) { ref var q = ref Context.Queries[k]; if (q.Counter != Context.Counter) { q.Counter = Context.Counter; q.Node?.DoUpdate(step); } }
        do
        {
            Flags &= ~AIElementFlags.UpdatesAgain; if ((Skips & 4) == 0) { Evaluate(false); Update(step); }
            if ((Skips & 8) == 0) foreach (int k in _attachments)
            {
                ref var a = ref Context.Attachments[k]; if (a.Attachment is not { } x || a.Counter == Context.Counter && !x.UpdatesAlways) continue;
                a.Counter = Context.Counter; x.Node = this; x.Evaluate(false); x.Update(step);
            }
            if ((Skips & 32) == 0) { if (!IsNoCalcChildren && ChildAt(Child) is { } c) { c.DoUpdate(step); TakeResult(c); } UpdateUpdateStatus(); }
            Flags |= AIElementFlags.Updated;
        } while (Has(AIElementFlags.UpdatesAgain));
        if (Has(AIElementFlags.HasTransitions) && (Skips & 16) == 0) UpdateRoot();
    }

    /// <summary>Element::doLeave (0x710074b0bc).</summary>
    public void DoLeave(in AIStep step)
    {
        Evaluate(false); if (!IsNoCalcChildren && ChildAt(Child) is { } c) { c.DoLeave(step); TakeResult(c); }
        foreach (int k in _attachments) { ref var a = ref Context.Attachments[k]; if (--a.Users == 0 && a.Attachment is { } x) { x.Node = this; x.Leave(step); } }
        Leave(step); Child = NoChild; Flags &= ~(AIElementFlags.Entered | AIElementFlags.IsRunning); if (Has(AIElementFlags.HasQueries) && !step.NoQueries) LeaveQueries(step);
    }

    // enterQueries (0x71007888b4)
    private void EnterQueries(in AIStep step)
    {
        foreach (int k in _queries)
        {
            ref var q = ref Context.Queries[k];
            if (q.Users++ == 0) { if (q.Node != null) { q.Node.DoEnter(step); q.Counter = 0; } }
            else if (q.Counter != Context.Counter) { q.Counter = Context.Counter; q.Node?.DoUpdate(step); }
        }
    }

    // leaveQueries (0x710074b488)
    private void LeaveQueries(in AIStep step) { foreach (int k in _queries) { ref var q = ref Context.Queries[k]; if (q.Users < 1) q.Users = 0; else if (--q.Users == 0) q.Node?.DoLeave(step); } }

    /// <summary>Element::setChildNode (0x710093d138): leaves the child that runs and enters another one, which may be the same.</summary>
    /// <param name="child">Its number.</param>
    /// <param name="onlyStore">Only the number changes.</param>
    protected void SetChild(int child, bool onlyStore = false)
    {
        Flags &= ~AIElementFlags.ChildIsCutOff; if (onlyStore) { Child = (byte)child; return; }
        bool same = Child == (byte)child; var step = Context.Controller.Step with { SameChild = same };
        if (Child != NoChild) { if (ChildAt(Child) is { } old) { old.DoLeave(step); TakeResult(old); } Child = NoChild; }
        if ((byte)child == NoChild || child >= Data.Children.Count || Data.Children[child].Node is not (var n and >= 0)) return;
        if (!Context.File.Nodes[n].IsUsed) { Flags |= AIElementFlags.ChildIsCutOff; return; }
        if (ChildAt(child) is not { } c) return;
        Child = (byte)child; c.DoEnter(step); TakeResult(c);
    }

    /// <summary>Unless its class forbids it.</summary>
    protected void ChooseChild(int child) { if (!Has(AIElementFlags.NoChildSelecting)) SetChild(child); }
    /// <summary>Element::trySetChildNode: only if it is another one.</summary>
    protected void TrySetChild(int child) { if (Child != (byte)child) ChooseChild(child); }
    protected bool IsChildBusy => ChildAt(Child) is { } c && Ask(c) == AIResult.Busy;

    /// <summary>updateActiveNode_ (0x71007d340c): takes the transitions of a node that is done.</summary>
    protected void UpdateActiveNode(bool fork, bool immediate)
    {
        int slot = 0;
        for (int k = 0; k < Data.Transitions.Count; k++)
        {
            var t = Data.Transitions[k]; if (t.Type != 1 || Ask(this) is not (AIResult.Success or AIResult.Failure)) continue;
            Context.AddActiveNode(t.Node, t.Flag || immediate, fork ? slot = k : 0);
        }
    }
}

/// <summary>What is attached to nodes and runs as long as one of them does (ai::Attachment).</summary>
public abstract class AIAttachmentElement(AIContext context, AIAttachment data) : AIParameters(context)
{
    public AIAttachment Data { get; } = data;
    /// <summary>The node that it is called for.</summary>
    public AIElement? Node { get; internal set; }
    /// <summary>It runs for each of its nodes, and not once in a frame. The file says so.</summary>
    public bool UpdatesAlways { get; internal set; }
    /// <summary>+0x38, and +0x58 when its module gets the blackboard of another caller.</summary>
    protected internal virtual void Parse() { }
    protected internal virtual void Enter(in AIStep step) { }
    protected internal virtual void Update(in AIStep step) { }
    protected internal virtual void Leave(in AIStep step) { }
    /// <summary>
    /// ai::Attachment::parseProperty (0x7100dfa6ec for ints). Unlike a node, an attachment looks an entry of the blackboard up again by its name: where two have the same name, it gets the first.
    /// </summary>
    public AIRef Property(AIType type, string name)
    {
        if (Data.Properties.FirstOrDefault(p => p.Type == type && p.Name == name) is not { } p) return new(new AICell(type));
        if (p.Flags.Source == AIValueSource.Blackboard && p.Flags.Index < Context.Blackboard.Count(type)) return new(Context.Blackboard[type, Context.Blackboard.Name(type, p.Flags.Index)]!);
        return Resolve(name, type, true, p.Flags, p.Value);
    }
}

/// <summary>Makes the classes that files name. The engine knows none of them by itself.</summary>
public interface IAINodeFactory
{
    /// <summary>null: not known; a stand-in takes its place.</summary>
    AIElement? CreateNode(AIContext context, AINode data);
    AIAttachmentElement? CreateAttachment(AIContext context, AIAttachment data);
}

/// <summary>Holds the place of a class that is not built. It does nothing, and says at once that it is done.</summary>
public sealed class StandInNode(AIContext context, AINode data) : AIElement(context, data) { protected internal override AIResult GetResult() => AIResult.Success; }
/// <summary>Likewise.</summary>
public sealed class StandInAttachment(AIContext context, AIAttachment data) : AIAttachmentElement(context, data);
