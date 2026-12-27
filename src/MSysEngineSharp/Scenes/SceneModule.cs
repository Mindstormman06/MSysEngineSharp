using MSysEngineSharp.AI;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Systems;
using MSysROMSharp;
using MSysROMSharp.Param;

namespace MSysEngineSharp.Scenes;

/// <summary>
/// Slot 12 (engine::scene::SceneModule): has the scene that is running, and changes it. A change goes: ask the scene whether it can be left, leave it, finalize it over some frames,
/// destroy it and its heap, load the new one on a thread of its own, start it, calculate it.
/// </summary>
public class SceneModule(ModuleSystem system, ModuleInfo info) : StandInModule(system, info), IModule
{
    public const int Slot = 12;
    private readonly Queue<Action> _work = new(); private bool _bootRequested, _changeRequested, _loading;

    /// <summary>+0x1e8. While it loads, nobody but the loading itself sees it, see <see cref="CurrentScene"/>.</summary>
    internal Scene? Current { get; private set; }
    /// <summary>getCurrentScene (0x7100cdc904): null while it loads.</summary>
    public Scene? CurrentScene => _loading ? null : Current;
    /// <summary>+0x1f0: the scene that is on its way out.</summary>
    public Scene? LeavingScene { get; private set; }
    /// <summary>+0x308: the SceneParam of the scene, such as "Scene/FormalScene". Empty at the start: a scene without anything.</summary>
    public string CurrentName { get; private set; } = "";
    /// <summary>+0x1f8: what comes next. Empty: nothing.</summary>
    public string NextName { get; private set; } = "";
    /// <summary>+0x468, bit 1.</summary>
    public bool IsChangeRequested => _changeRequested;
    /// <summary>+0x468, bit 3: the scene that was asked for is the one that is there.</summary>
    public bool IsSameScene { get; private set; }
    /// <summary>+0x468, bit 5: from the end of the old scene to the start of the new one.</summary>
    public bool IsLoading => _loading;
    /// <summary>+0x1e0.</summary>
    public EngineHeap? SceneHeap { get; private set; }
    /// <summary>+0x420.</summary>
    public GeneralFormatDocument? Document { get; private set; }
    /// <summary>+0x468, bit 2: files that nobody holds are given back after each scene. TotK sets it.</summary>
    public bool ClearsCaches { get; set; }

    /// <summary>What components are made of, by their names. The others are stand-ins. null as an answer: it is not made.</summary>
    public Dictionary<string, Func<Scene, SceneComponentInfo, string, SceneComponent?>> ComponentFactories { get; } = new() { ["Sequence"] = (s, i, p) => new SequenceComponent(s, i, p) };
    /// <summary>The nodes with a name for the sequences of scenes. null: all of them are stand-ins.</summary>
    public Func<SequenceComponent, IAINodeFactory>? SequenceNodes { get; set; }

    /// <summary>0x71047284a0: before the old scene is destroyed. All must say yes, and all are asked in each frame.</summary>
    public List<Func<bool>> CanDestroy { get; } = [];
    /// <summary>engine::scene::sSceneChangeCallbackList: the old scene is gone, and the new one begins to load.</summary>
    public event Action? SceneChanged;
    /// <summary>0x7104728450 and 0x71047284e8.</summary>
    public event Action<EngineHeap>? SceneHeapCreated; public event Action? SceneHeapDestroyed;

    /// <summary>prepare_ (0x710116d5f4): there is a scene from the start on, the one without anything.</summary>
    public override void Prepare(PrepareArg arg)
    {
        if (arg.Settings?.TryGetNumber(0x20, 1, out uint packs) == true && packs != 0) System.StandIns.Report("scene: a pack for each scene (Pack/<name>.pack)");       // not in TotK
        Current = new(this); Current.Initialize(new(new("Scene", 0), null)); _bootRequested = System.Game.BootupScene.Length != 0; if (System.Game.UsesSceneSelector) System.StandIns.Report("scene: SceneSelector");
        System.BetweenFrames += RunWork;
    }
    /// <summary>preloadPrepare_ (0x7101133c64) and postWorkerPrepare_ (0x7101109460) make SceneLowPriorityThread and get it going.</summary>
    public override void PreloadPrepare(PrepareArg arg) { }
    public override void PostWorkerPrepare(PrepareArg arg) { }

