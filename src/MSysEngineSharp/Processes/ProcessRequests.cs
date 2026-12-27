using MSysEngineSharp.Systems;

namespace MSysEngineSharp.Processes;

/// <summary>A place for links that is there before its process, so that links to the one from before go over to the new one.</summary>
public sealed record ReservedPlace(ProcessLinkData Data, ProcessUnit? Unit);

/// <summary>What a process is made with (shaft::baseproc::BaseProcInitializeArg).</summary>
public class ProcessArg : IDisposable
{
    private BaseProc? _parent, _dependent, _other; private bool _disposed;

    /// <summary>+0.</summary>
    public string Name { get; init; } = "";
    /// <summary>+0x18.</summary>
    public ReservedPlace? Linked { get; init; }
    /// <summary>+0x20: how big its heap is.</summary>
    public long HeapSize { get; init; }
    /// <summary>+0x28: it does not start to calculate by itself.</summary>
    public bool StartsAsleep { get; init; }
    /// <summary>+0x2b: it has a heap that only grows (sead::FrameHeap). Without this it is one that takes back what is freed (ExpHeap).</summary>
    public bool HasFrameHeap { get; init; }
    /// <summary>+0x2c: the heap is made as small as its contents at the end.</summary>
    public bool AdjustsHeap { get; init; } = true;
    /// <summary>+0x58: without its resources it is not made.</summary>
    public bool NeedsResources { get; init; }
    /// <summary>+0x60: runs before it. The request holds this process: it is not taken down before the request is through.</summary>
    public BaseProc? Parent { get => _parent; init => Hold(ref _parent, value); }
    /// <summary>+0x68: runs after it. Held as well.</summary>
    public BaseProc? Dependent { get => _dependent; init => Hold(ref _dependent, value); }
    /// <summary>+0x70: only held.</summary>
    public BaseProc? Other { get => _other; init => Hold(ref _other, value); }

    /// <summary>Makes the heap. Null as answer: there is not enough memory.</summary>
    public Func<BaseProc, long, EngineHeap?>? MakeHeap { get; init; }
    /// <summary>Waits for the files that were asked for along with the process (+0x30). False: they are not there.</summary>
    public Func<BaseProc, bool>? LoadResources { get; init; }

    private static void Hold(ref BaseProc? at, BaseProc? p) { at?.LinkData?.Decrement(2); at = p?.LinkData == null ? null : p; at?.LinkData!.Increment(2); }

    /// <summary>Destructor (0x71007fd1a8).</summary>
    public void Dispose() { if (_disposed) return; _disposed = true; foreach (var p in new[] { _parent, _dependent, _other }) p?.LinkData?.Decrement(2); GC.SuppressFinalize(this); }
}

/// <summary>Asks for a process (shaft::baseproc::BaseProcCreateRequest).</summary>
public sealed class ProcessCreateRequest(Func<ProcessArg, BaseProc?> factory, ProcessArg arg) : IDisposable
{
    public Func<ProcessArg, BaseProc?> Factory { get; } = factory;
    public ProcessArg Arg { get; } = arg;
    /// <summary>+0x98: where the one who asks finds the process, or what went wrong.</summary>
    public ProcessUnit? Unit { get; set; }
    /// <summary>+0x130: for an actor of a map, the number of its set.</summary>
    public int? Set { get; init; }
    /// <summary>+0xf0: it was made but not made ready yet. False: it is thrown away again, since there was no place for links.</summary>
    public Action<BaseProc, bool>? Created { get; init; }
    /// <summary>+0x110.</summary>
    public Action? NotCreated { get; init; }
    /// <summary>The factory takes back a process that was thrown away.</summary>
    public Action<BaseProc>? Discard { get; init; }
    /// <summary>+0x13c, for <see cref="ProcessQueueKind.Priority"/>: the highest goes first.</summary>
    public int Priority { get; set; }
    /// <summary>+0x140: the priority as it is now.</summary>
    public Func<int>? GetPriority { get; init; }
    /// <summary>+0x138.</summary>
    public bool IsCancelled { get; internal set; }
    public bool IsTaken { get; internal set; }
    public bool IsWaiting => !IsCancelled && !IsTaken;
    /// <summary>+0x160: at the very end.</summary>
    public Action? Freed { get; init; }

    public void Dispose() { Arg.Dispose(); Freed?.Invoke(); }
}

public enum ProcessQueueKind { First, Priority, Last }

/// <summary>
/// What waits to be made or deleted, and the threads that do it, one for each core (shaft::baseproc::BaseProcRequestQueueMgr and CreateAndDeleteThread).
/// On the console these threads go on beside everything else. Here they do their work in <see cref="Run"/>, one message after the other in the order in which they were sent.
/// </summary>
public sealed class ProcessRequestQueue
{
    private enum Message { Create, Delete, Update }
    private sealed class Thread(int core) { public int? At; public readonly int Core = core; public readonly bool[] Asked = new bool[3]; }

    private readonly BaseProcMgr _manager; private readonly Thread[] _threads = [.. Enumerable.Range(0, 3).Select(i => new Thread(i))]; private readonly Queue<(Thread, Message)> _messages = [];
    private readonly Queue<ProcessCreateRequest>[] _rings = [new(), new()]; private readonly List<ProcessCreateRequest> _heap = []; private readonly Queue<BaseProc> _deletes = new(); private readonly int _room, _deleteRoom; private bool _update;

    internal ProcessRequestQueue(BaseProcMgr manager, int requests, int deletes) { _manager = manager; _room = RoundUp(requests); _deleteRoom = RoundUp(deletes); }
    private static int RoundUp(int n) => n <= 0 ? 1 : (int)Math.Min(0x40000000u, global::System.Numerics.BitOperations.RoundUpToPowerOf2((uint)n));

