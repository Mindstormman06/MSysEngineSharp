using MSysEngineSharp.Modules;
using MSysROMSharp.Param;

namespace MSysEngineSharp.Scenes;

/// <summary>
/// One scene of the game with its components (engine::scene::IScene). By itself it is the scene without parameters, which is there when nothing else is.
/// Loading makes the components, on a thread of its own; <see cref="Start"/> and everything after it is on the main thread.
/// </summary>
public class Scene(SceneModule module)
{
    /// <summary>"Custom_Sequence": while it is paused, component 0 does not calculate and scenes do not change.</summary>
    internal const uint SequencePause = 0xb18ee279;
    private const byte NoOwner = 0xff;
    private SceneComponent?[] _slots = []; private byte[] _owner = []; private bool[] _initialized = [], _leaving = []; private readonly bool[][] _draws = [[], [], [], []];

    public SceneModule Module { get; } = module;
    /// <summary>+0x08: the SceneParam. null: there is none, so there are no components.</summary>
    public GeneralFormatDocument? Document { get; private set; }
    /// <summary>+0x130: the map file that it starts with. Empty: the scene names none.</summary>
    public string StartupMap { get; protected set; } = "";
    /// <summary>+0x1c0, bit 0.</summary>
    public bool IsLeaving { get; private set; }
    /// <summary>By slot. A component can be in more than one.</summary>
    public IReadOnlyList<SceneComponent?> Components => _slots;
    public T? GetComponent<T>() where T : SceneComponent => _slots.OfType<T>().FirstOrDefault();
    public SequenceComponent? Sequence => _slots.Length > 0 ? _slots[0] as SequenceComponent : null;

    /// <summary>getComponentFactoryInfo (+0x70): what the class has, in the order in which it is made.</summary>
    protected virtual IReadOnlyList<SceneComponentInfo> ComponentInfos => SceneComponentInfo.Engine;

    /// <summary>initialize (+0x20, 0x7100cb8014). Nothing happens without parameters.</summary>
    protected internal virtual void Initialize(in SceneArg arg)
    {
        if (arg.Document == null) return;
        Document = arg.Document; Module.System.StandIns.Report("scene: BlackboardAccessor");
        var infos = ComponentInfos; int n = infos.Count; _slots = new SceneComponent?[n]; _owner = new byte[n]; Array.Fill(_owner, NoOwner); _initialized = new bool[n]; _leaving = new bool[n]; for (int k = 0; k < 4; k++) _draws[k] = new bool[n];
        var files = Document.MergedWithDefaults["Components"]; string File(string key) => files?[key]?.Value as string ?? "";
        StartupMap = File("StartupMap");
        // createComponents (0x7100cb89b4)
        foreach (var info in infos)
        {
            if (_slots[info.Index] != null || !info.IsMade) continue;
            string path = File(info.Key); if (path.Length == 0) { if (info.DefaultFile == null) { _owner[info.Index] = (byte)info.Index; continue; } path = info.DefaultFile; }
            var c = Module.CreateComponent(this, info, path); _owner[info.Index] = (byte)info.Index; if (c == null) continue;
            _slots[info.Index] = c;
            // initializeComponent (0x7100cb8e88)
            c.Initialize(arg.Heap); for (int k = 0; k < 4; k++) _draws[k][info.Index] = c.Draws((SceneDraw)k);
            _initialized[info.Index] = true;
        }
    }

    // each component once, in the order of the slots
    private IEnumerable<int> Owned() { for (int k = 0; k < _slots.Length; k++) if (_slots[k] != null && _owner[k] == k) yield return k; }

    /// <summary>start (+0x28, 0x710116711c).</summary>
    protected internal virtual void Start(in SceneArg arg) { foreach (int k in Owned()) _slots[k]!.Start(arg); }

    /// <summary>calc (+0x30, 0x710198dda0).</summary>
    protected internal virtual void Calc(ModuleCalcArg arg) { if (!IsLeaving) foreach (int k in Calculating(arg)) _slots[k]!.Calc(arg); }

    /// <summary>The slots whose components calculate in this frame. Those that wait to be gone are asked once more here.</summary>
    protected IEnumerable<int> Calculating(ModuleCalcArg arg)
    {
        foreach (int k in Owned())
        {
            if (_leaving[k]) { if (_slots[k]!.FinalizeComponent()) Remove(k); }
            else if (_initialized[k] && (k != 0 || !arg.Pause.IsPaused(SequencePause))) yield return k;
        }
    }
    private void Remove(int k) { var c = _slots[k]!; c.Dispose(); for (int i = 0; i < _slots.Length; i++) if (_owner[i] == _owner[k]) _slots[i] = null; _leaving[k] = _initialized[k] = false; }

    /// <summary>isLeavable (+0x38, 0x710198ee04): not while the sequence calculates in the background.</summary>
    protected internal virtual bool IsLeavable() => Sequence is not { CalculatesInBackground: true };
    /// <summary>leave (+0x40, 0x7101161b34).</summary>
    protected internal virtual void Leave() { IsLeaving = true; Sequence?.RunExitCommands(); Module.System.StandIns.Report("scene: GraphicsModule::onLeaveScene"); }
    /// <summary>isFinalized (+0x48, 0x710198e008): all components are gone.</summary>
    protected internal virtual bool IsFinalized() => _slots.All(c => c == null);
    /// <summary>finalize (+0x50, 0x710198eea4): once a frame until all are gone. The sequence is first; the others wait for it.</summary>
    protected internal virtual void FinalizeScene()
    {
        if (_slots.Length == 0 || !Destroy(0)) return;
        foreach (int k in Owned()) Destroy(k);
    }
    // destroyComponents (0x71024b007c)
    private bool Destroy(int k)
    {
        if (_owner[k] == NoOwner || _slots[k = _owner[k]] is not { } c) return true;
        if (!c.FinalizeComponent()) { _leaving[k] = true; return false; }
        Remove(k); return true;
    }
    /// <summary>destroy (+0x58, 0x7101068b40): the last thing before the scene is gone.</summary>
    protected internal virtual void Destroy() => Module.System.StandIns.Report("scene: GraphicsModule::onDestroyScene");

    /// <summary>drawTool2D and three more (0x71024b0618, 0x71024b06e0, 0x7100c0f180, 0x7100bf8e3c): the scene, then its components.</summary>
    internal void DrawAll(SceneDraw what, object renderInfo) { Draw(what, renderInfo); foreach (int k in Owned()) if (_initialized[k] && !_leaving[k] && _draws[(int)what][k]) _slots[k]!.Draw(what, renderInfo); }
    /// <summary>+0x78 to +0x90. No scene of the game draws by itself.</summary>
    protected virtual void Draw(SceneDraw what, object renderInfo) { }
}
