using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using MSysROMSharp;
using MSysROMSharp.Actor;
using MSysROMSharp.Banc;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Game.Actors;
using MSysEngineSharp.Game.Maps;
using MSysEngineSharp.Maps;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Processes;

/// <summary>Walks over the maps of the game: which of them BancLoadMgr loads and gives back, and what it tells the rules for the actors. The reference is made by tools/ModuleTables/mapreference.py.</summary>
sealed class MapCheck : ProcessCheck, ITraverseJudge, IPreActorRenderer
{
    const uint Extend = 0xffffffff;
    readonly Mgr _actors; readonly PlacementMgr _around; readonly BancMgr _banc; readonly World _world; readonly BancLoadMgr _load; readonly Dictionary<(int, int), PreActor> _parts = []; readonly Dictionary<PreActor, string> _names = []; readonly HashSet<PreActor> _absent = [];
    readonly Dictionary<int, Actor?> _fars = []; readonly Dictionary<int, ProcessUnit> _units = []; readonly Dictionary<int, string> _last = []; readonly List<string> _said = []; static ActorInfo? _any; static readonly Dictionary<string, BancScene> Scenes = [];
    Vector3? _at; HashSet<uint> _bools = []; Dictionary<string, int> _answers2 = []; int _counter; float _dt; bool _paused, _changing;

    MapCheck(string head, ModuleSystem s) : base("case\t40 20 60 60 8000 16 16", s)
    {
        var v = head.Split('\t'); _any ??= ((ActorModule)s.Modules[ActorModule.Slot].Module!).Actors.Infos.Find("Item_Enemy_00"); _actor.Actors = _actors = new(this, s, _m); _actors.PreActors.Initialize([.. Enumerable.Range(0, 56).Select(i => (10, 1, i))]);
        _actors.PreActors.Request = (p, r) => { Say($"make {_names[p]}"); return true; };
        _actors.Around = _around = new(_actors, this, new() { MinX = -5000, MinZ = -4000, MaxX = 5000, MaxZ = 4000, SmallestSquare = 100, PreActors = 100, Found = [1000, 1000, 1000, 1000], AIGroups = 100 }) ; _banc = new(_actors, new Files(this)); _world = new(this, _actors); _load = new(_actors, _banc, _world);
        if (!Scenes.TryGetValue(v[1], out var scene)) Scenes[v[1]] = scene = s.Resources.LoadBancScene(v[1])!; _load.Setup(scene);
        foreach (var e in v[2].Split(';', StringSplitOptions.RemoveEmptyEntries)) Event(e.Split(' ')); _load.FinishSetup(); _m.Requests.Trace = null;
    }
    void Say(string s) => _said.Add(s);
    static float F(string s) => BitConverter.UInt32BitsToSingle(Convert.ToUInt32(s, 16));
    static string X(float f) => BitConverter.SingleToUInt32Bits(f).ToString("x8");
    static string X(Vector3 v) => $"{X(v.X)} {X(v.Y)} {X(v.Z)}";
    static Vector3? V(string s) => s == "-" ? null : s.Split(' ') is var a ? new(F(a[0]), F(a[1]), F(a[2])) : null;
    int Ask(string s) => _answers2.GetValueOrDefault(s, 1);

