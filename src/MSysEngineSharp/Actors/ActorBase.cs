using System.Numerics;
using MSysROMSharp.Actor;
using MSysROMSharp.Hashing;
using MSysEngineSharp.Processes;
using MSysEngineSharp.Systems;

namespace MSysEngineSharp.Actors;

/// <summary>+0x440 of an actor. The names are by what the exe does with each.</summary>
[Flags]
public enum ActorFlags : uint
{
    /// <summary>At the end of the first frame that it calculates, the model of the PreActor makes way.</summary>
    HidesPreActor = 1,
    /// <summary>Whether it should be there, for frames with an even and an odd number, and whether that is known.</summary>
    PresentEven = 1 << 1, PresentOdd = 1 << 2, PresenceKnown = 1 << 3,
    /// <summary>Physics ties it to others, or it was paired with one (<see cref="ActorMgr.MakePair"/>), now and before that: then they go together. Once one of a group is far, that stays.</summary>
    InConstraintGroup = 1 << 4, Paired = 1 << 5, PairedBefore = 1 << 6, FarDeletes = 1 << 7,
    MayBegin = 1 << 8, Begins = 1 << 9,
    /// <summary>When it begins, position and rotation go back to those of its home.</summary>
    ResetsPosition = 1 << 10, ResetsRotation = 1 << 11,
    PauseMaskChanged = 1 << 12, PauseMaskWaits = 1 << 13,
    /// <summary>It is somewhere else now, without having moved there.</summary>
    Teleported = 1 << 14,
    /// <summary>What was asked for with <see cref="ActorBase.SetPosition"/> counts as a movement, with a velocity.</summary>
    Moves = 1 << 15,
    DeleteChecked = 1 << 16, Always17 = 1 << 17,
    /// <summary>The placement did not want it any more when it was made.</summary>
    NotWanted = 1 << 18,
    KeptByActor = 1 << 19,
    /// <summary>From <see cref="PreActorFlags.KeepsActor"/> and <see cref="PreActorFlags.UsesPlacement"/>.</summary>
    StaysAwake = 1 << 20, CanBeFar = 1 << 21,
    TransformChanged = 1 << 22, ForcesTransformChanged = 1 << 23,
    SkipsEffects = 1 << 24, EffectsNeedCalc = 1 << 25,
    /// <summary>The map that it is from was left. It sleeps, and is deleted once that map is given up for good.</summary>
    KeptAsleep = 1 << 27,
    /// <summary>It sleeps so that the model of its PreActor can take its place.</summary>
    LeavesToModel = 1 << 28,
    /// <summary>It did not move with the bodies for a while (bit 31), or something set it down anew (bit 30): the next updateMatrix has the bodies start over.</summary>
    BodiesRestart = 1 << 30, BodiesResume = 1u << 31,
}

/// <summary>What getEventParticipateAbility tells.</summary>
public enum EventAbility
{
    /// <summary>It can stay, but only its own distance decides about that.</summary>
    Unsure = 0,
    /// <summary>Somebody keeps it already.</summary>
    Held = 1,
    /// <summary>It is about to be deleted because it is far away.</summary>
    Leaves = 2, Able = 3,
}

/// <summary>What an actor wakes up with (the argument of requestCancelSleep).</summary>
public sealed class ActorStart
{
    public Vector3? Position { get; init; }
    /// <summary>Only its rotation counts.</summary>
    public Transform? Rotation { get; init; }
    public Vector3? Scale { get; init; }
    public bool FromHomePosition { get; init; }
    public bool FromHomeRotation { get; init; }
    public bool PreActorScale { get; init; }
    /// <summary>The PreActor also gets the new place.</summary>
    public bool ChangesPreActor { get; init; }
    /// <summary>For the blackboard.</summary>
    public object? Values { get; init; }
}

/// <summary>What an actor is made with, beside the things of a process.</summary>
/// <summary>Who asked for an actor (in the exe the type info of its class): an event that is prepared, one that runs, or the loader of the maps.</summary>
public enum ActorMaker { Other, PreloadEvent, Event, MapLoader, /// <summary>The component Shooter: arrows that somebody has ready.</summary>
    Shooter }

public class ActorArg : ProcessArg
{
    public PreActor? PreActor { get; init; }
    /// <summary>+8. Null: that of <see cref="PreActor"/>.</summary>
    public ActorCalcPriority? CalcPriority { get; init; }
    /// <summary>+0x70: the actor keeps a link to it.</summary>
    public BaseProc? LinkTo => Other;
    /// <summary>+0x18 of the copy config: the new actor takes this over from another one.</summary>
    public ActorCopyConfig? Copy { get; init; }
    /// <summary>+0x78: what kind of thing asks for the actor.</summary>
    public ActorMaker Maker { get; init; }
    /// <summary>The files of the actor.</summary>
    public Actor? Data { get; init; }
    /// <summary>The actor has no pack, or no ActorParam in it.</summary>
    public bool HasNoFiles { get; init; }
}

public sealed class ActorCopyConfig { public required Transform Home { get; init; } public Dictionary<int, (string Type, object Config)> Components { get; } = []; }

/// <summary>
/// An actor (engine::actor::ActorBase, 0x4b8 bytes; method table 0x71045fe1d8). Methods whose exe names end with "_" are there for the classes above it.
/// </summary>
public partial class ActorBase : BaseProc, AI.IAIActor
{
    private static readonly float NaN = BitConverter.UInt32BitsToSingle(0x7fc00000);
    private readonly SortedDictionary<uint, uint> _pauseMasks = []; private readonly BaseProcLink _link = new(); private readonly Dictionary<int, Component> _slots = []; private readonly List<Component> _order = [];
    private Vector3 _nextPosition; private Transform _nextRotation; private bool _registered; private uint _state;

