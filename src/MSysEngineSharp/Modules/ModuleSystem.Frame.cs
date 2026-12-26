using MSysEngineSharp.Frame;
using MSysEngineSharp.Jobs;

namespace MSysEngineSharp.Modules;

// what runs in every frame
public sealed partial class ModuleSystem
{
    /// <summary>For how long a picture stays, and so how much time a frame counts for.</summary>
    public PresentationInfo Presentation { get; } = new();
    public FrameTime Time { get; } = new();
    /// <summary>The game makes it in <see cref="GameSystem.PostInitializeModules"/>. Without one, time goes at normal speed.</summary>
    public TimeRateMgr? TimeRates { get; set; }
    /// <summary>There from the time when modules get postWorkerPrepare.</summary>
    public PauseMgr PauseMgr { get; private set; }
    public JobWorkers Workers { get; }
    public PhysicsTime Physics { get; } = new();
    public ControllerPause Controllers { get; } = new();
    public GSysPauseMode GSysPause { get; private set; }

    /// <summary>How many frames were calculated.</summary>
    public uint FrameCount { get; private set; }
    /// <summary>The event in ActorModule (+0x108). Off from the end of drawing to the calculation, if the system jobs were already handed out.</summary>
    public CoreEvent ActorEvent { get; } = new();
    /// <summary>All that run jobs, those of gsys and those of the processes.</summary>
    public CoreThreads Threads { get; } = new();

    /// <summary>
    /// A whole frame (engine::framework::Framework::procFrame_, 0x71008f2378): the present interval, then drawing, then the calculation.
    /// </summary>
    /// <param name="gpuTicks">How long the graphics chip took for the last picture, see <see cref="PresentationInfo.Update"/>.</param>
    public void RunFrame(long gpuTicks = 0)
    {
        Presentation.Update(gpuTicks); StandIns.Report("frame: SystemExtensionInfo::update");
        Draw(); Calc(); BetweenFrames?.Invoke();
    }

    /// <summary>
    /// Not in the exe: when the threads that are not part of the frame do their work, as those that create and delete processes.
    /// On the console they run whenever a core has time for them.
    /// </summary>
    public event Action? BetweenFrames;

    /// <summary>draw (0x710248c978).</summary>
    public void Draw()
    {
        Workers.Submit(GSysDrawJobs); Workers.Run();
        if (!Flags.HasFlag(ModuleSystemFlags.SystemJobsWithDraw)) return;
        SetActorEvent(false);
        if (Pause.IsPaused(_modules[ActorModule.Slot].NameHash)) { SetFlag(ModuleSystemFlags.SystemJobsSubmitted, false); return; }
        Workers.Submit(SystemJobs); SetFlag(ModuleSystemFlags.SystemJobsSubmitted, true);
    }

    /// <summary>moduleCalc_ (0x71007ed0e4).</summary>
    public void Calc()
    {
        SetActorEvent(true);
        bool early = Flags.HasFlag(ModuleSystemFlags.SystemJobsWithDraw), submitted = Flags.HasFlag(ModuleSystemFlags.SystemJobsSubmitted); SetFlag(ModuleSystemFlags.SystemJobsSubmitted, false);
        if (!early)
        {
            if (submitted) { Workers.Run(); SetActorEvent(true); }
            UpdateTime();
            Workers.Submit(BackgroundJobs); Workers.Run();
            Workers.Submit(SystemJobs); Workers.Run();
            PauseMgr.ProcessRequests();
        }
        else
        {
            if (!submitted) Workers.Submit(SystemJobs);
            Workers.Run();
            PauseMgr.ProcessRequests();
            UpdateTime();
            Workers.Submit(BackgroundJobs); Workers.Run();
        }
        GSysPause = Pause.IsPaused(PauseInfo.GSys) || Pause.IsPaused(PauseInfo.GSysAndController) ? GSysPauseMode.Paused : Pause.IsPaused(PauseInfo.GSysPauseMenu) ? GSysPauseMode.PauseMenu : GSysPauseMode.None;
        Workers.Submit(GSysCalcJobs); Workers.Run();
    }

    private void UpdateTime()
    {
        FrameCount++;
        Time.Update(Presentation.Interval, TimeRates);
        bool paused = Pause.IsPaused(PauseInfo.PhysicsUpdateWorld); Physics.UpdateDeltaFrame(Time.RawDeltaFrame, paused); Physics.UpdateRate(Time.GetRate(0), paused);
        Controllers.Update(Pause); Game.CalcController(Pause);
        CalcArg.DeltaTime = Time.DeltaTime; CalcArg.DeltaFrame = Time.DeltaFrame;
    }

    /// <summary>changePauseStateForAllControllers (0x71010654c8): requests count at once for the controllers of the game, and all controllers are told.</summary>
    public void UpdateControllerPause() { PauseMgr.ProcessRequests("Custom_Controller_"); Controllers.Update(Pause); }

    /// <summary>What a scene does at its start (0x71019b011c): 30 pictures a second all the time in a dungeon of the type 0, as they come everywhere else.</summary>
    public void SetFixedInterval(bool on) { SetFlag(ModuleSystemFlags.FixedInterval, on); Presentation.SetFixed(on); }

    internal void SetFlag(ModuleSystemFlags flag, bool on) => Flags = on ? Flags | flag : Flags & ~flag;
    private void SetActorEvent(bool on) { Trace?.Invoke($"actorEvent {(on ? 1 : 0)}"); if (on) ActorEvent.Signal(); else ActorEvent.Clear(); }
    internal void StandInJob(string trace, string name) { Trace?.Invoke(trace); StandIns.Report($"job \"{name}\""); }
}
