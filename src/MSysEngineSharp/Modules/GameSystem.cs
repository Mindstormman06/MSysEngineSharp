using MSysEngineSharp.Frame;
using MSysEngineSharp.Scenes;
using MSysEngineSharp.Systems;
using MSysROMSharp.Param;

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
    /// <summary>createScene (+0x38): on the thread that loads the scene.</summary>
    public abstract Scene CreateScene(SceneModule sceneModule, GeneralFormatDocument sceneParam, EngineHeap heap);
    /// <summary>RomConfigMgr+0x08: the SceneParam of the first scene. Empty: none.</summary>
    public virtual string BootupScene => "";
    /// <summary>RomConfigMgr+0x118: a menu for the developers that asks for the first scene.</summary>
    public virtual bool UsesSceneSelector => false;
    /// <summary>createRSDBMgr (+0x40).</summary>
    public abstract object? CreateRSDBMgr(EngineHeap heap);
    /// <summary>postInitializeModules (+0x48): once all modules are through, before the job graphs of the graphics are made.</summary>
    public abstract void PostInitializeModules(EngineHeap heap);
}
