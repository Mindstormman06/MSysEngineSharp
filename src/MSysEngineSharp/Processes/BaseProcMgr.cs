using MSysEngineSharp.Jobs;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Systems;

namespace MSysEngineSharp.Processes;

/// <summary>How much room the manager has. The numbers here are those that the exe takes if there are no settings (0x71012660e8); TotK has its own, for slot 9.</summary>
public sealed record ProcessSettings
{
    /// <summary>Places for links, one for each process at a time.</summary>
    public int Links { get; init; } = 1000;
    /// <summary>Room for jobs, in 32s.</summary>
    public int Jobs { get; init; } = 100;
    public ushort Dependencies { get; init; } = 100;
    public ushort DependencyQueue { get; init; } = 100;
    public int Units { get; init; } = 100;
    /// <summary>Requests in each queue. The room is the next power of two, less 3 in those that are rings.</summary>
    public int Requests { get; init; } = 300;
    public int DeleteQueue { get; init; } = 100;
    /// <summary>+0x28: the workers do all of it. Otherwise the thread that waits for them works as well.</summary>
    public bool WorkersOnly { get; init; }

    /// <summary>From the settings object of the module.</summary>
    public static ProcessSettings From(ModuleSettings? s)
    {
        if (s == null) return new();
        uint At(int o, int bytes = 4) => s.TryGetNumber(o, bytes, out uint v) ? v : 0;
        return new() { Links = (int)At(0x18), Jobs = (int)At(0x1c), Dependencies = (ushort)At(0x20), DependencyQueue = (ushort)(At(0x20) >> 16), Units = (int)At(0x24), Requests = (int)At(0x28), DeleteQueue = (int)At(0x2c), WorkersOnly = (At(0x30, 1) & 1) != 0 };
    }
}

/// <summary>A runs before B in each stage and priority in which both have a job.</summary>
public sealed class ProcessDependency { public BaseProc? A { get; internal set; } public BaseProc? B { get; internal set; } }

// the values are the exe's
internal enum ProcessRequestList { None = 0, First = 2, Again = 4, Second = 6 }

/// <summary>Knows all processes and moves them from state to state (shaft::baseproc::BaseProcMgr).</summary>
public sealed partial class BaseProcMgr
{
    private sealed class QueuedDependency(BaseProc a, BaseProc b, bool remove) { public readonly BaseProc A = a, B = b; public readonly bool Remove = remove; public bool Off; public bool Same(BaseProc a, BaseProc b) => A == a && B == b; public bool Either(BaseProc a, BaseProc b) => Same(a, b) || Same(b, a); }

    private readonly ProcessLinkData[] _links; private readonly ProcessDependency[] _slots; private readonly List<ProcessDependency> _dependencies = []; private readonly List<QueuedDependency> _dependencyQueue = [];
    private readonly LinkedList<BaseProc> _active = new(), _deleting = new(), _again = new(); private readonly LinkedList<BaseProc>[] _requests = [new(), new()]; private int _current; private BaseProc? _handled;
    private readonly Dictionary<string, List<BaseProc>> _byName = []; private int _nextId;

    /// <summary>createInstance (0x710116e550), initialize (0x71011713f0) and initializeJobQueue (0x7101266154).</summary>
    public BaseProcMgr(ProcessSettings settings, CoreThreads? threads = null, ModuleSystem? system = null)
    {
        Settings = settings; System = system; Threads = threads ?? new(); _links = [.. Enumerable.Range(0, settings.Links).Select(_ => new ProcessLinkData())]; _slots = [.. Enumerable.Range(0, settings.Dependencies).Select(_ => new ProcessDependency())];
        Units = [.. Enumerable.Range(0, settings.Units).Select(_ => new ProcessUnit())]; Requests = new(this, settings.Requests, settings.DeleteQueue); InitializeJobs();
    }

