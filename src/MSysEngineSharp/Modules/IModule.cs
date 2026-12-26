using MSysROMSharp.Hashing;
using MSysEngineSharp.Jobs;
using MSysEngineSharp.Systems;

namespace MSysEngineSharp.Modules;

/// <summary>What a module gets in its prepare methods. One object is used for all of them, one after another, as in the exe.</summary>
public sealed class PrepareArg
{
    /// <summary>The heap of the module, or null if it has none. A heap that the module leaves empty is deleted right after the call.</summary>
    public EngineHeap? Heap { get; internal set; }
    /// <summary>"ExtraArgHeap": for the time of the startup only.</summary>
    public required EngineHeap TemporaryHeap { get; init; }
    public required ModuleSystem System { get; init; }
    /// <summary>What the ModuleMgr made for the module (getModuleCreateArg), or null.</summary>
    public ModuleSettings? Settings { get; internal set; }
}

/// <summary>
/// A part of the engine or the game, in one of the 77 slots (engine::module::IModule). Its methods are called in the order below while the game starts, and then once a frame.
/// Methods with a body here do nothing in the exe either, unless a module has its own.
/// </summary>
public interface IModule
{
    /// <summary>getClassName. Also the name of its heap.</summary>
    string ClassName { get; }
    /// <summary>getNameMurmur32 (0x7101374adc). What can pause a module goes by this.</summary>
    uint NameHash => Murmur3.Hash(ClassName);

    /// <summary>prepare_ (+0x28).</summary>
    void Prepare(PrepareArg arg);
    /// <summary>systemPrepare_ (+0x30): each time that a module was prepared, for all modules. Prepared is the slot of that one.</summary>
    void SystemPrepare(int prepared, PrepareArg arg) { }
    /// <summary>preloadPrepare_ (+0x38): slots 3 and up, before the first of them is prepared.</summary>
    void PreloadPrepare(PrepareArg arg) { }
    /// <summary>postPrepare_ (+0x40): once all are prepared.</summary>
    void PostPrepare(PrepareArg arg) { }
    /// <summary>postWorkerPrepare_ (+0x48): once the workers and the pause manager are there.</summary>
    void PostWorkerPrepare(PrepareArg arg) { }
    /// <summary>actorPrepare_ (+0x50): once actors can be made. The settings are deleted after it.</summary>
    void ActorPrepare(PrepareArg arg) { }

    /// <summary>registerGSysCalcJobs (+0x58): jobs of its own among those of the graphics calculation.</summary>
    void RegisterGSysCalcJobs(DependencyJobGraph graph, GSysJobManager gsys, EngineHeap heap) { }
    /// <summary>getGSysCalcJob (+0x78): a job that runs before the end of stage 4 of the graphics calculation, or null. <see cref="GSysCalcJob"/> is the one that calls <see cref="GSysCalc"/>.</summary>
    Job? GetGSysCalcJob() => null;
    /// <summary>getGSysDrawJob (+0x80). No module of the game has one.</summary>
    Job? GetGSysDrawJob() => null;

    /// <summary>calc (+0x60): what its job among the system or background jobs runs, unless the module is paused. A module that is among both runs twice a frame.</summary>
    void Calc(ModuleCalcArg arg) { }
    /// <summary>For a module that waits for something in the middle of calc: it then has <see cref="CalcSteps"/> in place of <see cref="Calc"/>.</summary>
    bool CalcWaits => false;
    IEnumerable<CoreEvent?> CalcSteps(ModuleCalcArg arg) => [];
    /// <summary>gsysCalc (+0x68).</summary>
    void GSysCalc(ModuleCalcArg arg) { }
    /// <summary>gsysDraw (+0x70).</summary>
    void GSysDraw() { }

    /// <summary>draw2D (+0x88), and four more below. The argument is an agl::lyr::RenderInfo, which belongs to the library that draws.</summary>
    void Draw2D(object renderInfo) { }
    void DrawTool2D(object renderInfo) { }
    void DrawTool2DSuper(object renderInfo) { }
    void Draw3DOpa(object renderInfo) { }
    void Draw3DXlu(object renderInfo) { }

    /// <summary>hotReload (+0xb8).</summary>
    void HotReload() { }
}
