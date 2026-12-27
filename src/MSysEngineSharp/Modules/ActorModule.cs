using MSysEngineSharp.Actors;
using MSysEngineSharp.Jobs;
using MSysEngineSharp.Processes;
using MSysEngineSharp.Systems;

namespace MSysEngineSharp.Modules;

/// <summary>
/// Slot 9 (engine::actor::ActorModule): runs the processes, and so the actors, in every frame. Built only the way that TotK's settings ask for (+0x163, bit 0).
/// Stage 0 of the processes runs in the graphics calculation, together with their lists of requests. Stage 1 begins in calc, up to the process that starts physics;
/// everything after that is put together while it runs, and comes next.
/// </summary>
public class ActorModule(ModuleSystem system, ModuleInfo info) : StandInModule(system, info), IModule
{
    public const int Slot = 9;
    /// <summary>"Custom_ActorCalc".</summary>
    private const uint ActorCalcPause = 0x9f0b75e7;
    private bool _aiGroupJobs; private ProcessJobQueue _physicsQueue = null!; private ProcessJob _postPhysics = null!;

    /// <summary>
    /// From the settings (+0x288); on in TotK. The system jobs, in which actors calculate, are then handed out at the end of drawing already, and the background jobs come after them instead of before.
    /// On the console the other cores work on them while the main thread is still busy with the picture.
    /// </summary>
    public bool SystemJobsWithDraw { get; set; }

    /// <summary>shaft::baseproc::BaseProcMgr. There from prepare on.</summary>
    public BaseProcMgr Processes { get; private set; } = null!;
    /// <summary>engine::actor::ActorMgr.</summary>
    public ActorMgr Actors { get; internal set; } = null!;
    /// <summary>+0x158 to +0x161: the process after which physics is through, and which of its jobs that is. <see cref="PhysicsModule"/> sets it.</summary>
    public (BaseProc? Process, int Stage, int Priority) PhysicsProcess { get; set; } = (null, 0, 3);
    /// <summary>PlacementMgr+0x11c, bit 17: while it is set, processes that sleep do nothing at all.</summary>
    public bool SkipsSleepJobs { get => _skips || Actors.Around is { } p && (p.Flags & PlacementFlags.Together) != 0; set => _skips = value; } private bool _skips;
    /// <summary>+0x154 and +0x150: <see cref="BaseProcMgr.Frame"/> of this frame and of the one before. They stay while "Custom_ActorCalc" is paused.</summary>
    public uint CalcFrame { get; private set; }
    public uint PreviousCalcFrame { get; private set; }

    /// <summary>For the checker: leaves the processes out.</summary>
    internal bool WithoutProcesses { get; set; }

    /// <summary>prepare_ (0x710116e090), and the queues of postWorkerPrepare_ (0x7101265eac).</summary>
    public override void Prepare(PrepareArg arg)
    {
        var s = arg.Settings; ushort At(int o, ushort none) => s?.TryGetNumber(o, 2, out uint v) == true ? (ushort)v : none;
        SystemJobsWithDraw = s?.TryGetNumber(0x288, 1, out uint with) == true && (with & 1) != 0; StartProcesses(ProcessSettings.From(s), At(0x28a, 0x800), At(0x28e, 0x800));
        if (s?.TryGetNumber(0x94, 4, out uint tied) == true) Actors.ConstraintGroupRoom = (int)tied; if (s?.TryGetNumber(0x98, 4, out uint pairs) == true) Actors.PairRoom = (int)pairs;
        // initialize (0x710116e884) has the plain class at hand
        if (s?.TryGetNumber(0x90, 4, out uint classes) == true) Actors.ClassRoom = (int)classes; Actors.RegisterClass("ActorBase", (m, a) => new ActorBase(m, a));
        if (s?.TryGetNumber(0x88, 4, out uint heap) == true) Actors.InstanceHeapSize = heap; if (s?.TryGetNumber(0x8c, 1, out uint frame) == true) Actors.HasFrameHeaps = frame != 0; if (s?.TryGetNumber(0x8d, 1, out uint adjusts) == true) Actors.AdjustsHeaps = adjusts != 0;
        if (s?.TryGetNumber(0x138, 4, out uint own) == true) Actors.DynamicRoom = (int)own; InitializePlacement(s); System.BetweenFrames += () => Actors.Around?.RunThread(); System.BetweenFrames += () => Processes.Requests.Run(); base.Prepare(arg);
    }
    internal void StartProcesses(ProcessSettings settings, int jobs, int low)
    {
        PreviousCalcFrame = CalcFrame = 0; Processes = new(settings, System.Threads, System); _physicsQueue = new(Processes, jobs, low, Processes.Jobs); _postPhysics = new PostPhysicsJob(this); Actors = new(System, Processes, () => (CalcFrame, PreviousCalcFrame));
    }

    // PreActorMgr::initialize (0x710116eff0)
    private void InitializePlacement(ModuleSettings? s)
    {
        if (s == null || !s.TryGet<uint[]>(0x100, out var room) || !s.TryGet<uint[]>(0x120, out var kinds)) return; var groups = s.TryGet<uint[]>(0x110, out var g) ? g : [];
        Actors.PreActors.Initialize([.. room.Select((n, i) => ((int)n, (int)kinds.ElementAtOrDefault(i), (int)groups.ElementAtOrDefault(i)))]);
        if (s.TryGetNumber(0x280, 4, out uint list)) Actors.PreActors.Groups.ListRoom = (int)list; if (s.TryGetNumber(0x284, 4, out uint requests)) Actors.PreActors.Groups.RequestRoom = (int)requests;
    }

