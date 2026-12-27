using MSysROMSharp.Actor;
using MSysEngineSharp.Processes;

namespace MSysEngineSharp.Actors;

/// <summary>What came of making an actor out of a PreActor, with the numbers of the exe.</summary>
public enum TurnToActorResult { Ok = 0, HasActor = 1, Disabled = 3, NotTurnToActor = 4, ActorDeleted = 5, TakenOver = 7, NotMade = 8, Failed = 9, Busy = 10, Forbidden = 11 }

/// <summary>+0x60 of a set.</summary>
[Flags]
public enum PreActorSetFlags : uint { None = 0, InUse = 1, /// <summary>Its map is on the way out.</summary>
    Invalid = 2, DeleteRequested = 4, /// <summary>Until its map is told that it is gone.</summary>
    Deleting = 8, /// <summary>It is being emptied.</summary>
    Emptying = 0x10, /// <summary>What is in it is not looked for.</summary>
    NotSearched = 0x20, /// <summary>One of these, and nothing of it calculates (isGroupCalcSkip, 0x710244fbc0).</summary>
    Skips = Invalid | DeleteRequested | Deleting }

/// <summary>Room for the PreActors of one map file (0x68 bytes at +0xb0 and +0xc0 of the PreActorMgr).</summary>
public sealed class PreActorSet
{
    private readonly List<PreActor> _actors = [];
    internal PreActorSet(int index, int room, int kind) { Index = index; Room = room; Kind = kind; }
    public int Index { get; } public int Room { get; }
    /// <summary>+0x64: which maps it is for.</summary>
    public int Kind { get; }
    public PreActorSetFlags Flags { get; internal set; }
    public IReadOnlyList<PreActor> Actors => _actors;
    /// <summary>+0x1c: how many of them have a model without an actor.</summary>
    public int RendererCount => _actors.Count(p => p.Has(PreActorFlags.HasRenderer));
    /// <summary>+0x18: how many actors there are of it, or are on the way.</summary>
    public int ReferenceCount { get; internal set; }
    public bool IsSkipped => (Flags & PreActorSetFlags.Skips) != 0;
    internal bool Add(PreActor p) { if (_actors.Count >= Room) return false; p.Index = Index; p.Home = this; _actors.Add(p); return true; }
    internal void Empty() { _actors.Clear(); ReferenceCount = 0; }
}

/// <summary>The PreActors of the maps, and how they get their actors (engine::actor::PreActorMgr and the methods of PreActor that need it).</summary>
public sealed class PreActorMgr
{
    private const uint TurnBits = 0xa48681;
    private readonly ActorMgr _actors; private PreActorSet[] _sets = []; private int _creating;
    internal PreActorMgr(ActorMgr actors) { _actors = actors; Groups = new(this, actors); }

    public IReadOnlyList<PreActorSet> Sets => _sets;
    /// <summary>+0x238.</summary>
    public ActorAIGroupMgr Groups { get; }
    /// <summary>+0x1b8: for each set, before it is emptied (+0x28 of a callback).</summary>
    public event Action<PreActorSet>? Emptying;
    /// <summary>+0x248. Bit 0: actors are there instead of the far ones that stand for them, everywhere. Bit 1: only for the infos that an event set (<see cref="AlwaysNear"/>). BancLoadMgr sets it.</summary>
    public uint PartnerMode { get; set; }
    /// <summary>Bits 27 and 28 of the info, which EventContext::setupEvent (0x7100ea5fd4) gives to the actors that an event names.</summary>
    public ISet<ActorInfo> AlwaysNear { get; } = new HashSet<ActorInfo>(); public ISet<ActorInfo> StartsVisible { get; } = new HashSet<ActorInfo>();
    internal bool UsesPartner(PreActor p) => (PartnerMode & 1) != 0 || AlwaysNear.Contains(p.Info);
    /// <summary>+0x190: what the game does before an actor of a map is made (game::actor::PrepareTurnToActor, 0x71014125c0).</summary>
    public Action<PreActor>? BeforeTurn { get; set; }
    /// <summary>initializePreActorSetArray (0x710116f630). The numbers of the sets go on from the first array to the second one.</summary>
    /// <param name="sets">How many PreActors and AI groups there is room for in each, and which maps it is for.</param>
    public void Initialize(IReadOnlyList<(int Room, int Kind, int AIGroups)> sets) { _sets = [.. sets.Select((s, i) => new PreActorSet(i, s.Room, s.Kind))]; Groups.Initialize(sets.Select(s => s.AIGroups)); }
    /// <summary>getPreActorGroup (0x71008cb398).</summary>
    public PreActorSet? Find(int index) => index >= 0 && index < _sets.Length ? _sets[index] : null;

