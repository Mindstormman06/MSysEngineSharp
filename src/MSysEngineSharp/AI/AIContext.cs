using System.Buffers.Binary;
using MSysROMSharp.AI;

namespace MSysEngineSharp.AI;

/// <summary>What happens to the node of a slot next.</summary>
public enum AISlotState { Empty, NextNow, NextFrame, Running, Waiting }

/// <summary>A place for a root node that runs. Only a fork needs more than one.</summary>
public sealed class AISlot
{
    public AIElement? Node { get; internal set; }
    public AISlotState State { get; internal set; }
    /// <summary>The node that comes after it.</summary>
    public int Next { get; internal set; }
}

/// <summary>One file that runs, with its nodes, its blackboard and its state (ai::Context).</summary>
public sealed class AIContext
{
    internal struct Query { public AIElement? Node; public int Users; public uint Counter; }
    internal struct Attached { public AIAttachmentElement? Attachment; public int Users; public uint Counter; }

    private readonly AIElement?[] _elements; private readonly int[] _queryOfNode; private readonly List<AIElement?> _outputs = [];
    internal readonly Query[] Queries; internal readonly Attached[] Attachments;
    private AISlot? _current; private bool _runs, _hasNoNode, _outputsEntered;

    internal AIContext(AIController controller, AIFile file, int index, IReadOnlyList<AIBlackboard> outer)
    {
        Controller = controller; File = file; Index = index; _elements = new AIElement?[file.Nodes.Count]; _queryOfNode = new int[file.Nodes.Count]; int q = 0;
        foreach (var n in file.Nodes) _queryOfNode[n.Index] = n.Flags.HasFlag(AINodeFlags.Query) ? q++ : -1;
        Queries = new Query[q]; Attachments = new Attached[I(0x18)]; Slots = Enumerable.Range(0, controller.SlotCount).Select(_ => new AISlot()).ToArray();
        if (I(0x70) is var ids and not 0) (OwnId, CallerId) = (I(ids), I(ids + 4));
        Blackboard = new(file, controller, outer); Machine = new(this);
    }

    private int I(int at) => BinaryPrimitives.ReadInt32LittleEndian(File.Data.Span[at..]);

    public AIController Controller { get; }
    public AIFile File { get; }
    /// <summary>0 is the root file.</summary>
    public int Index { get; }
    public AIBlackboard Blackboard { get; }
    /// <summary>By their numbers in the file. null: nothing leads there, or it is cut off.</summary>
    public IReadOnlyList<AIElement?> Elements => _elements;
    /// <summary>In the order of the file; null for one that is not used.</summary>
    public IReadOnlyList<AIAttachmentElement?> AttachmentElements => Array.ConvertAll(Attachments, a => a.Attachment);
    public IReadOnlyList<AISlot> Slots { get; }
    /// <summary>The node that runs this module now.</summary>
    public ModuleCallerNode? Caller { get; private set; }
    /// <summary>Counts the frames, so that a node which several others need runs once in each.</summary>
    public uint Counter { get; private set; } = 1;
    internal int OwnId { get; }
    internal int CallerId { get; }
    internal ushort Change { get; private set; }
    internal IReadOnlyList<AIElement?> OutputNodes => _outputs;
    internal ulong OutputMask;
    internal ExpressionMachine Machine { get; }
    internal bool IsFree => !_runs && Caller == null;
    internal bool IsActive => Slots.Any(s => s.State is AISlotState.NextNow or AISlotState.NextFrame or AISlotState.Running);

    // ---- set-up (0x7100779440)

