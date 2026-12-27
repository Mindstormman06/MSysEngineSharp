using System.Numerics;
using MSysROMSharp.Banc;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Game.Actors;
using MSysEngineSharp.Maps;

namespace MSysEngineSharp.Game.Maps;

/// <summary>+0xed2c: which field is there. The numbers in between are the steps from one to the other.</summary>
public enum MapLayer : byte { Main = 0, LeavesMain = 1, UnloadsMain = 2, WaitsForMain = 3, FreesMain = 4, LoadsDepths = 5, SearchesDepths = 6, FillsDepths = 7, Depths = 8, LeavesDepths = 9, UnloadsDepths = 10, WaitsForDepths = 11, FreesDepths = 12, LoadsMain = 13, SearchesMain = 14, FillsMain = 15 }

/// <summary>How <see cref="BancLoadMgr.LoadFixed"/> goes about the squares of a field.</summary>
public enum FixedLoad { All = 0, Near = 1, /// <summary>Near the position with actors, and the others only with their placement groups.</summary>
    NearFirst = 2, /// <summary>The actors of those others.</summary>
    Rest = 3 }

/// <summary>
/// Says which maps are there (game::scene::component::BancLoadMgr, scene component 6): the squares of the field around the player, sky islands, caves, chasms and large dungeons, and either the main field or the depths.
/// <see cref="Update"/> runs once in a frame. What the rules for actors ask about the maps is in <see cref="Maps"/>.
/// </summary>
public sealed partial class BancLoadMgr
{
    private readonly ActorMgr _actors; private readonly BancMgr _banc; private readonly ulong[] _pending = new ulong[16]; private BancScene? _scene; private BancCellWindow _window; private int _good, _dungeonWait, _mist;

    public BancLoadMgr(ActorMgr actors, BancMgr banc, MapWorld world) { _actors = actors; _banc = banc; World = world; }

    public MapWorld World { get; }
    /// <summary>What <see cref="ActorPresenceJudge"/> asks. The flags at +0xed30 and the layer are in there.</summary>
    public PlacementMaps Maps { get; } = new();
    /// <summary>The GameBancParam of the scene.</summary>
    public BancScene? Scene => _scene;
    public MapLayer Layer { get => (MapLayer)Maps.Layer; private set => Maps.Layer = (byte)value; }
    /// <summary>+0xed20: around this place maps are loaded, instead of around the player. X is NaN: there is none.</summary>
    public Vector3 BasePosition { get; set; } = new(float.NaN);
    /// <summary>+0xc2a0, +0xc2a4, +0xc2a8: the sky island that the player is at, and two small ones. -1: none.</summary>
    public int CurrentSky { get; private set; } = -1; public (int First, int Second) SmallSkies { get; private set; } = (-1, -1);
    /// <summary>+0xc2ac: the one before. +0xed30, bit 26: which of the two counts more.</summary>
    public int PreviousSky { get; private set; } = -1;
    /// <summary>+0xc2c0: the large dungeon that is loaded. -1: none.</summary>
    public int CurrentDungeon { get; private set; } = -1;
    /// <summary>+0xf03d: the chasm that the player is in. -1: none.</summary>
    public int CurrentHole { get; private set; } = -1;
    /// <summary>+0xc498: how deep the player is inside a cave.</summary>
    public float CaveDepth { get; private set; }
    /// <summary>+0xc2e8, +0xc2b0, +0xc2c4: the chasms, skies and caves whose collision was asked for.</summary>
    internal ulong HoleBodies; internal readonly ulong[] SkyBodies = new ulong[2]; internal readonly uint[] CaveBits = new uint[8];
    internal IReadOnlyList<ulong> Pending => _pending; internal int GoodFrames => _good;

    private PlacementMgr? Around => _actors.Around;
    private bool Is(MapFlags f) => (Maps.Flags & f) != 0;
    private void Set(MapFlags f, bool on = true) => Maps.Flags = on ? Maps.Flags | f : Maps.Flags & ~f;
    private void SearchAgain() { if (Around is { } p) p.Flags |= PlacementFlags.SearchWanted; }
    private readonly BancSceneFile?[] _views = new BancSceneFile?[2];

