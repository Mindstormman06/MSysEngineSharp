namespace MSysEngineSharp.Frame;

/// <summary>What gsys does in its calculation.</summary>
public enum GSysPauseMode { None = 0, PauseMenu = 1, Paused = 2 }

/// <summary>
/// The time step of the physics (in phive's DynamicsFramework), as the frame sets it. The physics itself belongs to another library.
/// </summary>
public sealed class PhysicsTime
{
    // PhysicsModule::prepare_ gives 1/30, and CreateDynamicsFramework (0x71010fa850) allows no step over 0.999
    private const uint Largest = 0x3f7fbe77;

    public bool IsPaused { get; private set; }
    /// <summary>The step has changed. Whoever uses it sets this back.</summary>
    public bool IsChanged { get; set; }
    /// <summary>In seconds, for a frame of 1/30 s at normal speed.</summary>
    public float BaseStep { get; } = Fz.Bits(0x3d088889);
    /// <summary>In seconds.</summary>
    public float Step { get; private set; } = Fz.Bits(0x3d088889);
    /// <summary>1 / Step.</summary>
    public float Frequency { get; private set; } = 30;
    public float DeltaFrame { get; private set; } = 1;
    public float Rate { get; private set; } = 1;

    // PhysicsModule::updateDeltaFrame (0x71007edc00)
    internal void UpdateDeltaFrame(float deltaFrame, bool paused) { IsPaused = paused; if (paused || DeltaFrame == deltaFrame) return; DeltaFrame = deltaFrame; Change(); }
    // PhysicsModule::updateTimeRate (0x71007ee4c4)
    internal void UpdateRate(float rate, bool paused) { if (paused || Rate == rate) return; Rate = rate; Change(); }

    private void Change() { IsChanged = true; float v = Fz.Mul(Fz.Mul(BaseStep, Rate), DeltaFrame); Step = Fz.Bits(Largest) < v ? Fz.Bits(Largest) : v; Frequency = Fz.Div(1, Step); }
}

/// <summary>What the controllers know about pauses (in engine::controller::ControllerModule).</summary>
public sealed class ControllerPause
{
    /// <summary>The engine's own five controllers give nothing.</summary>
    public bool IsPaused { get; private set; }
    /// <summary>A copy of <see cref="PauseInfo"/> from the time when the controllers were last told.</summary>
    internal readonly uint[] Bits = new uint[4];

    // ControllerModule::updatePauseState (0x71007edcec)
    internal void Update(PauseInfo pause)
    {
        pause.Bits.CopyTo(Bits, 0);
        IsPaused = pause.IsPaused(pause.IsTarget(PauseInfo.GSysAndController) ? PauseInfo.GSysAndController : PauseInfo.GSys);
    }
}
