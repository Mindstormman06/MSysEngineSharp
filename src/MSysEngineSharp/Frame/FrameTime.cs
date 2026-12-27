namespace MSysEngineSharp.Frame;

/// <summary>A time rate that goes to its target step by step.</summary>
public struct TimeRate()
{
    public float Current = 1;
    /// <summary>NaN: none.</summary>
    public float Target = Fz.Bits(0x7fc00000);
}

/// <summary>
/// The time that a frame counts for (engine::framework::VFRMgr), with 16 time rates. The first one is the time of the game as a whole.
/// </summary>
public sealed class FrameTime
{
    public const int RateCount = 16;
    private static readonly float ThirtiethSecond = Fz.Bits(0x3d088889);
    private readonly TimeRate[] _rates = new TimeRate[RateCount]; private readonly (float, float)[] _cores = new (float, float)[Modules.ModuleSystem.CoreCount];

    public FrameTime() { Array.Fill(_rates, new()); }

    /// <summary>In frames of 1/30 s, with the time rate.</summary>
    public float DeltaFrame { get; private set; }
    internal void SetForCheck(float frames) => DeltaFrame = frames;
    /// <summary>In seconds, with the time rate.</summary>
    public float DeltaTime { get; private set; }
    /// <summary>In frames of 1/30 s, without it.</summary>
    public float RawDeltaFrame { get; private set; }
    /// <summary>In seconds, without it.</summary>
    public float RawDeltaTime { get; private set; }
    public IReadOnlyList<TimeRate> Rates => _rates;
    internal void SetRate(int i, float rate) => _rates[i] = new() { Current = rate };
    /// <summary>Goes on top of every rate.</summary>
    public float Multiplier { get; set; } = 1;
    /// <summary>The same time for each core, by the rate of what runs there. <see cref="PushRate"/> changes it.</summary>
    public IReadOnlyList<(float DeltaFrame, float DeltaTime)> Cores => _cores;

    /// <summary>getMultiplierValue: a rate as it counts.</summary>
    public float GetRate(int i) => Fz.Mul(_rates[i].Current, Multiplier);

    /// <summary>What an actor with its own time rate does for as long as it calculates: the time of its core is by that rate. Gives the rate in relation to the first one.</summary>
    public float PushRate(int core, int rate) { SetCore(core, rate); _pushed = core; return Fz.Div(_rates[rate].Current, _rates[0].Current); }
    /// <summary>updateCoreCounter (0x71007dd714).</summary>
    public void PopRate(int core) { SetCore(core, 0); _pushed = -1; }
    private int _pushed = -1;
    /// <summary>getCounter (0x710065a508): the time of the core that asks, so that of the actor that calculates.</summary>
    public (float DeltaFrame, float DeltaTime) Current => _pushed >= 0 ? _cores[_pushed] : (DeltaFrame, DeltaTime);
    private void SetCore(int core, int rate) { float f = Fz.Mul(RawDeltaFrame, GetRate(rate)); _cores[core] = (f, Fz.Mul(f, ThirtiethSecond)); }

    /// <summary>update (0x71007ede6c). Interval: refreshes of the screen (1/60 s) for this frame.</summary>
    public void Update(int interval, TimeRateMgr? requests)
    {
        RawDeltaFrame = interval * 0.5f; RawDeltaTime = interval / 60f;
        if (requests != null)
        {
            Span<float> wanted = stackalloc float[RateCount]; int n = requests.GetTargets(wanted, true);
            for (int i = 0; i < n && i < RateCount; i++) if (Fz.F(wanted[i]) > 0) _rates[i].Target = wanted[i];
        }
        foreach (ref var r in _rates.AsSpan())
        {
            if (float.IsNaN(r.Target)) continue;
            float target = Fz.F(r.Target), current = Fz.F(r.Current);
            if (target < current) r.Current = r.Target;
            else if (current < target)
            {
                float next = Fz.Add(current, MathF.Max(Fz.Mul(RawDeltaFrame, current), Fz.Bits(0x3c23d70a)));       // at least 0.01
                r.Current = next >= target || next < current ? r.Target : next;
            }
            if (r.Current == 1) r.Target = Fz.Bits(0x7fc00000);
        }
        DeltaFrame = Fz.Mul(RawDeltaFrame, GetRate(0)); DeltaTime = Fz.Mul(DeltaFrame, ThirtiethSecond);
        for (int i = 0; i < _cores.Length; i++) _cores[i] = (DeltaFrame, DeltaTime);
    }
}
