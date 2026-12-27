namespace MSysEngineSharp.Processes;

/// <summary>The low half of the unit's status word. The names are mine, after what the exe does with each.</summary>
public enum UnitStatus : ushort
{
    Free, Taken, Requested, Success, Failure,
    /// <summary>The process has to be deleted, and could not be yet.</summary>
    Deleting,
    /// <summary>The same, and nobody waits for it: <see cref="ProcessHandle.TryAcquire"/> looks after it.</summary>
    Abandoned,
    LookedAfter, Done,
    /// <summary>The process that had to be deleted is gone. A process that takes its place goes on with the unit.</summary>
    Left,
}

/// <summary>What became of a process that was asked for (the high half of the status word).</summary>
public enum ProcessResult { NotPrepared = 0, Success = 1, NoResources = 2, PostInitializeFailed = 3, NoLinkData = 4, NoHeap = 5, InitializeFailed = 6 }

/// <summary>Stands between the one who asks for a process and the process (shaft::baseproc::BaseProcUnit, 0x30 bytes).</summary>
public sealed class ProcessUnit
{
    public UnitStatus Status { get; internal set; }
    /// <summary>After a failure. It is not cleared later.</summary>
    public int Error { get; private set; }
    public BaseProc? Process { get; internal set; }

    // 0x710387a424
    private void Leave() { Status = Status switch { UnitStatus.Taken => UnitStatus.Taken, UnitStatus.LookedAfter => UnitStatus.Done, _ => UnitStatus.Free }; Process = null; }

    /// <summary>setStatusFailure (0x71007fe5f0).</summary>
    internal bool SetFailure(ProcessResult error)
    {
        if (Status is not (UnitStatus.Requested or UnitStatus.Success or UnitStatus.Failure or UnitStatus.Left)) return false;
        Process = null; Status = UnitStatus.Failure; Error = (int)error; return true;
    }
    /// <summary>setStatusSuccess (0x710244a0fc).</summary>
    internal bool TakeOver() { if (Status != UnitStatus.Left) return false; Status = UnitStatus.Requested; return true; }
    /// <summary>release (0x71008eeb68).</summary>
    internal bool Release() { if (Status == UnitStatus.Deleting) { Status = UnitStatus.Left; Process = null; return false; } Leave(); return true; }
    /// <summary>cancel (0x7100c52800).</summary>
    internal void Cancel() => Leave();

    /// <summary>onDelete_ (0x7100c514fc): the process is not wanted any more. False: it could not be deleted yet.</summary>
    internal bool OnDelete(bool abandon)
    {
        switch (Status)
        {
            case UnitStatus.Free or UnitStatus.Done: return true;
            case UnitStatus.Failure or UnitStatus.Left: Cancel(); return true;
            case UnitStatus.Requested or UnitStatus.Success or UnitStatus.Deleting or UnitStatus.Abandoned or UnitStatus.LookedAfter:
                if (Status is not (UnitStatus.Abandoned or UnitStatus.LookedAfter)) Status = abandon ? UnitStatus.Abandoned : UnitStatus.Deleting;
                var held = new BaseProcReference(); held.Set(Process); bool ok = Process != null && Process.RequestDelete(ProcessReasons.DeleteCancelled);
                if (ok) Cancel(); held.Set(null); return ok;
            default: return false;
        }
    }

    /// <summary>clearOnFailure (0x7100cdc49c).</summary>
    public bool ClearFailure() => Status == UnitStatus.Failure && OnDelete(false);

    /// <summary>acquire (0x7100d5b5fc): the process stays without the unit from now on.</summary>
    public BaseProc? Acquire(bool start, object? arg = null)
    {
        if (Process is not { } p) return null;
        if (start) p.RequestCancelSleep(1u, arg);
        p.ReleaseFromUnit(); return p;
    }
}

/// <summary>What the one who asks for a process keeps (shaft::baseproc::BaseProcHandle).</summary>
public sealed class ProcessHandle(BaseProcMgr manager)
{
    public ProcessUnit? Unit { get; private set; }

    /// <summary>tryAcquireUnit (0x7100aba3d0): takes a free unit. On the way it looks after those whose process nobody wants.</summary>
    public bool TryAcquire()
    {
        if (Unit != null) return false;
        foreach (var u in manager.Units)
        {
            if (u.Status == UnitStatus.Abandoned)
            {
                u.Status = UnitStatus.LookedAfter;
                if (u.OnDelete(false) || u.Status == UnitStatus.Done) { if (u.Status == UnitStatus.Done) u.Status = UnitStatus.Free; } else if (u.Status == UnitStatus.LookedAfter) u.Status = UnitStatus.Abandoned;
            }
            if (u.Status != UnitStatus.Free) continue;
            u.Status = UnitStatus.Requested; Unit = u; manager.OutOfUnits = false; return true;
        }
        manager.OutOfUnits = true; return false;
    }

    /// <summary>clearUnit (0x7100ab91a8): lets go of the unit and of its process, or of the request if that waits still. False: later again.</summary>
    /// <param name="abandon">If the process cannot be deleted yet, whoever takes a unit next will look after it.</param>
    public bool Clear(bool abandon)
    {
        if (Unit == null) return true;
        if (manager.Requests.Cancel(Unit)) Unit.Cancel(); else if (!Unit.OnDelete(abandon)) return false;
        Unit = null; return true;
    }

    /// <summary>cancel (0x710119480c): nobody waits for it any more.</summary>
    public void Cancel() => Clear(true);
    /// <summary>clearOnFailure (0x710067da4c). The handle lets go of the unit in any case, also of one that has not failed.</summary>
    public void ClearOnFailure() { Unit?.ClearFailure(); Unit = null; }

    /// <summary>isInUse (0x710128ba24).</summary>
    public bool IsInUse => Unit is { Status: not UnitStatus.Free };
    /// <summary>isCreating (0x7101240744).</summary>
    public bool IsCreating => Unit is { Status: UnitStatus.Taken or UnitStatus.Requested };
    /// <summary>isSuccess (0x7100fc128c).</summary>
    public bool IsSuccess => Unit is { Status: UnitStatus.Success };
    /// <summary>isFailure (0x7101116550).</summary>
    public bool IsFailure => Unit is { Status: UnitStatus.Failure };
    /// <summary>isCancelled (0x710158b5b8).</summary>
    public bool IsCancelled => Unit is { Status: UnitStatus.Deleting or UnitStatus.Abandoned };

    /// <summary>The queue had no room for the request.</summary>
    internal void Drop() { Unit?.Cancel(); Unit = null; }

    /// <summary>acquireBaseProcLink (0x7100ec9c2c): the process is there; it stays, and the unit goes.</summary>
    public BaseProc? Acquire(bool start, object? arg = null) { if (Unit is not { Status: UnitStatus.Success } u) return null; var p = u.Acquire(start, arg); Unit = null; return p; }
}
