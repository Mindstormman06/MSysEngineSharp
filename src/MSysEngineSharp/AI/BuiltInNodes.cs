using MSysROMSharp.AI;

namespace MSysEngineSharp.AI;

/// <summary>Runs all its children at the same time (ai::Element_Simultaneous).</summary>
public sealed class SimultaneousNode(AIContext context, AINode data) : AIElement(context, data)
{
    private bool _followsFirst;
    protected internal override void Parse() => _followsFirst = Property(AIType.Int, "ResultPolicy").Int == 1;
    protected override bool IsNoCalcChildren => true;
    protected override void Enter(in AIStep step) { for (int k = 0; k < Data.Children.Count; k++) ChildAt(k)?.DoEnter(step); }
    protected override void Update(in AIStep step) { for (int k = 0; k < Data.Children.Count; k++) ChildAt(k)?.DoUpdate(step); }
    protected override void Leave(in AIStep step) { for (int k = Data.Children.Count; k-- > 0;) ChildAt(k)?.DoLeave(step); }

    protected internal override AIResult GetResult()
    {
        int busy = 0, done = 0; bool? first = null;
        for (int k = 0; k < Data.Children.Count; k++)
        {
            if (ChildAt(k) is not { } c) continue; var r = Ask(c); if (r == AIResult.Failure) return r;
            first ??= r == AIResult.Success; if (r == AIResult.Busy) busy++; else if (r == AIResult.Success) done++;
        }
        return busy > 0 ? AIResult.Busy : (_followsFirst ? first == true : done == Data.Children.Count) ? AIResult.Success : AIResult.None;
    }
}

/// <summary>What the selectors have in common (ai::Element_SelectorBase).</summary>
public abstract class SelectorNode(AIContext context, AINode data) : AIElement(context, data)
{
    private protected bool WaitsForChild, SelectsOnce;
    protected internal override void Parse() { WaitsForChild = Property(AIType.Bool, "IsNoSelectWhenChildBusy").Bool; SelectsOnce = Property(AIType.Int, "CalculateTiming").Int == 1; }
    /// <summary>+0x108.</summary>
    protected abstract void Select();

    // enterImpl_ (0x7102a77344): one that only chooses here needs no more updates of its own
    protected override void Enter(in AIStep step) { Select(); if (SelectsOnce) SkipOwnUpdates(); }
    // updateImpl_ (0x71022da3c4)
    protected override void Update(in AIStep step) { if (Has(AIElementFlags.Updated) && !(WaitsForChild && IsChildBusy)) Select(); }
    // 0x71022d65d4
    protected internal override AIResult GetResult() => Child == NoChild ? Has(AIElementFlags.ChildIsCutOff) ? AIResult.Success : AIResult.None : ChildAt(Child) is { } c ? Ask(c) : AIResult.None;

    private protected int IntOf(object? value, int? entry) => entry is { } k ? Context.Blackboard[AIType.Int, k].Int : value is int i ? i : 0;
    private protected float FloatOf(object? value, int? entry) => entry is { } k ? Context.Blackboard[AIType.Float, k].Float : value is float f ? f : 0;
    /// <summary>The number of the first child that <paramref name="fits"/>. The last child is for all else.</summary>
    private protected int First(Func<AICondition, bool> fits) { int n = Data.Children.Count - 1; for (int k = 0; k < n; k++) if (Data.Children[k].Condition is { } c && fits(c)) return k; return n; }
}

/// <summary>ai::Element_S32Selector.</summary>
public sealed class S32SelectorNode(AIContext context, AINode data) : SelectorNode(context, data)
{
    private AIRef _input; private bool _keepsSame;
    protected internal override void Parse() { _input = Input(AIType.Int, "Input"); base.Parse(); _keepsSame = Property(AIType.Bool, "IsNoSelectIfSameInstance").Bool; }

    // 0x71022d9cb0
    protected override void Select()
    {
        int v = _input.Int, k = First(c => IntOf(c.Value, c.ValueBlackboard) == v); if (!_keepsSame) { TrySetChild(k); return; }
        // SelectorBase::setChildNode (0x71009d9078): two links to the same node only change the number
        if (Child != (byte)k && !Has(AIElementFlags.NoChildSelecting) && (byte)k != NoChild) SetChild(k, (Child == NoChild ? null : ChildAt(Child)) == ChildAt(k));
    }
}

/// <summary>ai::Element_F32Selector.</summary>
public sealed class F32SelectorNode(AIContext context, AINode data) : SelectorNode(context, data)
{
    private AIRef _input; private int _judge;
    protected internal override void Parse() { _input = Input(AIType.Float, "Input"); base.Parse(); _judge = Property(AIType.Int, "PlugJudgeType").Int & 3; }
    protected override void Select()
    {
        float v = _input.Float;
        TrySetChild(First(c =>
        {
            float low = FloatOf(c.Value, c.ValueBlackboard), high = FloatOf(c.Max, c.MaxBlackboard);
            return _judge switch { 0 => low <= v && v < high, 1 => low <= v && v <= high, 2 => low < v && v < high, _ => low < v && v <= high };
        }));
    }
}