    // ---- beginning and end ----

    /// <summary>setup (0x7100ed3214): the scene that is loaded next. Nothing happens before <see cref="FinishSetup"/>.</summary>
    public void Setup(BancScene scene)
    {
        _scene = scene; Set(MapFlags.IsSetUp); Set(MapFlags.StaticsLoaded | MapFlags.DungeonLoaded | MapFlags.HidesFarDungeon, false);
        Set(MapFlags.HasDepths, scene.HasMinusField); Maps.DepthsHeight = scene.MinusLoadHeight; Maps.DeepHoles = scene.DeepHoles.Count; Maps.Caves = scene.Caves.Count; Maps.Columns = scene.Columns; Maps.Rows = scene.Rows;
        for (int n = 0; n < 2; n++) _views[n] = scene.MainPath.Length > 0 ? null : scene.StartFiles(n == 1, false).FirstOrDefault(f => f.Entity == scene.DeepHoles.Count * 2 + n);
        Set(MapFlags.HasAreas, scene.Param.MergedWithDefaults["IsEnableStaticGameDataArea"]?.Value is true); World.ReadScene(scene); _large.Clear(); _skies = [.. scene.Skies.Select((p, i) => new SkyMap(p, IsLarge(p, i)) { DrawDistance = World.GetFarActorRadius(p) is var r ? r * r : 0 })]; Maps.Skies = [.. _skies.Select(s => s.State)];
    }
    /// <summary>finishSetup (0x71012015f4) and onFinishSetup (0x710120176c).</summary>
    public void FinishSetup() { if (!Is(MapFlags.IsSetUp)) return; Around?.ResetState(); Set(MapFlags.IsActive | MapFlags.WantsSearch); Set(MapFlags.IsSetUp, false); }
    /// <summary>loadByTraversePos (0x710128dc1c): begins in the depths if the place is there. True: it does.</summary>
    public bool BeginAt(Vector3 at)
    {
        if (_scene is not { } s) return false; bool below = s.HasMinusField && at.Y < s.MinusLoadHeight; if (below) { Set(MapFlags.IsInDepths); Layer = MapLayer.Depths; DropBodies(true); }
        Forest = s.Param.MergedWithDefaults["ForestSceneName"]?.Value switch { "MainOrMinus" => below ? 1 : 0, "Ancient" => 2, _ => 3 }; if (Forest < 3) World.LoadForest(Forest); return below;
    }
    /// <summary>+0xed40: the forest that is loaded, 0 to 2. 3: none. Less than 0: that one goes (~Forest).</summary>
    public int Forest { get; private set; } = 3;
    /// <summary>unloadBancParam (0x71011806a0): lets go of all that the scene has here. The maps themselves are the business of <see cref="BancMgr.DestroyAll"/>.</summary>
    public void UnloadScene()
    {
        if (Is(MapFlags.HasAreas)) UpdateAreas(null); World.SetChanging(false); if (Is(MapFlags.IsUnloading)) { _actors.PreActors.Forbid(false); Around?.Forbid(false); } if (Is(MapFlags.IsFreeing)) _banc.RunThread();
        foreach (var k in _skies) { var a = Alive(k.Actor); Release(k); if (a != null) World.Delete(a); k.Actor = null; } World.HasNoCollision = false; Reset();
    }
    /// <summary>What <see cref="UnloadScene"/> does to the numbers: nothing of this scene counts any more. The maps themselves are the business of <see cref="BancMgr.DestroyAll"/>.</summary>
    public void Reset()
    {
        _scene = null; Maps.Flags = 0; Maps.Layer = 0; Maps.VisibleHoles = 0; Maps.CurrentHole = null; Maps.Skies = []; Array.Clear(_views); _skies = []; _large.Clear(); CurrentSky = PreviousSky = CurrentDungeon = CurrentHole = -1; SmallSkies = (-1, -1); CaveDepth = 0; HoleBodies = 0; ForgetDungeons();
        Array.Clear(SkyBodies); Array.Clear(CaveBits); Array.Clear(_pending); _window = default; _good = _dungeonWait = _mist = 0; _hasMistEffect = false; BasePosition = new(float.NaN); Forest = 3;
    }
    /// <summary>checkLoadedByPos (0x71013e4864): the maps of the square at a place are there.</summary>
    public bool IsLoadedAt(Vector3 at)
    {
        if (_scene is not { } s) return false;
        if (s.MainPath.Length > 0) return s.UsesDynamic ? _banc[2].IsLoaded && (!s.UsesStatic || _banc[1].IsLoaded) : _banc[1].IsLoaded;
        bool minus = Is(MapFlags.HasDepths) && at.Y < Maps.DepthsHeight; int x = Cell(at.X, s.WorldMinX, s.UnitX, s.Columns), z = Cell(at.Z, s.WorldMinZ, s.UnitZ, s.Rows);
        return (!s.UsesStatic || Loaded(s.StaticFile(x, z, minus))) && (!s.UsesDynamic || Loaded(s.DynamicFile(x, z, minus)));
        bool Loaded(BancSceneFile? f) => f == null || _banc[f.Entity].IsLoaded;
        static int Cell(float at, int min, int unit, int count) => Math.Clamp((int)MathF.Floor((at - min) / unit), 0, count - 1);
    }

