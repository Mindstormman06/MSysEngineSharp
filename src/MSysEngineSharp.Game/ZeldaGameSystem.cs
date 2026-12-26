using MSysEngineSharp.Modules;
using MSysEngineSharp.Systems;

namespace MSysEngineSharp.Game;

/// <summary>What of the game is ready while it starts (+0x30 of the object at 0x7104639a18). The bits are the exe's; the names are after the module that sets each.</summary>
[Flags] public enum GameBootFlags : uint
{
    None = 0, Actor = 1, RSDB = 2, UI = 4, Challenge = 8, GameUI = 0x10, Event = 0x20, GameTerrain = 0x40, GameData = 0x80,
}

/// <summary>TotK as the engine sees it (game::system::GameSystem). Called ZeldaGameSystem here to tell it from the engine's.</summary>
public class ZeldaGameSystem : GameSystem
{
    /// <summary>Modules are plugged in here, before <see cref="ModuleSystem.Prepare"/>.</summary>
    public GameModuleMgr ModuleMgr { get; init; } = new();
    public GameBootFlags BootFlags { get; private set; }

    /// <summary>0x7102841874.</summary>
    public override ModuleMgr? GetModuleMgr() => ModuleMgr;

    /// <summary>0x71010c28dc.</summary>
    public override void RegisterActorClasses() => Missing("actor class \"GameActor\"");

    /// <summary>0x710109321c: three scenes (ParamViewerScene, RsdbViewerScene, FormalScene), and settings of modules that are not built.</summary>
    public override void Initialize() => Missing("scenes and last settings");

    /// <summary>0x7101057c90.</summary>
    public override void PostPrepareModule(int slot)
    {
        if (slot == 2) Missing("threads for loading at boot (BootupBackgroundWorkMgr)");
        BootFlags |= slot switch
        {
            3 => GameBootFlags.RSDB, 9 => GameBootFlags.Actor, 0x12 => GameBootFlags.Event, 0x16 => GameBootFlags.UI, 0x1e => GameBootFlags.GameData, 0x2d => GameBootFlags.GameUI, 0x30 => GameBootFlags.Challenge, 0x36 => GameBootFlags.GameTerrain, _ => 0,
        };
        if (slot == 9) Missing("work in the background once actors are ready (0x7101057d9c)");
    }

    /// <summary>0x7102841880.</summary>
    public override void CalcController(PauseInfo pause) => Missing("controllers");
    /// <summary>0x71010c5350.</summary>
    public override object? CreateScene(IModule sceneModule, object scene, EngineHeap heap) { Missing("scenes"); return null; }
    /// <summary>0x710113dc24.</summary>
    public override object? CreateRSDBMgr(EngineHeap heap) { Missing("RSDB manager"); return null; }
    /// <summary>0x7101259b80: hit stop and the like (SpStepRateMgr).</summary>
    public override void PostInitializeModules(EngineHeap heap) => Missing("time rates (SpStepRateMgr)");

    private void Missing(string what) => System.StandIns.Report($"GameSystem: {what}");
}
