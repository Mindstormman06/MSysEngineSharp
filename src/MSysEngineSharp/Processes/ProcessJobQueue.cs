using MSysEngineSharp.Jobs;
using MSysEngineSharp.Modules;

namespace MSysEngineSharp.Processes;

/// <summary>
/// Runs the graph of the processes on three cores (shaft::baseproc::BaseProcJobMgr, BaseProcDepJobQueue and the "BaseProcExecutor" workers). It works differently from the queue of gsys:
/// what can run waits in the order in which it became possible, there is a second queue for what can wait, and a core can keep a job for itself.
/// The exe has a third queue, for jobs that run more than once. No job of a process does.
/// </summary>
public sealed class ProcessJobQueue
{
    private sealed class Entry(Job? job, ushort field, int? core) { public readonly Job? Job = job; public readonly ushort Field = field; public readonly int? Core = core; public readonly List<Entry> Dependents = []; public int WaitsFor; }

    private sealed class Worker(int core)
    {
        public static readonly object Waits = new();
        public readonly int Core = core; public readonly CoreEvent Wake = new(), End = new(); public readonly Queue<Entry> Ring = new();
        public object? Slot;            // null: at work, Waits, or an Entry
        public bool Started;
    }

    private readonly BaseProcMgr _manager; private readonly Queue<Entry> _ready = new(), _low = new(); private readonly int _readyRoom, _lowRoom; private readonly bool _callerWorks;
    private readonly Worker[] _workers; private Entry[] _all = []; private Entry _end = new(null, 0, null); private bool _done;

    /// <param name="manager">Whose jobs they are.</param>
    /// <param name="jobs">Room for those that can run.</param>
    /// <param name="low">Room for those that can wait.</param>
    /// <param name="other">Another queue, whose workers do the work of this one as well: one queue at a time.</param>
    internal ProcessJobQueue(BaseProcMgr manager, int jobs, int low, ProcessJobQueue? other = null)
    {
        _manager = manager; _callerWorks = !manager.Settings.WorkersOnly; _workers = other?._workers ?? [.. Enumerable.Range(0, ModuleSystem.CoreCount).Select(i => new Worker(i))]; _readyRoom = Round(jobs); _lowRoom = low == 0 ? 0 : Round(low);
        static int Round(int n) => (int)global::System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(1, n)) - 3;
    }

    public bool IsDone => _done;

    /// <summary>registerGraph (0x7100a8629c): what is to run next. The graph can be used for something else afterwards.</summary>
    public void Register(DependencyJobGraph graph)
    {
        _ready.Clear(); _low.Clear(); _done = false; _end = new(null, 0, null); _all = [.. graph.Jobs.Select(j => new Entry(j.Job, j.Priority, j.Core))];
        foreach (var e in _all) { e.Dependents.Add(_end); _end.WaitsFor++; }
        foreach (var d in graph.Dependencies) { _all[d.Parent].Dependents.Add(_all[d.Dependent]); _all[d.Dependent].WaitsFor++; }
    }

    /// <summary>begin (0x710078b464): what waits for nothing can run, and the workers get ready.</summary>
    public void Begin()
    {
        _manager.JobsRun = _all.Length > 0; foreach (var e in _all) if (e.WaitsFor == 0) Push(e);
        foreach (var w in _workers) { w.Slot = null; w.Started = false; w.Wake.Clear(); w.End.Clear(); }       // setupWorkers (0x710078b628)
    }

    private void Push(Entry e) { if (e.Field == 0 && _lowRoom != 0) { if (_low.Count < _lowRoom) _low.Enqueue(e); } else if (_ready.Count < _readyRoom) _ready.Enqueue(e); }

    // the threads of the workers (0x71008a5e30)
    private void Start(Worker w) { w.Started = true; _manager.Threads.Start(CoreThreads.Processes + w.Core, Thread(w)); }
    private IEnumerable<CoreEvent?> Thread(Worker w) { foreach (var e in Work(w)) yield return e; w.End.Signal(); }

    /// <summary>submitGraphSync (0x7100a861f4) after <see cref="Register"/>: all workers start, and the caller waits for them.</summary>
    public IEnumerable<CoreEvent?> RunAll()
    {
        if (_all.Length == 0) yield break;
        if (_callerWorks) throw new NotSupportedException("The game's settings leave all of it to the workers. The other way is not built.");
        Begin(); foreach (var w in _workers) Start(w);
        foreach (var w in _workers) yield return w.End;
    }

    /// <summary>runSingleWorker (0x710086bd40) after <see cref="Begin"/>: the worker of this core starts, and the caller waits for it.</summary>
    public IEnumerable<CoreEvent?> RunOne(int core)
    {
        var w = _workers[core]; if (_all.Length == 0 || w.Started) yield break;
        Start(w); yield return w.End;
    }

    // BaseProcDepJobQueue::run (0x71008a5e78)
    private IEnumerable<CoreEvent?> Work(Worker w)
    {
        while (true)
        {
            Entry job; int wake;
            while (true)
            {
                if (_done) yield break;
                if (w.Slot is Entry own) { job = own; w.Slot = w.Ring.Count > 0 ? w.Ring.Dequeue() : null; wake = _ready.Count + _low.Count; break; }
                bool low = _ready.Count == 0; var queue = low ? _low : _ready;
                if (queue.Count > 0)
                {
                    wake = queue.Count; job = queue.Dequeue(); if (job.Core is { } core && core != w.Core) { Give(job, core); continue; }
                    if (!low) wake += _low.Count; break;
                }
                w.Slot = Worker.Waits; yield return w.Wake;
            }
            foreach (var o in _workers) if (wake > 0 && o.Slot == Worker.Waits) { o.Slot = null; o.Wake.Signal(); wake--; }
            var run = new JobRun(_manager.System, w.Core);
            if (Safe(() => job.Job!.Steps(run)) is { } steps) { using var s = steps.GetEnumerator(); while (Safe(s.MoveNext)) yield return s.Current; }
            else { Safe(() => { job.Job!.Invoke(run); return true; }); if (job.Job is ProcessJob { IsOwn: true } && _manager.LeavesTurn?.Invoke() == true) yield return null; }
            Finish(job, w);
        }
    }

    // what runs on a worker of the processes is on a safe thread
    private T Safe<T>(Func<T> f) { bool before = _manager.IsSafeThread; _manager.IsSafeThread = true; try { return f(); } finally { _manager.IsSafeThread = before; } }

    // 0x71008a6cb4, 0x710232ebc8
    private void Give(Entry job, int core)
    {
        if (core >= _workers.Length) return;
        var w = _workers[core]; if (w.Slot is Entry) { w.Ring.Enqueue(job); return; }
        bool waits = w.Slot == Worker.Waits; w.Slot = job; if (waits) w.Wake.Signal();
    }

    private void Finish(Entry job, Worker w)
    {
        foreach (var d in job.Dependents)
        {
            if (--d.WaitsFor != 0) continue;
            if (d == _end) { _done = true; _manager.JobsRun = false; foreach (var o in _workers) if (o.Slot == Worker.Waits) { o.Slot = null; o.Wake.Signal(); } }
            else if (d.Field == 0xfffe) { if (w.Slot is Entry) w.Ring.Enqueue(d); else w.Slot = d; }
            else Push(d);
        }
    }
}
