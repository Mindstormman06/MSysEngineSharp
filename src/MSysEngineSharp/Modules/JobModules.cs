using MSysEngineSharp.Jobs;
using MSysEngineSharp.Systems;

namespace MSysEngineSharp.Modules;

/// <summary>Slot 9 (engine::actor::ActorModule). Built so far: the jobs that it registers, and when the system jobs are handed out. The rest is a stand-in.</summary>
public class ActorModule(ModuleSystem system, ModuleInfo info) : StandInModule(system, info)
{
    public const int Slot = 9;
    private bool _aiGroupJobs;

    /// <summary>
    /// From the settings (+0x288); on in TotK. The system jobs, in which actors calculate, are then handed out at the end of drawing already, and the background jobs come after them instead of before.
    /// On the console the other cores work on them while the main thread is still busy with the picture.
    /// </summary>
    public bool SystemJobsWithDraw { get; set; }

    /// <summary>prepare_ (0x710116e090).</summary>
    public override void Prepare(PrepareArg arg) { SystemJobsWithDraw = arg.Settings?.TryGet(0x288, out byte v) == true && (v & 1) != 0; base.Prepare(arg); }
    /// <summary>calc (0x7100a85380).</summary>
    public override void Calc(ModuleCalcArg arg) { System.SetFlag(ModuleSystemFlags.SystemJobsWithDraw, SystemJobsWithDraw); base.Calc(arg); }

    /// <summary>The job that lets actors go on after the graphics calculation of stage 4.</summary>
    public ushort StartBaseProcId { get; private set; } = DependencyJobGraph.NoJob;
    public ushort EntryJobsBgGraphicsId { get; private set; } = DependencyJobGraph.NoJob;

    /// <summary>registerActorAIGroupMgrJobs: the manager of the game has these among the system jobs. Otherwise they go before the job of this module.</summary>
    public void RegisterAIGroupJobs(DependencyJobGraph graph, byte userId) { _aiGroupJobs = true; JobGroups.Register(graph, "ActorAIGroupMgr", userId); }

    public override void RegisterGSysCalcJobs(DependencyJobGraph graph, GSysJobManager gsys, EngineHeap heap)
    {
        if (!_aiGroupJobs) JobGroups.Register(graph, "ActorAIGroupMgr", null, graph.GetId(Slot));
        ushort start = StartBaseProcId = graph.RegisterJob(new(new("StartBaseProc")));
        graph.AddDependency(gsys.GetBeginId(5), start);
        ushort entry = EntryJobsBgGraphicsId = graph.RegisterJob(new(new("EntryJobsBgGraphics")));
        graph.AddDependencyByParentUserId(Slot, entry); graph.AddDependency(entry, start);
        for (byte core = 0; core < ModuleSystem.CoreCount; core++) graph.AddDependency(start, graph.RegisterJob(new(new("RunBaseProc"), core: core)));
    }
}

/// <summary>Slot 15 (engine::physics::PhysicsModule). Built so far: its job, between two of <see cref="ActorModule"/>.</summary>
public class PhysicsModule(ModuleSystem system, ModuleInfo info) : StandInModule(system, info)
{
    public override void RegisterGSysCalcJobs(DependencyJobGraph graph, GSysJobManager gsys, EngineHeap heap)
    {
        ushort id = graph.RegisterJob(new(new("PhysicsModule")));
        if (System.Modules[ActorModule.Slot].Module is ActorModule actor) { graph.AddDependency(id, actor.StartBaseProcId); graph.AddDependency(actor.EntryJobsBgGraphicsId, id); }
    }
}

/// <summary>Slot 24 (the sound module). Built so far: its job, in stage 5 of the graphics calculation.</summary>
public class SoundModule(ModuleSystem system, ModuleInfo info) : StandInModule(system, info)
{
    public override void RegisterGSysCalcJobs(DependencyJobGraph graph, GSysJobManager gsys, EngineHeap heap)
    {
        ushort id = graph.RegisterJob(new(new("SoundModule")));
        graph.AddDependency(gsys.GetBeginId(5), id);
        if (System.Modules[ActorModule.Slot].Module is ActorModule actor) { graph.AddDependency(id, actor.StartBaseProcId); graph.AddDependency(actor.EntryJobsBgGraphicsId, id); }
    }
}