    sealed class Actor : ActorBase { public string Id = ""; public bool HasModel; public Actor() : base(null!, null!) { } }
    sealed class Files(MapCheck c) : IMapFiles { public bool Begin(BancEntity map) { c._begun.Add(map); return true; } public MapFileState Poll(BancEntity map, out BancFile? file) { file = null; return MapFileState.Pending; } }
    readonly List<BancEntity> _begun = []; readonly HashSet<string> _bodies = [];      // it is asked for again in each frame
    sealed class Mgr : ActorMgr
    {
        public Mgr(MapCheck c, ModuleSystem s, BaseProcMgr m) : base(s, m, () => (m.Frame, m.Frame)) { }
        protected internal override void SetCollision(PreActor p, bool on) { } protected internal override void SetNavMesh(PreActor p, bool on) { } protected internal override void UpdateVisibility(PreActor p) { }
    }
    sealed class World(MapCheck c, ActorMgr actors) : MapWorld(actors)
    {
        public override Vector3? Position => c._at; public override bool IsPaused => c._paused; public override bool GetBool(uint n) => c._bools.Contains(n); public override int GetInt(uint n) => n == 0x363a3b6e ? c._counter : 0; public override float FrameTime => c._dt;
        public override bool? HidesSkies => c.Ask("hides") switch { 0 => false, 1 => true, _ => null }; public override bool IsTerrainLoaded(Vector3 at, bool main) => c.Ask("terrain") != 0; public override bool IsTerrainStable(Vector3 at) => c.Ask("stable") != 0;
        public override bool AreModelsReady(bool main, bool skips) => skips || c.Ask("actors") != 0; public override bool IsForestGone(int forest) => c.Ask("forest") != 0; public override bool IsSkyReady(Vector3 at) { c.Say("ground " + X(at)); return c.Ask("sky") != 0; }
        public override void SetCollision(string kind, string name, bool load) { string n = kind.Length == 0 ? name : kind + "/" + name; if (load ? c._bodies.Add(n) : c._bodies.Remove(n)) c.Say($"body {(load ? '+' : '-')} {n}"); } public override void Preload() { } public override void ReleaseForest() { } public override void LoadForest(int forest) { } public override void SetChanging(bool on) => c._changing = on;
        public override bool ShowMist(Vector3 at) { c.Say("mist?"); if (c.Ask("mist") == 0) return false; c.Say("mist at " + X(at)); return true; } public override bool SeesBelowMist => c.Ask("sees") != 0;
        public override ActorCreateResult RequestFarActor(BancPlacemark sky, ProcessUnit unit) { c.Say($"far {sky.Index} {Path.GetFileName(sky.FarActorPath).Split('.')[0]} {X(FarActorPlace(sky))}"); c._units[sky.Index] = unit; return (ActorCreateResult)c.Ask("far"); }
        internal override void FadeOut(ActorBase a) => c.Say("fade " + ((Actor)a).Id); internal override void Delete(ActorBase a) => c.Say("delete " + ((Actor)a).Id);
        public override bool HasModel(ActorBase a) => ((Actor)a).HasModel; public override bool IsPresent(PreActor p) => !c._absent.Contains(p); public override void LoadRoads() => c.Say("roads");
    }

    TraverseState ITraverseJudge.GetTraverseState(PreActor p, TraverseKind kind) => 0; float ITraverseJudge.GetLoadRadius(PreActor p) => 0; bool ITraverseJudge.ComesBack(PreActor p) => true; bool ITraverseJudge.IsWanted(PreActor p) => true; int ITraverseJudge.PositionCount => 1; Vector3? ITraverseJudge.GetPosition(int i) => null;
    int IPreActorRenderer.Status => 0; bool IPreActorRenderer.IsWaiting => false; bool IPreActorRenderer.Process(TraverseGroup g) => true; bool IPreActorRenderer.IsReady(TraverseGroup g) => true; bool IPreActorRenderer.WasDrawn(PreActor p) => false;

