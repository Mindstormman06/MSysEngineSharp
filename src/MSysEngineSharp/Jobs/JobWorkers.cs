using MSysEngineSharp.Modules;

namespace MSysEngineSharp.Jobs;

/// <summary>What a job is told when it runs. System is null if the workers belong to none.</summary>
public readonly record struct JobRun(ModuleSystem? System, int Core);

/// <summary>
/// Runs the jobs of a graph on three cores (sead::DependencyJobWorkerMgr and sead::DependencyLightJobQueue): the thread that calls is core 0, and there is a worker each for cores 1 and 2.
/// The queue, what goes to which core and who is woken are as in the exe. The three take turns here (<see cref="CoreThreads"/>).
/// </summary>
public sealed class JobWorkers(ModuleSystem? system = null, CoreThreads? threads = null)
{
    // a job in the queue (0x38 bytes)
    private sealed class Entry(Job? job, ushort priority, ushort count, bool endsOthers, int? core)
    {
        public readonly Job? Job = job; public readonly ushort Priority = priority; public readonly bool EndsOthers = endsOthers; public readonly int? Core = core;
        public uint Starts = count;         // low half: starts that are left, high half: how often it runs right now
        public int WaitsFor; public readonly List<Entry> Dependents = [];
    }

    private sealed class Worker(int core)
    {
        public const int RingSize = 8;
        public static readonly object Waits = new();
        public readonly int Core = core; public readonly CoreEvent Wake = new(), End = new(); public readonly Queue<Entry> Ring = new();
        public object? Slot;                // null: at work, Waits, or an Entry that another core put there
    }

    private readonly CoreThreads _threads = threads ?? new(); private Worker[] _workers = []; private readonly List<Entry> _heap = []; private Entry _end = null!; private int _ready; private bool _done;

    /// <summary>For the checker: whether a job leaves its turn to the other cores while it runs.</summary>
    internal Func<bool>? LeavesTurn { get; set; }

    /// <summary>
    /// submitGraph (0x71007ee590). A graph without jobs leaves nothing to run. On the console the other cores start right away; here nothing runs before <see cref="Run"/>.
    /// </summary>
    public void Submit(DependencyJobGraph graph)
    {
        _heap.Clear(); _ready = 0; _done = false; _workers = []; if (graph.Jobs.Count == 0) return;
        // registerGraph (0x71007eea44): a job without content at the end waits for all the others
        _end = new(null, 0, 1, false, null); var all = graph.Jobs.Select(j => new Entry(j.Job, j.Priority, j.Count, j.Kind == 1, j.Core) { WaitsFor = j.Held & 1 }).ToArray();
        foreach (var e in all) { e.Dependents.Add(_end); _end.WaitsFor++; }
        foreach (var d in graph.Dependencies) { all[d.Parent].Dependents.Add(all[d.Dependent]); all[d.Dependent].WaitsFor++; }
        foreach (var e in all) if (e.WaitsFor == 0) Push(e);
        _workers = [.. Enumerable.Range(0, ModuleSystem.CoreCount).Select(i => new Worker(i))];
        for (int i = 1; i < _workers.Length; i++) _threads.Start(i, Thread(_workers[i]));
    }

    /// <summary>run (0x71007edaf8): works until all jobs are through. Throws where the game would hang.</summary>
    public void Run() { if (_workers.Length > 0) _threads.Run(Caller()); }

    private IEnumerable<CoreEvent?> Caller() { foreach (var e in Work(_workers[0])) yield return e; foreach (var w in _workers[1..]) yield return w.End; }
    private IEnumerable<CoreEvent?> Thread(Worker w) { foreach (var e in Work(w)) yield return e; w.End.Signal(); }

    // DependencyLightJobQueue::run (0x710086a4ac). Gives what it waits for, or null where it only leaves its turn.
    private IEnumerable<CoreEvent?> Work(Worker w)
    {
        while (true)
        {
            Entry job; int wake;
            while (true)
            {
                if (_done) yield break;
                if (w.Slot is Entry own) { job = own; w.Slot = w.Ring.Count > 0 ? w.Ring.Dequeue() : null; wake = _ready; break; }
                if (_ready > 0)
                {
                    var top = _heap[0]; uint starts = top.Starts; top.Starts = starts + 0xffff;
                    if ((starts & 0xffff) != 1) { job = top; wake = _ready; break; }        // it stays for the next one
                    RemoveAt(0);
                    if (top.Core is not { } core || core == w.Core) { job = top; wake = _ready; break; }
                    Give(top, core); continue;
                }
                w.Slot ??= Worker.Waits; yield return w.Wake;
            }
            foreach (var o in _workers) if (wake > 0 && o.Slot == Worker.Waits) { o.Slot = null; o.Wake.Signal(); wake--; }
            var run = new JobRun(system, w.Core);
            if (job.Job?.Steps(run) is { } steps) foreach (var e in steps) yield return e; else job.Job?.Invoke(run);
            if (job.Job != null && LeavesTurn?.Invoke() == true) yield return null;
            Finish(job);
        }
    }

    private void Give(Entry job, int core)
    {
        if (core >= _workers.Length) return;
        var w = _workers[core];
        if (w.Slot is Entry) { if (w.Ring.Count < Worker.RingSize) w.Ring.Enqueue(job); return; }       // one more is lost
        bool waits = w.Slot == Worker.Waits; w.Slot = job; if (waits) w.Wake.Signal();
    }

    private void Finish(Entry job)
    {
        // kind 1: once it is through on one core, it does not start on others
        if (job.EndsOthers && (job.Starts & 0xffff) != 0) { job.Starts &= 0xffff0000; if (_heap.IndexOf(job) is >= 0 and var at) RemoveAt(at); }
        uint before = job.Starts; job.Starts -= 0x10000; if (before != 0x10000) return;
        foreach (var d in job.Dependents) if (d.WaitsFor-- == 1) Push(d);
        if (job != _end) return;
        _done = true; foreach (var w in _workers) { if (w.Slot == Worker.Waits) w.Slot = null; w.Wake.Signal(); }
    }

    // sead::PriorityQueue: the highest priority is on top. Which of two with the same comes first follows from the places in the heap, so these steps matter.
    private void Push(Entry e) { _heap.Add(e); Up(_heap.Count - 1); _ready++; }

    private void RemoveAt(int i)
    {
        _ready--; var last = _heap[^1]; _heap.RemoveAt(_heap.Count - 1); if (i == _heap.Count) return;
        _heap[i] = last; if (Up(i) == i) Down(i);
    }

    private int Up(int i)
    {
        var e = _heap[i];
        for (int p; i > 0 && _heap[p = (i - 1) / 2].Priority < e.Priority; i = p) _heap[i] = _heap[p];
        _heap[i] = e; return i;
    }

    private void Down(int i)
    {
        var e = _heap[i];
        for (int c; (c = 2 * i + 1) < _heap.Count; i = c)
        {
            if (c + 1 < _heap.Count && _heap[c + 1].Priority > _heap[c].Priority) c++;
            if (e.Priority >= _heap[c].Priority) break;
            _heap[i] = _heap[c];
        }
        _heap[i] = e;
    }
}
