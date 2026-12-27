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
    readonly bool _known; readonly Dictionary<string, float> _radii; readonly HashSet<ActorBase> _refused = []; readonly List<Actor> _everFar = []; Vector3? _at; HashSet<uint> _bools = []; Dictionary<string, int> _answers2 = []; int _counter; float _dt; bool _paused, _changing, _mist; static readonly FieldInfo Forbidden = typeof(PreActorMgr).GetField("_forbidden", BindingFlags.Instance | BindingFlags.NonPublic)!, Creating = typeof(PreActorMgr).GetField("_creating", BindingFlags.Instance | BindingFlags.NonPublic)!;

    MapCheck(string head, ModuleSystem s) : base("case\t40 20 60 60 8000 16 16", s)
    {
        var v = head.Split('\t'); _known = v[3] == "1"; _radii = v[4].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1] == "-" ? -1 : F(x[1])); _any ??= ((ActorModule)s.Modules[ActorModule.Slot].Module!).Actors.Infos.Find("Item_Enemy_00"); _far ??= With(s, f => (f & ActorInfoFlags.IsFarActor) != 0); _drawn ??= With(s, f => (f & ActorInfoFlags.UsePreActorRenderer) != 0); _plain ??= With(s, f => (f & (ActorInfoFlags.IsFarActor | ActorInfoFlags.UsePreActorRenderer)) == 0); _actor.Actors = _actors = new(this, s, _m); _actors.PreActors.Initialize([.. Enumerable.Range(0, 56).Select(i => (10, 1, i))]);
        _actors.PreActors.OnSet = (what, set) => { if (what is "turn" or "invalid") Say($"{what} {set}"); else _asked.Add($"{what} {set}"); return what != "made?" || !_made.TryDequeue(out bool m) || m; };
        _actors.PreActors.Request = (p, r) => { Say($"make {_names[p]}"); return true; };
        _actors.Around = _around = new(_actors, this, new() { MinX = -5000, MinZ = -4000, MaxX = 5000, MaxZ = 4000, SmallestSquare = 100, PreActors = 100, Found = [1000, 1000, 1000, 1000], AIGroups = 100 }) ; _banc = new(_actors, new Files(this)); _world = new(this, _actors); _load = new(_actors, _banc, _world);
        if (!Scenes.TryGetValue(v[1], out var scene)) Scenes[v[1]] = scene = s.Resources.LoadBancScene(v[1])!; _load.Setup(scene);
        foreach (var e in v[2].Split(';', StringSplitOptions.RemoveEmptyEntries)) Event(e.Split(' ')); _load.FinishSetup(); _m.Requests.Trace = null; _m.Requests.MapCancelled = _ => Say("cancel"); _m.Requests.Reordered = () => Say("order"); _load.WorkForCheck = () => (Ask("highest") is int h and not int.MinValue ? h : null, Ask("waits"), Ask("makes") != 0, Ask("deletes") != 0);
    }
    void Say(string s) => _said.Add(s);
    // the PreActors of the large dungeons, by number, and what is made up about them
    readonly Dictionary<uint, bool> _noted = []; readonly Dictionary<PreActor, int> _ids = []; readonly Dictionary<int, PreActor> _byId = []; readonly Dictionary<int, (bool Ready, bool Near, int Shown)> _looks = []; int _frames; static ActorInfo? _far, _drawn, _plain;
    static ActorInfo With(ModuleSystem s, Func<ActorInfoFlags, bool> want) { var infos = ((ActorModule)s.Modules[ActorModule.Slot].Module!).Actors.Infos!; return infos.Names.Select(n => infos.Find(n)!).First(i => want(i.Flags)); }
    PreActor Part(int i, uint flags, ActorInfo info) { var p = new PreActor(info) { Flags = (PreActorFlags)flags }; _ids[p] = i; _byId[i] = p; _looks[i] = (false, false, 2); return p; }
    static readonly string[] Names = ["A.bcett.json", "Sub/B_Set.bcett.json", "NoDot", "Dots.in.it", new string('L', 134) + ".bcett.json", new string('M', 120) + ".bcett.json"]; readonly List<string> _asked = []; bool _prefabs; Queue<bool> _made = [];
    static float F(string s) => BitConverter.UInt32BitsToSingle(Convert.ToUInt32(s, 16));
    static string X(float f) => BitConverter.SingleToUInt32Bits(f).ToString("x8");
    static string X(Vector3 v) => $"{X(v.X)} {X(v.Y)} {X(v.Z)}";
    static Vector3? V(string s) => s == "-" ? null : s.Split(' ') is var a ? new(F(a[0]), F(a[1]), F(a[2])) : null;
    int Ask(string s) => s is "makes" or "deletes" or "waits" ? _answers2.GetValueOrDefault(s) : s == "highest" ? _answers2.GetValueOrDefault(s, int.MinValue) : _answers2.GetValueOrDefault(s, 1);

    sealed class Actor : ActorBase { public string Id = ""; public bool HasModel; public Actor() : base(null!, null!) { } }
    sealed class Files(MapCheck c) : IMapFiles { public bool Begin(BancEntity map) { c._begun.Add(map); return true; } public MapFileState Poll(BancEntity map, out BancFile? file) { file = null; return MapFileState.Pending; } }
    readonly List<BancEntity> _begun = []; readonly HashSet<string> _bodies = [];      // it is asked for again in each frame
    sealed class Mgr : ActorMgr
    {
        readonly MapCheck c; public Mgr(MapCheck c, ModuleSystem s, BaseProcMgr m) : base(s, m, () => (m.Frame, m.Frame)) => this.c = c;
        string Who(PreActor p) => c._names.TryGetValue(p, out var n) ? n : $"d{c._ids[p]}"; protected internal override void Disable(PreActor p) => c.Say("off " + Who(p)); protected internal override void Enable(PreActor p) => c.Say("on " + Who(p));
        protected internal override void SetCollision(PreActor p, bool on) { } protected internal override void SetNavMesh(PreActor p, bool on) { } protected internal override void UpdateVisibility(PreActor p) { if (c._ids.TryGetValue(p, out int i)) c.Say($"visible {i}"); }
    }
    sealed class World(MapCheck c, ActorMgr actors) : MapWorld(actors)
    {
        public override Vector3? Position => c._at; public override bool IsPaused => c._paused; public override bool? FindBool(uint n) => n == 0xf08c3ce0 && !c._known ? null : c._bools.Contains(n); public override bool IsDrawingPaused => c.Ask("gsys") != 0; public override float GetFarActorRadius(BancPlacemark p) => c._radii.TryGetValue(Path.GetFileName(p.FarActorPath).Split('.')[0], out float r) ? r : base.GetFarActorRadius(p); public override bool DrawFarSky(ActorBase a) => !c._refused.Contains(a); public override int GetInt(uint n) => n == 0x363a3b6e ? c._counter : 0; public override float FrameTime => c._dt;
        public override bool? HidesSkies => c.Ask("hides") switch { 0 => false, 1 => true, _ => null }; public override bool IsTerrainLoaded(Vector3 at, bool main) => c.Ask("terrain") != 0; public override bool IsTerrainStable(Vector3 at) => c.Ask("stable") != 0;
        public override bool AreModelsReady => c.Ask("models") != 0; public override bool IsForestLoaded(int forest) => c.Ask("actors") != 0; public override bool AreGraphicsReady => c.Ask("draws") != 0; public override bool IsForestGone(int forest) => c.Ask("forest") != 0; public override bool IsSkyReady(Vector3 at) { c.Say("ground " + X(at)); return c.Ask("sky") != 0; }
        public override void SetCollision(string kind, string name, bool load) { string n = kind.Length == 0 ? name : kind + "/" + name; if (load ? c._bodies.Add(n) : c._bodies.Remove(n)) c.Say($"body {(load ? '+' : '-')} {n}"); } public override void Preload(Bundle b, bool load) => c.Say($"ahead {(load ? '+' : '-')} {(int)b.Kind} {b.Path[(b.Path.IndexOf('_') + 1)..^6]}{(b is { Place: "DeepHole", Index: 41 } ? "'" : "")}"); public override void ReleaseForest() => c.Say("forest -"); public override void LoadForest(int forest) => c.Say($"forest + {forest}"); internal override void DeleteKept() => c.Say("kept"); public override void SetMistAlpha(float a) => c.Say("alpha " + X(a)); public override void SetChasmAlpha(float a) => c.Say("chasm " + X(a)); public override void EndMist() => c.Say("mist ends"); public override bool IsMistAlive => c._mist; public override float? CameraHeight => c._answers2.TryGetValue("camera", out int y) ? y : null; public override void SetChanging(bool on) => c._changing = on;
        public override bool ShowMist(Vector3 at) { c.Say("mist?"); if (c.Ask("mist") == 0) return false; c.Say("mist at " + X(at)); c._mist = true; return true; } public override bool SeesBelowMist => c.Ask("sees") != 0;
        public override ActorCreateResult RequestFarActor(BancPlacemark sky, ProcessHandle handle) { c.Say($"far {sky.Index} {Path.GetFileName(sky.FarActorPath).Split('.')[0]} {X(FarActorPlace(sky))}"); var r = (ActorCreateResult)c.Ask("far"); if (r == ActorCreateResult.Ok) { handle.TryAcquire(); c._units[sky.Index] = handle.Unit!; } return r; }
        internal override void FadeOut(ActorBase a) => c.Say("fade " + ((Actor)a).Id); internal override void Delete(ActorBase a) => c.Say("delete " + ((Actor)a).Id);
        public override void SetBool(uint hash, bool on) { if (!c._noted.TryGetValue(hash, out bool was) || was != on) c.Say($"flag {hash:x8} {(on ? 1 : 0)}"); c._noted[hash] = on; }
        public override bool IsModelReady(PreActor p) => c._looks[c._ids[p]].Ready; public override bool IsModelWanted(PreActor p) => c._looks[c._ids[p]].Near; public override bool? IsModelShown(PreActor p) => c._looks[c._ids[p]].Shown switch { 0 => false, 1 => true, _ => null };
        public override IMapBodies? Bodies => c._ground; public override bool HasModel(ActorBase a) => ((Actor)a).HasModel; public override bool IsPresent(PreActor p) => !c._absent.Contains(p); public override void LoadRoads() => c.Say("roads");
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
            case "L": { var e = _banc[N(0)]; e.State = MapState.Ready; if (e.Set == BancEntity.NoSet && N(0) % 11 != 5) e.Set = N(0) % 56;        // every 11th map has no actors
                break; }
            case "U": _banc[N(0)].Destroy(); break;
            case "T": _banc.RunThread(); break;
            case "S": _around.State = N(0); break;
            case "F": { var u = _units[N(0)]; u.Status = UnitStatus.Success; u.Process = _fars[N(0)] = N(1) < 0 ? null : Make($"f{N(0)}", N(1), N(2) != 0); if (_fars[N(0)] is { } made) _everFar.Add(made); break; }
            case "f": if (_fars[N(0)] is { } far) far.State = (ProcessState)N(1); break;
            case "V": foreach (var g in _everFar.Where(g => g.Id == $"f{N(0)}")) if (N(1) is 1 or 2) _refused.Add(g); else _refused.Remove(g); break;
            case "K": _mist = false; break;
            case "H": _load.HiddenSkies = (uint.Parse(a[1]), uint.Parse(a[2])); break;
            case "h": _load.HidesFarSkies = N(0) != 0; break;
            case "R": { var f = a[2..].Select(x => int.Parse(x) / 4f).ToArray(); _prefabs = true; _asked.Add($"number {_load.RequestCreatePrefab("Work/Banc/Scene/Prefab/" + Names[N(0)], Matrix34.Make(f[0], f[1], f[2], f[3], f[4], f[5], f[6], f[7], f[8], f[9], f[10], f[11]))}"); break; }
            case "Q": _made = new([N(1) != 0, N(2) != 0]); _asked.Add($"state {(int)_load.GetPrefabState(N(0))}"); break;
            case "I": _load.IgnitePrefab(N(0)); break;
            case "G": _asked.Add($"unload {(_load.UnloadPrefab(N(0), N(1) != 0) is { } gone ? gone ? "1" : "0" : "-")}"); break;
            case "D": { var p = Part(N(0), 0, N(1) != 0 ? _far! : _plain!); ((PreActor?[])_load.FarDungeons)[N(0)] = p; if (N(2) != 0) Part(N(0) + 4, 0, _plain!).Link(p, "Reference"); break; }
            case "N": if (_load.DungeonFrames.Count < 32) _load.AddDungeonFrame(Part(8 + _frames++, (uint)N(0), N(1) != 0 ? _drawn! : _plain!)); break;
            case "O": { int i = N(0); _looks[i] = (N(1) != 0, N(2) != 0, N(3)); if (i < 8) break; var p = _byId[i]; p.Flags = (PreActorFlags)N(4); p.Actor = N(5) < 0 ? null : Make("d", N(5), false); p.ActorMark = p.Actor == null ? 0 : N(6); break; }
            case "X": typeof(BancLoadMgr).GetProperty("Forest")!.SetValue(_load, N(0)); _load.RequestDeleteForest(); _asked.Add($"forest {_load.Forest}"); break;
            case "Y": { int now = _answers2["forest"]; _answers2["forest"] = N(0); bool went = _load.IsForestGone(); _answers2["forest"] = now; _asked.Add($"gone {Bit(went)} {_load.Forest}"); break; }
            case "W": _load.UpdateAreas(null); break;
            case "B": { float f(int i) => BitConverter.Int32BitsToSingle(N(i)); bool below = _load.BeginAt(new(f(0), f(1), f(2))); _load.LoadFixed(!below, true, null, FixedLoad.All); Sort([.. _said.Concat(_begun.Select(e => $"load {e.Index} {e.Path}")).Select(x => "start " + x)], _asked); break; }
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
        _said.Clear(); _begun.Clear(); _around.Flags &= (PlacementFlags)15; int state = _around.State; bool thread = _banc.IsThreadBusy; if (Ask("searching") != 0) _around.Flags |= PlacementFlags.IsSearching; Creating.SetValue(_actors.PreActors, Ask("turning")); _load.Update(); _around.Flags &= ~PlacementFlags.IsSearching; if (_banc.IsThreadBusy && !thread) _said.Add("thread"); if (_around.State != state && _around.State == 1) _said.Add("search 1");
        foreach (var a2 in _load.DrawnFarSkies) _said.Add("draw " + ((Actor)a2).Id); foreach (var e in _begun) _said.Add($"load {e.Index} {e.Path}"); Sort(_said, _out);
        _out.AddRange(_asked.Select(x => "asked " + x)); _asked.Clear(); var m = _load.Maps; uint fl = (uint)m.Flags; var b = _load.SkyBodies; string last = string.Concat(_load.Pending.Select(p => string.Concat(BitConverter.GetBytes(p).Select(x => x.ToString("x2"))))).TrimEnd('0');
        _out.Add($"is {fl:x8} {(int)_load.Layer} {_load.CurrentSky} {_load.SmallSkies.First} {_load.SmallSkies.Second} {_load.PreviousSky} {_load.CurrentDungeon} {_load.CurrentHole} {m.VisibleHoles:x16} {_load.HoleBodies:x16} {X(_load.CaveDepth)}");
        _out.Add($"of {b[0]:x16} {b[1]:x16} {string.Concat(_load.CaveBits.SelectMany(BitConverter.GetBytes).Select(x => x.ToString("x2")))} {last} {(_changing ? 3 : 0)} {(_world.HasNoCollision ? 1 : 0)} {(uint)_around.Flags & 0x4800:x}");
        var now = _banc.Entities.Where(e => e.IsBusy || e.IsBound).ToDictionary(e => e.Index, e => $"{(e.State == MapState.Unloading ? 50 + e.Reason : (int)e.State)}.{(e.Set == BancEntity.NoSet ? -1 : e.Set)}.{e.Kind}{(e.IsFixed ? "*" : "")}{(e.OnlyGroups ? "g" : "")}");
        _out.Add("maps " + string.Join(' ', now.Keys.Union(_last.Keys).Order().Where(i => now.GetValueOrDefault(i) != _last.GetValueOrDefault(i)).Select(i => $"{i}:{now.GetValueOrDefault(i, "-")}"))); _last.Clear(); foreach (var (k, x) in now) _last[k] = x;
        _out.Add("skies " + string.Concat(_load.Skies.Select(k => (k.IsFar ? 1 : 0) | (k.State.IsLoaded ? 2 : 0) | (k.Failed ? 4 : 0))));
        _out.Add($"forbids {(uint)_around.Flags & 15} {Forbidden.GetValue(_actors.PreActors)}");
        if (_prefabs) { _out.Add($"prefabs {(_load.Prefabs.Any() ? string.Join(' ', _load.Prefabs.Select(p => $"{p.State}.{p.Id}.{p.Slot}")) : "-")} wait {_load.WantedPrefabs}"); _out.Add("places " + string.Join(' ', Enumerable.Range(_load.Scene!.PrefabEntity, 6).Select(i => _banc[i] is { IsBound: true, Transform: { } t } ? Mark(t) : "-"))); }
        if (_ids.Count != 0) _out.Add($"dungeon {string.Concat(_load.FarDungeons.Select(p => p != null ? 1 : 0))} {string.Join(' ', _load.DungeonFrames.Select(p => $"{_ids[p]}:{(uint)p.Flags:x}"))}");
        if (_parts.Count != 0) _out.Add("parts " + string.Join(' ', _parts.OrderBy(p => p.Key).Select(p => (uint)p.Value.Flags & 1)));
        if (a.Length > 8 && a[8].Length != 0) Question(a[8].Split(' '));
    }
    // what is asked about the maps from outside
    sealed class Bodies(MapCheck c, bool unit, bool body, bool ground, bool left) : IMapBodies
    {
        public bool IsUnitLoaded(string name) => unit; public bool IsLoadedFor(PreActor actor) => body; public bool HasLeftField => left;
        public bool IsCovered(Vector3 at, IReadOnlyList<string> caves) { c._covered = caves.Count == 0 ? "none" : string.Join(',', caves); return ground; }
    }
    string _covered = "-"; Bodies? _ground;
    void Question(string[] q)
    {
        Vector3 at = new(F(q[0]), F(q[1]), F(q[2])), place = new(F(q[3]), F(q[4]), F(q[5])); int N(int i) => int.Parse(q[i]); int map = N(13); var g = _load.GetProgress();
        _out.Add($"progress {g.Fixed} {g.FixedBuilding} {g.FixedAll} {g.Moving} {g.MovingBuilding} {g.MovingAll}"); _out.Add($"at {_load.GetMapPath(at)}|{_load.GetMapName(at)}");
        _out.Add($"mark {_load.GetPlacemarkName(map) ?? "-"} hole {Bit(_load.IsInDeepHole(at))}"); _out.Add($"status {_banc.Status} set {_banc.GetSet(map)}"); _out.Add($"field {Bit(_load.IsMainFieldLoaded)}");
        var p = new PreActor(_any!) { Transform = Transform.Identity with { Position = place }, Flags = PreActorFlags.IsMade | (N(7) != 0 ? PreActorFlags.IsDynamic : 0), Judge = (PreActorJudge)((uint)N(6) << 22), TraverseKinds = (uint)N(8) };
        _covered = "-"; _ground = N(9) != 0 ? new(this, N(10) != 0, N(11) != 0, (N(12) & 1) != 0, N(12) > 1) : null; int pause = (int)_load.GetBodyPause(p, at, N(14) != 0); _out.Add($"pause {pause} {_covered}");
    }
    static string Mark(Matrix34 m) => Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes<Matrix34>([m])))[..8];
    // what is asked for within one frame, sorted: the order between different things says nothing
    static void Sort(List<string> from, List<string> to) => to.AddRange(from.Order(StringComparer.Ordinal));

    // the numbers of each way into the depths and of each island, by tools/ModuleTables/maptables.py
    static int Tables([CallerFilePath] string file = "")
    {
        int n = 0, bad = 0; using var r = new StreamReader(new System.IO.Compression.GZipStream(File.OpenRead(Path.Combine(Path.GetDirectoryName(file)!, "MapTables-1.2.1.txt.gz")), System.IO.Compression.CompressionMode.Decompress));
        while (r.ReadLine() is { } l)
        {
            var a = l.Split(' '); var f = typeof(BancLoadMgr).GetMethod(a[0], BindingFlags.Static | BindingFlags.NonPublic)!; n++;
            string got = X((float)f.Invoke(null, [int.Parse(a[1]), .. a[2..^1].Select(x => (object)F(x))])!); if (got != a[^1] && bad++ < 10) Console.WriteLine($"{l}: {got}");
        }
        Console.WriteLine($"numbers of single holes and islands: {n} answers, {bad} different"); return bad;
    }
    // made-up places of the game data, and points near their edges, by tools/ModuleTables/areareference.py
    static int Places([CallerFilePath] string file = "")
    {
        int n = 0, bad = 0; using var r = new StreamReader(new System.IO.Compression.GZipStream(File.OpenRead(Path.Combine(Path.GetDirectoryName(file)!, "Areas-1.2.1.txt.gz")), System.IO.Compression.CompressionMode.Decompress));
        while (r.ReadLine() is { } l)
        {
            var a = l.Split('\t'); var area = new StaticArea(new MSysROMSharp.Byml.ByamlDocument(Convert.FromHexString(a[0])).Root, "");
            foreach (var p in a[1].Split(',')) { n++; if (area.Contains(V(p[..^2])!.Value) != (p[^1] == '1') && bad++ < 10) Console.WriteLine($"{a[0]} {p}"); }
        }
        Console.WriteLine($"points in places of the game data: {n} answers, {bad} different"); return bad;
    }
    sealed class Rules(ActorMgr actors) : MapWorld(actors) { public LayerRule Rule; public override LayerRule GetRule(ActorBase actor) => Rule; }
    static void Put(object o, string name, object? value)
    {
        for (var t = o.GetType(); t != null; t = t.BaseType) foreach (var n in new[] { name, $"<{name}>k__BackingField" }) if (t.GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly) is { } f) { f.SetValue(o, value); return; }
        throw new MissingFieldException(o.GetType().Name, name);
    }
    // what happens to an actor when the player goes into the depths or comes back, by tools/ModuleTables/leavereference.py
    static int Leaving(ModuleSystem s, [CallerFilePath] string file = "")
    {
        static T New<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T)); int n = 0, bad = 0; var actors = ((ActorModule)s.Modules[ActorModule.Slot].Module!).Actors; var infos = actors.Infos!;
        var tagged = infos.Find(infos.Names.First(x => infos.HasTag(x, "TreasureBox")))!; var plain = infos.Find(infos.Names.First(x => !infos.HasTag(x, "TreasureBox")))!; var load = New<BancLoadMgr>(); var rules = new Rules(actors); Put(load, "_actors", actors); Put(load, "World", rules);
        Put(load, "Maps", new PlacementMaps { DeepHoles = 41 }); var leave = typeof(BancLoadMgr).GetMethod("Leave", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(ActorBase), typeof(bool)])!; var some = (Component)RuntimeHelpers.GetUninitializedObject(typeof(ActorBase).Assembly.GetTypes().First(t => t.IsSubclassOf(typeof(Component)) && !t.IsAbstract)); int[] slots = [43, 54, 128, 146]; uint[] pushes = [1u << 29, 1u << 30, 1u << 31];
        using var r = new StreamReader(new System.IO.Compression.GZipStream(File.OpenRead(Path.Combine(Path.GetDirectoryName(file)!, "Leaving-1.2.1.txt.gz")), System.IO.Compression.CompressionMode.Decompress));
        while (r.ReadLine() is { } l)
        {
            var v = l.Split(' '); int N(int i) => int.Parse(v[i]); uint H(int i) => Convert.ToUInt32(v[i], 16); Vector3 P(string x) => x.Split(',') is var a ? new(F(a[0]), F(a[1]), F(a[2])) : default; n++;
            var p = new PreActor(N(9) != 0 ? tagged : plain) { Flags = (PreActorFlags)H(2), Judge = (PreActorJudge)(H(3) | (N(4) == 1 ? 5u : 900u) << 22) }; if (N(8) != 0) p.Simultaneous = New<SimultaneousGroup>();
            var a = New<GameActor>(); Put(a, "Manager", actors.Processes); Put(a, "Actors", actors); Put(a, "RequestNode", new LinkedListNode<BaseProc>(a)); Put(a, "LinkData", New<ProcessLinkData>()); Put(a, "_slots", slots.Where((_, i) => (N(7) >> i & 1) != 0).ToDictionary(x => x, _ => some)); a.PreActor = p; a.State = ProcessState.Calc;
            a.GameFlags = N(5) != 0 ? GameActorFlags.UnloadsGoingUp : 0; Put(a, "UnloadsGoingDown", N(6) != 0); var at = P(v[13]); a.Transform = Transform.Identity with { Position = at }; a.Home = a.Transform with { Position = at + new Vector3(N(10) != 0 ? 0 : 5, 0, 0) };
            uint before = N(11) != 0 ? 0 : 7u << 29; a.Flags = (ProcessFlags)before; rules.Rule = (LayerRule)N(1); load.BasePosition = v[12] == "-" ? new(float.NaN) : P(v[12]); leave.Invoke(load, [a, N(0) != 0]);
            uint f = (uint)a.Flags & ~before; var did = pushes.Where(x => (f & x) != 0).Select(x => "push" + BitOperations.Log2(x)).ToList(); if ((f & (uint)ProcessFlags.Delete) != 0) did.Add("delete6"); if ((f & 1) != 0) did.Add("sleep0"); if (((uint)a.ActorFlags >> 27 & 1) != 0) did.Add("mark");
            string got = did.Count == 0 ? "-" : string.Join('+', did); if (got != v[^1] && bad++ < 10) Console.WriteLine($"{l}: {got}");
        }
        Console.WriteLine($"actors when the player changes the layer: {n} cases, {bad} different"); return bad;
    }
    static ModuleSystem Started(string romfs) { var s = new ModuleSystem(new MSysEngineSharp.Game.ZeldaGameSystem(), MSysROMSharp.FileSystem.ResourceSystem.OpenRomfs(romfs), MSysROMSharp.Messages.SystemRegion.America, MSysROMSharp.Messages.SystemLanguage.English); s.Prepare(); return s; }
    public new static int Run(string[] args) => (Tables() + Places() + Leaving(Started(args[1])) == 0 ? 0 : 1) | Run(args, "Maps-1.2.1.txt.gz", "walks over the maps", (head, s) => new MapCheck(head, s));
}
