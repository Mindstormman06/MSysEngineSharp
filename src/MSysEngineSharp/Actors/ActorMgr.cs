using MSysROMSharp.Actor;
using MSysROMSharp;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Processes;

namespace MSysEngineSharp.Actors;

/// <summary>What came of asking for an actor, with the numbers of the exe.</summary>
public enum ActorCreateResult { Ok = 0, Blocked = 1, NoName = 2, NotInTable = 3, Cancelled = 4, NoClass = 5, UnknownClass = 6, NoMemory = 7, NotMade = 8 }

/// <summary>How an actor is asked for.</summary>
public sealed class ActorCreateRequest
{
    public ProcessUnit? Unit { get; init; }
    public ProcessQueueKind Queue { get; init; } = ProcessQueueKind.Last;
    public ActorCopyConfig? Copy { get; init; }
    public BaseProc? Parent { get; init; }
    public BaseProc? Dependent { get; init; }
    public BaseProc? LinkTo { get; init; }
    public bool StartsAsleep { get; init; }
    /// <summary>+0x4b: it does not wait for the neighbourhood to be loaded. Null as well: only if it has a <see cref="Unit"/>.</summary>
    public bool? Begins { get; init; }
    public bool MayBegin { get; init; }
    /// <summary>The actor is there (it begins some frames later).</summary>
    public Action<ActorBase>? OnCreated { get; init; }
    /// <summary>Where it begins.</summary>
    public Transform? At { get; init; }
    /// <summary>+0x10 of the arguments in the exe: false turns the request down once there is a PreActor.</summary>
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
            FarDeleteNode? root = null; foreach (var l in links) if ((root = Find((ActorBase?)l.Process)) != null) break;
            if ((root ?? Root()) is not { } to) continue; foreach (var l in links) if (l.Process is ActorBase a) Append(to, a);
        }
        _tied.Clear();
        foreach (var (a, b) in _pairs)
        {
            if ((Find((ActorBase?)a.Process) ?? Find((ActorBase?)b.Process) ?? Root()) is not { } root) continue;
            foreach (var l in (BaseProcLink[])[a, b]) if (l.Process is ActorBase x) { Append(root, x); x.ActorFlags |= ActorFlags.Paired; }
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

    /// <summary>Tells how to make the actors of a class.</summary>
    public void RegisterClass(string name, Func<ActorMgr, ActorArg, ActorBase?> make) => _classes[name] = make;

    /// <summary>PreActorMgr::createPreActor (0x7100abab98) for an actor away from the map. Null: the game does not know it, its info says that there is to be none (IsNotCreatePreActor), or there is no room left.</summary>
    /// <param name="name">The name in the ActorInfo table.</param><param name="result">Why there is none.</param><param name="fill">What the caller puts in. False: it is not to be made after all.</param>
    public PreActor? CreatePreActor(string name, out ActorCreateResult result, Func<PreActor, bool>? fill = null)
    {
        if (Infos?.Find(name) is not { } info || (info.Flags & ActorInfoFlags.IsNotCreatePreActor) != 0 || _dynamic.Count >= DynamicRoom) { result = ActorCreateResult.NotInTable; return null; }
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
    public ActorCreateResult RequestCreate(string name, ActorCreateRequest? request = null, PreActor? preActor = null) => Prepare(name, request ??= new(), preActor, out var r) is var result && r == null ? result : Processes.Requests.Create(r, request.Queue) ? ActorCreateResult.Ok : NotMade(r);
    private static ActorCreateResult NotMade(ProcessCreateRequest r) { r.NotCreated?.Invoke(); r.Dispose(); return ActorCreateResult.NotMade; }

    /// <summary>createActorSync (0x71012a8b44): right now.</summary>
    public ActorBase? Create(string name, out ActorCreateResult result, ActorCreateRequest? request = null, PreActor? preActor = null)
    {
        result = Prepare(name, request ?? new(), preActor, out var r); if (r == null) return null;
        using (r) { var a = Processes.Create(r) as ActorBase; if (a == null) result = ActorCreateResult.NotMade; return a; }
    }

    private ActorCreateResult Prepare(string name, ActorCreateRequest request, PreActor? p, out ProcessCreateRequest? made)
    {
        made = null; if (IsBlocked) return ActorCreateResult.Blocked; if (name.Length == 0) return ActorCreateResult.NoName;
        if (p == null && (p = CreatePreActor(name, out var none)) == null) return none;
        bool own = p.Has(PreActorFlags.IsDynamic) && p.References == 0; ActorCreateResult Fail(ActorCreateResult r) { if (own) _dynamic.Remove(p); return r; }
        if (request.OnPreActor?.Invoke(p) == false) return Fail(ActorCreateResult.Cancelled);
        var info = p.Info; if (info.ClassName.Length == 0) return Fail(ActorCreateResult.NoClass);
        if (!_classes.TryGetValue(info.ClassName, out var make)) return Fail(ActorCreateResult.UnknownClass);
        if (request.At is { } at) p.Transform = at;
        p.AddReference(1); var files = Load(name); var arg = new ActorArg { Name = info.Name, PreActor = p, Copy = request.Copy, Data = files, HasNoFiles = files == null && Loader != null, Parent = request.Parent, Dependent = request.Dependent, Other = request.LinkTo, StartsAsleep = request.StartsAsleep };
        bool map = !p.Has(PreActorFlags.IsDynamic) && p.Has(PreActorFlags.UsesPlacement);
        made = new(a => make(this, (ActorArg)a), arg)
        {
            Unit = request.Unit, Set = p.Has(PreActorFlags.IsDynamic) ? null : p.Index, Priority = map ? Placement.GetPriority(p) : 0, GetPriority = map ? () => Placement.GetPriority(p) : null,
            Created = (q, ok) => OnCreated(p, q as ActorBase, ok, request), NotCreated = () => OnNotCreated(p),
        };
        return ActorCreateResult.Ok;
    }
    // 0x71010ef264
    private void OnCreated(PreActor p, ActorBase? a, bool ok, ActorCreateRequest request)
    {
        if (a == null) { OnNotCreated(p); return; }
        a.PreActor = p; if (ok) { if (request.MayBegin) a.ActorFlags |= ActorFlags.MayBegin; if (request.Begins ?? request.Unit != null) a.ActorFlags |= ActorFlags.Begins; request.OnCreated?.Invoke(a); return; }
        p.Actor = a; bool wakes = p.Has(PreActorFlags.WakesActor); p.Flags = p.Flags & (PreActorFlags)0xfbe3ffff | PreActorFlags.ActorReady | PreActorFlags.ActorFailed; if (wakes) a.RequestCancelSleep(0, new ActorStart());       // 0x710140d754
    }
    // 0x71010ef37c
    private void OnNotCreated(PreActor p) { p.AddReference(-1); if (p.Has(PreActorFlags.IsDynamic)) _dynamic.Remove(p); else p.ShowModel(this); }
    // Without files the exe makes the actor all the same: it is initializeActor_ that finds no ActorParam.
    private Actor? Load(string name) { if (Loader == null) return null; if (!_data.TryGetValue(name, out var a)) { try { a = Loader.Load(name); } catch (ResourceNotFoundException) { a = null; } _data[name] = a; } return a; }
}