    // ---- once in a frame ----

    /// <summary>update (0x7100b12044).</summary>
    public void Update()
    {
        Step(); if (_scene is not { } scene) return;
        if (Layer == MapLayer.FreesDepths && IsUnloadFinished()) { Set(MapFlags.WantsSearch, false); Layer = MapLayer.LoadsMain; LoadFixed(true, false, null, FixedLoad.All); }
        else if (Layer == MapLayer.FreesMain && IsUnloadFinished()) { Set(MapFlags.OnlySky | MapFlags.AllSkies | MapFlags.SkyFirst | MapFlags.HidesSkies, false); Layer = MapLayer.LoadsDepths; Set(MapFlags.WantsSearch, false); LoadFixed(false, false, World.Position, FixedLoad.NearFirst); World.HasNoCollision = true; }
        Set(MapFlags.SeesInside, false);
        if (Is(MapFlags.HasMist) && _mist < 20 && CurrentHole >= 0 && Layer <= MapLayer.LeavesMain) { if (Layer == MapLayer.Main && World.SeesBelowMist) Set(MapFlags.SeesInside); else { _mist = 20; FadeMist(1); } }
        DrawFarSkies(scene);
    }

    // calcImpl (0x7100b1333c)
    private void Step()
    {
        if (!Is(MapFlags.IsActive) || _scene is not { } s) { Set(MapFlags.AllLoaded); return; } StepPrefabs();
        if (s.MainPath.Length > 0) { StepSingle(s); Set(MapFlags.AllLoaded); return; }
        if (!s.UsesDynamic) { Set(MapFlags.AllLoaded); return; }
        if (World.Position is not { } at) { Set(MapFlags.AllLoaded); return; } if (Is(MapFlags.HasAreas)) UpdateAreas(at); var by = float.IsNaN(BasePosition.X) ? at : BasePosition; bool paused = World.IsPaused;
        StepHoles(s, at, by, paused); bool done = true, main = true;
        if (s.HasMinusField)
        {
            bool below = by.Y < s.MinusLoadHeight, forced = World.GetBool(0xa10acec0) || World.GetInt(0x363a3b6e) > 0; Set(MapFlags.IsInDepths, below); Set(MapFlags.WantsDepths, forced);
            main = Layer == MapLayer.Main; done = StepLayer(s, at, below, below || forced, !below && Is(MapFlags.HoldsLayer));
            if (Layer is > MapLayer.Main and < MapLayer.FillsMain) { PreviousSky = -1; Set(MapFlags.PrefersPrevious, false); Set(MapFlags.AllLoaded, done && Search(false)); return; }
        }
        Set(MapFlags.ExtendsSky, World.GetBool(ExtendSkyLoadMargin)); done &= LoadAround(at, true); done &= StepSkies(s, at); done &= StepCaves(s, at, by); Set(MapFlags.AllLoaded, done && Search(main));
    }
    private static readonly uint ExtendSkyLoadMargin = MSysROMSharp.Hashing.Murmur3.Hash("ExtendSkyLoadMargin");

