using MSysEngineSharp.Maps;

namespace MSysEngineSharp.Modules;

/// <summary>
/// Slot 11 (engine::banc::BancModule): the maps that are loaded. The game says which (<see cref="Maps"/>), and what it takes from them (<see cref="BancMgr.Game"/>).
/// </summary>
public class BancModule(ModuleSystem system, ModuleInfo info) : StandInModule(system, info), IModule
{
    public const int Slot = 11;
    /// <summary>There from prepare on, if there are actors.</summary>
    public BancMgr? Maps { get; private set; }
    /// <summary>Where the files come from. Null: from the romfs, and at once.</summary>
    public IMapFiles? Files { get; set; }

    /// <summary>prepare_ (0x71012c4630).</summary>
    public override void Prepare(PrepareArg arg)
    {
        base.Prepare(arg); int At(int o, int none) => arg.Settings?.TryGetNumber(o, 4, out uint v) == true ? (int)v : none;
        if (System.Modules[ActorModule.Slot].Module is not ActorModule { Actors: { } actors }) return;
        Maps = new(actors, Files ?? new RomfsMapFiles(System.Resources), At(8, 1011), At(0xc, 56)); System.BetweenFrames += Maps.RunThread; OnPrepared(Maps);
    }
    protected virtual void OnPrepared(BancMgr maps) { }
    /// <summary>calc_ (0x7102460bcc).</summary>
    public override void Calc(ModuleCalcArg arg) { base.Calc(arg); Maps?.Calc(); }
}