    public ProcessSettings Settings { get; }
    public ModuleSystem? System { get; }
    public CoreThreads Threads { get; }
    public ProcessRequestQueue Requests { get; }
    public IReadOnlyList<ProcessUnit> Units { get; }
    /// <summary>+0x41c.</summary>
    public int Count { get; private set; }
    /// <summary>+0x418: goes up with each <see cref="ProcessLists"/>.</summary>
    public uint Frame { get; private set; }
    /// <summary>+0x42c: how many processes are taken down at most in one go. Below 0: no limit.</summary>
    public int RemovalLimit { get; set; } = -1;
    /// <summary>+0x43c, bit 0: a process did not get its heap.</summary>
    public bool OutOfHeap { get; internal set; }
    /// <summary>+0x43c, bit 1: there was no place for links.</summary>
    public bool OutOfLinks { get; private set; }
    /// <summary>gOutOfBaseProcUnits.</summary>
    public bool OutOfUnits { get; internal set; }
    /// <summary>isSafeThread (0x710074adbc): what runs now is on a thread of the manager, so nothing is deleted meanwhile.</summary>
    public bool IsSafeThread { get; set; }

    /// <summary>Processes that calculate. The last one to begin is the first here.</summary>
    public IEnumerable<BaseProc> Active => _active;
    /// <summary>Processes that are being deleted, but not yet by the thread for that. The last one is the first here, and is taken down first.</summary>
    public IEnumerable<BaseProc> Deleting => _deleting;
    /// <summary>All of them in the order of the hashes (Murmur3) of their names, those with one name the oldest first. The exe goes through its tree of these hashes (+0x20).</summary>
    public IEnumerable<BaseProc> All => _byName.OrderBy(p => MSysROMSharp.Hashing.Murmur3.Hash(p.Key)).SelectMany(p => p.Value);
    /// <summary>In the order in which they were added.</summary>
    public IReadOnlyList<ProcessDependency> Dependencies => _dependencies;
    /// <summary>All with this name, the oldest first.</summary>
    public IReadOnlyList<BaseProc> Find(string name) => _byName.TryGetValue(name, out var l) ? l : [];

    internal int CurrentRequestList => _current;
    internal IEnumerable<BaseProc> RequestsIn(int list) => list == 2 ? _again : _requests[list];
    internal int DependencyPlace(ProcessDependency d) => Array.IndexOf(_slots, d);

    // ---- making them ----

    // the second half of the constructor of BaseProc
    internal void Add(BaseProc p, ReservedPlace? place)
    {
        if (place != null) { p.Id = place.Data.Id != -1 ? place.Data.Id : _nextId++; place.Data.Process = p; place.Data.Id = p.Id; p.LinkData = place.Data; }
        else
        {
            p.Id = _nextId++; var free = _links.FirstOrDefault(d => d.Id == -1); if (free == null) { OutOfLinks = true; return; }
            free.Process = p; free.Id = p.Id; free.AvoidDelete = 0; p.LinkData = free;
        }
        if (!_byName.TryGetValue(p.Name, out var l)) _byName[p.Name] = l = []; l.Add(p); Count++;
    }

    private void Remove(BaseProc p) { if (_byName.TryGetValue(p.Name, out var l) && l.Remove(p)) { if (l.Count == 0) _byName.Remove(p.Name); Count--; } }

    /// <summary>createBaseProcFromRequest (0x7100cf0820): right now, on this thread. The request is not disposed.</summary>
    public BaseProc? Create(ProcessCreateRequest request) => Maker != null ? Maker(request) : Initialize(CreateProc(request), request);

    /// <summary>For the checker: gets the requests instead.</summary>
    internal Func<ProcessCreateRequest, BaseProc?>? Maker;

    // createProc (0x71007fd2c4)
    private BaseProc? CreateProc(ProcessCreateRequest r)
    {
        if (r.Factory(r.Arg) is not { } p) { r.Unit?.SetFailure(ProcessResult.PostInitializeFailed); r.NotCreated?.Invoke(); return null; }
        if (p.LinkData == null) { r.Created?.Invoke(p, false); p.Dispose(); r.Discard?.Invoke(p); r.Unit?.SetFailure(ProcessResult.NoLinkData); return null; }
        var unit = r.Unit; if (unit == null && r.Arg.Linked?.Unit is { } u && u.TakeOver()) unit = u;
        p.Unit = unit; r.Created?.Invoke(p, true); return p;
    }

