using MSysROMSharp.Actor;
using MSysROMSharp;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Processes;
using System.Numerics;

namespace MSysEngineSharp.Actors;

/// <summary>What came of asking for an actor, with the numbers of the exe.</summary>
public enum ActorCreateResult { Ok = 0, Blocked = 1, NoName = 2, NotInTable = 3, Cancelled = 4, NoActorName = 5, UnknownClass = 6, NoMemory = 7, NotMade = 8 }

/// <summary>How an actor is asked for (ActorMgr::CreateArg, 0xa8 bytes). What is said about the PreActor "made for it" does nothing to one that was there before.</summary>
public sealed class ActorCreateRequest
{
    /// <summary>Gets a unit, by which the one who asks finds the actor. It must not have one yet; if there is none left the actor is not made. Only for <see cref="ActorMgr.RequestCreate"/>.</summary>
    public ProcessHandle? Handle { get; init; }
    public ProcessQueueKind Queue { get; init; } = ProcessQueueKind.Last;
    public ActorCopyConfig? Copy { get; init; }
    /// <summary>+0x68, +0x70 and +0x78.</summary>
    public BaseProc? Parent { get; init; }
    public BaseProc? Dependent { get; init; }
    public BaseProc? LinkTo { get; init; }
    /// <summary>+0x80: what asks for it.</summary>
    public ActorMaker Maker { get; init; }
    /// <summary>+0x48.</summary>
    public bool StartsAsleep { get; init; }
    /// <summary>+0x49: the PreActor made for it gets <see cref="PreActorFlags.WaitsForOthers"/>.</summary>
    public bool WaitsForOthers { get; init; }
    /// <summary>+0x4a: the PreActor made for it gets <see cref="PreActorFlags.KeepsActor"/>.</summary>
    public bool KeepsActor { get; init; }
    /// <summary>+0x4c, if +0x4d is set: it does not wait for the neighbourhood to be loaded. Null: only if it has a <see cref="Handle"/>, or is made right now.</summary>
    public bool? Begins { get; init; }
    /// <summary>+0x4b.</summary>
    public bool MayBegin { get; init; }
    /// <summary>+0x4e, if +0x4f is set: true gives its PreActor <see cref="PreActorFlags.UsesPlacement"/>. Null: if all actors that it is tied to (<see cref="Parent"/>, <see cref="Dependent"/>, <see cref="LinkTo"/>) have it.</summary>
    public bool? UsesPlacement { get; init; }
    /// <summary>The actor is there (it begins some frames later).</summary>
    public Action<ActorBase>? OnCreated { get; init; }
    /// <summary>+0, with bit 0 of +0x90: where it begins. Null: where its PreActor is.</summary>
    public Vector3? Position { get; init; }
    /// <summary>+0xc, with bit 1: how it is turned. The position in it does not count.</summary>
    public Transform? Rotation { get; init; }
    /// <summary>+0x30, with bit 2.</summary>
    public Vector3? Scale { get; init; }
    /// <summary>+0x40: <see cref="PreActor.InstanceName"/> of the PreActor made for it.</summary>
    public string InstanceName { get; init; } = "";
    /// <summary>+0x58 and +0x60: <see cref="PreActor.Overwrite"/>, if it has none yet.</summary>
    public object? Overwrite { get; init; }
    /// <summary>The caller has the last word on the PreActor: false turns the request down.</summary>
    public Func<PreActor, bool>? OnPreActor { get; init; }
}

/// <summary>Makes actors and knows them all (engine::actor::ActorMgr, with PreActorMgr). The classes of actors are registered by the game.</summary>
public class ActorMgr
{
    private sealed class NoPlacement : IActorPlacement { public bool IsWanted(PreActor actor) => true; public int GetPriority(PreActor actor) => 0; public bool IsPresent(ActorBase actor) => true; public bool IsFar(PreActor p, ActorBase actor) => false; }

    private readonly Dictionary<string, Func<ActorMgr, ActorArg, ActorBase?>> _classes = []; private readonly LinkedList<ActorBase> _ready = []; private readonly List<PreActor> _dynamic = []; private int _nextNumber; private IActorPlacement? _placement;
    private readonly Dictionary<string, Actor?> _data = [];

    public ActorMgr(ModuleSystem system, BaseProcMgr processes, Func<(uint, uint)> calcFrame) { System = system; Processes = processes; _calcFrame = calcFrame; PreActors = new(this); }
    private readonly Func<(uint Now, uint Before)> _calcFrame;