    internal void AskForCheck(int create, int delete) { for (int i = 0; i < 3; i++) { _threads[i].Asked[(int)Message.Create] = i < create; _threads[i].Asked[(int)Message.Delete] = i < delete; } }

    /// <summary>For the checker: a message to a thread, and that a thread takes one.</summary>
    internal Action<string>? Trace; internal Action<int?>? MapCancelled; internal Action? Reordered;
    /// <summary>For the checker: gets the requests instead of the queue.</summary>
    internal Func<ProcessCreateRequest, ProcessQueueKind, bool>? Taker;
    /// <summary>Threads that still have something to make or to delete.</summary>
    public bool IsBusy => _messages.Count > 0;
    /// <summary>+0xe0 and +0xe2: how many threads were asked to make or to delete and are not done yet.</summary>
    public int Creating => _threads.Count(t => t.Asked[(int)Message.Create]);
    public int Deleting => _threads.Count(t => t.Asked[(int)Message.Delete]);
    public int WaitingDeletes => _deletes.Count;
    /// <summary>getPendingRequestCount (0x7101957ec4): what waits to be made.</summary>
    public int WaitingCount => _rings[0].Count + _heap.Count + _rings[1].Count;
    public (int First, int Priority, int Last) Waiting => (_rings[0].Count, _heap.Count, _rings[1].Count);

    /// <summary>requestCreate (0x7100ab9ebc). False: there is no room.</summary>
    public bool Create(ProcessCreateRequest request, ProcessQueueKind kind)
    {
        if (Taker != null) return Taker(request, kind);
        if (kind == ProcessQueueKind.Priority) { if (_heap.Count >= _room) return false; _heap.Add(request); Up(_heap.Count - 1); }
        else { var ring = _rings[kind == ProcessQueueKind.Last ? 1 : 0]; if (ring.Count >= _room - 3) return false; ring.Enqueue(request); }
        Send(Message.Create); return true;
    }

    internal bool Delete(BaseProc p) { if (_deletes.Count >= _deleteRoom - 3) return false; _deletes.Enqueue(p); Send(Message.Delete); return true; }

    /// <summary>updateRequestQueue (0x7101956e4c): the priorities of what waits are asked for again.</summary>
    public void Update() { Reordered?.Invoke(); _update = true; Send(Message.Update); }

    private void Send(Message m) { foreach (var t in _threads) Send(t, m); }
    private void Send(Thread t, Message m) { if (t.Asked[(int)m]) return; t.Asked[(int)m] = true; _messages.Enqueue((t, m)); Trace?.Invoke($"post {t.Core} {m.ToString().ToLowerInvariant()}"); }

    // clearUnit goes through all queues (forEachRequest, 0x7100c528f0)
    internal bool Cancel(ProcessUnit unit)
    {
        bool any = false; foreach (var r in _rings[0].Concat(_rings[1]).Concat(_heap)) if (r.Unit == unit && r.IsWaiting) { r.IsCancelled = true; any = true; }
        return any;
    }

    /// <summary>What a map does when it goes (0x7101959800, isAIGroupAwaitingCreation): actors of maps that nobody waits for are not made any more.</summary>
    /// <param name="set">Of which set. Null: of any.</param>
    public void CancelMap(int? set = null) { MapCancelled?.Invoke(set); foreach (var r in _rings[0].Concat(_rings[1]).Concat(_heap)) if (r.Unit == null && r.Set is { } s && (set ?? s) == s && r.IsWaiting) r.IsCancelled = true; }
    /// <summary>0x7101959a48: the highest priority of what the threads make right now (+0x158 of each). Null: they make nothing. What still waits does not count.</summary>
    public int? HighestPriority => _threads.Max(t => t.At);

    /// <summary>The threads do what they were asked for (calc_, 0x710244a634).</summary>
    public void Run()
    {
        while (_messages.TryDequeue(out var next))
        {
            var (t, m) = next; Trace?.Invoke($"thread {t.Core}"); bool asked = t.Asked[(int)m]; t.Asked[(int)m] = false; if (!asked) continue;
            if (m == Message.Create) { while (!Interrupted(t) && Next() is { } r) { t.At = r.Priority; _manager.Take(r); t.At = null; } if (Interrupted(t)) Send(t, Message.Create); }        // deleting goes first
            else if (m == Message.Delete) while (_deletes.TryDequeue(out var p)) _manager.Delete(p);
            else if (_update) { _update = false; foreach (var r in _heap) r.Priority = r.GetPriority?.Invoke() ?? r.Priority; for (int i = 1; i < _heap.Count; i++) Up(i); }
        }
        static bool Interrupted(Thread t) => t.Asked[(int)Message.Delete] || t.Asked[(int)Message.Update];
    }

    private ProcessCreateRequest? Next()
    {
        if (_rings[0].TryDequeue(out var r)) return r;
        if (_heap.Count == 0) return _rings[1].TryDequeue(out r) ? r : null;
        r = _heap[0]; var last = _heap[^1]; _heap.RemoveAt(_heap.Count - 1); if (_heap.Count == 0) return r;
        int i = 0; for (int c; (c = 2 * i + 1) < _heap.Count; i = c) { if (c + 1 < _heap.Count && _heap[c + 1].Priority > _heap[c].Priority) c++; if (_heap[c].Priority <= last.Priority) break; _heap[i] = _heap[c]; }
        _heap[i] = last; return r;
    }

    private void Up(int i) { var r = _heap[i]; for (int p; i > 0 && _heap[p = (i - 1) / 2].Priority < r.Priority; i = p) _heap[i] = _heap[p]; _heap[i] = r; }
}