    // initializeProc (0x71007fd3d8) and BaseProc::initialize (0x71007fd750)
    private static BaseProc? Initialize(BaseProc? p, ProcessCreateRequest r)
    {
        if (p == null) return null;
        p.ReferenceCount++; bool ok = false;
        if (p.State == ProcessState.New)
        {
            p.State = ProcessState.Initializing; var result = Make(p, r.Arg); p.FinishInitialization(result, r.Arg);
            if (result == ProcessResult.Success && !p.Has(ProcessFlags.Delete) && p.State == ProcessState.Initializing)
            {
                p.State = ProcessState.Initialized; bool first = !p.Has(ProcessFlags.Created); p.Flags |= ProcessFlags.Created; if (first) p.Manager.AddToRequestList(p); ok = true;
            }
        }
        if (!ok && !p.Has(ProcessFlags.Delete)) p.RequestDelete(ProcessReasons.DeleteInitializeFailed);
        if (p.ReferenceCount > 0) p.ReferenceCount--;
        return ok ? p : null;
    }

    private static ProcessResult Make(BaseProc p, ProcessArg arg)
    {
        if (!p.Prepare(arg)) return ProcessResult.NotPrepared;
        p.GetReservedInstanceHeapSize(); long size = p.GetReservedInstanceHeapSize() + arg.HeapSize;
        p.Heap = arg.MakeHeap != null ? arg.MakeHeap(p, size) : new(p.Name, size); if (p.Heap == null) return ProcessResult.NoHeap;
        if (arg.LoadResources != null && !arg.LoadResources(p) && arg.NeedsResources) return ProcessResult.NoResources;
        var result = p.Initialize(p.Heap) ? p.PostInitialize(arg) : ProcessResult.InitializeFailed;
        if (arg.AdjustsHeap) p.Heap.Adjust();
        return result;
    }

    // BaseProcCreateRequest is taken from a queue: BaseProc::create::invoke (0x71007fd0a0)
    internal void Take(ProcessCreateRequest r)
    {
        if (r.IsWaiting) { r.IsTaken = true; Create(r); } else r.NotCreated?.Invoke();
        r.Dispose();
    }

    // BaseProc::delete::invoke (0x7100f41d48) and BaseProc::delete (0x7100f41db0), on the thread for that
    internal void Delete(BaseProc p)
    {
        if (p.State > ProcessState.Initializing)
        {
            p.Destroy0(); p.Destroy1(); if (p.ListNode.List == _deleting) _deleting.Remove(p.ListNode); Remove(p); p.OnDeleted();
            if (p.State == ProcessState.WaitsForDeleteThread) p.State = ProcessState.Deleted;
        }
        p.Dispose(); p.Heap?.Destroy();
    }

    // ---- once a frame ----

    /// <summary>processLists (0x71008ed56c): takes down what was deleted, and then does what was asked of the processes.</summary>
    public void ProcessLists() { bool safe = IsSafeThread; IsSafeThread = true; Frame++; ProcessRemovals(); ProcessRequests(); IsSafeThread = safe; }

    // processRemovals (0x71008ed6fc)
    private void ProcessRemovals()
    {
        int n = 0;
        for (var at = _deleting.First; at != null;)
        {
            var p = at.Value; at = at.Next;
            if (p.State == ProcessState.Delete && (p.LinkData == null || (p.LinkData.AvoidDelete & 0xff00) == 0) && (RemovalLimit < 0 || n < RemovalLimit))
            {
                if (p.PreFinalize())
                {
                    p.State = ProcessState.Finalizing;
                    if (p.LinkData is { } d) { if (!d.IsReserved) { d.Id = -1; d.ReservedLinks = 0; d.AvoidDelete = 0; } d.Process = null; p.LinkData = null; }
                    p.OnFinalize(); p.State = ProcessState.Finalized;
                }
                n++;
            }
            if (p.State == ProcessState.Finalized) { p.State = ProcessState.WaitsForDeleteThread; if (!Requests.Delete(p)) p.State = ProcessState.Finalized; }
        }
    }