    // SceneLowPriorityThread, and the thread on which a sequence runs in the background
    internal bool IsWorking => _work.Count != 0;
    internal void Background(Action work) => _work.Enqueue(work);
    internal void RunWork() { for (int n = _work.Count; n > 0; n--) _work.Dequeue()(); }

    /// <summary>requestChangeScene (0x7100938468).</summary>
    /// <param name="name">Its SceneParam, "Work/Scene/FormalScene.engine__scene__SceneParam.gyml".</param>
    /// <returns>False: a change is under way already.</returns>
    public bool RequestChangeScene(string name)
    {
        if (_changeRequested || LeavingScene != null) return false;
        NextName = SceneName(name); _changeRequested = true; IsSameScene = NextName == CurrentName; return true;
    }
    /// <summary>engine::util::removeExtension (0x71024b2278): "Work/Scene/FormalScene.engine__scene__SceneParam.gyml" becomes "Scene/FormalScene". A name without two extensions stays.</summary>
    internal static string SceneName(string path)
    {
        string s = path.StartsWith("Work/", StringComparison.Ordinal) ? path[5..] : path; int d = s.LastIndexOf('.'); if (d > 0) d = s.LastIndexOf('.', d - 1); return d > 0 ? s[..d] : path;
    }

    /// <summary>calc (0x71009370e8).</summary>
    public override void Calc(ModuleCalcArg arg)
    {
        if (_bootRequested) { if (System.Game.BootupScene.Length != 0) RequestChangeScene(System.Game.BootupScene); _bootRequested = false; }
        bool paused = arg.Pause.IsPaused(Scene.SequencePause);
        if (_changeRequested && !paused && Current?.IsLeavable() != false && !_loading) { (LeavingScene, Current) = (Current, null); LeavingScene!.Leave(); _changeRequested = false; }
        if (Current != null)
        {
            if (_loading && !IsWorking) { Current.Start(new(SceneHeap!, Document)); _loading = IsSameScene = false; }
            if (!_loading) Current.Calc(arg);
        }
        if (LeavingScene == null || paused) return;
        bool done = LeavingScene.IsFinalized(); if (!done) LeavingScene.FinalizeScene();
        foreach (var f in CanDestroy) done &= f();
        if (!done) return;
        Document = null; LeavingScene.Destroy(); LeavingScene = null;
        if (SceneHeap != null) { SceneHeapDestroyed?.Invoke(); SceneHeap.Destroy(); SceneHeap = null; }
        if (ClearsCaches) System.Resources.ClearArchiveCache();
        (CurrentName, NextName) = (NextName, ""); _loading = true; SceneChanged?.Invoke(); _work.Enqueue(LoadScene);
    }

    /// <summary>loadScene (0x71011ec7e0).</summary>
    private void LoadScene()
    {
        if (CurrentName.Length != 0) Document = LoadDocument($"Work/{CurrentName}.engine__scene__SceneParam.gyml");
        SceneHeap = new(CurrentName, 0); SceneHeapCreated?.Invoke(SceneHeap); var arg = new SceneArg(SceneHeap, Document);
        Current = Document == null ? new(this) : System.Game.CreateScene(this, Document, SceneHeap); Current.Initialize(arg);
    }

    internal SceneComponent? CreateComponent(Scene scene, SceneComponentInfo info, string path) => ComponentFactories.TryGetValue(info.Name, out var make) ? make(scene, info, path) : new StandInSceneComponent(scene, info, path);
    internal virtual GeneralFormatDocument? LoadDocument(string path) { try { return System.Resources.LoadGeneralFormat(path); } catch (ResourceNotFoundException) { return null; } }

    private void Draw(SceneDraw what, object renderInfo) => CurrentScene?.DrawAll(what, renderInfo);
    public override void DrawTool2D(object renderInfo) => Draw(SceneDraw.Tool2D, renderInfo);
    public override void DrawTool2DSuper(object renderInfo) => Draw(SceneDraw.Tool2DSuper, renderInfo);
    public override void Draw3DOpa(object renderInfo) => Draw(SceneDraw.Opa3D, renderInfo);
    public override void Draw3DXlu(object renderInfo) => Draw(SceneDraw.Xlu3D, renderInfo);
}
