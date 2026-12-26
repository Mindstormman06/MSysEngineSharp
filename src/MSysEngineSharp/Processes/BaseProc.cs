using System.Numerics;
using MSysEngineSharp.Systems;

namespace MSysEngineSharp.Processes;

/// <summary>+0x24. The names are by what the exe does in each.</summary>
public enum ProcessState { New, Initializing, Initialized, Ready, Calc, Pause, Sleep, Delete, Finalizing, Finalized, WaitsForDeleteThread, Deleted }

/// <summary>+0x28: what is asked of the process, and why it sleeps or pauses.</summary>
[Flags]
public enum ProcessFlags : uint
{
    /// <summary>A bit for each reason to sleep. It wakes up when the last one is taken back.</summary>
    SleepReasons = 0x7ff,
    /// <summary>A bit for each reason to pause.</summary>
    PauseReasons = 0x1f800,
    Delete = 1 << 17, Created = 1 << 18, Sleep = 1 << 19, CancelSleep = 1 << 20, Pause = 1 << 21, CancelPause = 1 << 22,
    /// <summary>Whoever asked for the process does not want it any more (delete reason 2).</summary>
    Cancelled = 1 << 23,
    ChangePriority = 1 << 24, ReleaseUnit = 1 << 25,
    /// <summary>For the class of the process (<see cref="BaseProc.UpdateUserState"/>).</summary>
    UserState = 0xfc000000,
    Requests = 0xfffe0000,
}

/// <summary>Reasons that this layer uses itself. Others belong to the classes above it.</summary>
public static class ProcessReasons
{
    public const int DeleteInitializeFailed = 1, DeleteCancelled = 2;
    /// <summary>It goes to sleep and starts again right away.</summary>
    public const int SleepReset = 4;
    /// <summary>What <see cref="BaseProc.OnRequestCancelSleep"/> is given for the first start.</summary>
    public const int CancelSleepStart = 11;
}

/// <summary>
/// Something that lives and calculates by itself (shaft::baseproc::BaseProc); actors are such processes. It is made by a <see cref="ProcessCreateRequest"/>.
/// The methods that can be overridden are those of the exe's method table, with what they do there by themselves.
/// </summary>
public class BaseProc
{
    public const int StageCount = 4, PriorityCount = 8, MaxDependencies = 33;

    internal readonly LinkedListNode<BaseProc> ListNode, RequestNode; internal readonly List<ushort> DependencyRing = [];

    /// <summary>Constructor (0x7100be76e0): takes a number and a place for links in the manager.</summary>
    protected internal BaseProc(BaseProcMgr manager, ProcessArg arg)
    {
        Manager = manager; Name = arg.Name; ListNode = new(this); RequestNode = new(this); manager.Add(this, arg.Linked);
    }

    public BaseProcMgr Manager { get; }
    public string Name { get; }
    public int Id { get; internal set; }
    public ProcessState State { get; internal set; }
    public ProcessFlags Flags { get; internal set; }
    /// <summary>+0x2c, bit 0: it starts to calculate by itself once it is ready.</summary>
    public bool StartsByItself { get; internal set; }
    /// <summary>+0x2c, bits 1 and 2: the list of requests that it is in.</summary>
    internal ProcessRequestList RequestList;
    /// <summary>By stage and priority. What is null has no job there.</summary>
    public ProcessJobLink?[,] Jobs { get; } = new ProcessJobLink?[StageCount, PriorityCount];
    /// <summary>Runs while the process does not calculate.</summary>
    public SleepJobLink? SleepJob { get; protected internal set; }
    public ProcessLinkData? LinkData { get; internal set; }
    /// <summary>How many hold it back from being deleted (<see cref="BaseProcReference"/>), or -1 if it is being deleted.</summary>
    public int ReferenceCount { get; internal set; }
    public ProcessUnit? Unit { get; internal set; }
    public EngineHeap? Heap { get; internal set; }
    /// <summary>Places in <see cref="BaseProcMgr.Dependencies"/>.</summary>
    public IReadOnlyList<ushort> Dependencies => DependencyRing;

    /// <summary>State 7 and later.</summary>
    public bool IsDeleting => State is >= ProcessState.Delete and <= ProcessState.Deleted;
    internal bool Has(ProcessFlags f) => (Flags & f) != 0;
    /// <summary>It exists and nobody asked to delete it.</summary>
    internal bool IsAlive => !IsDeleting && !Has(ProcessFlags.Delete);

