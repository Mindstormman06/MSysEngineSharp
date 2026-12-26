namespace MSysEngineSharp.Jobs;

/// <summary>Something that a worker runs (sead::Job).</summary>
/// <param name="name">For people only.</param>
/// <param name="action">What it does. A job without one, and without an Invoke of its own, stands for one of the exe that is not built.</param>
public class Job(string name, Action<JobRun>? action = null)
{
    /// <summary>"" for the stages of gsys, which have none.</summary>
    public string Name { get; } = name;
    /// <summary>invoke (+0x10).</summary>
    public virtual void Invoke(JobRun run) { if (action != null) action(run); else run.System?.StandInJob($"job {run.Core} {Name}", Name); }
    /// <summary>For a job that waits in between, or null for one that does not: what it does, step by step, in place of <see cref="Invoke"/>.</summary>
    public virtual IEnumerable<CoreEvent?>? Steps(JobRun run) => null;
    public override string ToString() => Name;
}

/// <summary>What registerJob is given (sead::DependencyJobGraph's register arg, 0x20 bytes).</summary>
public struct JobArg(Job job, ushort priority = 0, byte? userId = null, byte core = JobArg.AnyCore)
{
    public const byte AnyCore = 0xff;

    /// <summary>The number by which others can name the job before it is registered. For the job of a module it is the module's slot.</summary>
    public byte? UserId = userId;
    public Job Job = job;
    /// <summary>1: once it is through on one core, it does not start again on others.</summary>
    public byte Kind;
    /// <summary>Of the jobs that can run, the one with the highest goes first.</summary>
    public ushort Priority = priority;
    /// <summary>How often it runs, on several cores at once if there are free ones.</summary>
    public ushort Count = 1;
    public int Tag = -1;
    /// <summary>1: it waits for one thing more than its dependencies. Nothing in the exe sets it for the graphs of a frame.</summary>
    public byte Held;
    public byte Core = core;
}

/// <summary>A job in a graph. Ids go up from 0 in the order of registration.</summary>
public sealed record GraphJob(ushort Id, Job Job, ushort Priority, ushort Count, byte Kind, byte CoreBits, int Tag)
{
    /// <summary>The core that must run it, or null for any.</summary>
    public int? Core => (CoreBits & 0x1f) == 0x1f ? null : CoreBits & 0x1f;
    public int Held => CoreBits >> 5;
}

/// <summary>Parent runs before Dependent.</summary>
public readonly record struct JobDependency(ushort Parent, ushort Dependent);

/// <summary>A dependency by user id. It counts once both jobs are registered; until then Resolved is false.</summary>
public sealed class UserDependency(byte parent, byte dependent)
{
    public byte Parent { get; } = parent;
    public byte Dependent { get; } = dependent;
    public bool Resolved { get; internal set; }
}

/// <summary>
/// Jobs and what has to run before what (sead::DependencyJobGraph, constructor 0x71007f55d4).
/// The room is fixed, as in the exe: what does not fit is left out without an error.
/// </summary>
public sealed class DependencyJobGraph
{
    public const ushort NoJob = 0xffff;

    private readonly List<GraphJob> _jobs = []; private readonly List<JobDependency> _dependencies = []; private readonly List<UserDependency> _userDependencies = [];
    private readonly ushort[] _byUserId = new ushort[256]; private ushort _nextId;

    /// <param name="maxJobs">Room for jobs.</param>
    /// <param name="maxLinks">Room for dependencies, and as much again for those by user id.</param>
    public DependencyJobGraph(ushort maxJobs, ushort maxLinks) { MaxJobs = maxJobs; MaxLinks = maxLinks; Array.Fill(_byUserId, NoJob); }

    public ushort MaxJobs { get; }
    public ushort MaxLinks { get; }
    public IReadOnlyList<GraphJob> Jobs => _jobs;
    public IReadOnlyList<JobDependency> Dependencies => _dependencies;
    public IReadOnlyList<UserDependency> UserDependencies => _userDependencies;

    /// <summary>registerJob (0x7100f86ec0). Gives the id, or <see cref="NoJob"/> if there is no room.</summary>
    public ushort RegisterJob(in JobArg arg)
    {
        ushort id = NoJob;
        if (_jobs.Count < MaxJobs) { id = _nextId++; _jobs.Add(new(id, arg.Job, arg.Priority, arg.Count, arg.Kind, (byte)((arg.Core == JobArg.AnyCore ? 0x1f : arg.Core & 0xdf) | arg.Held << 5), arg.Tag)); }
        if (arg.UserId is not { } user) return id;
        _byUserId[user] = id;
        foreach (var d in _userDependencies)
        {
            if (d.Resolved || (d.Parent != user && d.Dependent != user) || _byUserId[d.Parent == user ? d.Dependent : d.Parent] == NoJob) continue;
            AddDependency(_byUserId[d.Parent], _byUserId[d.Dependent]); d.Resolved = true;
        }
        return id;
    }

    /// <summary>addDependency (0x710106aeb4).</summary>
    public void AddDependency(ushort parent, ushort dependent) { if (_dependencies.Count < MaxLinks) _dependencies.Add(new(parent, dependent)); }

    /// <summary>addUserDependency (0x7100f86dec).</summary>
    public void AddUserDependency(byte parent, byte dependent)
    {
        if (_userDependencies.Count >= MaxLinks) return;
        var d = new UserDependency(parent, dependent); _userDependencies.Add(d);
        if (_byUserId[parent] == NoJob || _byUserId[dependent] == NoJob) return;
        AddDependency(_byUserId[parent], _byUserId[dependent]); d.Resolved = true;
    }

    /// <summary>addDependencyByParentUserID (0x710106af08). The parent has to be registered already.</summary>
    public void AddDependencyByParentUserId(byte parent, ushort dependent) => AddDependency(_byUserId[parent], dependent);

    /// <summary>addDependencyByDependentUserId (0x710113fbac). The dependent has to be registered already.</summary>
    public void AddDependencyByDependentUserId(ushort parent, byte dependent) => AddDependency(parent, _byUserId[dependent]);

    /// <summary>convertUserIDToID (0x71024594fc).</summary>
    public ushort GetId(byte userId) => _byUserId[userId];

    /// <summary>clear (0x710232d588).</summary>
    public void Clear() { _jobs.Clear(); _dependencies.Clear(); _userDependencies.Clear(); _nextId = 0; Array.Fill(_byUserId, NoJob); }
}
