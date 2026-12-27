using System.Reflection;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Systems;
using MSysROMSharp.Param;

namespace MSysEngineSharp.Scenes;

/// <summary>What a scene or a component of it draws.</summary>
public enum SceneDraw { Tool2D, Tool2DSuper, Opa3D, Xlu3D }

/// <summary>A component that scenes of a class have.</summary>
/// <param name="Index">Its slot.</param>
/// <param name="Key">What names its file in the Components of the SceneParam.</param>
/// <param name="Name">What the component is called.</param>
/// <param name="IsMade">False: it is only in the list.</param>
/// <param name="DefaultFile">What it takes if the scene names no file. Empty: nothing. null: then it is not made.</param>
/// <param name="MethodTable">In the exe.</param>
/// <param name="Methods">Those that do something in the exe.</param>
public sealed record SceneComponentInfo(int Index, string Key, string Name, bool IsMade, string? DefaultFile, ulong MethodTable, IReadOnlySet<string> Methods)
{
    /// <summary>Those that every scene can have (0x710460c878).</summary>
    public static IReadOnlyList<SceneComponentInfo> Engine { get; } = Load(typeof(SceneComponentInfo).Assembly, "SceneComponents-1.2.1.txt");

    public static IReadOnlyList<SceneComponentInfo> Load(Assembly assembly, string name) => [.. ModuleTable.Lines(assembly, name).Select(c =>
        new SceneComponentInfo(int.Parse(c[0]), c[1], c[2], c[3] == "1", c[4] switch { "-" => "", "none" => null, var f => f }, Convert.ToUInt64(c[5], 16), c[6].Split(',').ToHashSet()))];
}

/// <summary>What components and scenes get when they are made and started.</summary>
/// <param name="Heap">The heap of the scene.</param>
/// <param name="Document">The SceneParam. null: the scene has none.</param>
public readonly record struct SceneArg(EngineHeap Heap, GeneralFormatDocument? Document);

/// <summary>
/// A part of a scene that lives as long as it does (engine::scene::component::ISceneComponent). Methods with a body here do nothing in the exe either, unless a component has its own.
/// </summary>
public abstract class SceneComponent(Scene scene, SceneComponentInfo info, string path)
{
    public Scene Scene { get; } = scene;
    public SceneComponentInfo Info { get; } = info;
    /// <summary>+0x08: its parameter file. Empty: it has none.</summary>
    public string Path { get; } = path;

    /// <summary>+0x20. The scene goes on whatever the answer is.</summary>
    protected internal virtual bool Initialize(EngineHeap heap) => true;
    /// <summary>+0x28: on the main thread, once the whole scene is loaded.</summary>
    protected internal virtual void Start(in SceneArg arg) { }
    /// <summary>+0x30. False: not yet, ask again in the next frame.</summary>
    protected internal virtual bool FinalizeComponent() => true;
    /// <summary>+0x18: it is gone.</summary>
    protected internal virtual void Dispose() { }
    /// <summary>+0x38: once a frame.</summary>
    protected internal virtual void Calc(ModuleCalcArg arg) { }
    /// <summary>+0x78 to +0x90: asked once, after <see cref="Initialize"/>.</summary>
    protected internal virtual bool Draws(SceneDraw what) => false;
    /// <summary>+0x58 to +0x70. The argument is an agl::lyr::RenderInfo, which belongs to the library that draws.</summary>
    protected internal virtual void Draw(SceneDraw what, object renderInfo) { }

    /// <summary>The parameter document with this path, or null.</summary>
    protected GeneralFormatDocument? LoadDocument(string path) => Scene.Module.LoadDocument(path);
}

/// <summary>A component without a library behind it: it holds its parameters and notes each call that does something in the exe.</summary>
public sealed class StandInSceneComponent(Scene scene, SceneComponentInfo info, string path) : SceneComponent(scene, info, path)
{
    /// <summary>Its parameters. null: it has no file.</summary>
    public GeneralFormatDocument? Document { get; private set; }
    private static readonly string[] DrawNames = ["drawTool2D", "drawTool2DSuper", "draw3DOpa", "draw3DXlu"];
    private void Use(string method) { if (Info.Methods.Contains(method)) Scene.Module.System.StandIns.Report($"scene: component {Info.Index} \"{Info.Name}\": {method}"); }

    protected internal override bool Initialize(EngineHeap heap) { if (Path.Length != 0) Document = LoadDocument(Path); Use("initialize"); return true; }
    protected internal override void Start(in SceneArg arg) => Use("start");
    protected internal override bool FinalizeComponent() { Use("finalize"); return true; }
    protected internal override void Calc(ModuleCalcArg arg) => Use("calc");
    protected internal override bool Draws(SceneDraw what) => Info.Methods.Contains(DrawNames[(int)what]);
    protected internal override void Draw(SceneDraw what, object renderInfo) => Use(DrawNames[(int)what]);
}