    /// <summary>Constructor (0x7100be7380).</summary>
    public ActorBase(ActorMgr actors, ProcessArg arg) : base(actors.Processes, arg)
    {
        Actors = actors; Data = (arg as ActorArg)?.Data; _hasNoFiles = (arg as ActorArg)?.HasNoFiles == true; _priority = (arg as ActorArg)?.CalcPriority; actors.OnMade(); Number = actors.NextNumber(); _nextPosition.X = NaN; _nextRotation.R00 = NaN; ActorFlags = ActorFlags.HidesPreActor | ActorFlags.Always17; _state = 0x01ff0000;
    }

    public ActorMgr Actors { get; }
    /// <summary>+0x370.</summary>
    public PreActor? PreActor { get; internal set; }
    /// <summary>What its files say, or null.</summary>
    public Actor? Data { get; }
    /// <summary>+0x3f0: another one each time that it begins anew.</summary>
    public int Number { get; private set; }
    /// <summary>+0x440.</summary>
    public ActorFlags ActorFlags { get; internal set; }
    /// <summary>+0x284: where it belongs.</summary>
    public Transform Home { get; internal set; } = Transform.Identity;
    /// <summary>+0x2b4: where it is.</summary>
    public Transform Transform { get; internal set; } = Transform.Identity;
    /// <summary>+0x2e4.</summary>
    public Vector3 Scale { get; private set; } = Vector3.One;
    /// <summary>+0x320 and +0x32c, per second.</summary>
    public Vector3 Velocity { get; private set; }
    public Vector3 AngularVelocity { get; private set; }
    /// <summary>+0x338 and +0x344: the same after the last movement.</summary>
    public Vector3 LastVelocity { get; private set; }
    public Vector3 LastAngularVelocity { get; private set; }
    /// <summary>+0x280: its share of the time of the game.</summary>
    public float TimeRate { get; private set; } = 1;
    /// <summary>+0x3f4: the target of the PauseMgr that stops it.</summary>
    public uint CalcPause { get; set; } = 0x9f0b75e7;       // "Custom_ActorCalc"
    /// <summary>+0x3f8: the target that stops it, but lets it go when it is far away.</summary>
    public uint CalcPauseExceptFarDelete { get; set; } = 0x0dd5a812;       // "Custom_ActorCalcExceptFarDelete"
    /// <summary>+0x448.</summary>
    public FarDeleteNode FarDelete { get; } = new();
    /// <summary>+0x444, as in the exe: bits 0-1 what it fades out for (1 delete, 2 sleep, 3 pause), 2-5 the reason for that, 6-9 how many ignore that it is far, 10-11 how many have stopped looking, 12-15 how many do not want it drawn, 16-24 all set: it can be drawn.</summary>
    public uint StateBits { get => _state; internal set => _state = value; }
    /// <summary>+0x4b0: which parts of the frame it has calculated since it began.</summary>
    internal byte Calculated;
    /// <summary>+0x4b1. Bit 0: it sleeps because it should not be there. Bit 1: physics has a home of its own. Bit 2: effects and sounds run.</summary>
    internal byte Presence;
    /// <summary>GameActor writes the velocities in some cases by itself.</summary>
    protected void ClearVelocities() => Velocity = AngularVelocity = LastVelocity = LastAngularVelocity = default;
    /// <summary>+0x3d0.</summary>
    public BaseProc? LinkedActor => _link.Process;
    public BoundingBox Bounds { get; set; } = new(new(float.MaxValue), new(-float.MaxValue));

    internal bool Has(ActorFlags f) => (ActorFlags & f) != 0;
    protected void Set(ActorFlags f, bool on) => ActorFlags = on ? ActorFlags | f : ActorFlags & ~f;

    // ---- components ----
    /// <summary>In the order of their slots. A component that has more than one slot is only in the one that it belongs to.</summary>
    public IEnumerable<Component> Components => _slots.Where(s => _owner.Contains(s.Key)).OrderBy(s => s.Key).Select(s => s.Value);
    private readonly HashSet<int> _owner = [];
    /// <summary>In the order in which they were made ready.</summary>
    public IReadOnlyList<Component> InitializeOrder => _order;
    public Component? GetComponent(int slot) => _slots.GetValueOrDefault(slot);
    public T? Get<T>(int slot) where T : Component => _slots.GetValueOrDefault(slot) as T;
    /// <summary>Puts a component in its slot, and others in which it can be found as well.</summary>
    protected internal void AddComponent(int slot, Component c, params ReadOnlySpan<int> also) { _slots[slot] = c; _owner.Add(slot); _order.Add(c); foreach (int a in also) _slots.TryAdd(a, c); }

    protected BlackboardComponent? Blackboard => Get<BlackboardComponent>(ComponentSlots.Blackboard);
    protected ModelComponent? Model => Get<ModelComponent>(ComponentSlots.Model);
    protected ModelInfoComponent? ModelInfo => Get<ModelInfoComponent>(ComponentSlots.ModelInfo);
    protected ModelBindComponent? ModelBind => Get<ModelBindComponent>(ComponentSlots.ModelBind);
    protected ASComponent? AS => Get<ASComponent>(ComponentSlots.AS);
    protected PhysicsComponent? Physics => Get<PhysicsComponent>(ComponentSlots.Physics);
    protected XLinkComponent? XLink => Get<XLinkComponent>(ComponentSlots.XLink);
    protected XLinkSubComponent? XLinkSub => Get<XLinkSubComponent>(ComponentSlots.XLinkSub);
    protected LODComponent? LOD => Get<LODComponent>(ComponentSlots.LOD);

