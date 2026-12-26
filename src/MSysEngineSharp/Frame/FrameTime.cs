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
    /// <summary>In seconds, with the time rate.</summary>
    public float DeltaTime { get; private set; }
    /// <summary>In frames of 1/30 s, without it.</summary>
    public float RawDeltaFrame { get; private set; }
    /// <summary>In seconds, without it.</summary>
    public float RawDeltaTime { get; private set; }
    public IReadOnlyList<TimeRate> Rates => _rates;
    /// <summary>Goes on top of every rate.</summary>
    public float Multiplier { get; set; } = 1;
    /// <summary>The same time for each core, by the rate of what runs there. So far that is always the first rate: what changes it comes with the actors.</summary>
    public IReadOnlyList<(float DeltaFrame, float DeltaTime)> Cores => _cores;

    /// <summary>getMultiplierValue: a rate as it counts.</summary>
    public float GetRate(int i) => Fz.Mul(_rates[i].Current, Multiplier);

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
