using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using MSysROMSharp.Actor;
using MSysROMSharp.Banc;
using MSysEngineSharp.Maps;
using MSysEngineSharp.Game.Actors;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Processes;

/// <summary>The cases of tools/ModuleTables/placementreference.py: the search around the player, the sets of PreActors, how they get actors, and the AI groups.</summary>
sealed class PlacementCheck : ProcessCheck, ITraverseJudge, IPreActorRenderer
{
    readonly Mgr _actors; readonly PlacementMgr _around; readonly List<PreActor> _pres = []; readonly Dictionary<PreActor, Extra> _extra = []; readonly List<Group> _groups = []; readonly List<SimultaneousGroup> _sims = []; readonly Dictionary<int, ActorBase> _made = []; readonly ActorInfo[] _infos; readonly Vector3?[] _at = new Vector3?[3]; readonly Dictionary<string, string> _seen = []; bool _queued;
    PreActorMgr All => _actors.PreActors;

    static int[] I(string s) => [.. s.Split(',').Select(int.Parse)];
    static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
    static uint X(string s) => Convert.ToUInt32(s, 16);
    static string B(float f) => BitConverter.SingleToUInt32Bits(f).ToString("x8");
    const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
    static readonly DistanceType[] Types = [.. Enum.GetValues<DistanceType>()];

    PlacementCheck(string head, ModuleSystem s, ActorInfo[] infos, int maps = 0) : base("case\t40 20 60 60 8 16 16", s)
    {
        var v = head.Split('\t')[1].Split(' '); _actor.Actors = _actors = new(this, s, _m); _actors.SetPlacement(new Wanted()); _infos = infos; var g = I(v[0]);
        (int, int, int)[] sets = [.. new[] { v[8], v[9] }.Where(t => t != "-").SelectMany(t => t.Split(';')).Select(t => I(t.Replace('.', ','))).Select(t => (t[0], t[1], t[2]))]; All.Initialize(sets);
        All.Groups.ListRoom = int.Parse(v[10]); All.Groups.RequestRoom = int.Parse(v[11]); All.Groups.Interval = byte.Parse(v[12]); var bits = I(v[13]);
        for (int i = 0; i < 4; i++) { if ((bits[i] & 1) != 0) All.AlwaysNear.Add(infos[i]); if ((bits[i] & 2) != 0) All.StartsVisible.Add(infos[i]); }
        if (v[14] == "1") All.BeforeTurn = p => Say($"before {No(p)}"); All.Emptying += q => Say($"emptying {q.Index} {q.Actors.Count}");
        All.Request = (p, r) => { bool ok = Answer() < 9; Say($"create {No(p)} {Bit(r.StartsAsleep)} {Bit(r.Begins == true)} {Bit(r.MayBegin)} {(int)r.Queue} {Bit(ok)}"); return ok; }; All.OnWake = a => Say($"wake {_made.First(m => m.Value == a).Key} 1");
        _actors.Around = _around = new(_actors, this, new() { MinX = g[0], MinZ = g[1], MaxX = g[2], MaxZ = g[3], SmallestSquare = int.Parse(v[1]), PreActors = int.Parse(v[2]), Found = I(v[3]), AIGroups = int.Parse(v[4]), Distance = F(v[5]), DistanceType = Types[int.Parse(v[6])], Squares = int.Parse(v[7]) }) { Renderer = this };
        _around.Searched += _ => Say("searched"); _around.Reset += () => Say("forgotten"); _around.OnUpdateQueue = () => _queued = true;
        if (maps != 0) _maps = new(_actors, _files = new(this, s), maps, sets.Length) { RetryFrames = 1, SetPosition = v => Say($"position {B(v.X)} {B(v.Y)} {B(v.Z)}"), Judged = (set, how) => Say($"judge {set} {how}") }; if (_maps != null) _actors.Processes.Requests.MapCancelled = set => Say($"cancel {set}"); Show();
    }