    // ---- made ready ----
    /// <summary>prepare (0x7102453b94).</summary>
    protected internal override bool Prepare(ProcessArg arg)
    {
        _link.Connect((arg as ActorArg)?.LinkTo); if (!IsCreate((arg as ActorArg)!)) return false;
        Set(ActorFlags.StaysAwake, PreActor?.Has(PreActorFlags.KeepsActor) == true); Set(ActorFlags.CanBeFar, PreActor?.Has(PreActorFlags.UsesPlacement) == true); return true;
    }

    /// <summary>isCreate (0x7102ad7c94): whether it is still wanted. If not, it is deleted again.</summary>
    protected virtual bool IsCreate(ActorArg arg)
    {
        if (PreActor is not { FarGroup: null } p || !p.Has(PreActorFlags.UsesPlacement) || p.Has(PreActorFlags.IsDynamic) || Actors.Placement.IsWanted(p)) return true;
        ActorFlags |= ActorFlags.NotWanted; return false;
    }

    /// <summary>initialize (0x7100d2ba4c): the jobs, and then what the class above does.</summary>
    protected internal override bool Initialize(EngineHeap heap)
    {
        if (!CreateBlackboardAccessor()) return false; _maskRoom = 8;
        var flags = PreActor == null || (PreActor.Info.Flags & ActorInfoFlags.IsCalcNodePushBack) != 0 ? ProcessJobFlags.AtEnd : 0; if (Name == "Player") flags |= ProcessJobFlags.SameCore;
        Action<Jobs.JobRun>[] calc = [PreCalcJob, PostCalcJob, PostSensorCalcJob, FrameEndCalcJob]; string[] names = ["PreCalcJob", "PostCalcJob", "PostSensorCalcJob", "FrameEndCalcJob"];
        for (int i = 0; i < 4; i++) base.Jobs[i, CalcPriority < PriorityCount ? CalcPriority : 0] = _jobs[i] = new(this, new(names[i], AsThis(calc[i])) { Offset = (byte)Id }, CalcPriority, flags);
        SleepJob = new(new("SleepCalcJob", AsThis(SleepCalcJob)) { Offset = (byte)Id }); if (!InitializeActor(heap)) return false;
        if (LOD?.ForbidsSleepJob == true) SleepJob.Job.Interval = 0;
        return true;
    }
    private Action<Jobs.JobRun> AsThis(Action<Jobs.JobRun> job) => run => Actors.Processes.RunFor(this, () => job(run));
    private readonly ProcessJobLink?[] _jobs = new ProcessJobLink?[4];
    internal byte? JobInterval(int job) => _jobs[job]?.Job.Interval;
    /// <summary>+0x258: preCalc, postCalc, postSensor and frameEndCalc run in every n-th frame. 0: not at all.</summary>
    protected void SetJobInterval(int job, byte interval) { if (_jobs[job] is { } l) l.Job.Interval = interval; }
    /// <summary>+0x20: the place of its jobs in each stage.</summary>
    public byte CalcPriority => (byte)(_priority ?? PreActor?.Info.CalcPriority ?? ActorCalcPriority.Default); private readonly ActorCalcPriority? _priority;
    private readonly bool _hasNoFiles;
    protected virtual bool CreateBlackboardAccessor() => true;
    /// <summary>
    /// initializeActor_ (0x7100e58ce0): it stands where its PreActor says, and gets its components. They are made in the order of their slots, and made ready in the steps
    /// that MSysROMSharp has worked out from the files (<see cref="Actor.InitializeSteps"/>). Without files there are none.
    /// </summary>
    protected virtual bool InitializeActor(EngineHeap heap)
    {
        if (PreActor is not { } p) return false;
        Transform = Home = p.Transform; Scale = p.Scale; Velocity = AngularVelocity = LastVelocity = LastAngularVelocity = default;
        if (_hasNoFiles) return false; if (Data == null) return true;
        if (Data.Refusals.Count > 0) return false;
        foreach (var c in Data.Components.OrderBy(c => c.Slot)) AddComponent(c.Slot, Actors.MakeComponent(this, c), [.. Enumerable.Range(0, Data.Slots.Count).Where(i => Data.Slots[i] == c && i != c.Slot)]);
        _order.Clear(); foreach (var c in Data.InitializeOrder) _order.Add(_slots[c.Slot]);
        foreach (var (c, step) in Data.InitializeSteps) if (!_slots[c.Slot].Initialize(step)) return false;
        if (!InitializeAdditionalComponents(heap)) return false; UpdateBox(); return true;
    }
    /// <summary>+0x350 and +0x35c: how far its model goes, from the table of the actors, or from the model if the table says nothing. An actor without a model has none: the smallest is larger than the largest.</summary>
    public (Vector3 Min, Vector3 Max) Box { get; protected set; } = (new(float.MaxValue), new(-float.MaxValue));
    private void UpdateBox()
    {
        if (Model is not { HasModel: true } m) return;
        if (PreActor!.Info.Row is { } r) { Box = (V("ModelAabbMin"), V("ModelAabbMax")); if (Box != default) return; Vector3 V(string n) => r[n] is { } v ? new(F(v, "X"), F(v, "Y"), F(v, "Z")) : default; }
        Box = m.GetBox();
        static float F(MSysROMSharp.Byml.ByamlNode v, string n) => v[n]?.Value switch { float f => f, int i => i, _ => 0 };
    }
    /// <summary>initializeAdditionalComponents_ (0x168).</summary>
    protected virtual bool InitializeAdditionalComponents(EngineHeap heap) => true;

