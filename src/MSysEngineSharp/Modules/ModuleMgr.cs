using MSysEngineSharp.Jobs;
using MSysEngineSharp.Systems;

namespace MSysEngineSharp.Modules;

/// <summary>
/// Which modules there are, and in which jobs they run (engine::module::ModuleMgr, method table 0x7104607548). By itself it has the 41 modules of the engine.
/// </summary>
public class ModuleMgr
{
    private static readonly JobTable EngineJobs = JobTable.Load(typeof(ModuleMgr).Assembly, "Jobs-1.2.1.txt");

    /// <summary>The place to plug in a module: slot → what makes it. A slot without one gets a stand-in.</summary>
    public Dictionary<int, Func<ModuleSystem, ModuleInfo, IModule>> Factories { get; } = new()
    {
        [ActorModule.Slot] = (s, i) => new ActorModule(s, i), [BancModule.Slot] = (s, i) => new BancModule(s, i), [Scenes.SceneModule.Slot] = (s, i) => new Scenes.SceneModule(s, i), [15] = (s, i) => new PhysicsModule(s, i), [24] = (s, i) => new SoundModule(s, i),
        [GameData.GameDataModule.Slot] = (s, i) => new GameData.GameDataModule(s, i),
    };

    /// <summary>getMaxJobCount (0x7102af1328).</summary>
    public virtual ushort MaxJobCount => EngineJobs.MaxJobs;
    /// <summary>getMaxJobLinkCount (0x7102af1330).</summary>
    public virtual ushort MaxJobLinkCount => EngineJobs.MaxLinks;
    /// <summary>getGSysCalcPriority (0x71027f10bc).</summary>
    public virtual ushort GSysCalcPriority => EngineJobs.CalcPriority;
    /// <summary>getDeferModuleIndex (0x7102af12bc): the slot of a module that is prepared after all others. 255: none, in the engine and in the game.</summary>
    public virtual byte DeferModuleIndex => EngineJobs.DeferredModule;
    /// <summary>isConsumeAllHeapOnPrepare (0x71027f10c4). 1: each heap is made with all the memory there is. 0, in the engine and in the game: with the size from the file.</summary>
    public virtual int ConsumeAllHeapOnPrepare => EngineJobs.ConsumeAllHeap;

    /// <summary>createModules (0x71011d1b14): puts the modules into their slots.</summary>
    public virtual void CreateModules(ModuleSystem system, EngineHeap heap, ModuleSlot[] slots) => Create(system, ModuleTable.Engine, slots);
    /// <summary>registerSystemJobs (0x7100f877b4).</summary>
    public virtual void RegisterSystemJobs(ModuleSystem system, DependencyJobGraph graph) => Register(system, EngineJobs, "system", graph);
    /// <summary>registerBackgroundJobs (0x71012bc470).</summary>
    public virtual void RegisterBackgroundJobs(ModuleSystem system, DependencyJobGraph graph) => Register(system, EngineJobs, "background", graph);
    /// <summary>modifyDepJobRegisterArg (0x7102af1338): a look at each job of the engine's modules before it is registered.</summary>
    public virtual void ModifyJobArg(ref JobArg arg, int slot) { }
    /// <summary>setupGSysCalcJobs (0x710113faa0): after each module had registerGSysCalcJobs.</summary>
    public virtual void SetupGSysCalcJobs(ModuleSystem system, DependencyJobGraph graph) => Register(system, EngineJobs, "calcSetup", graph);
    /// <summary>setupGSysDrawJobs (0x7102af12c4): nothing, in the engine and in the game.</summary>
    public virtual void SetupGSysDrawJobs(ModuleSystem system, DependencyJobGraph graph) { }
    /// <summary>getModuleCreateArg (0x7102af133c): the settings of a module. The engine by itself has none.</summary>
    public virtual ModuleSettings? GetModuleCreateArg(ModuleSystem system, int slot, EngineHeap temporaryHeap) => null;

    /// <summary>How many slots there are.</summary>
    public virtual int SlotCount => ModuleTable.Engine.Count;

    protected void Create(ModuleSystem system, IReadOnlyList<ModuleInfo> modules, ModuleSlot[] slots)
    {
        foreach (var m in modules.OrderBy(m => m.Order)) slots[m.Slot] = new(m.Slot, Factories.TryGetValue(m.Slot, out var make) ? make(system, m) : new StandInModule(system, m));
    }

    /// <summary>Makes the calls of a table for one of the graphs, in order.</summary>
    protected void Register(ModuleSystem system, JobTable table, string part, DependencyJobGraph graph)
    {
        foreach (var r in table.Rows)
        {
            if (r.Graph != part) continue;
            switch (r.Kind)
            {
                case "job": var arg = new JobArg(system.Modules[r.A].Job, r.Priority, r.A, r.Core); ModifyJobArg(ref arg, r.A); graph.RegisterJob(arg); break;
                case "user": graph.AddUserDependency(r.A, r.B); break;
                case "stage": graph.AddDependencyByDependentUserId(r.Name == "end" ? system.GSys.GetEndId(r.A) : system.GSys.GetBeginId(r.A), r.B); break;
                case "group": if (r.Name == "ActorAIGroupMgr" && system.Modules[ActorModule.Slot].Module is ActorModule actor) actor.RegisterAIGroupJobs(graph, r.A); else JobGroups.Register(graph, r.Name, r.A); break;
            }
        }
    }
}