    internal void AddToRequestList(BaseProc p)
    {
        if (p == _handled) return;
        var list = _current == 0 ? ProcessRequestList.First : ProcessRequestList.Second; if (p.RequestList == list) return;
        p.RequestNode.List?.Remove(p.RequestNode); _requests[_current].AddLast(p.RequestNode); p.RequestList = list;
    }

    // processRequests (0x71008edad0). What a process asks for meanwhile is still done, up to four rounds long.
    private void ProcessRequests()
    {
        if (_requests[_current].Count == 0) { FlushDependencies(); return; }
        FlushDependencies();
        for (int round = 0; round < 4 && _requests[_current].Count > 0; round++)
        {
            var list = _requests[_current]; _current ^= 1;
            while (list.First is { } first)
            {
                var p = first.Value; list.RemoveFirst(); p.RequestList = ProcessRequestList.None;
                _handled = p; ProcessRequests(p); _handled = null; FlushDependencies();
                if ((p.Flags & ProcessFlags.Requests) != 0) { p.RequestNode.List?.Remove(p.RequestNode); _again.AddLast(p.RequestNode); p.RequestList = ProcessRequestList.Again; }
            }
        }
        while (_again.First is { } a) { _again.RemoveFirst(); _requests[_current].AddLast(a); a.Value.RequestList = _current == 0 ? ProcessRequestList.First : ProcessRequestList.Second; }
    }