    /// <summary>postInitialize (0x7102ad7e04).</summary>
    protected internal override ProcessResult PostInitialize(ProcessArg arg)
    {
        var copy = (arg as ActorArg)?.Copy;
        foreach (var (slot, c) in Owned()) { if (copy?.Components.TryGetValue(slot, out var k) == true && k.Type == c.Type) c.ApplyCopyConfig(k.Config); c.PostInitialize(); }
        return ProcessResult.Success;
    }
    private List<(int Slot, Component Component)> Owned() => [.. _slots.Where(s => _owner.Contains(s.Key)).OrderBy(s => s.Key).Select(s => (s.Key, s.Value))];
    private void Each(Action<Component> f) { foreach (var (_, c) in Owned()) f(c); }

    /// <summary>finishInitialization (0x7100d64e80).</summary>
    protected internal override void FinishInitialization(ProcessResult result, ProcessArg arg)
    {
        bool ok = result == ProcessResult.Success;
        if (PreActor is { } p)
        {
            p.Actor = this; p.ActorMark = 0; bool wakes = p.Has(PreActorFlags.WakesActor); p.Flags = p.Flags & (PreActorFlags)0xfbe3ffff | (ok ? PreActorFlags.ActorReady : PreActorFlags.ActorReady | PreActorFlags.ActorFailed);
            if (wakes) RequestCancelSleep(0, new ActorStart());
            if ((arg as ActorArg)?.Copy is { } copy) { p.Transform = copy.Home; SetHome(copy.Home); }
            if (p.Presence is { } presence) Set(ActorFlags.KeptByActor, presence.IsKeptByActor);
        }
        if (ok) Presence = (byte)(Presence & ~2 | (Physics?.Home != null ? 2 : 0));
        if (Has(ActorFlags.NotWanted)) PreActor?.ShowModel(Actors);
        Actors.Trace?.Invoke("finish", null); base.FinishInitialization(result, arg); ActorFlags |= ActorFlags.ResetsPosition | ActorFlags.ResetsRotation;
    }

    /// <summary>isReady (0x7100ab5c38).</summary>
    protected internal override bool IsReady() { if (!_registered) { _registered = true; Actors.Register(this); } if (IsReadyActor()) return true; CheckRequestDelete(); return false; }
    /// <summary>isReady_ (0x208).</summary>
    protected virtual bool IsReadyActor() => true;

    /// <summary>isIgnitable (0x7102455fa8): whether it can begin. One that should not be there falls asleep right away.</summary>
    protected internal override bool IsIgnitable()
    {
        if (!IsIgnitableActor()) return false;
        if (!Has(ActorFlags.Begins))
        {
            if (PreActor!.Simultaneous is { } all && !Has(ActorFlags.MayBegin)) { if (!all.CanBegin(Manager.Frame)) return false; }
            else { bool waits = PreActor.AIGroup is { Step: < AIGroupStep.Near }; UpdatePresence(); if (waits || !Has(PresenceBit)) return false; }
        }
        ActorFlags |= ActorFlags.Begins | ActorFlags.MayBegin;
        if (PreActor!.Presence is { } p && (!p.IsPresent || (Presence & 1) != 0 && !IsValidPresence())) { RequestSleep(3); Presence |= 1; return false; }
        Presence &= 0xfe; return true;
    }
    protected virtual bool IsIgnitableActor() => true;
    /// <summary>0x290.</summary>
    protected virtual bool IsValidPresence() => true;
    protected ActorFlags PresenceBit => (Manager.Frame & 1) != 0 ? ActorFlags.PresentOdd : ActorFlags.PresentEven;
    internal bool IsPresenceKnown => Has(ActorFlags.PresenceKnown);
    internal bool IsPresentBefore => Has((Manager.Frame & 1) != 0 ? ActorFlags.PresentEven : ActorFlags.PresentOdd);
    protected void UpdatePresence() { Set(PresenceBit, !PreActor!.Has(PreActorFlags.UsesPlacement) || Actors.Placement.IsPresent(this)); ActorFlags |= ActorFlags.PresenceKnown; }

    // ---- begins, sleeps, pauses, goes ----
    /// <summary>onReset (0x7100eb6ea4).</summary>
    protected internal override void OnReset()
    {
        bool again = (Calculated & 0xf) != 0; if (again) Number = Actors.NextNumber();
        _nextPosition.X = NaN; _nextRotation.R00 = NaN; Calculated = (byte)(Calculated & 0xe0 | 0x10); ActorFlags |= ActorFlags.Teleported | ActorFlags.TransformChanged; var old = ActorFlags;
        ActorFlags &= (ActorFlags)0xffff73ff; _state = (_state | 0x01ff0000) & ~0x3fu; _pauseMasks.Clear(); if (PauseMask != 0) { PauseMask = 0; ActorFlags |= ActorFlags.PauseMaskChanged; }
        Physics?.ResetControllers(Transform, !again, old & (ActorFlags.ResetsPosition | ActorFlags.ResetsRotation));
        Model?.ResetMaterials(); Each(c => c.Reset()); Model?.ResetTransform(Transform);
        if (XLink is { } x && x.Flags.HasFlag(XLinkComponent.XLinkFlags.Follows)) { bool drawn = IsDrawable; x.SetTransform(Transform, Scale); XLinkSub?.SetActive(drawn); Presence = (byte)(Presence & ~4 | (drawn ? 4 : 0)); }
        PreActor?.Presence?.SetCalculating(true); Reset(); Reinitialize(); Actors.OnReset(this); if (LOD is { } lod) { lod.PushedPause = 0; lod.ResetFlags(); } Calculated = 0x20;
    }
    /// <summary>reset_ (0x170).</summary>
    protected virtual void Reset() { }
    /// <summary>reinitialize_ (0x178).</summary>
    protected virtual void Reinitialize() { }