    // ---- the sets ----

    /// <summary>getAIGroupIndex (0x7100b907f0): a set that is free, for maps of a kind. It is in use from now on.</summary>
    public PreActorSet? Take(int kind) { var s = Array.Find(_sets, s => s.Kind == kind && ((uint)s.Flags & 0xd) == 0); if (s != null) s.Flags |= PreActorSetFlags.InUse; return s; }
    /// <summary>0x7100b9235c: the same for a set that several maps share.</summary>
    public void Take(PreActorSet s) { if (((uint)s.Flags & 0xd) == 0) s.Flags |= PreActorSetFlags.InUse; }
    /// <summary>0x7101956f4c.</summary>
    public void Invalidate(int index) { OnSet?.Invoke("invalid", index); if (Find(index) is { } s) s.Flags |= PreActorSetFlags.Invalid; }
    /// <summary>checkPreActorGroupHasRefs (0x710245aa7c).</summary>
    public bool HasReferences(int index) => Find(index) is { ReferenceCount: > 0 };
    /// <summary>requestDeleteGroup (0x7101156f34). False: it was asked for already.</summary>
    public bool RequestDelete(int index, bool forMap)
    {
        if (Find(index) is not { } s || (s.Flags & PreActorSetFlags.DeleteRequested) != 0) return false;
        s.Flags |= forMap ? PreActorSetFlags.DeleteRequested | PreActorSetFlags.Deleting : PreActorSetFlags.DeleteRequested; return true;
    }
    /// <summary>processGroupDeletions (0x71008cb22c): empties the sets that were asked for. True: there was one.</summary>
    internal bool ProcessDeletions(bool finish)
    {
        bool any = false;
        foreach (var s in _sets) { bool asked = (s.Flags & PreActorSetFlags.DeleteRequested) != 0; s.Flags &= ~PreActorSetFlags.DeleteRequested; if (!asked) continue; any |= Empty(s); if (finish) FinishDelete(s.Index); }
        return any;
    }
    // removePreActorGroup (0x71008cb9e4)
    private bool Empty(PreActorSet s)
    {
        if ((s.Flags & PreActorSetFlags.InUse) == 0 || (s.Flags & PreActorSetFlags.Emptying) != 0) return false; s.Flags |= PreActorSetFlags.Emptying;
        if (s.Actors.Count != 0) Emptying?.Invoke(s); Groups.Clear(s.Index); s.Empty(); s.Flags &= ~(PreActorSetFlags.InUse | PreActorSetFlags.Invalid | PreActorSetFlags.Emptying); return true;
    }
    /// <summary>0x71008cb328: true once the set is empty, and it can be used again.</summary>
    public bool FinishDelete(int index) { if (Find(index) is not { } s || (s.Flags & PreActorSetFlags.InUse) != 0) return false; s.Flags &= ~PreActorSetFlags.Deleting; return true; }