    // Everything is loaded: the actors around the player are looked for, once
    private bool Search(bool main)
    {
        if (!Is(MapFlags.WantsSearch) || !IsFixedLoaded(main)) return true;
        Around?.SearchAround(true); Set(MapFlags.WantsSearch, false); if (!Is(MapFlags.StaticsLoaded)) World.LoadRoads(); Set(MapFlags.StaticsLoaded); Set(MapFlags.IsLoadingFixed, false); return true;
    }

    // a scene with one map
    private void StepSingle(BancScene s)
    {
        if (s.MainDynamicFile is not { } f || _banc[f.Entity].IsBusy) return; if (!_banc[f.Entity].IsLoaded) { _banc.RequestShared(f.Entity, f.Path, 0); return; }
        if (!Is(MapFlags.WantsSearch) || !_banc[1].IsLoaded) return; Around?.SearchAround(true); Set(MapFlags.WantsSearch, false); Set(MapFlags.StaticsLoaded | MapFlags.DungeonLoaded);
    }

    // ---- maps that stay ----

    /// <summary>loadBanc (0x7100b12aa0): the "_Static" files of a field.</summary>
    /// <param name="main">The main field, with its skies and caves. Otherwise the depths.</param><param name="chasms">Also the chasms, with both of their files.</param>
    /// <param name="at">For <see cref="FixedLoad.Near"/> and <see cref="FixedLoad.NearFirst"/>. Null: the middle of the world.</param><param name="mode">Which squares.</param>
    public void LoadFixed(bool main, bool chasms, Vector3? at, FixedLoad mode)
    {
        if (_scene is not { UsesStatic: true } s) return; if (s.MainPath.Length > 0) { _banc.RequestShared(1, BancPath.Static(s.MainPath), 0); return; }
        var near = Window(s, at ?? default);
        for (int x = 0; x < s.Columns; x++) for (int z = 0; z < s.Rows; z++)
        {
            if (s.StaticFile(x, z, !main) is not { } f) continue; bool isNear = near.Contains(x, z);
            if (mode == FixedLoad.All) _banc.RequestShared(f.Entity, f.Path, 0); else if (mode == FixedLoad.Rest) _banc.AddActors(f.Entity);
            else if (isNear) _banc.RequestShared(f.Entity, f.Path, 2); else if (mode == FixedLoad.NearFirst && _banc[f.Entity].IsFree) _banc.RequestShared(f.Entity, f.Path, 0, true);
        }
        if (_views[main ? 0 : 1] is { } v)
        {
            if (mode == FixedLoad.All) _banc.RequestShared(v.Entity, v.Path, 0); else if (mode == FixedLoad.NearFirst && _banc[v.Entity].IsFree) _banc.RequestShared(v.Entity, v.Path, 0, true); else if (mode == FixedLoad.Rest) _banc.AddActors(v.Entity);
            World.SetCollision("", "_DistanceView", true);
        }
        if (main) foreach (var p in s.Skies.Concat(s.Caves)) { var f = s.StaticFile(p); _banc.RequestShared(f.Entity, f.Path, 0); }
        if (chasms) foreach (var p in s.DeepHoles) foreach (var f in (BancSceneFile[])[s.StaticFile(p), s.DynamicFile(p)]) _banc.RequestShared(f.Entity, f.Path, 1);
        if (mode <= FixedLoad.NearFirst) Set(MapFlags.IsLoadingFixed);
    }
    // here the last place does not count
    private static BancCellWindow Window(BancScene s, Vector3 at) => s.Around(at, new(int.MinValue / 4 / Math.Max(1, s.UnitX), int.MinValue / 4 / Math.Max(1, s.UnitZ), 0, 0, 0, 0));

