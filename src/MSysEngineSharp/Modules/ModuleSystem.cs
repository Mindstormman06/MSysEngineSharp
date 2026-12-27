using MSysROMSharp.FileSystem;
using MSysROMSharp.Messages;
using MSysEngineSharp.Frame;
using MSysEngineSharp.Jobs;
using MSysEngineSharp.Systems;

namespace MSysEngineSharp.Modules;

/// <summary>What every module can see while it calculates. The values are the ones from the start (0x71007f4cc8); from then on the frame sets them.</summary>
public sealed class ModuleCalcArg(PauseInfo pause)
{
    /// <summary>In seconds.</summary>
    public float DeltaTime { get; internal set; } = BitConverter.Int32BitsToSingle(0x3d088889);
    /// <summary>In frames of 1/30 s.</summary>
    public float DeltaFrame { get; internal set; } = 1f;
    public PauseInfo Pause { get; } = pause;
}

/// <summary>A module in its slot, with what the exe keeps in the module itself.</summary>
public sealed class ModuleSlot
{
    internal ModuleSlot(int index, IModule module) { Index = index; Module = module; Job = new ModuleJob(this); }

    public int Index { get; }
    public IModule Module { get; }
    public string Name { get; internal set; } = "";
    /// <summary>Set when the module is prepared for the first time.</summary>
    public uint NameHash { get; internal set; }
    public ModuleCalcArg? CalcArg { get; internal set; }
    /// <summary>The job in which the module calculates.</summary>
    public Job Job { get; }

    // What its jobs do first. Gives null if the module is paused.
    internal ModuleCalcArg? Enter(string method, JobRun run)
    {
        var arg = CalcArg!; if (arg.Pause.IsPaused(NameHash)) return null;
        run.System?.Trace?.Invoke($"{method} {run.Core} {Index} {BitConverter.SingleToUInt32Bits(arg.DeltaTime):x8} {BitConverter.SingleToUInt32Bits(arg.DeltaFrame):x8}"); return arg;
    }
}

[Flags] public enum ModuleSystemFlags : uint
{
    /// <summary>The present interval stays at 2.</summary>
    FixedInterval = 1,
    /// <summary>The system jobs are handed out at the end of drawing. ActorModule sets it, see <see cref="ActorModule.SystemJobsWithDraw"/>.</summary>
    SystemJobsWithDraw = 2,
    /// <summary>They were, for the calculation that comes next.</summary>
    SystemJobsSubmitted = 4,
    /// <summary>Leaves out actorPrepare.</summary>
    SkipActorPrepare = 8,
    /// <summary>Has "Pack/Bootup.Nin_NX_NVN.pack" as the default archive while the modules start. nnMain (0x7100e7a900) asks for it.</summary>
    LoadBootupPack = 0x10,
}

/// <summary>
/// The root of the running game (engine::module::ModuleSystem): makes the modules, starts them in order, builds the four job graphs and runs them in every frame.
/// </summary>
public sealed partial class ModuleSystem
{
    /// <summary>sead::CoreInfo on the console.</summary>
    public const int CoreCount = 3;

    private enum Phase { Prepare, PreloadPrepare, PostPrepare, PostWorkerPrepare, ActorPrepare }

    private ModuleSlot[] _modules = [];

    /// <param name="game">What the engine runs.</param>
    /// <param name="resources">The romfs.</param>
    /// <param name="region">What the console is set to.</param>
    /// <param name="language">What the console is set to.</param>
    public ModuleSystem(GameSystem game, ResourceSystem resources, SystemRegion region, SystemLanguage language)
    {
        Game = game; Resources = resources; HeapSizes = HeapSizeDB.Open(resources); Language = resources.RegionLanguages.Choose(region, language); CalcArg = new(Pause); game.System = this;
        Manager = null!; SystemJobs = BackgroundJobs = GSysCalcJobs = GSysDrawJobs = null!; Heap = null!; PauseMgr = null!; Workers = new(this, Threads);
    }