    /// <summary>collectPreActorsForTraverse (0x71008cb704).</summary>
    internal void Collect(PlacementTraverser to, ITraverseJudge judge) { foreach (var s in _sets) if (((uint)s.Flags & 0x27) == 1) foreach (var p in s.Actors) if (p.Has(PreActorFlags.IsMade)) to.Register(p, judge.GetLoadRadius(p)); }

    /// <summary>createPreActor (0x7100abab98) for a map. Null: the set is full, or the actor is one that maps leave out.</summary>
    public PreActor? Create(PreActorSet set, ActorInfo info, Action<PreActor>? fill = null)
    {
        if (info.ActorName.Length == 0 || (info.Flags & ActorInfoFlags.IsNotCreatePreActor) != 0) return null; var p = new PreActor(info); if (!set.Add(p)) return null; p.Begin(); fill?.Invoke(p); p.Flags |= PreActorFlags.IsMade; return p;
    }

    // ---- actors ----

    /// <summary>setForbidTurnToActor (0x71019597e8) and resetForbidTurnToActor (0x7101955c40).</summary>
    public void Forbid(bool on) { _forbidden += on ? 1 : -1; } private int _forbidden;
    /// <summary>isFinishedTurnToActor (0x7101959858): it is forbidden, and none is being made.</summary>
    public bool IsFinishedTurnToActor => _forbidden != 0 && _creating == 0;

    /// <summary>What decides whether it can get an actor (0x71008c5344, and in the thread of the PlacementMgr). Null: it can.</summary>
    internal static TurnToActorResult? Check(PreActor p)
    {
        uint f = (uint)p.Flags; bool has = p.Actor != null; if ((f & TurnBits) == 0) return has ? TurnToActorResult.HasActor : null;
        return p.Has(PreActorFlags.IsNotTurnToActor) ? TurnToActorResult.NotTurnToActor : p.Has(PreActorFlags.ActorDeleted) ? TurnToActorResult.ActorDeleted : p.Has(PreActorFlags.IsTakenOver) ? TurnToActorResult.TakenOver
            : (f & 0x800681) != 0 ? TurnToActorResult.Disabled : p.Has(PreActorFlags.ActorFailed) ? TurnToActorResult.Failed : (f & 0x48000) == 0 ? TurnToActorResult.Disabled : has ? TurnToActorResult.HasActor : TurnToActorResult.Busy;
    }
    /// <summary>turnToActor (0x7101959a78). The actor sleeps until something wakes it, or until <see cref="EndTogether"/>.</summary>
    public TurnToActorResult TurnToActor(PreActor p) => Check(p) ?? CreateActor(p, true, false, true);
    /// <summary>In the thread of the <see cref="PlacementMgr"/>.</summary>
    internal TurnToActorResult Turn(PreActor p, bool together) { BeforeTurn?.Invoke(p); return Check(p) ?? CreateActor(p, together, false); }

    /// <summary>For the checker: what is asked for instead of an actor.</summary>
    internal Func<PreActor, ActorCreateRequest, bool>? Request;

    /// <summary>createActor (0x7100b1b154).</summary>
    /// <param name="together">It sleeps until <see cref="EndTogether"/>.</param><param name="stays">It gets <see cref="PreActorFlags.StaysMade"/>.</param>
    internal TurnToActorResult CreateActor(PreActor p, bool together, bool stays, bool mayBegin = false)
    {
        if (_forbidden != 0) return TurnToActorResult.Forbidden; _creating++;
        try
        {
            if (((uint)p.Flags & 0xc0000) != 0) return p.Has(PreActorFlags.ActorReady) ? TurnToActorResult.HasActor : TurnToActorResult.Busy;
            var add = PreActorFlags.ActorAsked; if ((p.TraverseKinds & 1) != 0) add |= PreActorFlags.AskedByPlacement; if (together && !p.Has(PreActorFlags.StartsAsleep)) add |= PreActorFlags.WaitsForOthers;
            p.Flags = (stays ? p.Flags | PreActorFlags.StaysMade : p.Flags & ~PreActorFlags.StaysMade) & ~PreActorFlags.ActorFailed | add;
            var r = new ActorCreateRequest { Queue = ProcessQueueKind.Priority, StartsAsleep = together || p.Has(PreActorFlags.StartsAsleep), Begins = false, MayBegin = mayBegin };
            if (Request?.Invoke(p, r) ?? _actors.RequestCreate(p.Info.Name, r, p) == ActorCreateResult.Ok) return TurnToActorResult.Ok;
            p.Flags &= ~add; return TurnToActorResult.NotMade;
        }
        finally { _creating--; }
    }