    readonly BancMgr? _maps; readonly MapFiles? _files; static readonly HashSet<string> OfPlacement = ["emptying", "searched", "forgotten", "collision", "nav", "visibility", "leave"];
    void Say(string s) { if (_maps == null || !OfPlacement.Contains(s.Split(' ')[0])) _out.Add(s); }
    int Say(string s, int v) { Say($"{s} {v}"); return v; }
    int No(PreActor p) => _extra[p].No;
    bool Ask(string s, PreActor p, bool v) { Say($"{s} {No(p)} {Bit(v)}"); return v; }

    sealed record Extra(int No, float Radius, bool Drawn);
    sealed class Actor : GameActor { public Actor() : base(null!, null!) { } public string Bits => $"{(uint)ActorFlags:x} {(uint)GameFlags:x} {(UnloadsGoingDown ? 0x800000 : 0):x}"; }
    sealed class Wanted : IActorPlacement { public bool IsWanted(PreActor p) => true; public int GetPriority(PreActor p) => 0; public bool IsPresent(ActorBase a) => true; public bool IsFar(PreActor p, ActorBase a) => false; }
    sealed class Data(PlacementCheck c) : IActorGameData { public bool? GetBool(uint name, bool exp) { c.Say($"presence {name}"); return null; } }

    sealed class Mgr : ActorMgr
    {
        readonly PlacementCheck _c; public Mgr(PlacementCheck c, ModuleSystem s, BaseProcMgr m) : base(s, m, () => (m.Frame, m.Frame)) { _c = c; GameData = new Data(c); }
        protected internal override void SetCollision(PreActor p, bool on) => _c.Say($"collision {p.Hash} {Bit(on)}");
        protected internal override void SetNavMesh(PreActor p, bool on) => _c.Say($"nav {p.Hash} {Bit(on)}");
        protected internal override void UpdateVisibility(PreActor p) => _c.Say($"visibility {_c.No(p)}");
    }

    sealed class Presence(PlacementCheck c, int no) : IActorPresence
    {
        public bool IsPresent => throw new NotSupportedException(); public bool IsKeptByActor => throw new NotSupportedException();
        public bool WantsSleep { get { bool v = c.Answer() >= 3; c.Say($"sleeps {no} {Bit(v)}"); return v; } }
        public void OnTakenOver() => c.Say($"takenOver {no}");
        public void SetCalculating(bool on) => c.Say($"calculates {no} {Bit(on)}");
    }

    sealed class Group(PlacementCheck c, int no, int set, int index, bool logic) : ActorAIGroup(set, index)
    {
        public byte Waits, Entered; public bool Paused;
        protected internal override bool HasLogic => logic; protected internal override (byte Waits, byte Entered) LogicState => (Waits, Entered);
        protected override void Enter(float rate, float seconds) => c.Say($"enter {no}"); protected override void Update() => c.Say($"update {no}"); protected override void Leave() => c.Say($"leave {no}");
        protected override bool KeepsNear() { bool v = c.Answer() < 5; c.Say($"keeps {no} {Bit(v)}"); return v; }
        protected override void CalcMeta() => c.Say($"share {no}"); protected override void SyncShared() => c.Say($"share {no}"); protected override void OnPaused() => Paused = true;
    }

