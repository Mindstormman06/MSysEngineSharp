using MSysROMSharp;
using MSysROMSharp.FileSystem;
using MSysROMSharp.Banc;
using MSysEngineSharp.Actors;

namespace MSysEngineSharp.Maps;

/// <summary>Bits 0 to 2 of +0x2d8. Ready is also what an entity is that has nothing.</summary>
public enum MapState { Ready = 0, Requested = 1, Loading = 2, /// <summary>Its file is there, and the thread makes its PreActors next.</summary>
    ToBuild = 3, Building = 4, Unloading = 5 }

/// <summary>What became of the file of a map.</summary>
public enum MapFileState { Pending, Ready, /// <summary>There is no such file. The exe goes on as if the map were empty.</summary>
    Missing }

/// <summary>
/// The place for one map file (engine::banc::BancEntity, 0x2e0 bytes). The game has a number for each file that it may load, see <see cref="BancScene"/>.
/// </summary>
public sealed class BancEntity
{
    /// <summary>The number of a set that is none.</summary>
    public const int NoSet = int.MinValue;
    internal BancEntity(int index) => Index = index;

    public int Index { get; }
    /// <summary>+0x2d8, and in its bits 3 to 5 how far unloading is, in bits 6 and 7 what happens to its actors (<see cref="BancMgr.JudgeActors"/>).</summary>
    public MapState State { get; internal set; } public int Step { get; internal set; } public int Reason { get; internal set; }
    /// <summary>+0, bit 1: a file was asked for. It stays so until the entity is given back.</summary>
    public bool IsBound { get; internal set; }
    /// <summary>As the game asked for it, "Work/Banc/Scene/….bcett.json".</summary>
    public string Path { get; internal set; } = "";
    /// <summary>+0x248: where the map stands. Null: as it is.</summary>
    public Matrix34? Transform { get; internal set; }
    /// <summary>+0x278: the <see cref="PreActorSet"/> of its actors.</summary>
    public int Set { get; internal set; } = NoSet;
    /// <summary>+0x27c: which sets it can have, if it takes a free one.</summary>
    public int Kind { get; internal set; }
    /// <summary>+0x280: it shares a set that is there all the time, and is not unloaded alone.</summary>
    public bool IsFixed { get; internal set; }
    /// <summary>+0x281: only its placement groups are made, no actors.</summary>
    public bool OnlyGroups { get; internal set; }
    /// <summary>Null: it is not loaded, or there is no such file.</summary>
    public BancFile? File { get; internal set; }
    internal BancFile? Loaded;
    /// <summary>+0x298: its PreActors by the number that the map gives them.</summary>
    public IReadOnlyDictionary<ulong, PreActor> PreActors => Actors; internal readonly Dictionary<ulong, PreActor> Actors = [];
    /// <summary>+0x290: the first and the last one in the set. (-1, -1): none.</summary>
    public (int First, int Last) Range { get; internal set; } = (-1, -1);
    /// <summary>+0x288: the first of its AI groups in the set, and the one after the last. They are made one pass before the actors.</summary>
    public (int First, int End) AIGroups { get; internal set; } = (-1, -1);

    /// <summary>isEntityLoaded (0x7101956258).</summary>
    public bool IsLoaded => State == MapState.Ready && IsBound;
    /// <summary>isEntityNotInLoad (0x7101957258).</summary>
    public bool IsFree => State == MapState.Ready && !IsBound;
    /// <summary>State 1 to 5: asked for, or on the way out.</summary>
    public bool IsBusy => State != MapState.Ready;
    /// <summary>State 1 to 4 (checkBancEntityAvailable, 0x7101955ea8, is 1).</summary>
    public bool IsLoading => State is >= MapState.Requested and <= MapState.Building;

    // onDestroy_ (0x7100b1e508). OnlyGroups stays as it was; the next request sets it
    internal void Destroy() { State = MapState.Ready; Step = Reason = 0; IsBound = IsFixed = false; Path = ""; Transform = null; Set = NoSet; Kind = 0; File = Loaded = null; Actors.Clear(); Range = AIGroups = (-1, -1); }
    public override string ToString() => $"{Index} {State} {Path}";
}

/// <summary>Where the files of the maps come from.</summary>
public interface IMapFiles
{
    /// <summary>A map is asked for. False: it cannot be, and the request comes to nothing.</summary>
    bool Begin(BancEntity map) => true;
    /// <summary>Asked for in each frame until the file is there.</summary>
    MapFileState Poll(BancEntity map, out BancFile? file);
}

/// <summary>Maps of a romfs. Reading takes no frames here: a file is there when it is asked for the next time.</summary>
public sealed class RomfsMapFiles(ResourceSystem resources) : IMapFiles
{
    public MapFileState Poll(BancEntity map, out BancFile? file)
    {
        file = null; string path = BancPath.ToResource(map.Path); if (!resources.Exists(path)) return MapFileState.Missing;
        file = resources.LoadBanc(path, map.Transform); return MapFileState.Ready;
    }
}

/// <summary>What the game does with the maps that the engine builds (the functions in the settings of the module).</summary>
public interface IMapGame
{
    /// <summary>InitPreActorMapData: what the game takes from the map into the PreActor.</summary>
    void Fill(BancEntity map, BancActor actor, PreActor preActor) { }
    /// <summary>ActorAIGroup::create. Its members come later.</summary>
    ActorAIGroup CreateGroup(BancEntity map, BancAIGroup group, int index) => new(map.Set, index) { Hash = group.Hash };
    /// <summary>All of the map is there.</summary>
    void OnBuilt(BancEntity map) { }
}