    // ---- what a class of process does ----
    public virtual bool IsStageAndPriorityUsed(int stage, int priority) => Jobs[(uint)stage < StageCount ? stage : 0, (uint)priority < PriorityCount ? priority : 0] != null;
    /// <summary>First of the methods that make it ready, on the thread that creates (0x48). False: it is not wanted.</summary>
    protected internal virtual bool Prepare(ProcessArg arg) => true;
    /// <summary>Bytes on top of those that the request asks for (0x68). The exe asks twice.</summary>
    protected internal virtual long GetReservedInstanceHeapSize() => 0;
    /// <summary>0x60.</summary>
    protected internal virtual bool Initialize(EngineHeap heap) => true;
    /// <summary>0x50.</summary>
    protected internal virtual ProcessResult PostInitialize(ProcessArg arg) => ProcessResult.Success;
    /// <summary>finishInitialization (0x58, 0x7100d651b0).</summary>
    protected internal virtual void FinishInitialization(ProcessResult result, ProcessArg arg)
    {
        if (IsDeleting) return;
        if (result == ProcessResult.Success)
        {
            if (Unit == null && !arg.StartsAsleep) StartsByItself = true;
            if (arg.Parent != null) Manager.TryAddDependency(arg.Parent, this);
            if (arg.Dependent != null) Manager.TryAddDependency(this, arg.Dependent);
            return;
        }
        if (result == ProcessResult.NoHeap) Manager.OutOfHeap = true;
        bool ok = RequestDelete(ProcessReasons.DeleteInitializeFailed);
        if (Unit == null || !(ok || !IsAlive)) return;
        if (!Unit.SetFailure(result)) Unit.Release(); Unit = null;
    }
    /// <summary>0xa0. Asked in each frame until it says yes.</summary>
    protected internal virtual bool IsReady() => true;
    /// <summary>0xa8: whether it can begin to calculate now.</summary>
    protected internal virtual bool IsIgnitable() => true;
    /// <summary>0x80: it begins to calculate, for the first time or after sleep.</summary>
    protected internal virtual void OnReset() { }
    protected internal virtual void OnSleep() { }
    protected internal virtual void OnPause() { }
    protected internal virtual void OnCancelPause() { }
    /// <summary>0xd8: it does not calculate any more from here on.</summary>
    protected internal virtual void OnDelete() { }
    /// <summary>0x88. False: asked again in the next frame.</summary>
    protected internal virtual bool PreFinalize() => true;
    /// <summary>0x70.</summary>
    protected internal virtual void OnFinalize() { }
    /// <summary>0x90, on the thread that deletes.</summary>
    protected internal virtual void Destroy0() { }
    /// <summary>0x78, right after <see cref="Destroy0"/>.</summary>
    protected internal virtual void Destroy1() { }
    /// <summary>0x98: the manager does not know it any more.</summary>
    protected internal virtual void OnDeleted() { }
    /// <summary>The destructor (0x38, 0x40).</summary>
    protected internal virtual void Dispose() { }
    /// <summary>0xb8. Is given the bits of <see cref="ProcessFlags.UserState"/> that are set, and gives those that stay.</summary>
    protected internal virtual ProcessFlags UpdateUserState(ProcessFlags state) => 0;
    // when somebody asks for something
    protected internal virtual void OnRequestDelete(int reason) { }
    /// <summary>The request to delete it was turned down, because of the avoid-delete counters.</summary>
    protected internal virtual void OnRequestCancelDelete(int reason) { }
    protected internal virtual void OnRequestSleep(int reason) { }
    protected internal virtual void OnRequestCancelSleep(int reason, object? arg) { }
    protected internal virtual void OnRequestPause(int reason) { }
    protected internal virtual void OnRequestCancelPause(int reason) { }

    // ---- what can be asked of it. It happens when the manager goes through its requests. ----

    // for reasons 0, 3, 4, 6 and 8: the byte of the avoid-delete counters that turns the request down (0x710387a3d0)
    private protected static int AvoidShift(int reason) => reason switch { 0 => 16, 3 => 24, 4 => 32, 6 => 48, 8 => 40, _ => -1 };

    /// <summary>requestDelete (0x710083aa68).</summary>
    public bool RequestDelete(int reason)
    {
        if (!IsAlive) return false;
        if (AvoidShift(reason) is >= 0 and var shift) { ulong mask = 0xffUL << shift, v = LinkData!.AvoidDelete & mask; if (v != 0 && v != mask) { OnRequestCancelDelete(reason); return false; } }
        Flags |= ProcessFlags.Delete; Manager.AddToRequestList(this); OnRequestDelete(reason);
        if (reason != ProcessReasons.DeleteCancelled) return true;
        bool more = !Has(ProcessFlags.Cancelled); Flags |= ProcessFlags.Cancelled; if (more) Manager.AddToRequestList(this);
        return true;
    }