    internal void Initialize()
    {
        foreach (var n in File.Nodes)
        {
            if (n.Flags.HasFlag(AINodeFlags.Query)) { var e = Add(n.Index); Queries[_queryOfNode[n.Index]].Node = e; if (n.Type is >= AINodeType.ModuleOutputS32 and < AINodeType.ModuleChild) _outputs.Add(e); }
            if (n.Flags.HasFlag(AINodeFlags.Root)) Add(n.Index);
        }
        foreach (var n in File.Nodes) if (_elements[n.Index] is { } e) foreach (var (slot, data) in SlotsOf(n))
        {
            ref var a = ref Attachments[slot]; if (a.Attachment != null) continue;
            a.Attachment = Controller.CreateAttachment(this, data); a.Attachment.UpdatesAlways = File.Data.Span[I(I(0x3C) + 0x10 * slot + 4)] != 0;
        }
        Blackboard.Initialize(); foreach (var e in _elements) if (e != null) { e.Parse(); e.Flags |= AIElementFlags.Initialized; }
        foreach (var a in Attachments) a.Attachment?.Parse();
    }

    /// <summary>addNode: a node and all below it.</summary>
    private AIElement? Add(int index)
    {
        if ((uint)index >= _elements.Length || !File.Nodes[index].IsUsed) return null; if (_elements[index] is { } there) return there;
        var e = _elements[index] = Controller.CreateNode(this, File.Nodes[index]); foreach (var c in File.Nodes[index].Children) Add(c.Node); return e;
    }

    private AIElement? GetOrAdd(int index)
    {
        if ((uint)index >= _elements.Length || _elements[index] is { } e) return (uint)index < _elements.Length ? _elements[index] : null;
        var before = (AIElement?[])_elements.Clone(); e = Add(index)!; for (int k = 0; k < before.Length; k++) if (before[k] == null && _elements[k] is { } n) { n.Parse(); n.Flags |= AIElementFlags.Initialized; }
        return e;
    }

    // MSysROMSharp gives the attachments of a node but not their numbers
    private IEnumerable<(int Slot, AIAttachment Data)> SlotsOf(AINode n) { int first = I(0x74 + 0x18 * I(0xC) + 0x3c * n.Index + 0x20); for (int k = 0; k < n.Attachments.Count; k++) yield return (I(I(0x40) + 4 * (first + k)), n.Attachments[k]); }
    internal int[] AttachmentSlots(AINode n) => SlotsOf(n).Select(s => s.Slot).ToArray();
    internal int[] QuerySlots(AINode n) => n.Queries.Select(q => _queryOfNode[q]).ToArray();

    internal void ParseAgain() { foreach (var e in _elements) e?.Parse(); foreach (var a in Attachments) a.Attachment?.Parse(); }
    internal void SetCaller(ModuleCallerNode? caller) { if (Caller == caller) return; Caller = caller; Change++; }

    // ---- running

    /// <summary>enterCommand (0x7100da1170).</summary>
    internal void EnterCommand(in AIStep step, int command)
    {
        _outputsEntered = false; _hasNoNode = command >= File.Commands.Count;
        if (!_hasNoNode) { if (GetOrAdd(File.Commands[command].Node) is not { } root) return; _current = Slots[0]; _current.Node = root; _current.State = AISlotState.Running; root.DoEnter(step); }
        _runs = true; UpdateOutput(step);
    }

    /// <summary>leave (0x7100c1d6fc).</summary>
    internal void Leave(in AIStep step)
    {
        if (!IsActive && !_hasNoNode || !_runs) return;
        foreach (var s in Slots) if (s.State != AISlotState.Empty && s.Node is { } n) { _current = s; n.DoLeave(step); s.State = AISlotState.Empty; }
        _runs = false; if (_outputsEntered) { foreach (var o in UsedOutputs()) o.DoLeave(step); _outputsEntered = false; }
    }

    private IEnumerable<AIElement> UsedOutputs() { for (int k = 0; k < _outputs.Count && k < 64; k++) if ((OutputMask >> k & 1) != 0 && _outputs[k] is { } o) yield return o; }

