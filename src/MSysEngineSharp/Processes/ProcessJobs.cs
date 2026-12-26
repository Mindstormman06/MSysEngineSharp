using MSysEngineSharp.Jobs;

namespace MSysEngineSharp.Processes;

/// <summary>A job of a process (shaft::baseproc::BaseProcJob, constructor 0x7101170008).</summary>
public class ProcessJob(string name, Action<JobRun>? action = null) : Job(name, action)
{
    /// <summary>+0x10: its number in the graph of this frame.</summary>
    public ushort Id { get; internal set; } = DependencyJobGraph.NoJob;
    /// <summary>+0x12: 1 for each frame, 2 for each other, 0 for never.</summary>
    public byte Interval { get; set; } = 1;
    /// <summary>+0x13: in which of the frames.</summary>
    public byte Offset { get; set; }
    public byte Core { get; set; } = JobArg.AnyCore;
    /// <summary>Another job runs it, together with others.</summary>
    public bool IsShared { get; internal set; }

    // not one of the manager
    internal virtual bool IsOwn => true;
    internal bool RunsIn(uint frame) => Interval == 1 || Interval > 1 && (frame - Offset) % Interval == 0;
}

/// <summary>+0x22 of the link.</summary>
[Flags]
public enum ProcessJobFlags : byte
{
    /// <summary>It goes behind the others of its priority, not before them.</summary>
    AtEnd = 1,
    /// <summary>It runs only when nothing else can.</summary>
    Low = 2,
    /// <summary>The core that made it possible goes on with it.</summary>
    SameCore = 4,
    /// <summary>It is never run together with others.</summary>
    Own = 8,
}

/// <summary>Puts the job of a process in a stage and a priority (shaft::baseproc::BaseProcJobLink, constructor 0x7100f7ce4c).</summary>
public sealed class ProcessJobLink
{
    internal readonly LinkedListNode<ProcessJobLink> Node;
    public ProcessJobLink(BaseProc process, ProcessJob job, int priority, ProcessJobFlags flags = ProcessJobFlags.AtEnd) { Process = process; Job = job; Priority = NextPriority = (byte)priority; Flags = flags; Node = new(this); }

    public BaseProc Process { get; }
    public ProcessJob Job { get; }
    public byte Priority { get; internal set; }
    /// <summary>What <see cref="ProcessFlags.ChangePriority"/> will make of the priority.</summary>
    public byte NextPriority { get; set; }
    public ProcessJobFlags Flags { get; set; }
}

/// <summary>The job that a process has while it does not calculate.</summary>
public sealed class SleepJobLink
{
    internal readonly LinkedListNode<SleepJobLink> Node;
    public SleepJobLink(ProcessJob job) { Job = job; Node = new(this); }
    public ProcessJob Job { get; }
}

/// <summary>Which part of the first stage goes in the graph (the mode of registerJobsToGraph).</summary>
public enum GraphPart { All, UpToSplit, FromSplit }

public sealed partial class BaseProcMgr
{
    // 0x7102ad43ec: says which stage and priority it is now
    private sealed class GroupJob(BaseProcMgr m, int stage, int priority) : ProcessJob($"group {stage}.{priority}")
    {
        internal override bool IsOwn => false;
        public override void Invoke(JobRun run) { m.CurrentStage = stage; m.CurrentPriority = priority; }
    }

    // 0x7102ad41a0: runs small jobs, some at a time
    private sealed class SharedJob(BaseProcMgr m, int stage, int priority) : ProcessJob($"shared {stage}.{priority}")
    {
        public int Batch = 1; public readonly LinkedList<ProcessJob> Jobs = new();
        public override IEnumerable<CoreEvent?> Steps(JobRun run)
        {
            for (int i = 0; i < Batch && Jobs.First is { } j; i++)
            {
                Jobs.RemoveFirst(); if (j.Value.Steps(run) is { } steps) foreach (var e in steps) yield return e; else j.Value.Invoke(run);
                if (m.LeavesTurn?.Invoke() == true) yield return null;
            }
        }
    }