    public GameSystem Game { get; }
    public ResourceSystem Resources { get; }
    public HeapSizeDB? HeapSizes { get; internal set; }
    public RegionLanguage Language { get; }
    public ModuleMgr Manager { get; private set; }
    public IReadOnlyList<ModuleSlot> Modules => _modules;
    public ModuleSystemFlags Flags { get; internal set; }
    public PauseInfo Pause { get; } = new();
    /// <summary>sead::GlobalRandom. The exe starts it from the clock.</summary>
    public SeadRandom Random { get; set; } = new((uint)Environment.TickCount64);
    public ModuleCalcArg CalcArg { get; }
    /// <summary>"ModuleSystem": the heap of this object, not of a module.</summary>
    public EngineHeap Heap { get; private set; }

    /// <summary>The jobs of a frame in which modules calculate.</summary>
    public DependencyJobGraph SystemJobs { get; private set; }
    /// <summary>The jobs of a frame that come before those.</summary>
    public DependencyJobGraph BackgroundJobs { get; private set; }
    /// <summary>The jobs of the graphics calculation, with those that modules put between them.</summary>
    public DependencyJobGraph GSysCalcJobs { get; private set; }
    public DependencyJobGraph GSysDrawJobs { get; private set; }
    public GSysJobManager GSys { get; } = new();

    /// <summary>What the exe does and this library does not, as far as the library came by it.</summary>
    public StandIns StandIns { get; } = new();

    /// <summary>The calls in order, for the comparison with the exe.</summary>
    internal Action<string>? Trace { get; set; }
    /// <summary>For the checker: fewer modules than there are, and how many loading threads there are.</summary>
    internal int? CountForTest { get; set; }
    internal int? LoadingThreadsForTest { get; set; }

    /// <summary>prepare (0x71007f4cc8): everything from the empty system to the point where frames can run.</summary>
    public void Prepare(bool loadBootupPack = true)
    {
        Missing("createSystemTasks", "system tasks");
        MakeHeap("GeneralHeap", 0x1100);
        Heap = MakeHeap("ModuleSystem", HeapSizes?.GetHeapSize("ModuleSystem") ?? 0);
        if (loadBootupPack) Flags |= ModuleSystemFlags.LoadBootupPack;
        Trace?.Invoke("createVFRMgr");       // Time
        CreateModules();
        AdjustHeap(Heap);
        InitializeModules();
        Trace?.Invoke("GameSystem postInitializeModules"); Game.PostInitializeModules(Heap);

        ushort priority = Manager.GSysCalcPriority;
        GSys.RegisterJobs(GSysCalcJobs, false, priority); GSys.RegisterJobs(GSysDrawJobs, true, priority);
        foreach (var m in _modules)
        {
            byte slot = (byte)m.Index;
            if (m.Module.GetGSysCalcJob() is { } calc) { GSysCalcJobs.RegisterJob(new(calc, 0, slot)); GSysCalcJobs.AddDependency(GSysCalcJobs.GetId(slot), GSys.GetEndId(4)); }
            m.Module.RegisterGSysCalcJobs(GSysCalcJobs, GSys, Heap);
            if (m.Module.GetGSysDrawJob() is { } draw) GSysDrawJobs.RegisterJob(new(draw, 0, slot));
        }
        Manager.SetupGSysCalcJobs(this, GSysCalcJobs); Manager.SetupGSysDrawJobs(this, GSysDrawJobs);
        Trace?.Invoke("GameSystem initialize"); Game.Initialize();
    }

    /// <summary>The part of prepare that makes the job graphs and the modules.</summary>
    internal void CreateModules()
    {
        Manager = Game.GetModuleMgr() ?? new ModuleMgr();
        ushort jobs = Manager.MaxJobCount, links = Manager.MaxJobLinkCount;
        SystemJobs = new((ushort)(jobs + 0x23), (ushort)(links + 0x69)); BackgroundJobs = new(SystemJobs.MaxJobs, SystemJobs.MaxLinks); GSysCalcJobs = new(SystemJobs.MaxJobs, SystemJobs.MaxLinks);
        GSysDrawJobs = new((ushort)(jobs + 5), (ushort)(links + 10));
        _modules = new ModuleSlot[Manager.SlotCount]; Manager.CreateModules(this, Heap, _modules);
        foreach (var m in _modules) m.Name = m.Module.ClassName;
        Manager.RegisterSystemJobs(this, SystemJobs); Manager.RegisterBackgroundJobs(this, BackgroundJobs);
    }

