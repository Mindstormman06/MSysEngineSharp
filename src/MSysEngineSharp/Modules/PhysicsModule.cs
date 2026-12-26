using MSysEngineSharp.Jobs;
using MSysEngineSharp.Processes;
using MSysEngineSharp.Systems;

namespace MSysEngineSharp.Modules;

/// <summary>
/// One of the two processes around physics (engine::physics::PhysicsSystemBaseProc): the first hands the work of physics to the queue of the processes, to be done before the second.
/// The work itself is not built, so nothing moves by itself.
/// </summary>
public sealed class PhysicsSystemProc : BaseProc
{
    /// <summary>+0x228: the second one.</summary>
    public bool IsEnd { get; internal set; }

    internal PhysicsSystemProc(BaseProcMgr manager, ProcessArg arg) : base(manager, arg) { }

    /// <summary>0x710249144c, with what TotK's settings ask for: physics in stage 1 and its sensors in stage 2, on any core.</summary>
    protected internal override bool Initialize(EngineHeap heap)
    {
        void Add(int stage, string name, string what) => Jobs[stage, 0] = new(this, new(name, _ => { if (!IsEnd) Manager.System?.StandIns.Report($"physics: {what}"); }), 0, ProcessJobFlags.AtEnd | ProcessJobFlags.Own);
        Add(1, "PostCalcJob", "world"); Add(2, "PostSensorJob", "sensors"); return true;
    }
}

/// <summary>Slot 15 (engine::physics::PhysicsModule). Built so far: its processes, and its job between two of <see cref="ActorModule"/>.</summary>
public class PhysicsModule(ModuleSystem system, ModuleInfo info) : StandInModule(system, info)
{
    public const int Slot = 15;
    /// <summary>+0x20 and +0x28.</summary>
    public PhysicsSystemProc? Begin { get; private set; }
    public PhysicsSystemProc? End { get; private set; }

    /// <summary>actorPrepare_ (0x7100cf059c). The exe also has each worker of the processes make itself known to Havok here.</summary>
    public override void ActorPrepare(PrepareArg arg)
    {
        base.ActorPrepare(arg); if (System.Modules[ActorModule.Slot].Module is not ActorModule actor) return;
        PhysicsSystemProc? Make(bool end)
        {
            using var request = new ProcessCreateRequest(a => new PhysicsSystemProc(actor.Processes, a), new() { Name = "PhysicsSystemBaseProc", HeapSize = 0x1000 }) { Created = (p, _) => { if (p is PhysicsSystemProc q) q.IsEnd = end; } };
            return (PhysicsSystemProc?)actor.Processes.Create(request);
        }
        Begin = Make(false); End = Make(true); actor.PhysicsProcess = (End, 1, 0);
    }

    public override void RegisterGSysCalcJobs(DependencyJobGraph graph, GSysJobManager gsys, EngineHeap heap)
    {
        ushort id = graph.RegisterJob(new(new("PhysicsModule")));
        if (System.Modules[ActorModule.Slot].Module is ActorModule actor) { graph.AddDependency(id, actor.StartBaseProcId); graph.AddDependency(actor.EntryJobsBgGraphicsId, id); }
    }
}