    // the maps of bancreference.py. When a file is there, the case says
    sealed class MapFiles(PlacementCheck c, ModuleSystem system) : IMapFiles
    {
        static readonly (string Path, int Groups, int Actors)[] Maps = [("Banc/BossVehicle/KogaWithRide_Floater_00_Dynamic", 0, 0), ("Banc/LargeDungeon/Merged/Mrg_3d4241ed_10737322039731046523", 0, 2), ("Banc/MainField/Merged/Mrg_J-3_MrgD100_AO-BH-BC-1A9A1166", 0, 4),
            ("Banc/MainField/DeepHole/Set_DragonRail_Static", 1, 5), ("Banc/MainField/Cave/Well_0042_GroupSet_000_Static", 2, 11), ("Banc/MainField/Sky/Eldin_SkyIsland01_Static", 4, 13)];
        public readonly Dictionary<BancEntity, char> State = []; public Queue<char> Next = [];
        public bool Begin(BancEntity map) { char a = Next.TryDequeue(out char x) ? x : 'r'; c.Say($"asks {map.Index} {"rpm".IndexOf(a)}"); State[map] = a; return a != 'x'; }
        public MapFileState Poll(BancEntity map, out BancFile? file)
        {
            file = null; if (State[map] == 'p') return MapFileState.Pending; if (State[map] == 'm') return MapFileState.Missing; var m = Maps[int.Parse(map.Path)]; file = system.Resources.LoadBanc(m.Path + ".bcett.byml");
            if (file.Actors.Count != m.Actors || file.AIGroups.Count != m.Groups) throw new InvalidDataException($"{m.Path} has {file.AIGroups.Count} groups and {file.Actors.Count} actors"); return MapFileState.Ready;
        }
    }
    int? MapStep(string n, string[] v)
    {
        var m = _maps!; int N(int i) => int.Parse(v[i]); Func<BancEntity, bool> Which(int i) => e => (N(i) >> e.Index & 1) != 0;
        switch (n)
        {
            case "files": _files!.Next = new(v[0]); break;
            case "file": _files!.State[m.Entities[N(0)]] = v[1][0]; break;
            case "find": return m.FindFree();
            case "ask": return m.Request(N(0), v[1], N(2));
            case "shared": return m.RequestShared(N(0), v[1], N(2), N(3) != 0);
            case "add": return Bit(m.AddActors(N(0)));
            case "unload": return Bit(m.Unload(N(0)));
            case "invalidate": return Bit(m.Unload(N(0), N(1)));
            case "later": return Bit(m.RequestUnload(() => Say("unloads")));
            case "own": m.DestroyOwn(Which(0)); break;
            case "set": m.DestroyShared(N(0), v[1] == "-" ? null : Which(1)); break;
            case "all": m.DestroyAll(); break;
            case "calc": m.Calc(); break;
            case "thread": m.RunThread(); break;
            case "position": m.NextPosition = new(F(v[0]), 0, F(v[1])); break;
            case "refs": All.Sets[N(0)].ReferenceCount = N(1); break;
            case "deletions": All.ProcessDeletions(false); break;
            default: throw new InvalidDataException(n);
        }
        return null;
    }

    // ---- what is asked ----

    void ITraverseJudge.OnStartTraverse(int id) => Say("starts"); void ITraverseJudge.OnEndTraverse() => Say("ends");
    TraverseState ITraverseJudge.GetTraverseState(PreActor p, TraverseKind kind) { int d = Answer(), v = d < 7 ? 0 : d == 7 ? 1 : 2; Say($"state {No(p)} {(int)kind} {v}"); return (TraverseState)v; }
    float ITraverseJudge.GetLoadRadius(PreActor p) => _extra[p].Radius;
    bool ITraverseJudge.ComesBack(PreActor p) => Ask("comes", p, Answer() >= 8); bool ITraverseJudge.IsWanted(PreActor p) => Ask("wanted", p, Answer() < 8); bool ITraverseJudge.ShowsModel(PreActor p) => Ask("shows", p, Answer() < 8);
    int ITraverseJudge.PositionCount => 3; Vector3? ITraverseJudge.GetPosition(int i) => _at[i];
    int IPreActorRenderer.Status { get { int d = Answer(); return Say("status", d < 5 ? 0 : d < 8 ? 3 : 1); } }
    public bool IsWaiting { get; private set; }
    bool IPreActorRenderer.Process(TraverseGroup g) => Say("process", Bit(Answer() < 8)) != 0; bool IPreActorRenderer.IsReady(TraverseGroup g) => Say("ready", Bit(Answer() < 7)) != 0; bool IPreActorRenderer.WasDrawn(PreActor p) => _extra[p].Drawn;