/// <summary>ai::Element_StringSelector.</summary>
public sealed class StringSelectorNode(AIContext context, AINode data) : SelectorNode(context, data)
{
    private AIRef _input;
    protected internal override void Parse() { _input = Input(AIType.String, "Input"); base.Parse(); }
    protected override void Select() { string v = _input.String; TrySetChild(First(c => (c.ValueBlackboard is { } k ? Context.Blackboard[AIType.String, k].String : c.Value as string ?? "") == v)); }
}

/// <summary>ai::Element_BoolSelector: the first child for true, the second one for false.</summary>
public sealed class BoolSelectorNode(AIContext context, AINode data) : SelectorNode(context, data)
{
    private AIRef _input;
    protected internal override void Parse() { _input = Input(AIType.Bool, "Input"); base.Parse(); }
    protected override void Select() => TrySetChild(_input.Bool ? 0 : 1);
    // 0x71022d5698
    protected override void Update(in AIStep step) { if (!SelectsOnce && Child != (_input.Bool ? 0 : 1)) base.Update(step); }
}

/// <summary>ai::Element_RandomSelector: by the weights of the links.</summary>
public sealed class RandomSelectorNode(AIContext context, AINode data) : SelectorNode(context, data)
{
    protected internal override void Parse() { base.Parse(); SelectsOnce = (Property(AIType.Int, "JudgeTiming").Int & 3) == 0; }

    // 0x71022d9918
    protected override void Select()
    {
        int n = Data.Children.Count; float total = 0; for (int k = 0; k < n; k++) total += Weight(k);
        float roll = Context.Controller.Random.GetF32(), at = 0; int chosen = n - 1;
        for (int k = 0; k < n; k++) { float from = at; at += total != 0 ? Weight(k) / total : 1f / n; if (roll >= from && roll < at) { chosen = k; break; } }
        TrySetChild(chosen);
    }
    private float Weight(int k) => Data.Children[k].Condition is { } c ? FloatOf(c.Value, c.ValueBlackboard) : 0;
}

/// <summary>Runs its children one after the other (ai::Element_Sequential).</summary>
public sealed class SequentialNode(AIContext context, AINode data) : AIElement(context, data)
{
    private const int MostInFrame = 100;
    private int _busy; private bool _stopsOnFailure, _failsWithChild, _sameFrame, _isDone; private AIRef _loops, _loopCount; private int _count; private ushort _repeats; private uint _repeatFrame;

    // parseParameters_ (0x710076dbf8)
    protected internal override void Parse()
    {
        _stopsOnFailure = Property(AIType.Int, "PlayPolicy").Int == 1; _failsWithChild = Property(AIType.Int, "ResultPolicy").Int == 1; _busy = Property(AIType.Int, "BusyPolicy").Int & 3;
        _sameFrame = Property(AIType.Bool, "IsUpdateNextInFrame").Bool; _loops = Property(AIType.Bool, "IsLoop"); _loopCount = Property(AIType.Int, "NumLoop");
    }

    protected override void Enter(in AIStep step) { _count = 0; _isDone = false; Flags |= AIElementFlags.TakesChildResult; ChooseChild(0); }

    // updateImpl_ (0x7100eda80c)
    protected override void Update(in AIStep step)
    {
        if (_isDone || !Has(AIElementFlags.Updated)) return; int last = Data.Children.Count - 1;
        if (Child == NoChild) { if (!Has(AIElementFlags.ChildIsCutOff)) return; } else if (ChildAt(Child) is not { } c || Ask(c) is not (AIResult.Success or AIResult.Failure)) return;
        if (_stopsOnFailure && Has(AIElementFlags.ChildFailed)) { _isDone = true; return; }
        if (Child != last) { ChooseChild((byte)(Child + 1)); return; }
        int most = _loopCount.Int; if (most != 0) { if (most > 0) _count++; if (_count >= most) { _isDone = true; return; } }
        if (!_loops.Bool) { _isDone = true; return; }
        if (_sameFrame)
        {
            if (_repeatFrame != Context.Counter) { _repeatFrame = Context.Counter; _repeats = 0; }
            else if (++_repeats > MostInFrame) { Result = AIResult.Failure; return; }
        }
        ChooseChild(0);
    }

    // 0x71011948a4
    protected internal override AIResult GetResult()
    {
        if (Result == AIResult.Failure) return Result; var child = ChildAt(Child); if (_busy == 0 && child != null && Ask(child) == AIResult.Busy) return AIResult.Busy;
        if (!_isDone)
        {
            var going = _busy == 2 ? AIResult.Busy : AIResult.None; bool loops = _loops.Bool && (_loopCount.Int is var n && (n == 0 || _count < n)); if (!_stopsOnFailure && loops) return going;
            if (!(_stopsOnFailure && Has(AIElementFlags.ChildFailed)) && (!(child != null ? Ask(child) is AIResult.Success or AIResult.Failure : Has(AIElementFlags.ChildIsCutOff)) || Child != Data.Children.Count - 1 || loops)) return going;
        }
        return _failsWithChild && Has(AIElementFlags.ChildFailed) ? AIResult.Failure : AIResult.Success;
    }