    /// <summary>updateOutput (0x7100da131c): the outputs of a module that its caller has a use for.</summary>
    internal void UpdateOutput(in AIStep step)
    {
        bool enters = !_outputsEntered; _outputsEntered = true;
        foreach (var o in UsedOutputs()) if (enters) o.DoEnter(step); else o.DoUpdate(step);
    }

    /// <summary>calcCommand (0x7100811e3c).</summary>
    internal void CalcCommand(in AIStep step)
    {
        if (Slots.Any(s => s.State == AISlotState.NextFrame)) UpdateActiveNodes(step, AISlotState.NextFrame);
        if (!IsActive && !_hasNoNode) return;
        if (_runs)
            while (true)
            {
                foreach (var s in Slots) if (s.State == AISlotState.Running && s.Node is { } n) { _current = s; n.DoUpdate(step); }
                UpdateOutput(step);
                // transitions at once: the new nodes run in this frame too
                bool more = Slots.Any(s => s.State == AISlotState.NextNow); foreach (var s in Slots) if (s.State == (more ? AISlotState.Running : AISlotState.Waiting)) s.State = more ? AISlotState.Waiting : AISlotState.Running;
                if (!more) break; UpdateActiveNodes(step, AISlotState.NextNow);
            }
        if (++Counter == 0) Counter = 1;
    }

    // updateActiveNodes (0x71022cc0d4)
    private void UpdateActiveNodes(in AIStep step, AISlotState state)
    {
        var next = Slots.Where(s => s.State == state).ToArray();
        foreach (var s in next) if (GetOrAdd(s.Next) is JoinNode j) j.Arrived = 0;
        foreach (var s in next) if (GetOrAdd(s.Next) is JoinNode j) j.Arrived++;
        foreach (var s in Slots)
        {
            if (s.State != state) continue; _current = s; var to = GetOrAdd(s.Next);
            if (to is JoinNode { IsComplete: false }) { s.State = state == AISlotState.NextFrame ? AISlotState.Running : AISlotState.NextFrame; continue; }
            if (s.Node is { } old) { old.DoLeave(step); s.State = AISlotState.Empty; }
            s.Node = to; if (to != null && !to.IsDisableEnterInRootUpdate) { to.DoEnter(step); s.State = AISlotState.Running; }
        }
    }

    /// <summary>addActiveNode (0x71022cc1e8). With link 0 the slot that runs goes on there, else a free one.</summary>
    internal void AddActiveNode(int node, bool now, int link)
    {
        var s = link == 0 && _current != null ? _current : Slots.FirstOrDefault(x => x.State == AISlotState.Empty); if (s == null) return;
        s.Next = node; s.State = now ? AISlotState.NextNow : AISlotState.NextFrame;
    }

    /// <summary>ModuleCaller::transition (0x7100812b3c).</summary>
    internal void Transition(AITransition? t) { if (t != null) AddActiveNode(t.Node, t.Flag, 0); }

    /// <summary>getResult (0x7100c6f044).</summary>
    public AIResult GetResult()
    {
        int busy = 0, none = 0, done = 0;
        foreach (var s in Slots)
        {
            if (s.State == AISlotState.Empty) continue; if (s.State is AISlotState.NextNow or AISlotState.NextFrame) { busy++; continue; }
            if (s.State == AISlotState.Running && s.Node is StateEndNode { Command.Length: 0 }) { done++; continue; }
            switch (AIElement.Ask(s.Node!)) { case AIResult.None: none++; break; case AIResult.Busy: busy++; break; case AIResult.Failure: return AIResult.Failure; default: done++; break; }
        }
        return busy > 0 ? AIResult.Busy : none > 0 || done == 0 ? AIResult.None : AIResult.Success;
    }

    /// <summary>isAllFinished (0x71022cc3d4).</summary>
    public bool IsAllFinished() => Slots.All(s => s.State is not (AISlotState.NextNow or AISlotState.NextFrame) && (s.State != AISlotState.Running || AIElement.Ask(s.Node!) is AIResult.Success or AIResult.Failure));
}
