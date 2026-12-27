using System.Numerics;
using MSysROMSharp.Banc;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Game.Actors;
using MSysEngineSharp.Maps;

namespace MSysEngineSharp.Game.Maps;

/// <summary>How far the loading of a scene is (getLoadStatus, 0x7100e64228): how many maps are there, how many are being built, and how many belong to the place.</summary>
public readonly record struct MapProgress(int Fixed, int FixedBuilding, int FixedAll, int Moving, int MovingBuilding, int MovingAll);

/// <summary>Whether the body of an actor may move (getActorPhysicsPauseStatus, 0x7100826de0), with the numbers of the exe. The names are by when it gives each.</summary>
public enum BodyPause
{
    None = 0, /// <summary>The field changes.</summary>
    FieldChanges = 1, /// <summary>There is no ground of a map at the place.</summary>
    NoGround = 3, /// <summary>The collision of the map that it is from is missing.</summary>
    OwnMapMissing = 4, /// <summary>The same for an actor of an island or a cave.</summary>
    OwnPlaceMissing = 5, /// <summary>It is in the other field, or in a cave whose collision was not asked for.</summary>
    Elsewhere = 6
}

/// <summary>What <see cref="BancLoadMgr.GetBodyPause"/> asks the StaticCompoundBodyMgr (component 9), which looks after the collision of the maps.</summary>
public interface IMapBodies
{
    /// <summary>isUnitLoaded, by a name as "Cave/…" or "Sky/…".</summary>
    bool IsUnitLoaded(string name);
    /// <summary>isStaticCompoundLoaded, for the body that the actor has in its map (+0xa8).</summary>
    bool IsLoadedFor(PreActor actor);
    /// <summary>isContainedByValidStaticCompound. The caves are those that the place is in.</summary>
    bool IsCovered(Vector3 at, IReadOnlyList<string> caves);
    /// <summary>+0xb61, which unloadCastleAndCaveStaticCompounds sets.</summary>
    bool HasLeftField { get; }
}

public sealed partial class BancLoadMgr
{
    /// <summary>isInsideDeepHole (0x710195827c): the place is in one of the chasms. Two of them do not count.</summary>
    public bool IsInDeepHole(Vector3 at) => _scene?.DeepHoles.Where((_, i) => i is not (0x17 or 0x1e)).Any(p => IsInside(p, at)) == true;
    private static bool IsInside(BancPlacemark p, Vector3 at) => p.Min.X <= at.X && at.X <= p.Max.X && p.Min.Y <= at.Y && at.Y <= p.Max.Y && p.Min.Z <= at.Z && at.Z <= p.Max.Z;

    /// <summary>isFinishedLoadingMainField (0x7101728f80). The exe also wants the placement to be in state 6, see <see cref="PlacementMgr.State"/>.</summary>
    public bool IsMainFieldLoaded => Layer == MapLayer.Main && !Is(MapFlags.WantsSearch) && Around?.State == 6;

    /// <summary>getCurrentBancPath (0x7100d0b028): the map at a place, as the scene names it. Empty: there is none.</summary>
    public string GetMapPath(Vector3 at)
    {
        if (_scene is not { } s) return ""; if (s.MainPath.Length > 0) return s.MainPath;
        return s.CellPath(Cell(at.X, s.WorldMinX, s.UnitX, s.Columns), Cell(at.Z, s.WorldMinZ, s.UnitZ, s.Rows), Is(MapFlags.IsInDepths)) ?? "";
    }
    /// <summary>getCurrentBancName (0x71019594b4): the same without folder and ending, "MainField/A-1".</summary>
    public string GetMapName(Vector3 at)
    {
        const string folder = "Work/Banc/Scene/"; string path = GetMapPath(at); int slash = path.LastIndexOf('/'), dot = slash < 0 ? -1 : path.IndexOf('.', slash);
        int first = path.StartsWith(folder, StringComparison.Ordinal) ? folder.Length : 0; return dot < 0 ? path[first..] : path[first..Math.Max(first, dot)];
    }
    private static int Cell(float at, int min, int unit, int count) => Math.Max(0, Math.Min((int)MathF.Floor((at - min) / unit), count - 1));