    /// <summary>initializeModules (0x71007f5bc4).</summary>
    internal void InitializeModules()
    {
        var temporary = MakeHeap("ExtraArgHeap", 0xa9800); int count = CountForTest ?? _modules.Length;
        var arg = new PrepareArg { TemporaryHeap = temporary, System = this };
        int consume = Manager.ConsumeAllHeapOnPrepare; var settings = new ModuleSettings?[count]; var sizes = new long[count];
        for (int i = 0; i < count; i++) sizes[i] = HeapSizes == null ? -1 : HeapSizes.GetHeapSize(_modules[i].Module.ClassName) ?? (consume == 1 ? -1 : 0);
        int defer = Manager.DeferModuleIndex; bool bootup = Flags.HasFlag(ModuleSystemFlags.LoadBootupPack), threads = false;
        void Run(int i, Phase phase, bool make = false, bool destroy = false, int skip = 0xff) => PrepareModule(i, phase, arg, settings, sizes, consume, make, destroy, skip);
        void AfterPrepare(int i)
        {
            if (i != defer) PostPrepareModule(i);
            for (int k = 0; k < count; k++) { Trace?.Invoke($"systemPrepare {k} {i}"); _modules[k].Module.SystemPrepare(i, arg); }
        }

        // the first three one at a time: from then on there are resources
        for (int i = 0; i < 3 && i < count; i++) { HashName(i); Run(i, Phase.Prepare, make: true, skip: defer); AfterPrepare(i); }
        if (count > 2)
        {
            Missing("pauseGeneralFormatQueue", "queue for parameter files");
            if (bootup) { Trace?.Invoke("loadBootupPack"); if (Resources.Exists(ResourceSystem.BootupArchivePath)) { Resources.BeginModuleInit(); Trace?.Invoke("setDefaultArchive"); } }
        }
        for (int i = 3; i < count; i++) { HashName(i); Run(i, Phase.PreloadPrepare, make: true); }
        for (int i = 3; i < count; i++)
        {
            Run(i, Phase.Prepare, skip: defer); AfterPrepare(i);
            if (i == 3 && LoadingThreads(settings) > 1) { threads = true; SetThreads(); }
            else if (i == 4) Missing("resumeGeneralFormatQueue", "queue for parameter files");
        }
        for (int i = 0; i < count; i++) Run(i, Phase.PostPrepare, skip: defer);

        Trace?.Invoke("initializeModuleSystemWorkers");      // Workers
        var pause = MakeHeap("PauseMgrHeap", 0); Trace?.Invoke("initializePauseMgr");
        PauseMgr = new(Resources, Pause); AdjustHeap(pause);
        for (int i = 0; i < count; i++) Run(i, Phase.PostWorkerPrepare, skip: defer);
        if (defer != ActorModule.Slot) RegisterActorClasses();
        bool actors = !Flags.HasFlag(ModuleSystemFlags.SkipActorPrepare);
        if (actors) for (int i = 0; i < count; i++) Run(i, Phase.ActorPrepare, destroy: true, skip: defer);
        else Missing("waitGeneralFormatQueue", "queue for parameter files");

        if (defer < count)
        {
            var m = _modules[defer]; var heap = arg.Heap = MakeHeap(m.Module.ClassName, 0); arg.Settings = settings[defer]; HashName(defer);
            Call(m, Phase.Prepare, arg); PostPrepareModule(defer); Call(m, Phase.PostWorkerPrepare, arg); if (actors) Call(m, Phase.ActorPrepare, arg);
            if (heap.IsEmpty) DestroyHeap(heap);        // one that is not empty keeps its size
            Destroy(arg.Settings);
        }
        if (defer == ActorModule.Slot) RegisterActorClasses();
        if (bootup) { Trace?.Invoke("setDefaultArchive"); Resources.EndModuleInit(); }
        if (threads) SetThreads();
        DestroyHeap(temporary);
    }

