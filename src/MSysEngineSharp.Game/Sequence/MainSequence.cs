using System.Numerics;
using MSysEngineSharp.AI;
using MSysEngineSharp.Game.Actors;
using MSysEngineSharp.Game.Maps;
using MSysEngineSharp.GameData;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Scenes;
using MSysROMSharp.AI;
using MSysROMSharp.Banc;

namespace MSysEngineSharp.Game.Sequence;

/// <summary>
/// Runs the game's own main sequence (Sequence/FormalSequence.root.ainb): what its nodes work with. Give it to <see cref="ZeldaGameSystem.MainSequence"/> before the modules are made.
/// Without it, all nodes of the sequence are stand-ins.
/// </summary>
public sealed class MainSequence(SequenceInputs inputs)
{
    private readonly Dictionary<SequenceComponent, SequenceNodes> _nodes = []; private Screens? _screens;

    public SequenceInputs Inputs { get; } = inputs;
    public SequenceEvents Events { get; } = new(inputs);
    public ModuleSystem System { get; private set; } = null!;
    /// <summary>The menus.</summary>
    public Screens Screens => _screens ??= new(System);
    /// <summary>The map that is loaded (+0x28 of BancModule, 0x710462fce0). null: none.</summary>
    public BancScene? Map { get; internal set; }
    /// <summary>Its GameBancParam, "Work/Banc/GameBancParam/MainField.game__banc__GameBancParam.gyml".</summary>
    public string MapPath { get; internal set; } = "";
    /// <summary>Where the player can begin on maps of their own.</summary>
    public StartPlaces StartPlaces => _startPlaces ??= new(System.Resources); private StartPlaces? _startPlaces;
    /// <summary>Around which place the map loads (the first of the traversers' bases).</summary>
    public Vector3 TraverseBasePos { get => Judge is { } j ? j.GetPosition(0) ?? new(float.NaN) : _base; internal set { _base = value; Judge?.SetPosition(0, value); } } private Vector3 _base;
    internal ActorPresenceJudge? Judge => (System?.Game as ZeldaGameSystem)?.PresenceJudge;
    /// <summary>+0x1c0 of the scene, bit 4: the sequence has finished starting.</summary>
    public bool IsInitializeEnd { get; internal set; }
    /// <summary>+0x14c of AutoSaveMgr, bit 3.</summary>
    public bool IsAutoSaveValid { get; internal set; }

    /// <summary>A node with a name began. For tests and to see how far the sequence is.</summary>
    public event Action<SequenceNode>? NodeEntered;
    internal void Entered(SequenceNode node) => NodeEntered?.Invoke(node);

    internal GameDataMgr? Data => (System.Modules[GameDataModule.Slot].Module as GameDataModule)?.Manager;

    // the parts of three modules that the sequence can't do without: events, unloading menus, menus
    internal void Register(ZeldaGameSystem game)
    {
        var f = game.ModuleMgr.Factories;
        f[18] = (s, i) => new Part(s, i, a => Events.Calc(a.DeltaFrame)); f[45] = (s, i) => new Part(s, i, _ => Screens.CalcUnload());
        f[46] = (s, i) => new Part(s, i, a => { if (!a.Pause.IsPaused(PauseOfScreens)) Screens.Update(a.DeltaFrame, Data); });
    }
    private const uint PauseOfScreens = 0x41a318b6;
    internal void Attach(ModuleSystem system) { System = system; if (system.Modules[SceneModule.Slot].Module is SceneModule m) m.SequenceNodes = Nodes; }
    private IAINodeFactory Nodes(SequenceComponent c) => _nodes.TryGetValue(c, out var n) ? n : _nodes[c] = new(this, c);

    private sealed class Part(ModuleSystem system, ModuleInfo info, Action<ModuleCalcArg> calc) : StandInModule(system, info) { public override void Calc(ModuleCalcArg arg) { base.Calc(arg); calc(arg); } }
}