    public ModuleSystem System { get; }
    public BaseProcMgr Processes { get; }
    /// <summary>ActorModule+0x154.</summary>
    public uint CalcFrame => _calcFrame().Now;
    /// <summary>ActorModule+0x150.</summary>
    public uint PreviousCalcFrame => _calcFrame().Before;
    /// <summary>What the game knows about actors, from the romfs. Null: nothing.</summary>
    public ActorInfoTable? Infos { get => _infos ??= _knows ? System.Resources.ActorInfos : null; set { _infos = value; _knows = value != null; } } private ActorInfoTable? _infos; private bool _knows = true;
    /// <summary>Puts together the files of an actor. Null: actors get no files and no components.</summary>
    public ActorLoader? Loader { get => _loader ??= _loads ? new(System.Resources) : null; set { _loader = value; _loads = value != null; } } private ActorLoader? _loader; private bool _loads = true;
    /// <summary>Without it no actor depends on the game data.</summary>
    public IActorGameData? GameData { get; set; }
    /// <summary>Whether actors are wanted, present or far. Without a placement they always are the first two, and never far.</summary>
    public IActorPlacement Placement => _placement ?? None; private static readonly NoPlacement None = new();
    public bool HasPlacement => _placement != null;
    public void SetPlacement(IActorPlacement? placement) => _placement = placement;
    /// <summary>+0xe1, bit 1: no actor is made.</summary>
    public bool IsBlocked { get; set; }
    /// <summary>+0x48: how much memory an actor gets if its info does not say.</summary>
    public long InstanceHeapSize { get; set; }
    /// <summary>+0xe0, and bit 0 of +0xe1: <see cref="ProcessArg.HasFrameHeap"/> and <see cref="ProcessArg.AdjustsHeap"/> of every actor.</summary>
    public bool HasFrameHeaps { get; set; }
    public bool AdjustsHeaps { get; set; } = true;
    /// <summary>+0x70: how many there are.</summary>
    public int Count { get; private set; }
    /// <summary>+0x78: those that got as far as being asked whether they are ready.</summary>
    public IEnumerable<ActorBase> Ready => _ready;
    /// <summary>engine::actor::PreActorMgr: the PreActors of the maps.</summary>
    public PreActorMgr PreActors { get; }
    /// <summary>engine::actor::PlacementMgr. Null: there is no map.</summary>
    public PlacementMgr? Around { get; set; }
    /// <summary>PreActors that do not come from a map.</summary>
    public IReadOnlyList<PreActor> DynamicPreActors => _dynamic;
    /// <summary>For how many of these there is room (+0x100 of the PreActorMgr, +0x138 of the settings of the module).</summary>
    public int DynamicRoom { get; internal set; } = 0x400;
    /// <summary>+0x58: an actor begins, or begins anew.</summary>
    public event Action<ActorBase>? ActorReset;

    internal void AddDynamic(PreActor p) => _dynamic.Add(p);
    /// <summary>For the checker: what is done to a PreActor besides its flags.</summary>
    internal Action<string, PreActor?>? Trace;

    internal void ResetNumbers() => _nextNumber = 0;
    internal int NextNumber() { int n = _nextNumber++; return n == -1 ? _nextNumber++ : n; }
    internal void OnMade() => Count++;
    internal void OnGone(ActorBase a) { Count--; if (a.PreActor is { } p) { p.AddReference(-1); if (p.Has(PreActorFlags.IsDynamic)) _dynamic.Remove(p); } }
    internal void Register(ActorBase a) { Trace?.Invoke("register", null); _ready.AddLast(a); }
    internal void Unregister(ActorBase a) { Trace?.Invoke("unregister", null); _ready.Remove(a); }
    internal void OnReset(ActorBase a) => ActorReset?.Invoke(a);