    // prepareModule_ (0x71007f67ec)
    private void PrepareModule(int i, Phase phase, PrepareArg arg, ModuleSettings?[] settings, long[] sizes, int consume, bool make, bool destroy, int skip)
    {
        var m = _modules[i];
        if (make) { m.CalcArg = CalcArg; Trace?.Invoke($"settings {i}"); settings[i] = Manager.GetModuleCreateArg(this, i, arg.TemporaryHeap); }
        if (i == skip) return;
        // a size too small for an empty heap is no heap
        long size = sizes[i]; bool has = size != 0 && consume switch { 0 => size is < 0 or >= 0x109, 1 => true, _ => false };
        var heap = arg.Heap = has ? MakeHeap(m.Module.ClassName, consume == 0 && size > 0 ? size : 0) : null; arg.Settings = settings[i];
        Call(m, phase, arg);
        if (heap is { IsEmpty: true }) DestroyHeap(heap);
        else if (heap != null) { AdjustHeap(heap); if (size > 0) sizes[i] = consume == 1 && size == heap.Used ? 1 : size - heap.Used; }
        if (destroy) Destroy(arg.Settings);
    }

    private void Call(ModuleSlot m, Phase phase, PrepareArg arg)
    {
        Trace?.Invoke($"{char.ToLowerInvariant(phase.ToString()[0])}{phase.ToString()[1..]} {m.Index} {(arg.Heap != null ? "heap" : "noheap")} {(arg.Settings != null ? "arg" : "noarg")}");
        switch (phase)
        {
            case Phase.Prepare: m.Module.Prepare(arg); break;
            case Phase.PreloadPrepare: m.Module.PreloadPrepare(arg); break;
            case Phase.PostPrepare: m.Module.PostPrepare(arg); break;
            case Phase.PostWorkerPrepare: m.Module.PostWorkerPrepare(arg); break;
            case Phase.ActorPrepare: m.Module.ActorPrepare(arg); break;
        }
    }

    // The resource module makes as many loading threads as its settings say (+0xa0; 1 if it has none), the second one on core 0 (0x7102af6f1c).
    // If there is a second one, it moves to core 1 for the rest of the startup, and the threads for control and memory get its priority.
    private int LoadingThreads(ModuleSettings?[] settings) => LoadingThreadsForTest ?? (settings[2] is { } s && s.TryGet(0xa0, out uint n) ? (int)n : 1);
    private void SetThreads() { Missing("setLoadingThreadsAffinity", "loading threads"); Missing("setControlThreadPriority", "loading threads"); Missing("setMemoryThreadPriority", "loading threads"); }

    private void HashName(int i) => _modules[i].NameHash = _modules[i].Module.NameHash;
    private void PostPrepareModule(int i) { Trace?.Invoke($"GameSystem postPrepareModule {i}"); Game.PostPrepareModule(i); }
    private void RegisterActorClasses() { Trace?.Invoke("GameSystem registerActorClasses"); Game.RegisterActorClasses(); }
    private void Destroy(ModuleSettings? s) { if (s == null) return; Trace?.Invoke($"settings.destroy {s.Slot}"); s.IsDestroyed = true; }
    private EngineHeap MakeHeap(string name, long size) { Trace?.Invoke($"heap {name} {size}"); return new(name, size); }
    private void AdjustHeap(EngineHeap heap) { Trace?.Invoke($"heap.adjust {heap.Name}"); heap.Adjust(); }
    private void DestroyHeap(EngineHeap heap) { Trace?.Invoke($"heap.destroy {heap.Name}"); heap.Destroy(); }
    private void Missing(string call, string what) { Trace?.Invoke(call); StandIns.Report($"{what}: {call}"); }
}