    /// <summary>getPlacemarkName (0x710085e388): the name of the island or cave that a map file belongs to, as its collision has it. Null: it belongs to none.</summary>
    public string? GetPlacemarkName(int entity)
    {
        if (_scene is not { } s) return null; int i = entity - (s.DeepHoles.Count * 2 + s.Columns * s.Rows * 4 + 2); if (i < 0) return null;
        if (i < s.Skies.Count * 2) { var p = s.Skies[i % s.Skies.Count]; return (p.Flags.HasFlag(BancPlacemarkFlags.Castle) ? "Castle/" : "Sky/") + p.BaseName; }
        return (i -= s.Skies.Count * 2) < s.Caves.Count * 2 ? "Cave/" + s.Caves[i % s.Caves.Count].BaseName : null;
    }

    /// <summary>getLoadStatus (0x7100e64228): for the bar of a loading screen.</summary>
    public MapProgress GetProgress()
    {
        if (_scene is not { } s) return default; int[] still = new int[3], moving = new int[3];
        if (s.MainPath.Length > 0)
        {
            if (!s.UsesStatic && !s.UsesDynamic) Count(moving, 1); if (s.UsesStatic) Count(still, 1); if (s.UsesDynamic) Count(moving, 2); return Result();
        }
        bool main = Layer == MapLayer.Main, inDungeon = Is(MapFlags.HoldsBack); var window = _window == default ? s.FirstWindow : _window; int cells = s.Columns * s.Rows, after = 2 + s.DeepHoles.Count * 2 + cells * 4, dungeon = DungeonEntity(s);
        for (int x = 0; x < s.Columns; x++) for (int z = 0; z < s.Rows; z++) { int e = CellEntity(s, x, z, !main); Count(still, e); if (!inDungeon && window.Contains(x, z)) Count(moving, e + cells); }
        if (inDungeon) { Count(moving, dungeon); Count(moving, dungeon + 5); }
        for (int i = 0; i < s.DeepHoles.Count * 2; i++) Count(still, i); Count(still, s.DeepHoles.Count * 2 + (main ? 0 : 1)); if (!main) return Result();
        for (int i = 0; i < s.Skies.Count; i++) Count(still, after + i);
        foreach (int i in (int[])[CurrentSky, SmallSkies.First, SmallSkies.Second]) if (i >= 0) Count(moving, after + s.Skies.Count + i);
        for (int i = 0, e = after + s.Skies.Count * 2; i < s.Caves.Count; i++) { Count(still, e + i); if ((CaveBits[i >> 5] >> (i & 31) & 1) != 0) Count(moving, e + s.Caves.Count + i); }
        return Result();
        void Count(int[] to, int entity) { var e = _banc[entity]; if (e.IsLoaded) to[0]++; else if (e.State == MapState.Building) to[1]++; to[2]++; }
        MapProgress Result() => new(still[0], still[1], still[2], moving[0], moving[1], moving[2]);
    }

    // 0x7101957bc0: how far above the floor of a chasm its ground counts
    private static float FloorHeight(int i) => i switch { 1 or 9 or 10 or 13 or 20 or 22 or 28 or 29 or 33 or 37 or 39 or 41 => 0, 15 or 17 or 18 or 32 or 40 => 10, 3 or 6 or 7 or 24 or 25 or 35 => 15, 14 or 27 => 20, _ => 30 };