    // BaseProc::processRequests (0x71008edf78)
    private void ProcessRequests(BaseProc p)
    {
        ProcessFlags keep = 0; bool deleting = false;
        if (p.Has(ProcessFlags.ReleaseUnit) && p.Unit != null) { p.Unit.Release(); p.Unit = null; }
        if (p.Has(ProcessFlags.Delete))
        {
            if (p.State != ProcessState.New && (p.LinkData!.AvoidDelete & 0xff) == 0 && p.ReferenceCount == 0)
            {
                p.ReferenceCount = -1; SetDelete(p); foreach (ushort id in p.DependencyRing.ToArray()) RemoveDependency(_slots[id].A, _slots[id].B);
                p.Flags &= (ProcessFlags)0x1ffff; return;
            }
            keep = p.Flags & ProcessFlags.Cancelled | ProcessFlags.Delete; deleting = true;
        }
        void Cancel()           // CancelProc (0x71008eed4c)
        {
            if (p.RequestDelete(ProcessReasons.DeleteCancelled)) { keep = keep & ~ProcessFlags.Cancelled | ProcessFlags.Delete | p.Flags & ProcessFlags.Cancelled; deleting = true; } else if (!p.Has(ProcessFlags.Delete)) return;
            if (p.Unit != null) { p.Unit.Release(); p.Unit = null; }
        }
        bool Start(bool fromPause)      // setStateCalc (0x71008ef144)
        {
            if (p.Has(ProcessFlags.Delete)) return false;
            if (fromPause) p.OnCancelPause(); else p.OnReset();
            if (p.Has(ProcessFlags.Delete)) return false;
            p.State = ProcessState.Calc; RegisterCalcJobs(p); RemoveSleepJob(p); if (!fromPause && p.ListNode.List != _active) _active.AddFirst(p.ListNode); return true;
        }
        void GoToSleep()
        {
            if (p.State != ProcessState.Sleep) { p.Flags &= ~ProcessFlags.PauseReasons; RemoveCalcJobs(p); AddSleepJob(p); if (p.ListNode.List == _active) _active.Remove(p.ListNode); p.State = ProcessState.Sleep; p.OnSleep(); }
        }
        const ProcessFlags Reset = (ProcessFlags)(1u << ProcessReasons.SleepReset);
        if (p.State is < ProcessState.Initialized or > ProcessState.Sleep) return;
        if (p.State == ProcessState.Initialized)
        {
            if (!p.IsReady()) { if (p.Unit is not { Status: UnitStatus.Deleting or UnitStatus.Abandoned }) return; Cancel(); }
            else
            {
                p.State = ProcessState.Ready;
                if (p.Unit is { } unit)
                {
                    if (unit.Status is UnitStatus.Free or UnitStatus.Taken or UnitStatus.Done or UnitStatus.Deleting or UnitStatus.Abandoned or UnitStatus.LookedAfter) Cancel();
                    else { unit.Process = p; unit.Status = UnitStatus.Success; }
                }
                if (p.StartsByItself)
                {
                    if (!p.Has(ProcessFlags.Sleep | ProcessFlags.SleepReasons)) { p.OnRequestCancelSleep(ProcessReasons.CancelSleepStart, null); p.Flags |= ProcessFlags.CancelSleep; }
                    p.StartsByItself = false;
                }
            }
        }
        if (!(deleting && p.State != ProcessState.Calc))
        {
            if (p.Has(ProcessFlags.Sleep))
            {
                p.Flags &= ~ProcessFlags.PauseReasons; GoToSleep(); var old = p.Flags; p.Flags &= ~Reset;
                if ((old & ProcessFlags.SleepReasons) == Reset)
                {
                    p.OnRequestCancelSleep(ProcessReasons.SleepReset, null); p.Flags &= ~ProcessFlags.Sleep; Start(false); if (p.Has(ProcessFlags.Sleep)) keep |= ProcessFlags.Sleep;
                }
                else if ((old & Reset) == 0) { if (p.Has(ProcessFlags.CancelSleep)) keep |= ProcessFlags.CancelSleep; }
                else p.OnRequestCancelSleep(ProcessReasons.SleepReset, null);
            }
            else if (p.Has(ProcessFlags.Pause))
            {
                if (p.State == ProcessState.Calc) { RemoveCalcJobs(p); AddSleepJob(p); p.State = ProcessState.Pause; p.OnPause(); }
                else if (!p.Has(ProcessFlags.SleepReasons))
                {
                    if (!TryStart(ProcessFlags.Pause)) { if ((keep & ProcessFlags.Pause) == 0) p.Flags &= ~ProcessFlags.PauseReasons; }
                    else if (p.Has(ProcessFlags.Pause)) keep |= ProcessFlags.Pause;
                }
                else p.Flags &= ~ProcessFlags.PauseReasons;
            }
            else if (p.State == ProcessState.Pause)
            {
                if (p.Has(ProcessFlags.CancelPause)) { Start(true); if (p.Has(ProcessFlags.Sleep)) keep |= ProcessFlags.Sleep; }
            }
            else if (p.State == ProcessState.Calc)
            {
                if (p.Has(ProcessFlags.ChangePriority)) for (int s = 0; s < BaseProc.StageCount; s++) for (int i = 0; i < BaseProc.PriorityCount; i++) if (p.Jobs[s, i] is { } l && l.Priority != l.NextPriority) UpdateJob(p, s, i);
            }
            else if (!p.Has(ProcessFlags.CancelPause | ProcessFlags.CancelSleep)) { if (p.Has(ProcessFlags.Created)) AddSleepJob(p); }
            else TryStart(ProcessFlags.CancelSleep);
        }
        // TryPauseNonCalcBaseProc (0x71024493a8), and the same for a process that wakes up
        bool TryStart(ProcessFlags wanted)
        {
            if (p.IsIgnitable()) { Start(false); if (p.Has(ProcessFlags.Sleep)) keep |= ProcessFlags.Sleep; return true; }
            if (!p.Has(ProcessFlags.Sleep)) { if (p.Has(wanted)) keep |= wanted; if (p.Has(ProcessFlags.Created)) AddSleepJob(p); }
            else { p.Flags &= ~Reset; GoToSleep(); if (p.Has(ProcessFlags.CancelSleep)) keep |= ProcessFlags.CancelSleep; }
            return false;
        }
        // what stays for the next round
        if (p.Has(ProcessFlags.Delete)) keep |= ProcessFlags.Delete;
        if (p.Has(ProcessFlags.UserState)) keep |= p.UpdateUserState(p.Flags & ProcessFlags.UserState);
        switch (p.State)
        {
            case ProcessState.Calc: if (p.Has(ProcessFlags.SleepReasons)) keep |= ProcessFlags.Sleep; if (p.Has(ProcessFlags.PauseReasons) && (keep & ProcessFlags.Pause) == 0) p.Flags &= ~ProcessFlags.PauseReasons; break;
            case ProcessState.Sleep: if (!p.Has(ProcessFlags.SleepReasons)) keep |= ProcessFlags.CancelSleep; p.Flags &= ~ProcessFlags.PauseReasons; break;
            case ProcessState.Pause: var f = p.Flags; if ((f & ProcessFlags.SleepReasons) != 0 && (keep & ProcessFlags.Sleep) == 0) p.Flags &= ~ProcessFlags.SleepReasons; if ((f & ProcessFlags.PauseReasons) == 0) keep |= ProcessFlags.CancelPause; break;
        }
        p.Flags = p.Flags & ~ProcessFlags.Requests | keep & ProcessFlags.Requests;
    }

