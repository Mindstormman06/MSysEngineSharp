namespace MSysEngineSharp.Processes;

/// <summary>
/// The place of a process to which links point (0x60 bytes). The place outlives the process, and its number then says that the link is dead.
/// </summary>
public sealed class ProcessLinkData
{
    public BaseProc? Process { get; internal set; }
    /// <summary>The number of the process, or -1 if the place is free.</summary>
    public int Id { get; internal set; } = -1;
    /// <summary>
    /// +0x50, a counter in each byte, for those who need the process to stay. Byte 0: the request to delete it waits. Byte 1: it waits after that, before it is taken down.
    /// The others turn down requests for one reason each. 0xff cannot be counted up or down, and lets the request through.
    /// </summary>
    public ulong AvoidDelete { get; internal set; }
    /// <summary>+0x58: the number stays with the place after the process is gone, for the one that takes its place.</summary>
    public bool IsReserved { get; internal set; }
    internal uint ReservedLinks;        // +0x4c

    /// <summary>IncrementAvoidDeleteMask (0x7100aba248) for the bytes of these bits.</summary>
    public void Increment(int bytes) => Count(bytes, true);
    /// <summary>DecrementAvoidDeleteMask (0x710076f104).</summary>
    public void Decrement(int bytes) => Count(bytes, false);
    private void Count(int bytes, bool up)
    {
        for (int i = 0; i < 7; i++)
        {
            if ((bytes >> i & 1) == 0) continue;
            uint v = (uint)(AvoidDelete >> 8 * i) & 0xff; if (v == 0xff) continue;
            v = up ? v == 0xfe ? 0 : v + 1 : v == 0 ? 0xfe : v - 1; AvoidDelete = AvoidDelete & ~(0xffUL << 8 * i) | (ulong)v << 8 * i;
        }
    }
}

/// <summary>Points to a process without keeping it (shaft::baseproc::BaseProcLinkBase). Once the process is being deleted, there is nothing there any more.</summary>
public sealed class BaseProcLink
{
    private ProcessLinkData? _data;

    /// <summary>+0x14. A link that is not active cannot be connected.</summary>
    public bool IsActive { get; set; } = true;
    public int Id { get; private set; } = -1;
    /// <summary>+0x16: the avoid-delete counters that this link holds.</summary>
    public int AvoidDelete { get; private set; }

    /// <summary>isValid (0x71009ee828).</summary>
    public bool IsValid => Id != -1 && _data!.Id == Id && _data.Process is { IsDeleting: false };
    /// <summary>getProc_ (0x710074ad6c).</summary>
    public BaseProc? Process => IsValid ? _data!.Process : null;
    /// <summary>getStatic_ (0x7100bae08c): the same, but not while it is still being made.</summary>
    internal BaseProc? MadeProcess => Process is { State: >= ProcessState.Initialized } p ? p : null;

    /// <summary>connect (0x7100809ecc).</summary>
    public bool Connect(BaseProc? process, int avoidDelete = 0)
    {
        if (!IsActive) return false;
        if (process != null && Id == process.Id && _data == process.LinkData && AvoidDelete == avoidDelete) return IsValid;
        if (Id != -1) Disconnect();
        if (process is not { IsDeleting: false, LinkData: { } data }) return false;
        _data = data; Id = process.Id; if (avoidDelete != 0) { data.Increment(avoidDelete); AvoidDelete = avoidDelete; }
        return true;
    }

    /// <summary>disconnect (0x71009de880).</summary>
    public void Disconnect() { if (AvoidDelete != 0) { if (IsValid) _data!.Decrement(AvoidDelete); AvoidDelete = 0; } Id = -1; }

    /// <summary>setAvoidDeleteMask (0x7101056900). Only for a link that is valid.</summary>
    public bool SetAvoidDelete(int avoidDelete)
    {
        if (!IsValid) return false;
        if (AvoidDelete != 0) _data!.Decrement(AvoidDelete); if (avoidDelete != 0) _data!.Increment(avoidDelete); AvoidDelete = avoidDelete; return true;
    }
}

/// <summary>
/// Holds a process for as long as something works with it (shaft::baseproc::BaseProcReference): it is not deleted before that.
/// On the threads of the manager (<see cref="BaseProcMgr.IsSafeThread"/>) nothing has to be counted, since nothing is deleted meanwhile.
/// </summary>
public sealed class BaseProcReference
{
    private bool _held;
    public BaseProc? Process { get; private set; }

    /// <summary>setProc (0x710086a288). Lets the one from before go.</summary>
    public bool Set(BaseProc? process)
    {
        if (_held && Process is { ReferenceCount: > 0 } old) old.ReferenceCount--;
        _held = false; Process = null; if (process is not { State: >= ProcessState.Initialized and <= ProcessState.Sleep }) return false;
        if (!process.Manager.IsSafeThread) { if (process.ReferenceCount < 0) return false; process.ReferenceCount++; _held = true; }
        Process = process; return true;
    }
}
