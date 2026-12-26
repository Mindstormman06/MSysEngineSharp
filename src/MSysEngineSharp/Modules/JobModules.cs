using MSysEngineSharp.Jobs;
using MSysEngineSharp.Systems;

namespace MSysEngineSharp.Modules;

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