    /// <summary>onSleep (0x7102ad7fa4).</summary>
    protected internal override void OnSleep() { PreActor?.Presence?.SetCalculating(false); LeaveAI(); Each(c => c.OnSleep()); OnSleepActor(); }
    protected virtual void OnSleepActor() { }
    protected internal override void OnPause() { Each(c => c.OnPause()); OnPauseActor(); }
    protected virtual void OnPauseActor() { }
    protected internal override void OnCancelPause() { _state &= ~0x3fu; Each(c => c.OnCancelPause()); OnCancelPauseActor(); }
    protected virtual void OnCancelPauseActor() { }
    /// <summary>onDelete (0x710245655c).</summary>
    protected internal override void OnDelete() { if ((Calculated & 0x20) != 0) LeaveAI(); LOD?.RemoveFromList(); Physics?.RemoveFromWorld(); OnDeleteActor(); if (PreActor is { Actor: not null } p) p.ActorMark |= 1; }
    protected virtual void OnDeleteActor() { }

    /// <summary>preFinalize (0x7100f485cc): the components of the game are asked before those of the engine (the lists of getComponentFactory). All are asked, even when one says no.</summary>
    protected internal override bool PreFinalize() { bool all = true; foreach (var c in Owned().OrderBy(o => o.Slot < ComponentSlots.FirstOfGame).Select(o => o.Component).ToList()) all &= c.PreFinalize(); if (all && _registered) Actors.Unregister(this); return all; }
    protected internal override void OnFinalize() { if (PreActor is { Actor: not null } p) p.ActorMark |= 1; _pauseMasks.Clear(); _maskRoom = 0; }
    /// <summary>destroy (0x71024542f0).</summary>
    protected internal override void Destroy0() { for (int i = _order.Count - 1; i >= 0; i--) { _order[i].Finalize_(); _order[i].Dispose(); } _order.Clear(); _slots.Clear(); _owner.Clear(); }
    /// <summary>onDeleted (0x7102454584).</summary>
    protected internal override void OnDeleted() { Array.Clear(_jobs); Array.Clear(base.Jobs); SleepJob = null; }
    /// <summary>The destructor (0x7100fb41b0): only now its PreActor is free for another one.</summary>
    protected internal override void Dispose() { if (PreActor is { } p) { p.Actor = null; p.ActorMark = 0; } Actors.OnGone(this); PreActor = null; }

    // ---- requests ----
    /// <summary>onRequestDelete (0x71012b9f94).</summary>
    protected internal override void OnRequestDelete(int reason)
    {
        var p = PreActor; p?.MarkAsked(); bool fade = IsFadeDelete(reason), forGood = false;
        if (p != null)
        {
            if (!fade)
            {
                if (reason == ActorDeleteReasons.Scene) { }
                else if (!Has(ActorFlags.NotWanted)) { if (IsDisable(reason)) p.Set(PreActorFlags.ActorDeleted, Actors); forGood = true; }
            }
            if (reason == ActorDeleteReasons.Far)
            {
                p.ShowModel(Actors);
                if ((p.Flags & PreActorFlags.OffReasons) == 0) { if (State == ProcessState.Calc) ResetAutoAnimation(); Physics?.OnActorHidden(); if (XLink is { } x) { x.Flags |= XLinkComponent.XLinkFlags.ActorGoes; p.Flags &= ~PreActorFlags.EffectsAtEnd; } }
            }
            else { if (forGood) p.Set(PreActorFlags.DeletedForGood, Actors); p.Presence?.SetCalculating(false); }
        }
        OnRequestDeleteActor(reason);
    }
    /// <summary>isDisable (0x298): the actor does not come back.</summary>
    protected virtual bool IsDisable(int reason) => true;
    protected virtual void ResetAutoAnimation() { }
    protected virtual void OnRequestDeleteActor(int reason) { }
    protected virtual void OnRequestCancelDeleteActor(int reason) { }
    protected virtual void OnRequestSleepActor(int reason) { }
    protected virtual void OnRequestCancelSleepActor(int reason, ActorStart? start) { }
    protected virtual void OnRequestPauseActor(int reason) { }
    protected virtual void OnRequestCancelPauseActor(int reason) { }
    protected internal override void OnRequestCancelDelete(int reason) => OnRequestCancelDeleteActor(reason);
    protected internal override void OnRequestSleep(int reason) => OnRequestSleepActor(reason);
    protected internal override void OnRequestPause(int reason) => OnRequestPauseActor(reason);
    protected internal override void OnRequestCancelPause(int reason) => OnRequestCancelPauseActor(reason);

