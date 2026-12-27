using System.Globalization;
using MSysEngineSharp.Modules;

namespace MSysEngineSharp.Jobs;

/// <summary>A job of a table: the module in Slot runs in it.</summary>
public readonly record struct JobRow(string Graph, string Kind, byte A, byte B, ushort Priority, byte Core, string Name);

/// <summary>
/// The calls with which a ModuleMgr of the exe registers jobs, in the order of the exe (tools/ModuleTables gets them out of it).
/// </summary>
public sealed class JobTable
{
    private readonly List<JobRow> _rows = [];
    private readonly Dictionary<byte, (ushort, byte)> _changes = [];

    public ushort MaxJobs { get; private set; }
    public ushort MaxLinks { get; private set; }
    public ushort CalcPriority { get; private set; }
    public byte DeferredModule { get; private set; }
    public int ConsumeAllHeap { get; private set; }
    public IReadOnlyList<JobRow> Rows => _rows;
    /// <summary>What the manager of the game changes in jobs of the engine: slot → priority and core.</summary>
    public IReadOnlyDictionary<byte, (ushort Priority, byte Core)> Changes => _changes;

    /// <summary>Reads a table out of an assembly, for a game with modules of its own.</summary>
    public static JobTable Load(System.Reflection.Assembly assembly, string name)
    {
        var t = new JobTable(); static byte Core(string s) => s == "any" ? JobArg.AnyCore : byte.Parse(s, CultureInfo.InvariantCulture); static ushort N(string s) => ushort.Parse(s, CultureInfo.InvariantCulture);
        foreach (var c in ModuleTable.Lines(assembly, name))
            switch (c[0])
            {
                case "limits": t.MaxJobs = N(c[1]); t.MaxLinks = N(c[2]); break;
                case "calcPriority": t.CalcPriority = N(c[1]); break;
                case "defer": t.DeferredModule = (byte)N(c[1]); break;
                case "consume": t.ConsumeAllHeap = N(c[1]); break;
                case "change": t._changes[(byte)N(c[1])] = (N(c[2]), Core(c[3])); break;
                default:
                    t._rows.Add(c[1] switch
                    {
                        "job" => new(c[0], c[1], (byte)N(c[2]), 0, N(c[3]), Core(c[4]), ""),
                        "user" => new(c[0], c[1], (byte)N(c[2]), (byte)N(c[3]), 0, 0, ""),
                        "group" => new(c[0], c[1], (byte)N(c[2]), 0, 0, 0, c[3]),
                        "stage" => new(c[0], c[1], (byte)N(c[2]), (byte)N(c[4]), 0, 0, c[3]),
                        _ => throw new InvalidDataException(string.Join('\t', c)),
                    }); break;
            }
        return t;
    }
}

/// <summary>Jobs that do one thing on all cores: a job that sets it up, then one job for each core.</summary>
public static class JobGroups
{
    private sealed class SetUpJob(string name, Action? work) : Job(name) { public override void Invoke(JobRun run) { base.Invoke(run); work?.Invoke(); } }

    /// <summary>ActorAIGroupMgr (0x7100f8725c) and FootprintMgr (0x7100f87504).</summary>
    /// <param name="graph">Where to.</param>
    /// <param name="name">"ActorAIGroupMgr" or "FootprintMgr".</param>
    /// <param name="userId">The user id of the job that sets it up.</param>
    /// <param name="before">A job that waits for all of them.</param>
    /// <param name="setUp">What all of them do together. Null: nothing here.</param>
    public static void Register(DependencyJobGraph graph, string name, byte? userId, ushort before = DependencyJobGraph.NoJob, Action? setUp = null)
    {
        var (begin, work) = name switch { "ActorAIGroupMgr" => ("SetupJob", "Job"), "FootprintMgr" => ("SetupAddQuadJob", "AddQuadJob"), _ => throw new ArgumentException(name) };
        ushort first = graph.RegisterJob(new(new SetUpJob($"{name}::{begin}", setUp), 0, userId));
        for (int i = 0; i < ModuleSystem.CoreCount; i++)
        {
            ushort id = graph.RegisterJob(new(new($"{name}::{work}")));
            graph.AddDependency(first, id); if (before != DependencyJobGraph.NoJob) graph.AddDependency(id, before);
        }
    }
}