    /// <summary>calc (0x7100a85380). It waits in between, so it is one of steps.</summary>
    public bool CalcWaits => true;
    public IEnumerable<CoreEvent?> CalcSteps(ModuleCalcArg arg)
    {
        base.Calc(arg); System.SetFlag(ModuleSystemFlags.SystemJobsWithDraw, SystemJobsWithDraw); if (!SystemJobsWithDraw || WithoutProcesses) yield break;
        var m = Processes; var (process, stage, priority) = PhysicsProcess;
        m.Graph.Clear(); m.RegisterJobs(0b0010, false, process, stage, priority, part: GraphPart.UpToSplit, split: 0);
        _postPhysics.Id = m.Graph.RegisterJob(new(_postPhysics)); _physicsQueue.Register(m.Graph);
        foreach (var e in _physicsQueue.RunAll()) yield return e;
        yield return System.ActorEvent;             // drawing is over
        foreach (var e in m.Jobs.RunAll()) yield return e;
        Actors.ProcessFarDeleteGroups(); Actors.PreActors.Groups.MetaCalc(); Actors.PreActors.Groups.PostCalc(); Actors.Around?.Calc();
    }

    private sealed class PostPhysicsJob(ActorModule m) : ProcessJob("PostPhysicsJob", _ => m.PostPhysics()) { internal override bool IsOwn => false; }
    // 0x710129d16c: runs next to the jobs up to physics, and puts together those from there on
    private void PostPhysics()
    {
        var (process, stage, priority) = PhysicsProcess; bool sleep = !SkipsSleepJobs && stage != 0; if (!sleep || process != null && stage < 2 && priority == 0) process = null;
        Processes.Graph.Clear(); Processes.RegisterJobs(0b1110, sleep, process, stage, priority, part: GraphPart.FromSplit, split: 1); Processes.Jobs.Register(Processes.Graph);
    }

    private bool IsOff => WithoutProcesses || !SystemJobsWithDraw || System.Pause.IsPaused(System.Modules[Slot].NameHash);

    // EntryJobBgGraphics (0x71008ed1bc)
    private void EntryJobs()
    {
        if (IsOff) return;
        Processes.ProcessLists(); if (!System.Pause.IsPaused(ActorCalcPause)) (PreviousCalcFrame, CalcFrame) = (CalcFrame, Processes.Frame);
        bool sleep = !SkipsSleepJobs && PhysicsProcess.Stage == 0; Processes.Graph.Clear();
        if (sleep) Processes.RegisterJobs(0b0001, true, PhysicsProcess.Process, 0, PhysicsProcess.Priority); else Processes.RegisterJobs(0b0001, false);
    }

    // StartBaseProcJob (0x71024597d0)
    private void StartProcessJobs() { if (IsOff) return; Processes.Jobs.Register(Processes.Graph); Processes.Jobs.Begin(); }

    // The three jobs of the graphics calculation. The library notes them by their names for the comparison with the exe.
    private sealed class FrameJob(string name, Action<JobRun>? action, Func<int, IEnumerable<CoreEvent?>>? steps = null) : Job(name)
    {
        public override void Invoke(JobRun run) { run.System?.Trace?.Invoke($"job {run.Core} {Name}"); action?.Invoke(run); }
        public override IEnumerable<CoreEvent?>? Steps(JobRun run) { if (steps == null) return null; Invoke(run); return steps(run.Core); }
    }
    // RunBaseProcJob (0x710086bc04)
    private IEnumerable<CoreEvent?> RunProcessJobs(int core) => IsOff ? [] : Processes.Jobs.RunOne(core);

    /// <summary>The job that lets actors go on after the graphics calculation of stage 4.</summary>
    public ushort StartBaseProcId { get; private set; } = DependencyJobGraph.NoJob;
    public ushort EntryJobsBgGraphicsId { get; private set; } = DependencyJobGraph.NoJob;

    /// <summary>registerActorAIGroupMgrJobs: the manager of the game has these among the system jobs. Otherwise they go before the job of this module.</summary>
    public void RegisterAIGroupJobs(DependencyJobGraph graph, byte userId) { _aiGroupJobs = true; JobGroups.Register(graph, "ActorAIGroupMgr", userId, setUp: PreCalcAIGroups); }
    // ActorAIGroupMgr::SetupJob (0x71008ef20c), and the jobs that share its work
    private void PreCalcAIGroups() { if (WithoutProcesses || Actors == null) return; var g = Actors.PreActors.Groups; g.IsPaused = System.Pause.IsPaused(AIGroupPause); g.PreCalc(); }
    private const uint AIGroupPause = 0xa2c8c520;

    public override void RegisterGSysCalcJobs(DependencyJobGraph graph, GSysJobManager gsys, EngineHeap heap)
    {
        if (!_aiGroupJobs) JobGroups.Register(graph, "ActorAIGroupMgr", null, graph.GetId(Slot), PreCalcAIGroups);
        ushort start = StartBaseProcId = graph.RegisterJob(new(new FrameJob("StartBaseProc", _ => StartProcessJobs())));
        graph.AddDependency(gsys.GetBeginId(5), start);
        ushort entry = EntryJobsBgGraphicsId = graph.RegisterJob(new(new FrameJob("EntryJobsBgGraphics", _ => EntryJobs())));
        graph.AddDependencyByParentUserId(Slot, entry); graph.AddDependency(entry, start);
        for (byte core = 0; core < ModuleSystem.CoreCount; core++) graph.AddDependency(start, graph.RegisterJob(new(new FrameJob("RunBaseProc", null, RunProcessJobs), core: core)));
    }
}