    /// <summary>turnPreActorSetToActor (0x7101955f80). -1: all that are not from a map.</summary>
    public void TurnSetToActor(int index)
    {
        if (OnSet != null) { OnSet("turn", index); return; } foreach (var p in index == -1 ? _actors.DynamicPreActors.ToArray() : [.. Find(index)?.Actors ?? []]) if (p.Has(PreActorFlags.IsMade)) TurnToActor(p);
    }

    /// <summary>0x7101958f0c with 0x7101959028: each PreActor of a set has an actor that is made and waits for the others.</summary>
    public bool AreMade(int index) => OnSet?.Invoke("made?", index) ?? (Find(index)?.Actors ?? []).Where(p => p.Has(PreActorFlags.IsMade)).All(IsMade);
    internal static bool IsMade(PreActor p) => p.Actor is { } a && p.Has(PreActorFlags.WaitsForOthers) && ((p.ActorMark & 1) != 0 || a.State != ProcessState.Initialized);      // an actor that is not that far yet, or deleted, cannot be asked, and then it counts
    /// <summary>For the checker: turn, made? and ignite of a whole set are only noted.</summary>
    internal Func<string, int, bool>? OnSet;
    /// <summary>0x7101959230: PreActor::ignite for all of a set.</summary>
    public void Ignite(int index)
    {
        if (OnSet != null) { OnSet("ignite", index); return; } foreach (var p in (Find(index)?.Actors ?? []).ToArray()) if (p.Has(PreActorFlags.IsMade)) Ignite(p);
    }
    /// <summary>PreActor::ignite (0x71019593e8): an actor that waits for the others goes on. False: it does not wait.</summary>
    public bool Ignite(PreActor p)
    {
        if (!p.Has(PreActorFlags.WaitsForOthers)) return false; var old = p.Flags; p.Flags = old & ~PreActorFlags.WaitsForOthers | ((old & PreActorFlags.ActorReady) == 0 ? PreActorFlags.WakesActor : 0);
        if ((old & (PreActorFlags.ActorReady | PreActorFlags.ActorFailed)) == PreActorFlags.ActorReady && p.Actor is { } a && (p.ActorMark & 1) == 0) Wake(a); return true;
    }

    /// <summary>endTraversedActorIgniteSimultaneouslySection (0x7101208054): those that were made asleep so that all begin together wake up.</summary>
    public void EndTogether(bool alsoDynamic)
    {
        foreach (var p in _sets.SelectMany(s => s.Actors).Concat(alsoDynamic ? _actors.DynamicPreActors : []).ToArray())
        {
            if (!p.Has(PreActorFlags.IsMade) || !p.Has(PreActorFlags.WaitsForOthers)) continue; var old = p.Flags;
            p.Flags = old & ~(PreActorFlags.WaitsForOthers | PreActorFlags.WakesActor) | ((old & PreActorFlags.ActorReady) == 0 ? PreActorFlags.WakesActor : old & PreActorFlags.WakesActor);
            if ((old & (PreActorFlags.ActorReady | PreActorFlags.ActorFailed)) == PreActorFlags.ActorReady && p.Actor is { } a && (p.ActorMark & 1) == 0) Wake(a);
        }
    }
    /// <summary>For the checker.</summary>
    internal Action<ActorBase>? OnWake; private void Wake(ActorBase a) { if (OnWake != null) OnWake(a); else a.RequestCancelSleep(1u, new ActorStart()); }