    /// <summary>onRequestCancelSleep (0x71011eb354).</summary>
    protected internal override void OnRequestCancelSleep(int reason, object? arg)
    {
        var s = arg as ActorStart;
        if (s != null && Has(ProcessFlags.CancelSleep))
        {
            var p = PreActor; var t = Transform; bool placed = false;
            if (s.FromHomePosition) { t.Position = HomeNow.Position; ActorFlags |= ActorFlags.ResetsPosition; }
            else if (s.Position is { } at) { t.Position = at; placed = true; if (s.ChangesPreActor && p != null) p.Transform = p.Transform.At(at); }
            Transform = t;
            if (s.FromHomeRotation) { Transform = HomeNow.At(t.Position); ActorFlags |= ActorFlags.ResetsRotation; if (placed) SetHome(Home.At(t.Position)); }
            else if (s.Rotation is { } turn) { Transform = turn.At(t.Position); if (s.ChangesPreActor && p != null) p.Transform = Transform.At(p.Transform.Position); SetHome(placed ? Transform : Transform.At(Home.Position)); }
            else if (placed) SetHome(Home.At(t.Position));
            if (s.PreActorScale && p != null) SetScale(p.Scale); else if (s.Scale is { } scale) { if (s.ChangesPreActor && p != null) p.Scale = Scale; SetScale(scale); }
            Velocity = default; AngularVelocity = default; if (Calculated != 0 || s.Values != null) Blackboard?.ResetValues(Calculated != 0, s.Values);
        }
        OnRequestCancelSleepActor(reason, s);
    }

    /// <summary>updateUserState (0x7101407150): with bit 26 it gets a PreActor of its own, away from the map.</summary>
    protected internal override ProcessFlags UpdateUserState(ProcessFlags state)
    {
        if (((uint)state & 0x4000000) != 0) ChangePreActor((p, old) => p.CopyToDynamic(old, Actors)); return 0;
    }
    /// <summary>It goes on with a PreActor of its own.</summary>
    protected bool ChangePreActor(Func<PreActor, PreActor, bool> takeOver)
    {
        if (PreActor is not { } old || Actors.CreatePreActor(old.Info.Name, out _, p => takeOver(p, old)) is not { } p) return false;
        old.AddReference(-1); p.AddReference(1); PreActor = p; return true;
    }
    /// <summary>turnDynamic (0x7102452d90): it does not depend on the map from here on. False without a PreActor, and if this one has others with it.</summary>
    public bool TurnDynamic() => PreActor is { } p && (p.Has(PreActorFlags.IsDynamic) || PreActorMgr.CanTurnDynamic(p) && PushStateRequest((ProcessFlags)(1u << 26)));
    protected virtual void LeaveAI() { }

    // ---- fading out ----
    /// <summary>isFadeDelete (0x7100ccc7c4): it is about where it belongs, so that the PreActor's model can take over.</summary>
    public bool IsFadeDelete(int reason)
    {
        if (reason != ActorDeleteReasons.Far) return false;
        var home = HomeNow.Position; var at = Transform; float x = home.X - at.Position.X, y = home.Y - at.Position.Y, z = home.Z - at.Position.Z, d = x * x + y * y + z * z;
        return PreActor?.Has(PreActorFlags.HasRenderer) != true ? d <= 9f : !(d > 0.01f) && Home.R00 * at.R00 + Home.R10 * at.R10 + Home.R20 * at.R20 >= 0.9848078f;
    }

    // like requestDelete, but a counter of 0 is locked from here on: nobody can hold the actor back any more
    private bool PassesAvoidDelete(int reason)
    {
        int s = AvoidShift(reason); if (s < 0) return true;
        if ((LinkData!.AvoidDelete >> s & 0xff) is not (0 or 0xff)) return false;
        LinkData.AvoidDelete |= 0xffUL << s; return true;
    }
    private bool CanFade => State == ProcessState.Calc && ModelInfo?.Fade.HasFlag(ModelInfoComponent.FadeFlags.CanFade) == true;
    private bool Fade(int kind, int reason) { if ((_state & 0x3f) != 0) return false; _state |= (uint)(reason << 2 | kind); ModelInfo!.Fade |= ModelInfoComponent.FadeFlags.FadesOut; return true; }
    /// <summary>requestFadeOutDelete (0x7100ccc910).</summary>
    public bool RequestFadeOutDelete(int reason)
    {
        if (LinkData != null && !PassesAvoidDelete(reason)) return false;
        if (!CanFade) return RequestDelete(reason);
        if (Fade(1, reason)) { PreActor?.MarkAsked(); return true; }
        return (_state & 3) != 1 && RequestDelete(reason);
    }
    /// <summary>requestFadeOutSleep (0x7100bae90c).</summary>
    public bool RequestFadeOutSleep(int reason) => ((uint)Flags >> reason & 1) == 0 && (CanFade ? Fade(2, reason) : RequestSleep(reason));
    /// <summary>requestFadeOutPause (0x7100842d3c).</summary>
    public bool RequestFadeOutPause(int reason) => ((uint)Flags >> (11 + reason) & 1) == 0 && (CanFade ? Fade(3, reason) : RequestPause(reason));
    /// <summary>requestCancelFadePause (0x710163f2b0).</summary>
    public bool RequestCancelFadePause(int reason) { if (ModelInfo == null || (_state & 0x3f) != (uint)(reason << 2 | 3)) return false; _state &= ~(uint)(reason << 2 | 3); OnCancelFadePause(); return true; }
    protected virtual void OnCancelFadePause() { }

    // ---- far away ----
    /// <summary>isFarDelete (0x7102ad7d18).</summary>
    protected virtual bool IsFarDelete() => !(PreActor!.AIGroup is { StaysNear: true }) && Has(ActorFlags.CanBeFar) && Actors.Placement.IsFar(PreActor, this);
    /// <summary>updateFarDeleteGroup (0x71024536b0).</summary>
    protected virtual void UpdateFarDeleteGroup() { if (ModelBind?.FarDeletePartner is { } a) Actors.MakePair(this, a); }
    /// <summary>updateFarDelete (0x7100f46898).</summary>
    protected void UpdateFarDelete()
    {
        if ((_state & 0xc00) != 0) return;
        bool far = (_state & 0x3c0) == 0 && Actors.HasPlacement && IsFarDelete(); FarDelete.Update(Actors.CalcFrame, far); PreActor!.FarGroup?.Update(Actors.CalcFrame, far);
    }
    /// <summary>setPauseFarDelete (0x710140848c) and setUnpauseFarDelete (0x7100aee7cc): up to 3 can stop looking whether it is far.</summary>
    public void PauseFarDelete(bool on) { uint n = _state & 0xc00; if (on ? n != 0xc00 : n != 0) _state += on ? 0x400 : unchecked((uint)-0x400); }

