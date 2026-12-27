using MSysEngineSharp.Actors;
using MSysEngineSharp.Systems;
using MSysROMSharp.AI;

namespace MSysEngineSharp.AI;

/// <summary>What a controller needs from outside.</summary>
public class AIControllerArg
{
    /// <summary>The root file, then its modules in the order of <see cref="AIFile.LoadModules"/>.</summary>
    public required IReadOnlyList<AIFile> Files { get; init; }
    /// <summary>The classes with a name. Those that it does not know become stand-ins.</summary>
    public IAINodeFactory? Factory { get; init; }
    /// <summary>How many root nodes can run at the same time.</summary>
    public int SlotCount { get; init; } = 1;
    /// <summary>Blackboards that the root file's own is linked to, such as that of an actor. At most 4.</summary>
    public IReadOnlyList<AIBlackboard> Blackboards { get; init; } = [];
    /// <summary>Finds the value that all have in common for an entry with a file (BlackboardAccessor). If it gives null, there is no such value: the entry is 0 or empty then. Without this function entries keep the value of the file.</summary>
    public Func<AIBlackboardEntry, AICell?>? Shared { get; init; }
    /// <summary>The functions of expressions, by the text in the files.</summary>
    public IReadOnlyDictionary<string, ExpressionFunction> Functions { get; init; } = ExpressionFunctions.All;
    public required SeadRandom Random { get; init; }
    /// <summary>The actor whose AI this is.</summary>
    public IAIActor? Actor { get; init; }
    /// <summary>Is told what is not there.</summary>
    public Action<string>? Report { get; init; }
}

/// <summary>Runs an AI file with its modules (ai::ControllerBase).</summary>
public class AIController
{
    private const int First = 0xffff;
    private readonly AIControllerArg _arg; private readonly AIContext[] _contexts; private int _requested = -1;

    /// <summary>initialize (0x7100778a14).</summary>
    public AIController(AIControllerArg arg)
    {
        _arg = arg; _contexts = new AIContext[arg.Files.Count];
        for (int k = 0; k < _contexts.Length; k++) { _contexts[k] = new(this, arg.Files[k], k, k == 0 ? arg.Blackboards : [_contexts[0].Blackboard, .. arg.Blackboards]); _contexts[k].Initialize(); }
    }

    /// <summary>The root file and its modules.</summary>
    public IReadOnlyList<AIContext> Contexts => _contexts;
    public SeadRandom Random => _arg.Random;
    public IAIActor? Actor => _arg.Actor;
    /// <summary>The time that the step takes, in frames of 1/30 s.</summary>
    public float Frames => Step.Frames;
    internal AIStep Step { get; private set; }
    internal int SlotCount => _arg.SlotCount;
    internal IReadOnlyDictionary<string, ExpressionFunction> Functions => _arg.Functions;
    internal Func<AIBlackboardEntry, AICell?>? Shared => _arg.Shared;
    internal void Report(string what) => _arg.Report?.Invoke(what);

    /// <summary>setCommand (0x71007a5f58): the next step leaves what runs and starts at this command.</summary>
    /// <param name="name">Empty: the first one.</param>
    /// <param name="keepIfUnknown">What runs goes on if there is no such command. Otherwise the first one starts.</param>
    /// <returns>False: there is no such command.</returns>
    public virtual bool SetCommand(string name, bool keepIfUnknown = false)
    {
        if (name.Length == 0) { _requested = First; return true; }
        var l = _contexts[0].File.Commands; for (int k = 0; k < l.Count; k++) if (l[k].Name == name) { _requested = k; return true; }
        _requested = keepIfUnknown ? -1 : First; return false;
    }

    /// <summary>calcImpl_ (0x71007ddcc8): one step.</summary>
    public virtual void Calc(float frames, float seconds)
    {
        Step = new(frames, seconds); var c = _contexts[0];
        if (_requested >= 0) { int k = _requested; _requested = -1; c.Leave(Step); c.EnterCommand(Step, k == First ? 0 : k); }
        c.CalcCommand(Step);
    }

    /// <summary>leaveAll (0x7100c1d65c).</summary>
    public virtual void LeaveAll() { foreach (var c in _contexts) c.Leave(Step); }

    /// <summary>isAllFinished (0x710198ee98): nothing in the root file goes on.</summary>
    public virtual bool IsAllFinished() => _contexts[0].IsAllFinished();

    /// <summary>getContextByName (0x7100c1e6c8): the first context with this file that nobody uses.</summary>
    internal AIContext? FindFreeModule(string name) { for (int k = 1; k < _contexts.Length; k++) if (_contexts[k].IsFree && _contexts[k].File.Name == name) return _contexts[k]; return null; }

    internal AIElement CreateNode(AIContext c, AINode n)
    {
        if (n.Flags.HasFlag(AINodeFlags.ModuleCaller))
        {
            // a class of the exe comes before the file (0x710077a08c)
            if (_arg.Factory?.CreateNode(c, n) is { } compiled) return compiled;
            if (_arg.Files.FirstOrDefault(f => f.Name == n.Name) is { Nodes.Count: 0 }) Report($"AI: the module {n.Name}, which is compiled into the exe");
            return new ModuleCallerNode(c, n);
        }
        switch (n.Type)
        {
            case AINodeType.S32Selector: return new S32SelectorNode(c, n); case AINodeType.F32Selector: return new F32SelectorNode(c, n); case AINodeType.StringSelector: return new StringSelectorNode(c, n);
            case AINodeType.BoolSelector: return new BoolSelectorNode(c, n); case AINodeType.RandomSelector: return new RandomSelectorNode(c, n);
            case AINodeType.Sequential: return new SequentialNode(c, n); case AINodeType.Simultaneous: return new SimultaneousNode(c, n); case AINodeType.Fork: return new ForkNode(c, n); case AINodeType.Join: return new JoinNode(c, n);
            case AINodeType.Alert: return new AlertNode(c, n); case AINodeType.Expression: return new ExpressionNode(c, n); case AINodeType.ModuleChild: return new ModuleChildNode(c, n);
            case AINodeType.StateEnd: return new StateEndNode(c, n); case AINodeType.SplitTiming: return new SplitTimingNode(c, n);
            case >= AINodeType.ModuleInputS32 and <= AINodeType.ModuleInputPointer: return new ModuleInputNode(c, n); case >= AINodeType.ModuleOutputS32 and <= AINodeType.ModuleOutputPointer: return new ModuleOutputNode(c, n);
        }
        if (_arg.Factory?.CreateNode(c, n) is { } e) return e; Report($"AI: the node {n.Name}"); return new StandInNode(c, n);
    }

    internal AIAttachmentElement CreateAttachment(AIContext c, AIAttachment a) { if (_arg.Factory?.CreateAttachment(c, a) is { } e) return e; Report($"AI: the attachment {a.Name}"); return new StandInAttachment(c, a); }
}