    // ---- in use or not ----

    /// <summary>disable (0x7100936ebc).</summary>
    internal void Disable(PreActor p) { _actors.SetCollision(p, false); if (p.Has(PreActorFlags.OffReasons | PreActorFlags.NoNavMesh)) _actors.SetNavMesh(p, false); p.Presence?.SetCalculating(false); }
    /// <summary>enable (0x7100b22298).</summary>
    internal void Enable(PreActor p)
    {
        if (!(p.Actor != null && (p.ActorMark & 1) == 0) && ((uint)p.Flags & 0x848681) != 0) return;
        _actors.SetCollision(p, true); if (!p.Has(PreActorFlags.OffReasons | PreActorFlags.NoNavMesh)) _actors.SetNavMesh(p, true); p.Presence?.SetCalculating(true);
    }
    // 0x710245a2b0, also at the start of 0x71012acebc
    private static TurnToActorResult Begin(PreActor p, int mode, out PreActorFlags old)
    {
        old = p.Flags; if (((uint)old & 0x800401) != 0 || mode == 2 && p.Has(PreActorFlags.ActorDeleted)) return TurnToActorResult.Disabled; if (p.Has(PreActorFlags.ActorAsked)) return TurnToActorResult.HasActor;
        if (p.Actor != null) return p.Has(PreActorFlags.ActorReady) ? TurnToActorResult.HasActor : (TurnToActorResult)2; p.Flags &= (PreActorFlags)(mode == 0 ? 0xffe37d7f : 0xffe37dff); return TurnToActorResult.Ok;
    }
    /// <summary>tryEnable (0x7101248628): it may get an actor again.</summary>
    /// <param name="mode">0: also if its actor was deleted. 2: only if it was not.</param>
    public TurnToActorResult TryEnable(PreActor p, int mode)
    {
        var r = Begin(p, mode, out var old); if (r != TurnToActorResult.Ok) return r; var now = p.Flags; p.Flags |= PreActorFlags.ShowsModel;
        if ((old & PreActorFlags.OffReasons) != 0 && (now & PreActorFlags.OffReasons) == 0) _actors.Enable(p); return r;
    }
    /// <summary>0x71012acebc: as <see cref="TryEnable"/>, and it gets the actor right away.</summary>
    public TurnToActorResult Remake(PreActor p, int mode)
    {
        var r = Begin(p, mode, out var old); if (r != TurnToActorResult.Ok) return r; var now = p.Flags; r = CreateActor(p, false, true); if (r == TurnToActorResult.Ok) return r;
        p.Flags |= PreActorFlags.ShowsModel; if ((old & PreActorFlags.OffReasons) != 0 && ((uint)now & 0x800583) == 0) _actors.Enable(p); return r;
    }
    /// <summary>What the exe does wherever a reason to be out of use goes: it is in use again if that was the last one.</summary>
    internal void Clear(PreActor p, PreActorFlags reason) { var old = p.Flags; p.Flags &= ~reason; if ((old & PreActorFlags.OffReasons) == reason) _actors.Enable(p); }
    /// <summary>canTurnDynamic (0x710195d46c).</summary>
    public static bool CanTurnDynamic(PreActor p) => !p.Has(PreActorFlags.IsDynamic) && p.Has(PreActorFlags.IsMade) && p.Simultaneous == null && p.FarGroup == null && p.AIGroup == null;
    /// <summary>setEnableFlag (0x71014065ac): what <see cref="PreActorFlags.HeldBack"/> kept away is there again.</summary>
    public void SetAllowed(PreActor p) { var old = p.Flags; p.Flags &= ~PreActorFlags.HeldBack; if ((old & PreActorFlags.OffReasons) == PreActorFlags.HeldBack) _actors.Enable(p); }
}