    /// <summary>requestSleep (0x710083ac04). True if it was awake.</summary>
    public bool RequestSleep(int reason)
    {
        var bit = (ProcessFlags)(1u << reason); if (State is < ProcessState.Initializing or > ProcessState.Sleep || Has(bit)) return false;
        bool first = !Has(ProcessFlags.SleepReasons); var old = Flags; Flags |= bit;
        if (first)
        {
            Flags &= ~ProcessFlags.CancelSleep;
            if (State != ProcessState.Sleep) { Flags |= ProcessFlags.Sleep; if ((old & ProcessFlags.Sleep) == 0) Manager.AddToRequestList(this); }
        }
        OnRequestSleep(reason); return first;
    }

    /// <summary>requestPause (0x7100786948). True if it was not paused.</summary>
    public bool RequestPause(int reason)
    {
        var bit = (ProcessFlags)(1u << (11 + reason)); if (State is < ProcessState.Initialized or > ProcessState.Sleep || Has(bit)) return false;
        bool first = !Has(ProcessFlags.PauseReasons); var old = Flags; Flags |= bit;
        if (first)
        {
            Flags &= ~ProcessFlags.CancelPause;
            if (State != ProcessState.Pause) { Flags |= ProcessFlags.Pause; if ((old & ProcessFlags.Pause) == 0) Manager.AddToRequestList(this); }
        }
        OnRequestPause(reason); return first;
    }

    /// <summary>requestReset (0x71015aa75c): it sleeps and wakes up at once, so it begins anew.</summary>
    public bool RequestReset() => State is ProcessState.Calc or ProcessState.Pause && RequestSleep(ProcessReasons.SleepReset);

    /// <summary>requestCancelSleep (0x7101254254) for one reason.</summary>
    public bool RequestCancelSleep(int reason, object? arg = null) => RequestCancelSleep(1u << reason, arg);

    /// <summary>requestCancelSleep (0x7100aedc50): takes back these reasons. A process that did not start yet also starts if there were none. True if none is left.</summary>
    public bool RequestCancelSleep(uint reasons, object? arg = null)
    {
        if (Has(ProcessFlags.Delete) || State is < ProcessState.Initializing or > ProcessState.Sleep) return false;
        bool waits = State < ProcessState.Calc, start = waits || State == ProcessState.Sleep; var old = Flags;
        if (((uint)old & reasons) == 0 && !(waits && (old & ProcessFlags.SleepReasons) == 0)) return false;
        var now = old & (ProcessFlags)~reasons; bool none = (now & ProcessFlags.SleepReasons) == 0;
        if (none) { now &= ~ProcessFlags.Sleep; if (start) now |= ProcessFlags.CancelSleep; }
        Flags = now;
        if (none && start && (old & ProcessFlags.CancelSleep) == 0)
        {
            Manager.AddToRequestList(this); if ((old & ProcessFlags.SleepReasons) == 0) OnRequestCancelSleep(ProcessReasons.CancelSleepStart, arg);
        }
        for (int i = 0; i < 11; i++) if (((uint)(old & ~now) >> i & 1) != 0) OnRequestCancelSleep(i, arg);
        return none;
    }

    /// <summary>requestCancelPause (0x7100ba9e90).</summary>
    public bool RequestCancelPause(uint reasons)
    {
        var bits = (ProcessFlags)(reasons << 11); if (Has(ProcessFlags.Delete) || State is < ProcessState.Initialized or > ProcessState.Sleep || (Flags & bits) == 0) return false;
        var old = Flags; var now = old & ~bits; bool none = (now & ProcessFlags.PauseReasons) == 0;
        if (none) { now &= ~ProcessFlags.Pause; if (State == ProcessState.Pause) now |= ProcessFlags.CancelPause; }
        Flags = now; if (none && State == ProcessState.Pause && (old & ProcessFlags.CancelPause) == 0) Manager.AddToRequestList(this);
        for (int i = 0; i < 6; i++) if (((uint)(old & ~now) >> (11 + i) & 1) != 0) OnRequestCancelPause(i);
        return none;
    }

    /// <summary>pushStateRequest (0x7102449170): sets one of the flags from bit 17 on. True if it was not set.</summary>
    public bool PushStateRequest(ProcessFlags request)
    {
        if (BitOperations.PopCount((uint)request) != 1) throw new ArgumentException("one bit only", nameof(request));
        if (Has(request)) return false;
        Flags |= request; Manager.AddToRequestList(this); return true;
    }

    /// <summary>releaseBaseProcFromBinder (0x7100d5b6f0): it does not belong to its unit any more.</summary>
    public bool ReleaseFromUnit() => !IsDeleting && PushStateRequest(ProcessFlags.ReleaseUnit);

    public override string ToString() => $"{Name} ({Id}, {State})";
}