    /// <summary>makeActorPair (0x7100ae2790): in this frame they are far only together.</summary>
    public void MakePair(ActorBase a, ActorBase? b)
    {
        if (_pairs.Count >= PairRoom) return; BaseProcLink x = new(), y = new(); x.Connect(a); y.Connect(b); _pairs.Add((x, y)); a.ActorFlags |= ActorFlags.Paired;
        var r = new BaseProcReference(); if (r.Set(y.Process)) b!.ActorFlags |= ActorFlags.Paired; r.Set(null);
    }
    private readonly List<(BaseProcLink, BaseProcLink)> _pairs = []; private readonly List<ConstraintGroup> _tied = []; private readonly FarDeleteNode[] _roots = [.. Enumerable.Range(0, 64).Select(_ => new FarDeleteNode())];
    /// <summary>How many pairs and groups there can be in a frame (+0x98 and +0x94 of the module's settings).</summary>
    public int PairRoom { get; set; } = 0x400;
    public int ConstraintGroupRoom { get; set; } = 0x400;

    /// <summary>registerConstraintGroup (0x71007564dc).</summary>
    internal void RegisterConstraintGroup(ConstraintGroup g) { if (_tied.Count < ConstraintGroupRoom && !_tied.Contains(g)) _tied.Add(g); }

    /// <summary>
    /// processFarDeleteGroups (0x7100a88bec), at the end of calc: actors that belong together get the same root for this frame. In the next one they are only far if all of them were.
    /// The exe goes through the groups in the order of their addresses, the library in the order in which they were noted.
    /// </summary>
    internal void ProcessFarDeleteGroups()
    {
        uint frame = Processes.Frame; int used = 0; FarDeleteNode? Root() { if (used == _roots.Length) return null; var r = _roots[used++]; r.Clear(); return r; }
        FarDeleteNode? Find(ActorBase? a) => a == null ? null : a.PreActor?.FarGroup ?? a.FarDelete.Root(frame);
        void Append(FarDeleteNode root, ActorBase a) { if (a.PreActor?.FarGroup is { } own) { if (own != root) root.Add(frame, own, true); } else root.Add(frame, a.FarDelete, (a.StateBits & 0xc00) == 0); }
        foreach (var g in _tied)
        {
            var links = g.Actors.Select(a => { var l = new BaseProcLink(); l.Connect(a); return l; }).ToArray();
            FarDeleteNode? root = null; foreach (var l in links) if ((root = Find((ActorBase?)l.MadeProcess)) != null) break;
            if ((root ?? Root()) is not { } to) continue; foreach (var l in links) if (l.MadeProcess is ActorBase a) Append(to, a);
        }
        _tied.Clear();
        foreach (var (a, b) in _pairs)
        {
            if ((Find((ActorBase?)a.MadeProcess) ?? Find((ActorBase?)b.MadeProcess) ?? Root()) is not { } root) continue;
            foreach (var l in (BaseProcLink[])[a, b]) if (l.MadeProcess is ActorBase x) { Append(root, x); x.ActorFlags |= ActorFlags.Paired; }
        }
        _pairs.Clear();
    }

    /// <summary>PreActorRenderer::updatePreActorVisibility: the model of the PreActor.</summary>
    protected internal virtual void UpdateVisibility(PreActor p) { Trace?.Invoke("visibility", p); System.StandIns.Report("actors: the models that stand in for actors (PreActorRenderer)"); }
    /// <summary>PreActor::disable (0x7100936ebc).</summary>
    /// <summary>deleteAllActors (0x71010930dc): all that have begun are asked to go.</summary>
    public void DeleteAll(int reason) { AllDeleted?.Invoke(reason); foreach (var a in Processes.All.OfType<ActorBase>().ToArray()) if (a.State >= ProcessState.Initialized) a.RequestDelete(reason); }
    /// <summary>For the checker: DeleteAll was called.</summary>
    internal Action<int>? AllDeleted;
    /// <summary>clearActorLists (0x7101093170), which clears nothing: whether none is left that has begun.</summary>
    public bool HasNoActors => !Processes.All.OfType<ActorBase>().Any(a => a.State >= ProcessState.Initialized);
    protected internal virtual void Disable(PreActor p) { if (Trace != null) Trace("disable", p); else PreActors.Disable(p); }
    /// <summary>PreActor::enable (0x7100b22298): it is in use again.</summary>
    protected internal virtual void Enable(PreActor p) { if (Trace != null) Trace("enable", p); else PreActors.Enable(p); }
    protected internal virtual void TryEnable(PreActor p) { if (Trace != null) Trace("tryEnable", p); else PreActors.TryEnable(p, 0); }
    /// <summary>The state 5 of the PlacementTraverser: its place in the map is gone.</summary>
    protected internal virtual bool IsRemovedByTraverser(PreActor p) => false;

    // ---- made ----