    private readonly LinkedList<ProcessJobLink>[,] _calc = new LinkedList<ProcessJobLink>[BaseProc.StageCount, BaseProc.PriorityCount]; private readonly LinkedList<SleepJobLink> _asleep = new();
    private readonly ProcessJob[,] _groups = new ProcessJob[BaseProc.StageCount, BaseProc.PriorityCount]; private readonly SharedJob[,] _shared = new SharedJob[BaseProc.StageCount, BaseProc.PriorityCount]; private GroupJob _endJob = null!;

    private void InitializeJobs()
    {
        for (int s = 0; s < BaseProc.StageCount; s++) for (int p = 0; p < BaseProc.PriorityCount; p++) { _calc[s, p] = new(); _groups[s, p] = new GroupJob(this, s, p); _shared[s, p] = new(this, s, p); }
        _endJob = new(this, NoStage, NoStage); ushort jobs = (ushort)Math.Min(Settings.Jobs * 32, 0xffff); Graph = new(jobs, jobs); Jobs = new(this, jobs, Settings.Links);
    }

    /// <summary>+0x424, before the first group and after the last.</summary>
    public const int NoStage = 0xfe;
    public int CurrentStage { get; private set; } = NoStage;
    public int CurrentPriority { get; private set; } = NoStage;
    /// <summary>The jobs of the processes for this frame.</summary>
    public DependencyJobGraph Graph { get; private set; } = null!;
    /// <summary>For the checker: whether a job of a process leaves its turn to the other cores while it runs.</summary>
    internal Func<bool>? LeavesTurn { get; set; }
    /// <summary>What runs them.</summary>
    public ProcessJobQueue Jobs { get; private set; } = null!;

    public IEnumerable<BaseProc> CalcList(int stage, int priority) => _calc[stage, priority].Select(l => l.Process);
    internal IEnumerable<SleepJobLink> SleepJobs => _asleep;
    /// <summary>How many of the small jobs of a stage and priority one job runs. 1: each has its own.</summary>
    public void SetBatch(int stage, int priority, int count) => _shared[stage, priority].Batch = count;

    // registerCalcJobs (0x71024495c4)
    private void RegisterCalcJobs(BaseProc p) { for (int s = 0; s < BaseProc.StageCount; s++) for (int i = 0; i < BaseProc.PriorityCount; i++) if (p.IsStageAndPriorityUsed(s, i)) PushJob(p, s, i); }
    private void PushJob(BaseProc p, int stage, int place)
    {
        if (p.State == ProcessState.Sleep || p.Jobs[stage, place] is not { } l || l.Node.List != null) return;
        var list = _calc[stage, l.Priority < BaseProc.PriorityCount ? l.Priority : 0]; if (l.Flags.HasFlag(ProcessJobFlags.AtEnd)) list.AddLast(l.Node); else list.AddFirst(l.Node);
    }
    // removeCalcJobs (0x710244926c)
    private static void RemoveCalcJobs(BaseProc p) { foreach (var l in p.Jobs) if (l != null) RemoveJob(l); }
    private static void RemoveJob(ProcessJobLink l) { l.Node.List?.Remove(l.Node); l.Job.Id = DependencyJobGraph.NoJob; l.Job.IsShared = false; }
    // updateJob (0x7102449788)
    private void UpdateJob(BaseProc p, int stage, int place) { var l = p.Jobs[stage, place]!; RemoveJob(l); l.Priority = l.NextPriority; if (p.IsStageAndPriorityUsed(stage, place)) PushJob(p, stage, place); }
    // addSleepJob (0x71008eeddc), removeSleepJob (0x7102449740)
    private void AddSleepJob(BaseProc p) { if (p.SleepJob is not { } l) return; l.Node.List?.Remove(l.Node); _asleep.AddLast(l.Node); }
    private static void RemoveSleepJob(BaseProc p) => p.SleepJob?.Node.List?.Remove(p.SleepJob.Node);