    /// <summary>setNoIgnoreFarDelete (0x71010bcc2c): one less of those for whom it may not be far.</summary>
    public void ReleaseIgnoreFarDelete() { if ((_state & 0x3c0) != 0) _state -= 0x40; }

    /// <summary>getEventParticipateAbility (0x71024534cc): whether an event can use it.</summary>
    /// <param name="next">For the next frame.</param>
    public EventAbility GetEventAbility(bool next)
    {
        uint held = (uint)(LinkData?.AvoidDelete ?? 0) & 0xff000000; if ((_state & 0x3c0) != 0 || held is not (0 or 0xff000000)) return EventAbility.Held;
        if (Has(ActorFlags.StaysAwake) || Unit != null) return EventAbility.Able;
        return IsLeaving(next, out bool alone) ? EventAbility.Leaves : alone ? EventAbility.Unsure : EventAbility.Able;
    }
    /// <summary>isUnableToParticipateInEvent (0x7102453040): it is about to go because it is far away. The rules are those of <see cref="GetDeleteReason"/>, without changing anything.</summary>
    /// <param name="next">For the next frame.</param>
    /// <param name="alone">Only its own place counts, so this can still change.</param>
    public bool IsLeaving(bool next, out bool alone)
    {
        alone = false; if (Has(ActorFlags.FarDeletes)) return true;
        uint one = next ? 1u : 0, now = Actors.CalcFrame, last = Actors.PreviousCalcFrame + one; bool all = false;
        if (Calculated == 0 && PreActor!.Simultaneous is { } with) { if (!with.IsAllFar(now + one)) return false; all = true; }
        if (PreActor!.FarGroup is { } group) return group.IsDeleteRequested(last);
        if (Has(ActorFlags.InConstraintGroup)) { bool goes = FarDelete.IsDeleteRequested(last); if (all || !goes) return goes; }
        else if (all) return true;
        if (Has(ActorFlags.Paired)) return Has(ActorFlags.PairedBefore) && FarDelete.IsDeleteRequested(last);
        alone = true; return (_state & 0xc00) == 0 && FarDelete.IsFar(now);
    }

    /// <summary>checkRequestDelete (0x7100ab5ce0): asks for its own end if it is time. True: it did.</summary>
    protected internal bool CheckRequestDelete()
    {
        bool first = !Has(ActorFlags.DeleteChecked); ActorFlags |= ActorFlags.DeleteChecked;
        if (first && PreActor!.Index is not (-1 or int.MinValue) && Actors.IsRemovedByTraverser(PreActor) && RequestDelete(ActorDeleteReasons.Traverser)) return true;
        if (!Has(ActorFlags.StaysAwake)) UpdateFarDelete();
        if (GetDeleteReason() is not { } reason) return false;
        return IsFadeDelete(reason) && ((uint)PreActor!.Flags & 0x803681) == 0x3000 ? RequestDelete(reason) : RequestFadeOutDelete(reason);
    }

    /// <summary>getDeleteReason (0x7100755e38), or null.</summary>
    protected virtual int? GetDeleteReason()
    {
        UpdateFarDeleteGroup(); if (Has(ProcessFlags.Delete)) return null;
        if (PreActor!.Has(PreActorFlags.DeletesActor)) return ActorDeleteReasons.PreActor;
        if (Has(ActorFlags.StaysAwake) || Unit != null) return null;
        bool far = Has(ActorFlags.FarDeletes), forGood = false;
        if (!far)
        {
            uint now = Actors.CalcFrame, last = Actors.PreviousCalcFrame; bool? alone = Calculated == 0 ? PreActor.Simultaneous?.IsAllFar(now) : null;
            if (alone == false) { }             // the others need it
            else if (State is not (ProcessState.Ready or ProcessState.Sleep) && Physics?.ConstraintGroup is { } bound)
            {
                // tied to others: what counts is what their root said in the frame before
                Actors.RegisterConstraintGroup(bound); bool first = !Has(ActorFlags.InConstraintGroup); ActorFlags |= ActorFlags.InConstraintGroup;
                far = forGood = !first && (PreActor.FarGroup ?? FarDelete).IsDeleteRequested(last);
            }
            else
            {
                ActorFlags &= ~ActorFlags.InConstraintGroup;
                if (PreActor.FarGroup is { } group) far = forGood = group.IsDeleteRequested(last);
                else if (alone == true) far = forGood = true;
                else if (Has(ActorFlags.Paired)) far = Has(ActorFlags.PairedBefore) && FarDelete.IsDeleteRequested(last);
                else far = (_state & 0xc00) == 0 && FarDelete.IsFar(now);
            }
            if (forGood) { ActorFlags |= ActorFlags.FarDeletes; if (PreActor.Simultaneous is { } s) s.Waits = false; }
        }
        bool paired = Has(ActorFlags.Paired); ActorFlags &= ~ActorFlags.Paired; Set(ActorFlags.PairedBefore, paired); return far ? ActorDeleteReasons.Far : null;
    }