    private readonly Dictionary<string, Func<ActorBase, ActorComponent, Component>> _components = [];
    /// <summary>Tells how to make the components of a type. The others get a <see cref="StandInComponent"/>.</summary>
    public void RegisterComponent(string type, Func<ActorBase, ActorComponent, Component> make) => _components[type] = make;
    internal Component MakeComponent(ActorBase actor, ActorComponent data)
    {
        if (_components.TryGetValue(data.Name, out var make)) return make(actor, data);
        System.StandIns.Report($"actors: component {data.Name}"); return new StandInComponent(actor, data);
    }

    /// <summary>registerActorClass (0x71010c2924): tells how to make the actors of a class. The first of a name stays, and past <see cref="ClassRoom"/> nothing is taken.</summary>
    public void RegisterClass(string name, Func<ActorMgr, ActorArg, ActorBase?> make) { if (_classes.Count < ClassRoom) _classes.TryAdd(name, make); }
    public int ClassRoom { get; set; } = int.MaxValue;

    /// <summary>PreActorMgr::createPreActor (0x7100abab98) for an actor away from the map. Null: the game does not know it, its info has no ActorName or says that there is to be none (IsNotCreatePreActor), or there is no room left.</summary>
    /// <param name="name">The name in the ActorInfo table.</param><param name="result">Why there is none.</param><param name="fill">What the caller puts in. False: it is not to be made after all.</param>
    public PreActor? CreatePreActor(string name, out ActorCreateResult result, Func<PreActor, bool>? fill = null)
    {
        if (Infos?.Find(name) is not { } info || info.ActorName.Length == 0 || (info.Flags & ActorInfoFlags.IsNotCreatePreActor) != 0 || _dynamic.Count >= DynamicRoom) { result = ActorCreateResult.NotInTable; return null; }
        result = ActorCreateResult.Ok; var p = new PreActor(info) { Flags = PreActorFlags.IsDynamic }; p.Begin();
        if (fill?.Invoke(p) == false) { result = ActorCreateResult.Cancelled; return null; }
        p.Flags |= PreActorFlags.IsMade; _dynamic.Add(p); return p;
    }
    /// <summary>What the collision of the map has of a PreActor goes, or comes back.</summary>
    protected internal virtual void SetCollision(PreActor p, bool on) => System.StandIns.Report("actors: the collision and the nav mesh of a PreActor");
    protected internal virtual void SetNavMesh(PreActor p, bool on) => System.StandIns.Report("actors: the collision and the nav mesh of a PreActor");
    /// <summary>0x71012acebc: a PreActor of a map gets an actor.</summary>
    protected internal virtual void RequestActor(PreActor p) { if (Trace == null) PreActors.Remake(p, 0); }

    /// <summary>requestCreateActorAsync (0x7100ab92cc): the actor is made by the threads for that.</summary>
    /// <param name="preActor">What the actor is made of. Null: one is made for it.</param>
    public ActorCreateResult RequestCreate(string name, ActorCreateRequest? request = null, PreActor? preActor = null)
    {
        request ??= new() { Begins = false }; var result = Prepare(name, request, preActor, false, out var r); if (r == null) return result; bool unit = request.Handle?.TryAcquire() != false;
        if (unit) { r.Unit = request.Handle?.Unit; if (Processes.Requests.Create(r, request.Queue)) return ActorCreateResult.Ok; request.Handle?.Drop(); }
        r.NotCreated?.Invoke(); r.Dispose(); return ActorCreateResult.NotMade;
    }

    /// <summary>requestCreateActorSync (0x71012a8b44): right now.</summary>
    public ActorBase? Create(string name, out ActorCreateResult result, ActorCreateRequest? request = null, PreActor? preActor = null)
    {
        result = Prepare(name, request ?? new() { Begins = false }, preActor, true, out var r); if (r == null) return null;
        using (r) { var a = Processes.Create(r) as ActorBase; if (a == null) result = ActorCreateResult.NotMade; return a; }
    }

