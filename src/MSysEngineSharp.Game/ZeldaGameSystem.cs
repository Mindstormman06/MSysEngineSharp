using MSysEngineSharp.Frame;
using MSysEngineSharp.Game.Actors;
using MSysEngineSharp.Game.Scenes;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Scenes;
using MSysEngineSharp.Systems;
using MSysROMSharp.Byml;
using MSysROMSharp.Param;

namespace MSysEngineSharp.Game;

/// <summary>What of the game is ready while it starts (+0x30 of the object at 0x7104639a18). The bits are the exe's; the names are after the module that sets each.</summary>
[Flags] public enum GameBootFlags : uint
{
    None = 0, Actor = 1, RSDB = 2, UI = 4, Challenge = 8, GameUI = 0x10, Event = 0x20, GameTerrain = 0x40, GameData = 0x80,
}

/// <summary>The time rates of the game, in the order of the exe.</summary>
public enum TimeRateTarget { Default, Player, Camera, DeathTimer, PouchActor, Cloth }

/// <summary>What changes time rates, in the order of the exe: the index for <see cref="TimeRateMgr"/>.</summary>
public enum TimeRateReason
{
    HitStop, Guard, Bow, PreAvoid, Avoid, AvoidAttack, Scope, EventSlow1, EventSlow2, EventSlow3, EventSlow4, ReverseRecorder, GanondorfAvoid, DragonDarkness, RaumiGuard, ThinFilmBoardHit, Shattered,
}

/// <summary>TotK as the engine sees it (game::system::GameSystem). Called ZeldaGameSystem here to tell it from the engine's.</summary>
public class ZeldaGameSystem : GameSystem
{
    /// <summary>Modules are plugged in here, before <see cref="ModuleSystem.Prepare"/>.</summary>
    public GameModuleMgr ModuleMgr { get; init; } = new();
    public GameBootFlags BootFlags { get; private set; }

    /// <summary>0x7102841874.</summary>
    public override ModuleMgr? GetModuleMgr() { if (!_registered && MainSequence is { } s) { _registered = true; s.Register(this); } return ModuleMgr; }
    private bool _registered;
    /// <summary>Makes the game's own main sequence run. Set it before the modules are made. null: its nodes are stand-ins.</summary>
    public Sequence.MainSequence? MainSequence { get; init; }

    /// <summary>0x71010c28dc.</summary>
    public override void RegisterActorClasses() { if (System.Modules[ActorModule.Slot].Module is ActorModule { Actors: { } actors }) actors.RegisterClass("GameActor", (mgr, arg) => new GameActor(mgr, arg, ActorPlacement)); }
    /// <summary>What <see cref="GameActor"/> asks the map. Null: nothing is known about it.</summary>
    public IGameActorPlacement? ActorPlacement { get; set; }

    /// <summary>0x710109321c: the classes of scenes, that caches are cleared between them, and settings of modules that are not built.</summary>
    public override void Initialize() { if (System.Modules[SceneModule.Slot].Module is SceneModule scenes) scenes.ClearsCaches = true; MainSequence?.Attach(System); Missing("last settings"); }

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
    public override void CalcController(PauseInfo pause)
    {
        IsPlayerControllerPaused = pause.IsPaused("Custom_Controller_Player");
        bool skip = SkipControllers; SkipControllers = false; if (!skip) CalcControllers();
    }
    /// <summary>What the player's controller does is ignored (+0xd0: 2, else 1).</summary>
    public bool IsPlayerControllerPaused { get; private set; }
    /// <summary>Set: the controllers are not read in the next frame (+0xd4).</summary>
    public bool SkipControllers { get; set; }
    /// <summary>Before the sequence of the scene (0x710198d3f0): it sees the controllers even if the player's is paused, but they are read only once a frame.</summary>
    internal void CalcPausedControllers() { if (IsPlayerControllerPaused && !SkipControllers) { SkipControllers = true; CalcControllers(); } }
    /// <summary>Reads the controllers (sead::ControllerMgr, +0xb0).</summary>
    protected virtual void CalcControllers() => Missing("controllers");

    /// <summary>Classes of scenes, by the ClassName of the SceneParam. Any other name is a FormalScene, also that of the game's only scene, which is empty.</summary>
    public Dictionary<string, Func<SceneModule, Scene>> SceneClasses { get; } = [];
    /// <summary>What of a FormalScene calculates in which of three modules.</summary>
    public SceneJobs SceneJobs { get; }
    public ZeldaGameSystem() => SceneJobs = new(this);

    /// <summary>0x71010c5350. The exe has two more classes, for the developers: ParamViewerScene and RsdbViewerScene.</summary>
    public override Scene CreateScene(SceneModule sceneModule, GeneralFormatDocument sceneParam, EngineHeap heap)
    {
        string name = sceneParam.MergedWithDefaults["ClassName"]?.Value as string ?? ""; if (name is "ParamViewerScene" or "RsdbViewerScene" && !SceneClasses.ContainsKey(name)) Missing(name);
        return SceneClasses.TryGetValue(name, out var make) ? make(sceneModule) : new FormalScene(sceneModule, SceneJobs);
    }

    // GameRomConfigMgr::initialize (0x7100e7c10c): the file for the kind of rom, "NormalProduct"
    private ByamlNode? RomConfig => _romConfig ??= System.Resources.LoadGeneralFormat("System/GameRomConfig/NormalProduct.game__RomConfig.bgyml").MergedWithDefaults; private ByamlNode? _romConfig;
    public override string BootupScene => RomConfig?["BootupScene"]?.Value as string ?? "";
    public override bool UsesSceneSelector => RomConfig?["UseSceneSelector"]?.Value is true;
    /// <summary>0x710113dc24.</summary>
    public override object? CreateRSDBMgr(EngineHeap heap) { Missing("RSDB manager"); return null; }
    /// <summary>0x7101259b80: hit stop and the like.</summary>
    public override void PostInitializeModules(EngineHeap heap) =>
        System.TimeRates = new(CombinationTable.Load(System.Resources, TimeRateMgr.TableName), Enum.GetNames<TimeRateTarget>(), Enum.GetNames<TimeRateReason>());

    private void Missing(string what) => System.StandIns.Report($"GameSystem: {what}");
}