    // ---- where it is ----
    /// <summary>getNextPosition (0x7102452e34): where it will be after this frame, if nothing else happens. If physics has a body for it, that one decides.</summary>
    public Vector3 NextPosition => Physics?.BodyTransform is { } b ? b.Position : float.IsNaN(_nextPosition.X) ? Transform.Position : _nextPosition;
    /// <summary>getNextRotation (0x7102454c54), the same for the rotation.</summary>
    public Transform NextRotation => Physics?.BodyTransform is { } b ? b : float.IsNaN(_nextRotation.R00) ? Transform : _nextRotation;
    /// <summary>setPosition (0x7100e8daf0): counts at the end of the frame.</summary>
    /// <param name="to">Where to.</param>
    /// <param name="moves">It goes there, with the velocity that this takes. Otherwise it is just there.</param>
    public void SetPosition(Vector3 to, bool moves) { if (Physics?.TrySetPosition(to, !moves) == true) return; _nextPosition = to; Set(ActorFlags.Moves, moves); }
    public void SetRotation(in Transform to, bool moves) { if (Physics?.TrySetRotation(to, !moves) == true) return; _nextRotation = to; Set(ActorFlags.Moves, moves); }
    /// <summary>forceSetMatrix (0x71006ba86c), both of them.</summary>
    public void SetTransform(in Transform to, bool moves) { if (Physics?.ForceSetTransform(to, !moves) == true) return; _nextPosition = to.Position; _nextRotation = to; Set(ActorFlags.Moves, moves); }
    /// <summary>setTransform (0x71014d5880): it is just there, and what walks by itself stands still.</summary>
    public void Teleport(in Transform to) { SetTransform(to, false); Physics?.StopCharacter(new(to.R02, to.R12, to.R22)); }
    /// <summary>onApplyModelBindRotation (0x71008ae7bc): what the actor hangs on has moved it, and physics goes along.</summary>
    protected internal virtual void OnApplyModelBindRotation(bool moves) { if (State == ProcessState.Initializing) return; ActorFlags |= ActorFlags.ForcesTransformChanged; Physics?.ForceSetTransform(Transform, !moves); }
    /// <summary>setPositionAndRotationDirect (0x7100860020): at once, with the velocity that this takes. Physics does not hear of it.</summary>
    public void SetTransformDirect(float frames, in Transform to) => MoveTo(frames, to);
    /// <summary>getHomePosition (0x710129f0e0) and getHomeRotation: physics may have its own.</summary>
    public Transform HomeNow => (Presence & 2) != 0 && Physics?.Home is { } own ? own : Home;
    /// <summary>isHome (0x7101958c14): more than the square root of 2 m away from there. The name in the exe says the opposite.</summary>
    public bool IsAwayFromHome { get { Vector3 h = HomeNow.Position, p = Transform.Position; float x = h.X - p.X, y = h.Y - p.Y, z = h.Z - p.Z; return x * x + y * y + z * z > 2; } }
    /// <summary>setHome (0x7101616748), with that of physics.</summary>
    public void SetHome(in Transform home) { Home = home; if ((Presence & 2) != 0) Physics?.SetHome(home); }
    /// <summary>setHomePosition (0x7102452de4).</summary>
    public void SetHomePosition(Vector3 to) => SetHome(Home.At(to));
    /// <summary>setScale (0x7100e4d1f4).</summary>
    public void SetScale(Vector3 scale) { if (Scale == scale) return; var from = Scale; Scale = scale; Each(c => c.OnScale(from, scale)); }

    /// <summary>isDrawable (0x71026b5c0c).</summary>
    public virtual bool IsDrawable => (_state & 0x1fff000) == 0x1ff0000;

    /// <summary>What was asked for: NaN first, nothing.</summary>
    internal (Vector3 Position, Transform Rotation) Asked => (_nextPosition, _nextRotation);

    // ---- pause masks ----
    /// <summary>+0x3fc: what of the actor is stopped, from all that asked for it. Bits 2 to 5 are the four parts of the frame.</summary>
    public uint PauseMask { get; private set; }
    private int _maskRoom;
    /// <summary>pushPauseMask (0x71008aa77c). There is room for eight, and for none after onFinalize.</summary>
    public bool PushPauseMask(uint nameHash, uint mask)
    {
        if (!Actors.Processes.MayTouch(this) || State == ProcessState.Sleep && (Calculated & 0x10) == 0 || _pauseMasks.Count >= _maskRoom && !_pauseMasks.ContainsKey(nameHash)) return false;
        _pauseMasks[nameHash] = mask; ActorFlags |= ActorFlags.PauseMaskChanged; return true;
    }
    /// <summary>isLODComponentCalcSkipPause (0x710083ef60): somebody other than the LOD component holds the AI or the animation back.</summary>
    public bool IsLODPaused => _pauseMasks.Any(m => m.Key != LodMask && (m.Value & 0x300) != 0);
    public bool PushPauseMask(string name, uint mask) => PushPauseMask(Murmur3.Hash(name), mask);
    /// <summary>erasePauseMask (0x71007fc9e0).</summary>
    public bool ErasePauseMask(uint nameHash) { if (!Actors.Processes.MayTouch(this) || !_pauseMasks.Remove(nameHash)) return false; ActorFlags |= ActorFlags.PauseMaskChanged; return true; }
}

public readonly record struct BoundingBox(Vector3 Min, Vector3 Max);

/// <summary>Reasons for which actors are deleted.</summary>
public static class ActorDeleteReasons { public const int Far = 3, Scene = 4, PreActor = 5, Traverser = 6; }
