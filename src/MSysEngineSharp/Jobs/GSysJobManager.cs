namespace MSysEngineSharp.Jobs;

/// <summary>A step of a gsys stage. Flags are the ones that the exe keeps in the job: which parts of the graphics work it does.</summary>
public sealed class GSysStageJob(int stage, uint flags) : Job("")
{
    public int Stage { get; } = stage;
    public uint Flags { get; } = flags;
    // gsys::SystemJob::invoke (0x710096e2a8)
    public override void Invoke(JobRun run) => run.System?.StandInJob($"job {run.Core} gsys {Flags:x}", $"gsys stage {Stage}");
}

/// <summary>
/// The graphics work of a frame as jobs (gsys::JobManager): seven stages for calculation and one for drawing.
/// A stage is a begin job, one job for each core, and an end job.
/// </summary>
public sealed class GSysJobManager
{
    public const int CalcStages = 7, DrawStage = 7;

    // what JobManager::initialize (0x7101044054) puts in the jobs, for 3 cores
    private static readonly uint[][] Work = [[3, 4, 0], [8, 8, 8], [0x30, 0x20, 0x20], [0xc0, 0x40, 0x40], [0x100, 0x100, 0x100], [0x400, 0x400, 0x400], [0x8800, 0x8800, 0x8800], [0x7000, 0x3000, 0x3000]];
    private const uint Begin = 0x10000, End = 0x20000, EndOfStage4 = 0x20200;

    private readonly ushort[] _begin = new ushort[8], _end = new ushort[8];

    public ushort GetBeginId(int stage) => _begin[stage];
    public ushort GetEndId(int stage) => _end[stage];

    /// <summary>registerJobsToExternalGraph (0x71007f5928).</summary>
    public void RegisterJobs(DependencyJobGraph graph, bool draw, ushort priority)
    {
        int first = draw ? DrawStage : 0, last = draw ? DrawStage : CalcStages - 1;
        for (int s = first; s <= last; s++)
        {
            _begin[s] = graph.RegisterJob(new(new GSysStageJob(s, Begin), priority));
            _end[s] = graph.RegisterJob(new(new GSysStageJob(s, s == 4 ? EndOfStage4 : End), priority));
        }
        for (int s = first; s <= last; s++)
        {
            if (s > first) graph.AddDependency(_end[s - 1], _begin[s]);
            foreach (uint work in Work[s])
            {
                ushort id = graph.RegisterJob(new(new GSysStageJob(s, work), priority));
                graph.AddDependency(_begin[s], id); graph.AddDependency(id, _end[s]);
            }
        }
    }
}