    // an actor that is only looked at: no constructor ran
    Actor Make(string id, int state, bool model)
    {
        var o = (Actor)RuntimeHelpers.GetUninitializedObject(typeof(Actor)); const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(BaseProc).GetField("<Manager>k__BackingField", hidden)!.SetValue(o, _m); typeof(ActorBase).GetField("<Actors>k__BackingField", hidden)!.SetValue(o, _actors); typeof(BaseProc).GetField("RequestNode", hidden)!.SetValue(o, new LinkedListNode<BaseProc>(o)); o.Id = id; o.HasModel = model; o.State = (ProcessState)state; return o;
    }
    void Event(string[] a)
    {
        int N(int i) => int.Parse(a[i + 1]);
        switch (a[0])
        {
            case "L": { var e = _banc[N(0)]; e.State = MapState.Ready; if (e.Set == BancEntity.NoSet) e.Set = N(0) % 56; break; }
            case "U": _banc[N(0)].Destroy(); break;
            case "T": _banc.RunThread(); break;
            case "S": _around.State = N(0); break;
            case "F": { var u = _units[N(0)]; u.Status = UnitStatus.Success; u.Process = _fars[N(0)] = N(1) < 0 ? null : Make($"f{N(0)}", N(1), N(2) != 0); break; }
            case "f": if (_fars[N(0)] is { } far) far.State = (ProcessState)N(1); break;
            case "M": { var p = _parts[(N(0), N(1))] = new(_any!) { Flags = (PreActorFlags)N(2) }; _names[p] = $"p{N(0)}.{N(1)}"; _load.Skies[N(0)].Merged.Add(p); break; }
            case "P":
                { var p = _parts[(N(0), N(1))]; if (N(2) != 0) _absent.Remove(p); else _absent.Add(p); p.Flags = p.Flags & PreActorFlags.HeldBack | (PreActorFlags)N(3); p.Actor = N(4) < 0 ? null : Make($"a{N(0)}.{N(1)}", N(4), N(5) != 0); p.ActorMark = p.Actor == null ? 0 : N(6); break; }
        }
    }
    protected override void Step(string line)
    {
        _out.RemoveAt(_out.Count - 1); var a = line[2..].Split('\t'); _out.Add(line);
        _at = V(a[0]); _load.BasePosition = V(a[1]) ?? new(float.NaN); _paused = a[2] == "1"; _bools = [.. a[3].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => Convert.ToUInt32(x, 16))]; _counter = int.Parse(a[4]); _dt = F(a[5]);
        _answers2 = a[6].Split(',').Select(x => x.Split('=')).ToDictionary(x => x[0], x => int.Parse(x[1])); foreach (var e in a[7].Split(';', StringSplitOptions.RemoveEmptyEntries)) Event(e.Split(' '));
        _said.Clear(); _begun.Clear(); _around.Flags &= (PlacementFlags)15; int state = _around.State; bool thread = _banc.IsThreadBusy; _load.Update(); if (_banc.IsThreadBusy && !thread) _said.Add("thread"); if (_around.State != state && _around.State == 1) _said.Add("search 1");
        foreach (var e in _begun) _said.Add($"load {e.Index} {e.Path}"); Sort(_said, _out);
        var m = _load.Maps; uint fl = (uint)m.Flags & ~0x400020u; var b = _load.SkyBodies; string last = string.Concat(_load.Pending.Select(p => string.Concat(BitConverter.GetBytes(p).Select(x => x.ToString("x2"))))).TrimEnd('0');
        _out.Add($"is {fl:x8} {(int)_load.Layer} {_load.CurrentSky} {_load.SmallSkies.First} {_load.SmallSkies.Second} {_load.PreviousSky} {_load.CurrentDungeon} {_load.CurrentHole} {m.VisibleHoles:x16} {_load.HoleBodies:x16} {X(_load.CaveDepth)}");
        _out.Add($"of {b[0]:x16} {b[1]:x16} {string.Concat(_load.CaveBits.SelectMany(BitConverter.GetBytes).Select(x => x.ToString("x2")))} {last} {(_changing ? 3 : 0)} {(_world.HasNoCollision ? 1 : 0)} {(uint)_around.Flags & 0x4800:x}");
        var now = _banc.Entities.Where(e => e.IsBusy || e.IsBound).ToDictionary(e => e.Index, e => $"{(e.State == MapState.Unloading ? 50 + e.Reason : (int)e.State)}.{(e.Set == BancEntity.NoSet ? -1 : e.Set)}.{e.Kind}{(e.IsFixed ? "*" : "")}{(e.OnlyGroups ? "g" : "")}");
        _out.Add("maps " + string.Join(' ', now.Keys.Union(_last.Keys).Order().Where(i => now.GetValueOrDefault(i) != _last.GetValueOrDefault(i)).Select(i => $"{i}:{now.GetValueOrDefault(i, "-")}"))); _last.Clear(); foreach (var (k, x) in now) _last[k] = x;
        _out.Add("skies " + string.Concat(_load.Skies.Select(k => (k.IsFar ? 1 : 0) | (k.State.IsLoaded ? 2 : 0) | (k.Failed ? 4 : 0)))); if (_parts.Count != 0) _out.Add("parts " + string.Join(' ', _parts.OrderBy(p => p.Key).Select(p => (uint)p.Value.Flags & 1)));
    }
    // what is asked for within one frame, sorted: the order between different things says nothing
    static void Sort(List<string> from, List<string> to) => to.AddRange(from.Order(StringComparer.Ordinal));

    public new static int Run(string[] args) => Run(args, "Maps-1.2.1.txt.gz", "walks over the maps", (head, s) => new MapCheck(head, s));
}
