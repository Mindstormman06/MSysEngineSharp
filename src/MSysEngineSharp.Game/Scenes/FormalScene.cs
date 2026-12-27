using MSysEngineSharp.Modules;
using MSysEngineSharp.Scenes;

namespace MSysEngineSharp.Game.Scenes;

/// <summary>
/// The scene that TotK runs in (game::scene::FormalScene): 53 components on top of the two of the engine. It does not calculate most of them itself. It puts them in three lists
/// (<see cref="SceneJobs"/>), which three modules work through on three cores.
/// </summary>
public class FormalScene(SceneModule module, SceneJobs jobs) : Scene(module)
{
    /// <summary>The components of the game, from slot 2 on (0x7104391e10).</summary>
    public static IReadOnlyList<SceneComponentInfo> GameComponents { get; } = SceneComponentInfo.Load(typeof(FormalScene).Assembly, "GameSceneComponents-1.2.1.txt");
    private static readonly IReadOnlyList<SceneComponentInfo> All = [.. GameComponents, .. SceneComponentInfo.Engine];

    /// <summary>getComponentFactoryInfo (0x710280b1a8).</summary>
    protected override IReadOnlyList<SceneComponentInfo> ComponentInfos => All;

    // managers that live as long as the scene. They are not components
    private static readonly string[] Managers = ["UMiiConstructionMgr", "CookingMgr", "PouchMgr", "GameLodMgr", "TravelerMgr", "HorseInnMgr"];
    private void Missing(string what) => Module.System.StandIns.Report($"scene: {what}");

    /// <summary>0x7100cb73a0.</summary>
    protected internal override void Initialize(in SceneArg arg)
    {
        base.Initialize(arg); if (StartupMap.Length == 0) StartupMap = "MinimumField.bcett.byml";
        foreach (string m in Managers) Missing($"{m}::initialize");
        Missing("what ActorPresenceJudge knows of AreaCullingMgr");
    }
    /// <summary>0x7101166f90.</summary>
    protected internal override void Start(in SceneArg arg) { (Module.System.Game as ZeldaGameSystem)?.BeginPlacement(); base.Start(arg); }
    /// <summary>0x710198ef2c.</summary>
    protected internal override void Destroy()
    {
        foreach (string m in (string[])["AttentionMgr::onSceneDestroy", "PouchMgr::deleteInstance", "GameLodMgr::deleteInstance", "TravelerMgr::deleteInstance", "HorseInnMgr::deleteInstance", "TextureDataMgr::clearTextureCache", "UMiiConstructionMgr::destroyInstance"]) Missing(m);
        (Module.System.Game as ZeldaGameSystem)?.EndPlacement();
        base.Destroy();
    }

    /// <summary>
    /// executeEventBancChangePause (0x710198e928): an event tells that it changes the map (engine::event calls it back, 0x6db8cde8). If the save says so (0xf96989b6), the pause for that counts from here on.
    /// </summary>
    /// <param name="changes">What the event tells.</param>
    public void OnEventMapChange(bool changes)
    {
        if (!changes || ((Module.System.Modules[GameData.GameDataModule.Slot].Module as GameData.GameDataModule)?.Manager)?.TryGetDirect(GameData.GameDataType.Bool, 0xf96989b6, out bool on) != true || !on) return;
        Module.System.PauseMgr.Request(0x95dfb2f7); Module.System.PauseMgr.ProcessRequests();
    }
    /// <summary>finalize (0x710198ee30): once the sequence is finished, the judge does not know the maps of this scene any more.</summary>
    protected internal override void FinalizeScene()
    {
        if (Sequence?.Controller?.IsAllFinished() != false && (Module.System.Game as ZeldaGameSystem)?.PresenceJudge is { } judge) { judge.Maps = null; judge.Culling = null; }
        base.FinalizeScene();
    }

    /// <summary>0x7102809fd4: says which component calculates where. Three do it here and now.</summary>
    protected internal override void Calc(ModuleCalcArg arg)
    {
        if (IsLeaving) return;
        jobs.Clear(this);
        foreach (int k in Calculating(arg))
        {
            switch (k)
            {
                case 3 or 6 or 7: Components[k]!.Calc(arg); break;
                case 10 or 15 or 18 or 22 or 30 or 43 or 47: jobs.Add(0, (byte)k); break;
                case 0 or 2 or 8 or 21 or 37 or 42: jobs.Add(1, (byte)k); break;
                default: jobs.Add(2, (byte)k); break;
            }
        }
        jobs.Add(1, SceneJobs.PouchMgr); jobs.Add(2, SceneJobs.TravelerMgr);
        Missing("reports of too little memory, and what is given back then");
    }
}

/// <summary>
/// What of the scene calculates in this frame (game::scene::SceneModuleMain, +0x1c to +0x68). The modules 74, 75 and 76 each take what nobody has taken yet: the first one the first list
/// from start to end, the second one the second list, and after that each one component after another of the third list.
/// </summary>
public sealed class SceneJobs(ZeldaGameSystem game)
{
    /// <summary>In the lists next to components: PouchMgr::calc and TravelerMgr::calc.</summary>
    public const byte PouchMgr = 0x37, TravelerMgr = 0x38;
    private static readonly int[] Room = [8, 8, 57];
    private readonly List<byte>[] _lists = [[], [], []]; private int _taken; private Scene? _scene;

    public IReadOnlyList<byte> this[int list] => _lists[list];
    internal void Clear(Scene scene) { foreach (var l in _lists) l.Clear(); _taken = 0; _scene = scene; }
    // the exe starts again at the first place if a list is full. That never happens: it has room for all that can come
    internal void Add(int list, byte what) { if (_lists[list].Count < Room[list]) _lists[list].Add(what); }

    /// <summary>calc of the three modules (0x710198d3f0, 0x7100cd1944).</summary>
    internal void Run(ModuleCalcArg arg)
    {
        int n = _taken++;
        if (n == 0) { foreach (byte k in _lists[0]) Calc(k, arg); n = _taken++; }
        if (n == 1) { foreach (byte k in _lists[1]) Calc(k, arg); n = _taken++; }
        for (; n - 2 < _lists[2].Count; n = _taken++) Calc(_lists[2][n - 2], arg);
    }

    private void Calc(byte k, ModuleCalcArg arg)
    {
        if (k == PouchMgr) { game.System.StandIns.Report("scene: PouchMgr::calc"); return; }
        if (k == TravelerMgr) { game.System.StandIns.Report("scene: TravelerMgr::calc"); return; }
        if (k == 0) game.CalcPausedControllers();
        _scene!.Components[k]!.Calc(arg);
    }
}

/// <summary>Slots 74 (game::scene::SceneModuleMain), 75 and 76 (SceneModuleSub).</summary>
public sealed class SceneJobsModule(ModuleSystem system, ModuleInfo info) : StandInModule(system, info)
{
    public override void Calc(ModuleCalcArg arg) { if (System.Game is ZeldaGameSystem game) game.SceneJobs.Run(arg); }
}
