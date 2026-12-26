using MSysEngineSharp.Frame;
using MSysEngineSharp.Systems;

namespace MSysEngineSharp.Modules;

/// <summary>
/// Where a game plugs into the engine (engine::module::GameSystem). The engine knows the game only through this. The exe has 10 methods: these 8 and two destructors.
/// </summary>
public abstract class GameSystem
{
    /// <summary>The system that this game runs in. Set before the first call.</summary>
    public ModuleSystem System { get; internal set; } = null!;

    /// <summary>getModuleMgr (+0x10). null: the engine makes its own <see cref="ModuleMgr"/>, with nothing but the engine's modules.</summary>
    public abstract ModuleMgr? GetModuleMgr();
    /// <summary>registerActorClasses (+0x18): after all modules had postWorkerPrepare, or at the very end if the actor module is the one that comes last.</summary>
    public abstract void RegisterActorClasses();
    /// <summary>initialize (+0x20): the last step of the startup.</summary>
    public abstract void Initialize();
    /// <summary>postPrepareModule (+0x28): right after the module in this slot was prepared.</summary>
    public abstract void PostPrepareModule(int slot);
    /// <summary>calcController (+0x30): once a frame, before the background jobs.</summary>
    public abstract void CalcController(PauseInfo pause);
    /// <summary>createScene (+0x38). Scenes are not built yet, so their types are open: null if the game has no such scene.</summary>
    public abstract object? CreateScene(IModule sceneModule, object scene, EngineHeap heap);
    /// <summary>createRSDBMgr (+0x40).</summary>
    public abstract object? CreateRSDBMgr(EngineHeap heap);
    /// <summary>postInitializeModules (+0x48): once all modules are through, before the job graphs of the graphics are made.</summary>
    public abstract void PostInitializeModules(EngineHeap heap);
}