    /// <summary>areStaticBancEntitiesLoaded (0x7100b223cc).</summary>
    public bool IsFixedLoaded(bool main)
    {
        if (_scene is not { UsesStatic: true } s) return true; if (s.MainPath.Length > 0) return !_banc[0].IsLoading && !_banc[1].IsLoading && _banc[1].IsLoaded;
        for (int x = 0; x < s.Columns; x++) for (int z = 0; z < s.Rows; z++) if (!_banc[CellEntity(s, x, z, !main)].IsLoaded) return false;
        if (_views[main ? 0 : 1] is { } v && !_banc[v.Entity].IsLoaded) return false;
        return !s.Skies.Concat(s.Caves).Concat(s.DeepHoles).Any(p => _banc[s.StaticFile(p).Entity].IsLoading);
    }
    // also for squares without a file
    private static int CellEntity(BancScene s, int x, int z, bool minus) => 2 + s.DeepHoles.Count * 2 + s.Columns * z + x + (minus ? s.Columns * s.Rows * 2 : 0);

    // ---- maps that come and go ----

    /// <summary>loadDynamicBancEntitiesByPos (0x7100b1cf84): the squares around a place, or the large dungeon that the player is in. False: something is still missing.</summary>
    private bool LoadAround(Vector3 at, bool main)
    {
        var s = _scene!; _window = s.Around(at, _window); int dungeon = -1, there = 0;
        for (int i = 0; i < s.LargeDungeons.Count; i++)
        {
            if (CurrentDungeon != -1 && i != CurrentDungeon) continue; uint flag = s.LargeDungeons[i].FlagHash;
            if (flag != 0 && (World.GetBool(flag) || i == CurrentDungeon && (_dungeonWait = _dungeonWait + 1 & 0xff) < 0x97)) dungeon = i;
        }
        bool inside = dungeon >= 0, none = inside && Is(MapFlags.OnlySky); int needed = !inside ? 4 : none ? 2 : 6;
        for (int x = 0; x < s.Columns; x++) for (int z = 0; z < s.Rows; z++)
        {
            int entity = CellEntity(s, x, z, !main) + s.Columns * s.Rows;
            if (none || !_window.Contains(x, z)) { _banc.Unload(entity, !inside || dungeon == 4 ? 2 : 0); continue; }
            if (s.DynamicFile(x, z, !main) is not { } f) continue; if (_banc[entity].IsLoaded) there++; else if (!_banc[entity].IsBusy) _banc.Request(entity, f.Path, 1);
        }
        int first = DungeonEntity(s);
        if (!inside) { _banc.Unload(first, 0); _banc.Unload(first + 5, 0); if (CurrentDungeon >= 0) World.SetCollision("LargeDungeon", s.LargeDungeons[CurrentDungeon].BaseName, false); Set(MapFlags.DungeonLoaded); Set(MapFlags.HoldsBack, false); if (CurrentDungeon >= 0) _frames.Clear(); CurrentDungeon = -1; return there >= needed; }
        if (CurrentDungeon != dungeon) { CurrentDungeon = dungeon; _dungeonWait = 0; _frames.Clear(); SearchAgain(); }
        var p = s.LargeDungeons[dungeon]; bool still = LoadDungeon(s.StaticFile(p), 2), moving = LoadDungeon(s.DynamicFile(p), 1); if (still) there++; if (moving) there++; World.SetCollision("LargeDungeon", p.BaseName, true);
        Set(MapFlags.DungeonLoaded, still); Set(MapFlags.HoldsBack); return there >= needed;
    }
    private static int DungeonEntity(BancScene s) => 2 + s.DeepHoles.Count * 2 + s.Columns * s.Rows * 4 + (s.Skies.Count + s.Caves.Count) * 2;
    // LoadLargeDungeonBancEntity (0x7100b23450)
    private bool LoadDungeon(BancSceneFile f, int kind) { var e = _banc[f.Entity]; if (e.IsBusy) return false; if (e.IsLoaded) return true; _banc.Request(f.Entity, f.Path, kind); return false; }

    // a map that is not wanted any more. What cannot go yet is noted at +0xc4a0
    private void Drop(int entity) => SetPending(entity, !_banc.Unload(entity));
    private void SetPending(int entity, bool on) { if (entity < 0x400) _pending[entity >> 6] = on ? _pending[entity >> 6] | 1UL << (entity & 63) : _pending[entity >> 6] & ~(1UL << (entity & 63)); }
    private bool IsPending(int entity) => entity < 0x400 && (_pending[entity >> 6] >> (entity & 63) & 1) != 0;
}