    // setStateDelete (0x71008eec7c)
    private void SetDelete(BaseProc p)
    {
        p.OnDelete(); RemoveCalcJobs(p); RemoveSleepJob(p); p.ListNode.List?.Remove(p.ListNode); _deleting.AddFirst(p.ListNode); p.State = ProcessState.Delete;
        if (p.Unit is not { } unit) return;
        if (!p.Has(ProcessFlags.Cancelled)) { if (unit.Status is not (UnitStatus.Deleting or UnitStatus.Abandoned)) unit.OnDelete(false); unit.Release(); }
        p.Unit = null;
    }

    /// <summary>isBaseProcRequestEmpty (0x7101258ec4): nothing is asked of a process that is there. What waits to be made is not looked at.</summary>
    public bool HasNoRequests => _requests[0].Count == 0 && _requests[1].Count == 0 && _again.Count == 0;
    /// <summary>isDeleteQueueBusy (0x7101959878): processes go, or a thread was asked to delete some.</summary>
    public bool IsDeleting => Requests.Deleting != 0 || _deleting.Count != 0;
    /// <summary>isCreatingBaseProc (0x71013e61a0): a thread was asked to make some.</summary>
    public bool IsCreating => Requests.Creating != 0;
    /// <summary>isProcessedAllDeleteRequests (0x7101994ed0).</summary>
    public bool AllDeleteRequestsDone => !_requests[0].Concat(_requests[1]).Concat(_again).Any(p => p.Has(ProcessFlags.Delete));

    /// <summary>getCurrentProc (0x71013ff90c): the one whose job this core runs now.</summary>
    public BaseProc? CurrentProcess { get; private set; }
    /// <summary>The low byte of +0x424 is 2.</summary>
    internal bool JobsRun { get; set; }
    internal void RunFor(BaseProc p, Action job) { CurrentProcess = p; try { job(); } finally { CurrentProcess = null; } }
    /// <summary>In pushPauseMask and others: while the jobs run, a process may only touch another one that has no job in the same group, or that runs before or after it.</summary>
    public bool MayTouch(BaseProc p)
    {
        if (!JobsRun || CurrentStage == NoStage || CurrentPriority == NoStage || CurrentProcess == p) return true;
        return CurrentProcess is { } now && (p.Jobs[CurrentStage, CurrentPriority] == null || IsBefore(p, now) || IsBefore(now, p));
    }

    /// <summary>getProc of BaseProcLinkBase (0x7100677f0c): a process that is linked can be looked at if it is begun and not going away, and does not run at the same moment (<see cref="MayTouch"/>).</summary>
    public bool CanReach(BaseProc p) => p.State is >= ProcessState.Initialized and < ProcessState.Delete && MayTouch(p);

    // ---- what runs before what ----

    /// <summary>checkDependencyExists (0x7100d8b2c4).</summary>
    public bool HasDependency(BaseProc a, BaseProc b) => a.DependencyRing.Any(i => _slots[i].A == a && _slots[i].B == b);
    /// <summary>checkIsParentRecursive (0x71007d3c58): a runs before b, directly or over others. The same as <see cref="IsDependent"/>, looked for from b.</summary>
    public bool IsBefore(BaseProc a, BaseProc b) => b.DependencyRing.Any(i => _slots[i].B == b && _slots[i].A is { } x && (x == a || IsBefore(a, x)));