    // 0x7102a773ec: goes on in the same frame
    protected override void UpdateUpdateStatus()
    {
        if (!_sameFrame || _isDone) return;
        if ((ChildAt(Child) is { } c ? Ask(c) is AIResult.Success or AIResult.Failure : Has(AIElementFlags.ChildIsCutOff)) && Ask(this) is not (AIResult.Success or AIResult.Failure)) Flags |= AIElementFlags.UpdatesAgain;
    }
}

/// <summary>Goes on to several nodes at once (ai::Element_Fork). No file of the game has one.</summary>
public sealed class ForkNode(AIContext context, AINode data) : AIElement(context, data)
{
    protected override void Enter(in AIStep step) => Result = AIResult.Success;
    protected override void UpdateRoot() => UpdateActiveNode(true, false);
}

/// <summary>Waits until as many as its InFlowNum went on to it (ai::Element_Join). No file of the game has one.</summary>
public sealed class JoinNode(AIContext context, AINode data) : AIElement(context, data)
{
    private AIRef _needed; private int _entered;
    internal int Arrived;
    internal bool IsComplete => Arrived == _needed.Int;
    protected internal override void Parse() => _needed = Property(AIType.Int, "InFlowNum");
    protected override void Enter(in AIStep step) { _entered++; Result = AIResult.Success; }
    protected override void Leave(in AIStep step) => _entered = 0;
    protected internal override bool IsDisableEnterInRootUpdate => _entered > 0;
    protected override void UpdateRoot() => UpdateActiveNode(false, true);
}

/// <summary>ai::Element_Alert. Its message is for the developers.</summary>
public sealed class AlertNode(AIContext context, AINode data) : AIElement(context, data)
{
    private AIRef _result;
    protected internal override void Parse() => _result = Property(AIType.Int, "Result");
    protected internal override AIResult GetResult() => (AIResult)(_result.Int & 3);
}

/// <summary>Works out values for other nodes (ai::Element_Expression).</summary>
public sealed class ExpressionNode(AIContext context, AINode data) : AIElement(context, data)
{
    private readonly List<AIRef>[] _in = Enumerable.Range(0, 6).Select(_ => new List<AIRef>()).ToArray();
    protected internal override void Parse()
    {
        foreach (var l in _in) l.Clear();
        foreach (var t in (ReadOnlySpan<AIType>)[AIType.Int, AIType.Float, AIType.Bool, AIType.String, AIType.Vector3]) foreach (var i in Data.Inputs) if (i.Type == t) _in[(int)t].Add(Input(i));
        Property(AIType.Int, "ExpressionBase");
    }
    internal AIRef InputAt(AIType type, int index) { var l = _in[(int)type]; return l.Count == 0 ? new(new AICell(type)) : l[index < l.Count ? index : 0]; }
}

/// <summary>Another node each for the start, the time after it and the end (ai::Element_SplitTiming).</summary>
public sealed class SplitTimingNode(AIContext context, AINode data) : AIElement(context, data)
{
    private byte _enter = NoChild, _update = NoChild, _leave = NoChild; private bool _waits, _broken, _inEnter, _inUpdate, _atUpdate, _atLeave;
    protected internal override void Parse() { _enter = FindChild("Enter"); _update = FindChild("Update"); _leave = FindChild("Leave"); _waits = Property(AIType.Int, "ChildStateSyncPolicy").Int == 1; }
    protected override bool IsNoCalcChildren => true;

    protected override void Enter(in AIStep step)
    {
        _broken = _inEnter = _inUpdate = _atUpdate = _atLeave = false;
        if (ChildAt(_enter) is not { } e || ChildAt(_update) is not { } u || ChildAt(_leave) == null) { Result = AIResult.Failure; _broken = true; return; }
        e.DoEnter(step); if (e == u) { _inEnter = true; return; }
        e.DoLeave(step); _atUpdate = true; u.DoEnter(step); _inUpdate = true;
    }

    protected override void Update(in AIStep step) { if (!_broken) ChildAt(_update)!.DoUpdate(step); }

    protected override void Leave(in AIStep step)
    {
        if (_broken) return; AIElement e = ChildAt(_enter)!, u = ChildAt(_update)!, l = ChildAt(_leave)!;
        if (_inEnter) e.DoLeave(step); if (_inUpdate && u != e) u.DoLeave(step);
        if (l != u) { _atLeave = true; l.DoEnter(step); l.DoLeave(step); }
        Result = Ask(l);
    }

    // 0x7102a77dc4
    protected internal override AIResult GetResult() => _broken ? AIResult.Failure : _waits && !Has(AIElementFlags.Updated) ? AIResult.None : Ask(ChildAt(_atLeave ? _leave : _atUpdate ? _update : _enter)!);
}