    private ActorCreateResult Prepare(string name, ActorCreateRequest request, PreActor? given, bool now, out ProcessCreateRequest? made)
    {
        made = null; if (IsBlocked) return ActorCreateResult.Blocked; if (name.Length == 0) return ActorCreateResult.NoName;
        var p = given; bool own = p == null;
        if (own) { if ((p = CreatePreActor(name, out var none, q => Fill(q, request, true))) == null) return none; }
        else if (!Fill(p!, request, false)) { p!.Overwrite = null; return ActorCreateResult.Cancelled; }
        // one that was given stays counted even if nothing comes of it now
        p!.AddReference(1); var info = p.Info; ActorCreateResult Fail(ActorCreateResult r) { if (own) _dynamic.Remove(p); return r; }
        if (info.ActorName.Length == 0) return Fail(ActorCreateResult.NoActorName);
        if (!_classes.TryGetValue(info.ClassName, out var make)) return Fail(ActorCreateResult.UnknownClass);
        var files = Load(info.Name); var arg = new ActorArg
        {
            Name = info.ActorName, HeapSize = info.InstanceHeapSize != 0 ? info.InstanceHeapSize + 0x1000L : InstanceHeapSize, HasFrameHeap = HasFrameHeaps, AdjustsHeap = AdjustsHeaps, PreActor = p, Copy = request.Copy, Data = files, HasNoFiles = files == null && Loader != null,
            Parent = request.Parent, Dependent = request.Dependent, Other = request.LinkTo, StartsAsleep = request.StartsAsleep, Maker = request.Maker,
        };
        bool map = !p.Has(PreActorFlags.IsDynamic) && p.Has(PreActorFlags.UsesPlacement);
        made = new(a => make(this, (ActorArg)a), arg)
        {
            Set = p.Has(PreActorFlags.IsDynamic) ? null : p.Index, Priority = map ? Placement.GetPriority(p) : 0, GetPriority = map ? () => Placement.GetPriority(p) : null,
            Created = (q, ok) => OnCreated(p, q as ActorBase, ok, request, now), NotCreated = () => OnNotCreated(p),
        };
        return ActorCreateResult.Ok;
    }
    // 0x7100aba674, and 0x71012a9544 for right now
    private static bool Fill(PreActor p, ActorCreateRequest r, bool own)
    {
        if (r.Position is { } at) p.Transform = p.Transform.At(at); if (r.Rotation is { } turn) p.Transform = turn.At(p.Transform.Position); if (r.Scale is { } scale) p.Scale = scale;
        if (own && r.InstanceName.Length != 0) p.InstanceName = r.InstanceName; p.Overwrite ??= r.Overwrite; if (own && r.WaitsForOthers) p.Flags |= PreActorFlags.WaitsForOthers; if (own && r.KeepsActor) p.Flags |= PreActorFlags.KeepsActor;
        bool any = false, all = true; foreach (var x in (BaseProc?[])[r.Parent, r.Dependent, r.LinkTo]) if (x is ActorBase { PreActor: { } q }) { any = true; all &= q.Has(PreActorFlags.UsesPlacement); }
        if (r.UsesPlacement ?? (any && all)) p.Flags |= PreActorFlags.UsesPlacement;
        if (r.OnPreActor?.Invoke(p) == false) return false; if (own) p.Flags |= PreActorFlags.ActorAsked; return true;
    }
    // 0x71010ef264
    private void OnCreated(PreActor p, ActorBase? a, bool ok, ActorCreateRequest request, bool now)
    {
        if (a == null) { OnNotCreated(p); return; }
        a.PreActor = p; if (ok) { if (request.MayBegin) a.ActorFlags |= ActorFlags.MayBegin; if (request.Begins ?? (now || request.Handle != null)) a.ActorFlags |= ActorFlags.Begins; request.OnCreated?.Invoke(a); return; }
        p.Actor = a; bool wakes = p.Has(PreActorFlags.WakesActor); p.Flags = p.Flags & (PreActorFlags)0xfbe3ffff | PreActorFlags.ActorReady | PreActorFlags.ActorFailed; if (wakes) a.RequestCancelSleep(0, new ActorStart());       // 0x710140d754
    }
    // 0x71010ef37c
    private void OnNotCreated(PreActor p) { p.Overwrite = null; p.AddReference(-1); if (p.Has(PreActorFlags.IsDynamic)) _dynamic.Remove(p); else p.ShowModel(this); }
    // Without files the exe makes the actor all the same: it is initializeActor_ that finds no ActorParam.
    private Actor? Load(string name) { if (Loader == null) return null; if (!_data.TryGetValue(name, out var a)) { try { a = Loader.Load(name); } catch (ResourceNotFoundException) { a = null; } _data[name] = a; } return a; }
}