    // ---- steps ----

    PreActor Make(string[] v)
    {
        int no = _pres.Count; var p = new PreActor(_infos[int.Parse(v[4])]) { PresenceFlag = v[7] == "0" ? 0 : 100u + (uint)_pres.Count, TraverseKinds = uint.Parse(v[1]), Flags = (PreActorFlags)X(v[0]) | PreActorFlags.IsMade }; var at = v[3].Split(',');
        p.Transform = p.Transform with { Position = new(F(at[0]), 0, F(at[1])) }; if (v[5] == "1") p.Presence = new Presence(this, no); p.Hash = (ulong)no; _pres.Add(p); _extra[p] = new(no, F(v[2]), v[6] == "1"); return p;
    }
    protected override void Step(string line)
    {
        var a = line.Split(' ')[1..]; var v = a[1..]; PreActor P(int i) => _pres[int.Parse(v[i])]; int N(int i) => int.Parse(v[i]); int? result = null;
        if (a[0][0] == ':') result = MapStep(a[0][1..], v); else switch (a[0])
        {
            case "answers": SetAnswers(v[0]); break;
            case "place": _at[N(0)] = v[1] == "-" ? null : new(F(v[1]), 0, F(v[2])); break;
            case "pre": All.Sets[N(0)].Add(Make(v[1..])); break;
            case "dyn": { var p = Make(v); p.Flags |= PreActorFlags.IsDynamic; _actors.AddDynamic(p); break; }
            case "link": P(0).Link(P(1), v[2]); break;
            case "group":
                { var g = (Group)All.Groups.Create(N(0), i => new Group(this, _groups.Count, N(0), i, v[2][0] == '1') { Hash = ulong.Parse(v[1]), Waits = (byte)(v[2][1] - '0'), Entered = (byte)(v[2][2] - '0') })!; _groups.Add(g); g.Members = [.. I(v[3]).Select(i => i < 0 ? null : _pres[i])]; foreach (var p in g.Members) if (p != null) p.AIGroup = g; break; }
            case "publish": All.Groups.Publish(N(0)); break;
            case "sim": { var g = new SimultaneousGroup([.. I(v[1]).Select(i => _pres[i])]) { IsNew = true }; _sims.Add(g); foreach (var p in g.Members) p.Simultaneous = g; break; }
            case "logic": (_groups[N(0)].Waits, _groups[N(0)].Entered) = ((byte)(v[1][0] - '0'), (byte)(v[1][1] - '0')); break;
            case "calc": _around.Calc(); break;
            case "thread": if (_around.IsBusy) _around.RunOne(); if (_queued) Say("queue"); _queued = false; break;
            case "forbid": _around.Forbid(N(0) != 0); break;
            case "around": result = Bit(_around.SearchAround(N(0) != 0)); break;
            case "mode": _around.Flags = (PlacementFlags)((uint)_around.Flags & ~X(v[0]) | X(v[1])); break;
            case "first": result = Bit(_around.BeginFirstSearch()); break;
            case "interval": _around.Interval = F(v[0]); break;
            case "waits": IsWaiting = N(0) != 0; break;
            case "register": _around.Register(P(0)); break;
            case "forget": _around.ResetFound(); break;
            case "take": result = All.Take(N(0))?.Index ?? int.MinValue; break;
            case "invalid": All.Invalidate(N(0)); break;
            case "delete": result = Bit(All.RequestDelete(N(0), N(1) != 0)); break;
            case "finish": result = Bit(All.FinishDelete(N(0))); break;
            case "actor":
                {
                    var p = P(0); if (!_made.TryGetValue(N(1), out var o)) { _made[N(1)] = o = (Actor)RuntimeHelpers.GetUninitializedObject(typeof(Actor)); typeof(BaseProc).GetField("<Manager>k__BackingField", Hidden)!.SetValue(o, _m); typeof(ActorBase).GetField("<Actors>k__BackingField", Hidden)!.SetValue(o, _actors); typeof(ActorBase).GetField("_slots", Hidden)!.SetValue(o, new Dictionary<int, Component>()); }
                    o.State = (ProcessState)N(2); o.Flags = (ProcessFlags)X(v[3]); o.ActorFlags = (ActorFlags)X(v[4]); p.Actor = o; p.ActorMark = N(5); p.Flags = (PreActorFlags)((uint)p.Flags & ~0x1c0000u | 0x80000 | (uint)N(6) << 20); break;
                }
            case "room": _actors.DynamicRoom = N(0); break;
            case "leaves":
                {
                    var p = P(0); var o = (Actor)p.Actor!; o.PreActor = p; p.TraverseKinds = uint.Parse(v[2]); p.Judge = (PreActorJudge)X(v[3]); p.MoreFlags = X(v[4]); p.ExtraRadius = v[5] == "nan" ? float.NaN : F(v[5]); p.Scale = new(1, 2, .5f);
                    int before = p.Home?.ReferenceCount ?? 0; var home = p.Home; o.UpdateUserState((ProcessFlags)X(v[1])); var q = o.PreActor!; if (q != p) { _extra[q] = _extra[p] with { No = _pres.Count }; _pres.Add(q); }
                    Say($"now {No(q)} refs {(home?.ReferenceCount ?? 0) - before} actor {o.Bits}"); foreach (var x in new[] { p, q }.Distinct()) Say($"is {No(x)} {Fields(x)}"); break;
                }
            case "gone": { var p = P(0); p.Actor = null; p.ActorMark = 0; p.Flags = (PreActorFlags)((uint)p.Flags & ~0x1c8000u | X(v[1])); break; }
            case "flag": P(0).Flags = (PreActorFlags)((uint)P(0).Flags & ~X(v[1]) | X(v[2])); break;
            case "turn": result = (int)All.TurnToActor(P(0)); break;
            case "remake": result = (int)All.Remake(P(0), N(1)); break;
            case "mesh": P(0).SetNavMesh(N(1) == 1, _actors); break;
            case "enable": result = (int)All.TryEnable(P(0), N(1)); break;
            case "allow": All.SetAllowed(P(0)); break;
            case "together": All.EndTogether(N(0) != 0); break;
            case "noturn": All.Forbid(N(0) != 0); break;
            case "partner": All.PartnerMode = (uint)N(0); break;
            case "ask": All.Groups.Request(_groups[N(0)]); break;
            case "frame": _m.ProcessLists(); break;
            case "ai": All.Groups.IsPaused = N(1) != 0; if (N(0) == 0) All.Groups.PreCalc(); else if (N(0) == 1) All.Groups.MetaCalc(); else All.Groups.PostCalc(); break;
            default: throw new InvalidDataException(a[0]);
        }
        if (result != null) Say($"gives {result}"); Show();
    }
    static string Fields(PreActor p)
    {
        var t = p.Transform; float[] at = [t.Position.X, t.Position.Y, t.Position.Z, t.R00, t.R01, t.R02, t.R10, t.R11, t.R12, t.R20, t.R21, t.R22, p.Scale.X, p.Scale.Y, p.Scale.Z];
        return $"{p.Hash:x} {p.PresenceFlag} {(uint)p.Judge:x} {(float.IsNaN(p.ExtraRadius) ? "7fc00000" : B(p.ExtraRadius))} {p.MoreFlags:x} {p.TraverseKinds:x} {p.Index} {Bit(p.Presence != null)} {string.Join(' ', at.Select(B))}";
    }
    void Show()
    {
        string List<T>(IEnumerable<T> l, Func<T, string> f) => string.Join(' ', l.Select(f)) is { Length: > 0 } s ? s : "-"; string G(AIGroupId g) => $"{g.Set}.{g.Index}"; var p = _around;
        if (_maps is { } m)
        {
            foreach (var e in m.Entities) Line($"m{e.Index}", $"{(int)e.State | e.Step << 3 | e.Reason << 6:x} {Bit(e.IsBound)} {e.Set} {e.Kind} {Bit(e.IsFixed)} {Bit(e.OnlyGroups)}");
            Line("sets", string.Join(' ', m.Sets)); Line("done", Bit(m.IsUnloadDone).ToString()); Line("next", m.NextPosition is { } to ? $"{B(to.X)} {B(to.Z)}" : "-"); Line("bmail", List(m.Messages, x => x)); Line("placement", $"{(uint)p.Flags:x}");
            foreach (var x in All.Sets) Line($"s{x.Index}", $"{(uint)x.Flags:x} {x.Actors.Count} {All.Groups[x.Index].Count} {x.ReferenceCount}"); return;
        }
        Line("placement", $"{(uint)p.Flags:x} {p.State} {B(p.UntilNext)} {B(p.CoolDown)} {B(p.RenderWait)} {p.TraverseId} {p.FirstSearch} {B(p.Interval)}"); Line("cells", string.Join(' ', p.Cells)); Line("mail", List(p.Messages, m => m));
        for (int k = 0; k < 3; k++) Line($"found{k}", List(p.Found[(TraverseKind)k], x => No(x).ToString())); Line("near", List(p.FoundAIGroups, G)); Line("list", List(All.Groups.List, G));
        foreach (var x in _pres) if (x.Has(PreActorFlags.IsDynamic) || x.Home?.Actors.Contains(x) == true) Line($"p{No(x)}", $"{(uint)x.Flags:x} {x.TraverseId} {x.TraverseLevel} {x.ModelAlpha} {x.ActorMark} {Bit(x.Actor != null)}");
        foreach (var x in All.Sets) Line($"s{x.Index}", $"{(uint)x.Flags:x} {x.Actors.Count} {All.Groups[x.Index].Count}");
        for (int i = 0; i < _groups.Count; i++) { var g = _groups[i]; Line($"g{i}", $"{g.TraverseId} {(int)g.Step} {(int)g.StepBefore} {Bit(g.StaysNear) | Bit(g.IsRequested) << 1 | Bit(g.IsComplete) << 2} {Bit(g.Paused)} 0"); }
        for (int i = 0; i < _sims.Count; i++) Line($"t{i}", Bit(_sims[i].IsNew).ToString());
        void Line(string k, string t) { if (_seen.TryGetValue(k, out var old) && old == t) return; _seen[k] = t; Say($". {k} {t}"); }
    }

    public new static int Run(string[] args)
    {
        ActorInfo[]? infos = null; bool maps = args[0] == "--bancmodule";
        return Run(args, maps ? "BancModule-1.2.1.txt.gz" : "Placement-1.2.1.txt.gz", maps ? "series of steps with the maps" : "series of steps with the placement", (head, s) =>
        {
            if (infos == null) { var all = s.Resources.ActorInfos.Names.Select(n => s.Resources.ActorInfos.Find(n)!); ActorInfo[] Two(bool far) => [.. all.Where(i => i.Flags.HasFlag(ActorInfoFlags.IsFarActor) == far).Take(2)]; var (n, f) = (Two(false), Two(true)); infos = [n[0], f[0], n[1], f[1]]; if (args.Contains("-names")) foreach (var i in infos) { var p = new PreActor(i); p.Begin(); Console.WriteLine($"{i.Name} {i.Flags} {p.TraverseKinds}"); } }
            if (maps) { var t = head.Split('\t', ' '); return new PlacementCheck($"{t[0]}\t{string.Join(' ', t[2..])}", s, infos, int.Parse(t[1])); } return new PlacementCheck(head, s, infos);
        });
    }
}
