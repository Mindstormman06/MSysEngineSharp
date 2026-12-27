using MSysEngineSharp.AI;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Systems;
using MSysROMSharp.Actor;
using MSysROMSharp.AI;

namespace MSysEngineSharp.Scenes;

/// <summary>Component 0 (engine::scene::component::SequenceComponent): the AI file that runs the scene, such as Sequence/FormalSequence.root.ainb.</summary>
public class SequenceComponent(Scene scene, SceneComponentInfo info, string path) : SceneComponent(scene, info, path)
{
    /// <summary>What a frame counts for where the exe does not take the time of the frame.</summary>
    private const float Second = 1 / 30f;
    private IReadOnlyList<AIFile> _files = []; private string _enter = "", _exit = ""; private bool _busy;

    /// <summary>The path of the AI file in the romfs. Empty: the scene has none.</summary>
    public string File { get; private set; } = "";
    /// <summary>+0xe0. There from <see cref="Start"/> on.</summary>
    public AIController? Controller { get; internal set; }
    /// <summary>+0xf0: it runs on a thread of its own, as often as it can, and the scene can't be left. The game does so while it loads.</summary>
    public bool CalculatesInBackground { get; internal set; }
    /// <summary>+0xf1: what <see cref="CalculatesInBackground"/> becomes after the next step. A node of the sequence sets it.</summary>
    public bool WantsBackground { get; set; }

    /// <summary>0x71011b7da0.</summary>
    protected internal override bool Initialize(EngineHeap heap)
    {
        if (LoadDocument(Path)?.MergedWithDefaults is not { } d) return false;
        string Text(string key) => d[key]?.Value as string ?? "";
        string file = Text("SequenceRef"); SetCommands(Text("EntryCommand"), Text("ExitCommand"));
        // the folder after "Work" is where modules are that name none
        var parts = file.Split('/', StringSplitOptions.RemoveEmptyEntries); int w = Array.IndexOf(parts, "Work"); string folder = w >= 0 && w + 1 < parts.Length ? parts[w + 1] : parts.LastOrDefault() ?? ""; if (folder.Length > 15) folder = folder[..15];
        string name = RuntimePath.AI(file)["AI/".Length..]; var rom = Scene.Module.System.Resources;
        (AIFile? File, bool Global) Load(string at) { at = rom.GetAIFilePath(at); return rom.GlobalAI.TryGetValue(at, out var g) ? (g, true) : (rom.Exists(at) ? new AIFile(rom.Load(at).Data) : null, false); }
        File = RuntimePath.Module(name, folder); if (Load(File).File is not { } root) return Missing(File);
        var modules = AIFile.LoadModules(name, root, m => Load(RuntimePath.Module(m.Name, m.Category.Length == 0 ? folder : m.Category)));
        if (modules.FirstOrDefault(m => m.File == null) is { } gone) return Missing(gone.Reference.Name);
        _files = [root, .. modules.Select(m => m.File!)]; return true;
    }
    internal void SetCommands(string enter, string exit) => (_enter, _exit) = (enter, exit);
    // the exe does not get further here
    private bool Missing(string file) { Scene.Module.System.StandIns.Report($"scene: the sequence's file {file} is missing"); return false; }

    /// <summary>0x71010e59e0.</summary>
    protected internal override void Start(in SceneArg arg)
    {
        if (_files.Count == 0) return;
        var s = Scene.Module.System; Controller = new(new() { Files = _files, Factory = Scene.Module.SequenceNodes?.Invoke(this), Random = s.Random, Report = s.StandIns.Report }); Begin();
    }
    internal void Begin() => Controller!.SetCommand(_enter);

    /// <summary>update (0x71024b47d8), with the time of the frame.</summary>
    protected internal override void Calc(ModuleCalcArg arg)
    {
        if (Controller == null) return;
        if (CalculatesInBackground) { if (!_busy) { _busy = true; Scene.Module.Background(CalcInBackground); } return; }
        Controller.Calc(arg.DeltaFrame, arg.DeltaTime); CalculatesInBackground = WantsBackground;
    }
    // 0x71024b4a60
    private void CalcInBackground() { if (CalculatesInBackground) Controller!.Calc(1, Second); CalculatesInBackground = WantsBackground; _busy = false; }

    /// <summary>runExitCommands (0x71024affe0).</summary>
    internal virtual void RunExitCommands()
    {
        if (_exit.Length == 0) { Controller?.LeaveAll(); return; }
        if (Controller != null) { Controller.SetCommand(_exit); Controller.Calc(1, Second); }
    }

    /// <summary>finalize (0x71024b4740): it runs on until all that the exit command started is done, and waits for a step in the background.</summary>
    protected internal override bool FinalizeComponent()
    {
        if (_busy) return false;
        if (Controller == null) return true;
        if (Controller.IsAllFinished()) { Controller.LeaveAll(); return true; }
        Controller.Calc(1, Second); return false;
    }
}