    /// <summary>checkIsDependentRecursive (0x7100750b88): b runs after a, directly or over others.</summary>
    public bool IsDependent(BaseProc a, BaseProc b) => a.DependencyRing.Any(i => _slots[i].A == a && _slots[i].B is { } x && (x == b || IsDependent(x, b)));

    /// <summary>existsDependencyRequest (0x710062d880): a dependency between the two, in either order, waits to be taken away. One that waits to be added does not count.</summary>
    public bool HasDependencyRequest(BaseProc a, BaseProc b) => a != b && _dependencyQueue.Any(q => q is { Remove: true, Off: false } && q.Either(a, b));

    /// <summary>tryAddDependency (0x7100a2c958): a shall run before b, from the next <see cref="ProcessLists"/> on.</summary>
    public bool TryAddDependency(BaseProc a, BaseProc b)
    {
        if (!a.IsAlive || !b.IsAlive || a == b || _dependencyQueue.Count >= Settings.DependencyQueue) return false;
        bool on = false, off = false;
        foreach (var q in _dependencyQueue) { if (!q.Remove && q.Same(a, b)) { q.Off = false; on = true; } if (q is { Remove: true, Off: false } && q.Either(a, b)) { q.Off = true; off = true; } }
        if (HasDependency(a, b) || on) return on || off;
        _dependencyQueue.Add(new(a, b, false)); return true;
    }

    /// <summary>tryRemoveDependency (0x7100f517a4), in whichever direction it is.</summary>
    public bool TryRemoveDependency(BaseProc a, BaseProc b)
    {
        if (!a.IsAlive || !b.IsAlive) return true;
        bool on = false, off = false;
        foreach (var q in _dependencyQueue) { if (q.Remove && q.Either(a, b)) { q.Off = false; on = true; } if (q is { Remove: false, Off: false } && q.Either(a, b)) { q.Off = true; off = true; } }
        if (!HasDependency(a, b) && (!HasDependency(b, a) || on)) return on || off;
        if (!on && _dependencyQueue.Count < Settings.DependencyQueue) _dependencyQueue.Add(new(a, b, true));
        return true;
    }

    private void FlushDependencies()
    {
        foreach (var q in _dependencyQueue) if (!q.Off && q.A.IsAlive && q.B.IsAlive) { if (q.Remove) RemoveDependency(q.A, q.B); else AddDependency(q.A, q.B); }
        _dependencyQueue.Clear();
    }

    // addDependency (0x7100d8b0ec). What would go round in a circle is left out.
    private void AddDependency(BaseProc a, BaseProc b)
    {
        if (HasDependency(a, b) || IsBefore(b, a)) return;
        int i = Array.FindIndex(_slots, s => s.A == null && s.B == null); if (i < 0 || a.DependencyRing.Count >= BaseProc.MaxDependencies || b.DependencyRing.Count >= BaseProc.MaxDependencies) return;
        a.DependencyRing.Add((ushort)i); b.DependencyRing.Add((ushort)i); _slots[i].A = a; _slots[i].B = b; _dependencies.Add(_slots[i]);
    }

    // removeDependency (0x71008eee60)
    private void RemoveDependency(BaseProc? a, BaseProc? b)
    {
        if (a == null || b == null) return;
        int at = a.DependencyRing.FindIndex(i => _slots[i].A == b || _slots[i].B == b); if (at < 0) return;
        ushort id = a.DependencyRing[at]; Drop(b.DependencyRing, id); Drop(a.DependencyRing, id); var s = _slots[id]; s.A = s.B = null; _dependencies.Remove(s);
        static void Drop(List<ushort> ring, ushort id) { int i = ring.IndexOf(id); if (i < 0) return; ring[i] = ring[^1]; ring.RemoveAt(ring.Count - 1); }
    }
}
