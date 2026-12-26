namespace MSysEngineSharp.Frame;

/// <summary>
/// For how many refreshes of the screen (1/60 s) a picture stays (engine::framework::PresentationInfo). 2 is 30 pictures a second. The game's time goes by it.
/// </summary>
public sealed class PresentationInfo
{
    /// <summary>nn::os ticks in a second.</summary>
    public const long TicksPerSecond = 19200000;

    public int Min { get; internal set; } = 2;
    public int Max { get; internal set; } = 3;
    /// <summary>Added to the time that the graphics chip took, in refreshes.</summary>
    public float Margin { get; internal set; } = 0.05f;
    /// <summary>So many slow frames are let pass before the interval goes up.</summary>
    public int WaitUp { get; internal set; } = 2;
    /// <summary>So many fast frames are waited for before it goes down.</summary>
    public int WaitDown { get; internal set; } = 6;

    public int Interval { get; internal set; } = 2;
    public int WantedInterval { get; internal set; } = 2;
    public int SlowFrames { get; internal set; }
    public int FramesToWait { get; internal set; }
    /// <summary>Set: the interval does not change by itself.</summary>
    public bool IsFixed { get; private set; }

    /// <summary>Asked before the interval goes down, with the wanted and the current one. If one gives true, it stays for this frame.</summary>
    public List<Func<int, int, bool>> Refusals { get; } = [];

    /// <summary>gsys sDeltaFrame (0x71008f2378): what the graphics takes for a frame, in frames of 1/30 s.</summary>
    public float GraphicsDeltaFrame => Interval * 0.5f;

    /// <summary>update (0x71008f26c8), once a frame. Ticks: how long the graphics chip took for the last picture. 0 or less if that is not known.</summary>
    public void Update(long gpuTicks)
    {
        if (IsFixed || gpuTicks < 1) return;
        int took = (int)(Margin + (float)gpuTicks / (float)TicksPerSecond * 60f), needs = took < Max ? took + 1 : Max; if (Min > took + 1) needs = Min;
        int before = Interval, now = before;
        if (before >= needs) SlowFrames = 0;
        else if (SlowFrames < WaitUp) SlowFrames++;
        else { SlowFrames = 0; FramesToWait = WaitDown; WantedInterval = needs <= Min ? Min : needs - 1; now = needs; }

        if (FramesToWait == 0)
        {
            if (WantedInterval < before)
            {
                bool refused = false; foreach (var r in Refusals) refused |= r(WantedInterval, before);
                if (!refused) { now = WantedInterval; if (Min < WantedInterval) { FramesToWait = WaitDown; WantedInterval--; } }
            }
        }
        else if (FramesToWait > 0 && needs < now) FramesToWait--;
        Interval = now;
    }

    /// <summary>setPresentInterval (0x71019b02b4).</summary>
    public void SetInterval(int interval) { Interval = WantedInterval = interval; SlowFrames = FramesToWait = 0; }

    // the end of 0x71019b011c
    internal void SetFixed(bool on)
    {
        if (on) { IsFixed = true; SetInterval(2); }
        else if (IsFixed) { IsFixed = false; if (Min < Interval) { WantedInterval = Interval - 1; FramesToWait = WaitDown; } }
    }
}