    /// <summary>getActorPhysicsPauseStatus (0x7100826de0): whether the body of an actor has to wait for the ground.</summary>
    /// <param name="actor">Its place in the map.</param><param name="at">Where the actor is now.</param><param name="strict">What the exe is asked with for some actors: nothing of the other field or of a change counts as ground.</param>
    public BodyPause GetBodyPause(PreActor actor, Vector3 at, bool strict)
    {
        var bodies = World.Bodies; var answer = BodyPause.NoGround; bool changes = Layer is not (MapLayer.Main or MapLayer.Depths), onFloor = false, below = Is(MapFlags.IsInDepths);
        if (strict && changes) return BodyPause.FieldChanges;
        if (changes)
        {
            var hole = CurrentHole < 0 || _scene is not { DeepHoles: { Count: > 0 } h } ? null : h[CurrentHole < h.Count ? CurrentHole : 0]; bool inside = hole != null && IsInside(hole, at); if (inside) answer = BodyPause.FieldChanges;
            if (below) { if (!Is(MapFlags.SeesDepths) || !inside) return BodyPause.FieldChanges; float f = FloorHeight(CurrentHole); onFloor = !(f <= 0 || f + Floor(CurrentHole, hole!.LoadMin.Y) <= at.Y); }
        }
        // still near its place: the map that it is from has to have its ground
        float d2 = Vector3.DistanceSquared(actor.Transform.Position, at);
        if (!actor.Has(PreActorFlags.IsDynamic) && d2 <= 2500 && (uint)actor.Judge >> 22 is not 0x3ff and var map && Maps.GetFlag((int)map).Kind is var kind && (kind == PlacementFlag.Sky || d2 <= 1225))
        {
            if (kind is PlacementFlag.Sky or PlacementFlag.Cave) { if (GetPlacemarkName((int)map) is { } name) return bodies == null || bodies.IsUnitLoaded(name) ? BodyPause.None : BodyPause.OwnPlaceMissing; }
            else if (kind is PlacementFlag.Prefab or PlacementFlag.Other) return BodyPause.None;
            else if (kind == PlacementFlag.LargeDungeon && !Is(MapFlags.HidesFarDungeon) || bodies != null && !bodies.IsLoadedFor(actor) && (actor.TraverseKinds >> 5 & 1) == 0) return BodyPause.OwnMapMissing;
        }
        bool deep = at.Y < Maps.DepthsHeight + -20;
        if (Is(MapFlags.HasDepths))
        {
            if (Layer == MapLayer.Main ? deep : Layer == MapLayer.Depths && below && Maps.DepthsHeight + 20 < at.Y) return BodyPause.Elsewhere;
            if (Layer is MapLayer.LeavesMain or MapLayer.UnloadsMain && deep && bodies is { HasLeftField: false }) return BodyPause.FieldChanges;
        }
        var caves = new List<string>();
        if (strict && _scene is { } s)
        {
            bool missing = false; foreach (var p in s.Caves) if (IsInside(p, at)) { if ((CaveBits[p.Index >> 5] >> (p.Index & 31) & 1) == 0) missing = true; else if (caves.Count < 32) caves.Add("Cave/" + p.BaseName); }
            if (missing) return BodyPause.Elsewhere;
        }
        if (Is(MapFlags.WantsDepths) && !below && (strict || !deep)) return strict ? BodyPause.Elsewhere : BodyPause.None;
        return (!below || !changes || onFloor || !Is(MapFlags.SeesDepths)) && bodies != null && !bodies.IsCovered(at, caves) ? answer : BodyPause.None;
    }

    /// <summary>requestDeleteForestResources (0x71011fbe80), for the sequence: the forest goes. Afterwards <see cref="IsForestGone"/> says when.</summary>
    public void RequestDeleteForest() { if (Forest is < 0 or > 2) return; World.ReleaseForest(); Forest = ~Forest; }
    /// <summary>isDeleteForestResourcesFinished (0x710115f468).</summary>
    public bool IsForestGone() { if (Forest >= 0) return true; if (!World.IsForestGone(~Forest)) return false; Forest = 3; return true; }
}
