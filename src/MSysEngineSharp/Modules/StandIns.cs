using MSysEngineSharp.Jobs;
using MSysEngineSharp.Systems;

namespace MSysEngineSharp.Modules;

/// <summary>What the exe does at a point and this library does not yet. Each is noted when the library gets there.</summary>
public sealed class StandIns
{
    private readonly Dictionary<string, int> _used = [];

    /// <summary>The first time that each one is used.</summary>
    public event Action<string>? Reported;
    /// <summary>Each time that one is used.</summary>
    internal Action<string>? Trace { get; set; }
    /// <summary>Name → how often it was used.</summary>
    public IReadOnlyDictionary<string, int> Used => _used;

    /// <summary>For anything that is plugged in as well.</summary>
    public void Report(string name) { Trace?.Invoke(name); int n = _used.GetValueOrDefault(name); _used[name] = n + 1; if (n == 0) Reported?.Invoke(name); }
}

/// <summary>
/// Holds the slot of a module that is not built yet. It has the module's name and jobs, and notes each call of a method that does something in the exe.
/// </summary>
public class StandInModule(ModuleSystem system, ModuleInfo info) : IModule
{
    private readonly Job _calcJob = new GSysCalcJob(info.Slot, info.ClassName), _drawJob = new(info.ClassName);

    public ModuleSystem System { get; } = system;
    public ModuleInfo Info { get; } = info;
    public string ClassName => Info.ClassName;

    private void Use(string method) { if (Info.Methods.Contains(method)) System.StandIns.Report($"module {Info.Slot} \"{ClassName}\": {method}"); }

    public virtual void Prepare(PrepareArg arg) => Use("prepare");
    public virtual void SystemPrepare(int prepared, PrepareArg arg) => Use("systemPrepare");
    public virtual void PreloadPrepare(PrepareArg arg) => Use("preloadPrepare");
    public virtual void PostPrepare(PrepareArg arg) => Use("postPrepare");
    public virtual void PostWorkerPrepare(PrepareArg arg) => Use("postWorkerPrepare");
    public virtual void ActorPrepare(PrepareArg arg) => Use("actorPrepare");
    public virtual void RegisterGSysCalcJobs(DependencyJobGraph graph, GSysJobManager gsys, EngineHeap heap) => Use("registerGSysCalcJobs");
    public virtual Job? GetGSysCalcJob() => Info.Methods.Contains("getGSysCalcJob") ? _calcJob : null;
    public virtual Job? GetGSysDrawJob() => Info.Methods.Contains("getGSysDrawJob") ? _drawJob : null;
    public virtual void Calc(ModuleCalcArg arg) => Use("calc");
    public virtual void GSysCalc(ModuleCalcArg arg) => Use("gsysCalc");
    public virtual void GSysDraw() => Use("gsysDraw");
    public virtual void Draw2D(object renderInfo) => Use("draw2D");
    public virtual void DrawTool2D(object renderInfo) => Use("drawTool2D");
    public virtual void DrawTool2DSuper(object renderInfo) => Use("drawTool2DSuper");
    public virtual void Draw3DOpa(object renderInfo) => Use("draw3DOpa");
    public virtual void Draw3DXlu(object renderInfo) => Use("draw3DXlu");
    public virtual void HotReload() => Use("hotReload");
}