    /// <summary>
    /// registerJobsToGraph (0x7100a87a28). In each stage the priorities come one after the other, with a job of the manager at the beginning of each. Gives the id of the job at the very end.
    /// </summary>
    /// <param name="stages">A bit for each stage.</param>
    /// <param name="process">See <paramref name="sleepJobs"/>.</param>
    /// <param name="stage">Of the job of <paramref name="process"/>.</param>
    /// <param name="priority">Of the same.</param>
    /// <param name="part">Of the first stage.</param>
    /// <param name="sleepJobs">Also those of the processes that do not calculate, after the job of <paramref name="process"/> in this stage and priority if there is one.</param>
    /// <param name="after">A job that is in the graph already, and goes before all of this.</param>
    /// <param name="split">For a part of the first stage: the priority at which it is split. Its group is in both parts, its jobs too.</param>
    public ushort RegisterJobs(int stages, bool sleepJobs, BaseProc? process = null, int stage = 0, int priority = 3, ushort after = DependencyJobGraph.NoJob, GraphPart part = GraphPart.All, int split = 3)
    {
        const ushort None = DependencyJobGraph.NoJob; const int Priorities = BaseProc.PriorityCount;
        var used = Enumerable.Range(0, BaseProc.StageCount).Where(s => (stages >> s & 1) != 0).ToArray(); var id = new ushort[BaseProc.StageCount, Priorities]; ushort before = None;
        bool In(int s, int p) => part == GraphPart.All || s != used[0] && part == GraphPart.FromSplit || s == used[0] && (part == GraphPart.UpToSplit ? p <= split : p >= split);
        ushort Register(ProcessJob j, ushort field, byte? user = null) => j.Id = Graph.RegisterJob(new(j, field, user, j.Core));
        foreach (int s in used) for (int p = 0; p < Priorities; p++)
        {
            if (!In(s, p)) continue;
            int user = s * Priorities + p; while (user < 0xff && Graph.GetId((byte)user) != None) user += BaseProc.StageCount * Priorities;
            id[s, p] = Register(_groups[s, p], 1, (byte)user); if (before != None) Graph.AddDependency(before, id[s, p]); else if (after != None) Graph.AddDependency(after, id[s, p]); before = id[s, p];
        }
        if (part != GraphPart.UpToSplit) { Register(_endJob, 1); if (before != None) Graph.AddDependency(before, _endJob.Id); }
        ushort end = _endJob.Id;       // without the end it is still the one from before
        for (int at = 0; at < used.Length; at++)
        {
            int s = used[at];
            for (int p = 0; p < Priorities; p++)
            {
                if (!In(s, p)) continue;
                ushort group = id[s, p]; bool last = part == GraphPart.UpToSplit && p == split; ushort next = last ? None : p < Priorities - 1 ? id[s, p + 1] : at < used.Length - 1 ? id[used[at + 1], 0] : end;
                void Between(ushort j) { Graph.AddDependency(group, j); if (!last) Graph.AddDependency(j, next); }
                var shared = _shared[s, p]; shared.Jobs.Clear();
                foreach (var l in _calc[s, p])
                {
                    var j = l.Job; j.Id = None; j.IsShared = false; if (!j.RunsIn(Frame)) continue;
                    if (shared.Batch < 2 || (l.Flags & (ProcessJobFlags.Low | ProcessJobFlags.Own)) != 0 || l.Process.DependencyRing.Count != 0) Between(Register(j, l.Flags.HasFlag(ProcessJobFlags.Low) ? (ushort)0 : l.Flags.HasFlag(ProcessJobFlags.SameCore) ? (ushort)0xfffe : (ushort)1));
                    else { j.IsShared = true; shared.Jobs.AddLast(j); }
                }
                if (shared.Jobs.Count > 0) for (int n = Math.Max(Modules.ModuleSystem.CoreCount, (shared.Jobs.Count + shared.Batch - 1) / shared.Batch); n > 0; n--) Between(Register(shared, 1));
            }
            foreach (var d in _dependencies) for (int p = 0; p < Priorities; p++)
                if (In(s, p) && d.A!.Jobs[s, p]?.Job is { } a && d.B!.Jobs[s, p]?.Job is { } b && (a.Id != None || a.IsShared) && (b.Id != None || b.IsShared)) Graph.AddDependency(a.Id, b.Id);
        }
        if (sleepJobs)
        {
            ushort parent = process?.Jobs[stage, priority]?.Job.Id ?? None;
            foreach (var l in _asleep) { if (!l.Job.RunsIn(Frame)) { l.Job.Id = None; continue; } Register(l.Job, 0); if (parent != None) Graph.AddDependency(parent, l.Job.Id); }
        }
        return end;
    }

    /// <summary>rebuildGraphFull (0x710245954c).</summary>
    public void RebuildGraph(bool sleepJobs) { Graph.Clear(); RegisterJobs(0xf, sleepJobs); }
}
