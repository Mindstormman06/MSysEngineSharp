namespace MSysEngineSharp.Jobs;

/// <summary>nn::os::LightEvent that clears itself: a thread waits for it, another signals it.</summary>
public sealed class CoreEvent
{
    private bool _on;
    public void Signal() => _on = true;
    public void Clear() => _on = false;
    public bool IsOn => _on;
    internal bool Take() { bool on = _on; _on = false; return on; }
}

/// <summary>
/// The threads that work on jobs: the one that calls (on core 0), the workers of gsys for cores 1 and 2, and those of the processes for cores 0 to 2.
/// They take turns here instead of running at once: one goes on until it has to wait, then the next that can. So the same things always run in the same order, one of those that can happen on the console.
/// What a thread does is an iterator, which gives an event where it waits, or null where it only leaves its turn.
/// </summary>
public sealed class CoreThreads
{
    /// <summary>The first of the threads of the processes.</summary>
    public const int Processes = 3;
    private const int Count = 6;

    private readonly IEnumerator<CoreEvent?>?[] _steps = new IEnumerator<CoreEvent?>?[Count]; private readonly CoreEvent?[] _waitsFor = new CoreEvent?[Count]; private bool _busy;

    /// <summary>A message to a thread that it has work. It begins when it gets its turn.</summary>
    public void Start(int thread, IEnumerable<CoreEvent?> steps) { _steps[thread] = steps.GetEnumerator(); _waitsFor[thread] = null; }
    /// <summary>Forgets what was started.</summary>
    public void Stop() { Array.Clear(_steps); Array.Clear(_waitsFor); }

    /// <summary>Does this on the thread that calls, until it is through. Throws where the game would hang.</summary>
    public void Run(IEnumerable<CoreEvent?> caller)
    {
        if (_busy) throw new InvalidOperationException("This waits for jobs from inside a job. Give the steps to the job instead (Job.Steps).");
        _busy = true; Start(0, caller);
        try
        {
            for (int now = 0; ;)
            {
                if (_steps[now]!.MoveNext()) { _waitsFor[now] = _steps[now]!.Current; if (_waitsFor[now]?.Take() == true) continue; }
                else { _steps[now] = null; if (now == 0) return; }
                int next = -1;
                for (int k = 1; k <= Count && next < 0; k++) { int t = (now + k) % Count; if (_steps[t] != null && (_waitsFor[t]?.Take() ?? true)) next = t; }
                if (next < 0) throw new InvalidOperationException("Every thread waits, so nothing goes on: a job is held or needs itself, or more jobs for the same core were handed over at once than there is room for. The game hangs here.");
                now = next; _waitsFor[now] = null;
            }
        }
        catch { Stop(); throw; }
        finally { _busy = false; }
    }
}
