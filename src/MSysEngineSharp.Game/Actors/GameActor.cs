using System.Numerics;
using MSysROMSharp.Actor;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Frame;
using MSysEngineSharp.Processes;
using MSysEngineSharp.Systems;

namespace MSysEngineSharp.Game.Actors;

/// <summary>+0x5ac of a GameActor. The names are by what the exe does with each.</summary>
[Flags]
public enum GameActorFlags : uint
{
    /// <summary>It belongs to something in the pouch, was made by the auto builder, or has the tag OpeningEventActor: some pauses leave it out.</summary>
    IsPouchActor = 1, IsAutoBuilderActor = 1 << 2, IsOpeningEventActor = 1 << 3,
    /// <summary>From <see cref="PreActorFlags.KeepsActor"/>, until nothing holds it any more.</summary>
    KeepsActor = 1 << 1,
    /// <summary>It is still to be seen whether it may stand where it is.</summary>
    PlaceNotChecked = 1 << 4,
    /// <summary>The model has been given a place.</summary>
    ModelPlaced = 1 << 5,
    /// <summary>In this frame: it does not calculate, and it is not drawn.</summary>
    Paused = 1 << 6, DrawPaused = 1 << 7,
    /// <summary>The model's matrices were calculated in this frame.</summary>
    ModelUpdated = 1 << 8,
    WantsDelete = 1 << 9,
    /// <summary>Its physics waits for the ground to be there. The next one is from the tag DisableOutOfCllisionPhysicalPose: it does not do that.</summary>
    PhysicsPaused = 1 << 10, NeverPausesPhysics = 1 << 11,
    NoDeleteIfCulled = 1 << 12,
    /// <summary>What comes after calc in short is still to be made up for.</summary>
    WasSimple = 1 << 13,
    /// <summary>One of the later jobs is off: the end of the frame comes at the end of postCalc, or of postSensor.</summary>
    EndsInPostCalc = 1 << 14, EndsInPostSensor = 1 << 15,
    LodPause = 1 << 16, LodPauseLong = 1 << 17,
    /// <summary>It calculates only the least. The other one: since this frame.</summary>
    IsSimple = 1 << 18, SimpleBegins = 1 << 30,
    /// <summary>Something that a Shooter made ready. The first: nobody holds that one, so it does not have to look at anything while it is asleep. The second: somebody does.</summary>
    IsLooseAmmo = 1 << 21, IsHeldAmmo = 1 << 22,
    /// <summary>It came along into the depths, and is deleted on the way back.</summary>
    UnloadsGoingUp = 1 << 20,
    /// <summary>From the tag NoCalcAIIfImaginaryAutoBuilded.</summary>
    NoAI = 1 << 25,
    /// <summary>It sleeps when it is far away, so that its PreActor takes its place. The next one: that was looked at.</summary>
    SleepsWhenFar = 1 << 26, SleepsWhenFarKnown = 1 << 27,
    NoCaveCulling = 1 << 28, NoRemoveRigidBodyOnAreaCulling = 1 << 29,
}

/// <summary>+0x5a8 of <see cref="GameActor"/>: what other parts of the game look for. The two with a number have no name in the exe; they are bits of what the actor can be to the player (AttentionSender).</summary>
[Flags]
public enum GameActorKinds
{
    Wears = 1, Food = 1 << 1, HasLife = 1 << 2, Liftable = 1 << 3, Attention8Or9 = 1 << 4, Attention52 = 1 << 5, Shootable = 1 << 6, Ridable = 1 << 7, Weapon = 1 << 8, Shield = 1 << 9, TakesOrders = 1 << 10, GivesOrders = 1 << 11, FortGolem = 1 << 12, BSA = 1 << 13,
}

/// <summary>What GameActor asks the placement of the game, beside what the engine asks.</summary>
public interface IGameActorPlacement
{
    /// <summary>ActorPresenceJudge::isInvalid (0x7100cbdd40): nothing may be here now.</summary>
    bool IsInvalid(PreActor actor, in Transform at);
    /// <summary>Whether the weather and the place are known already. An actor waits with its first look at <see cref="IsInvalid"/> until they are.</summary>
    bool IsPlaceKnown(PreActor actor, in Transform at);
    /// <summary>ActorPresenceJudge::isWithinCalcRange.</summary>
    bool IsWithinCalcRange(PreActor actor);
    /// <summary>BancLoadMgr::getPreActorPlacementFlag. Its low byte is 7: it is not to be looked at for being far.</summary>
    int GetPlacementFlag(PreActor actor);
    /// <summary>+0xb8 of the ActorMgr's placement (the view): more than 0, everything stays as it is.</summary>
    float StayTime => 0;
    /// <summary>+0xd0: no actor goes back to being a PreActor.</summary>
    bool KeepsActors => false;
    /// <summary>+0xbc: a place where nothing changes for the moment, 4 m around it.</summary>
    Vector3? StayPlace => null;
    /// <summary>0x7101408510: whether one of the views is nearer to where the actor stands than its calc range and this margin.</summary>
    bool IsInView(ActorBase actor, float margin);
    /// <summary>0x7100aee2bc: whether something the game watches over is near (+0x48 of the instance at 0x710462f040).</summary>
    bool IsWatched(Vector3 at, float margin) => false;
    /// <summary>0x710245ac6c: whether the model that stands in for the actor can be shown at once.</summary>
    bool HasStandInModel(PreActor actor);
    /// <summary>BancLoadMgr::getActorPhysicsPauseStatus (0x7100826de0). Null: there is no such manager.</summary>
    Maps.BodyPause? GetBodyPause(ActorBase actor) => null;
    /// <summary>IsEnableRecreateAttachedActor in the GameBancParam of the map that is there (BancModule::getGameBancParam). False without one.</summary>
    bool RecreatesAttached => false;
    /// <summary>getPosition(0) of the ActorMgr's placement: the player.</summary>
    Vector3? PlayerPosition => null;
    /// <summary>+0x58 of the EventMgr: an event has the scene.</summary>
    bool HasEvent => false;
}

/// <summary>
/// The class of all actors of TotK (game::actor::GameActor, 0x690 bytes, method table 0x71042eba20): when it calls what of its components, and what decides whether it runs. The components themselves are made by others.
/// </summary>
public class GameActor : ActorBase
{
    // names of the pause table, by their hash
    private const uint ExceptPouchActor = 0x7bf055fc, ExceptAutoBuilderActor = 0xe2c8d2ec, ExceptPlayer = 0xb95e7d6d, ExceptOpeningEventActor = 0xeb7181da, ExceptPlayerEquipment = 0x0778e566, ReverseRecorder = 0x4fe69c14;
    // names of pause masks; the exe has only the hashes
    private const uint FadeMask = 0xb0225ef5, LodCalcMask = 0x248e9a85, PhysicsMask = 0x992ea573, EquipmentMask = 0x063b5147;
    private const int PlayerSlot = 117, NpcPlayerSlot = 118, EquipmentSlot = 69, AttachmentSlot = 36, ShootableSlot = 136, ModelControllerSlot = 80, OwnMatrixSlot = 73, CombinedSlot = 52, DynamicActorsSlot = 64, SensorHitSlot = 133;
    private uint? _pauseFrame; private int _rate; private bool _fadeMasked;
    private readonly IGameActorPlacement? _place;

    /// <summary>Constructor (0x7100be7190).</summary>
    public GameActor(ActorMgr actors, ProcessArg arg, IGameActorPlacement? placement = null) : base(actors, arg) 
    {
        _place = placement; GameFlags = GameActorFlags.PlaceNotChecked;
        // it runs in place of postCalc, see FrameStartCalc
        SimpleJob = new(this, new("", SimplePostCalcJob) { Offset = (byte)Id, Interval = 0 }, 0, ProcessJobFlags.AtEnd | ProcessJobFlags.Low); Jobs[1, 0] = SimpleJob;
    }
    /// <summary>+0x4d0: a fifth job, for actors that are far away. The exe gives it no name.</summary>
    public ProcessJobLink SimpleJob { get; }
    // 0x710140a1a0
    private void SimplePostCalcJob(MSysEngineSharp.Jobs.JobRun run) => Actors.Processes.RunFor(this, () =>
    {
        var t = Actors.System.Time; var a = new ActorCalcArg(t.DeltaTime, t.DeltaFrame, Actors.System.Pause); if (a.Pause.IsPaused(ReverseRecorder)) Game(144)?.Call("pauseReverseRecorder", "game::component::SpecialPowerReceiver::pauseReverseRecorder", a);
        UpdatePause(a.Pause); if (Is(GameActorFlags.Paused) || (PauseMask & 8) != 0) StayNear(); else SimplePostCalc(a, true);
    });

    /// <summary>+0x5ac.</summary>
    public GameActorFlags GameFlags { get; protected internal set; }
    /// <summary>+0x5b0: how many frames it does not go home yet.</summary>
    public float HomeTimer { get; set; }
    /// <summary>+0x5bc, from the placement or the actor that this one is linked to.</summary>
    public int PlacementFlag { get; private set; }

    private bool Is(GameActorFlags f) => (GameFlags & f) != 0;
    private void Put(GameActorFlags f, bool on) => GameFlags = on ? GameFlags | f : GameFlags & ~f;
    private GameComponent? Game(int slot) => GetComponent(slot) as GameComponent;
    private bool HasSlot(int slot) => GetComponent(slot) != null;
    private bool HasTag(string tag) => PreActor is { } p && Actors.Infos?.HasTag(p.Info.Name, tag) == true;
    private void StandIn(string what) => Actors.System.StandIns.Report($"GameActor: {what}");
    private GameActorCalls.Walk Calls(string method, in ActorCalcArg a) => new(this, method, a);
    private void CallAll(string method, in ActorCalcArg a = default) => Calls(method, a).Rest();

    // ---- made ----
    /// <summary>prepare (0x7101408288).</summary>
    protected override bool IsCreate(ActorArg arg)
    {
        if (!base.IsCreate(arg)) return false; Maker = arg.Maker;
        if (PreActor is { } p) { if ((_place?.GetPlacementFlag(p) & 0xff) == 7) PauseFarDelete(true); Put(GameActorFlags.KeepsActor, p.Has(PreActorFlags.KeepsActor)); Put(GameActorFlags.IsPouchActor, (p.Judge & PreActorJudge.IsPouchActor) != 0); }
        return true;
    }

    /// <summary>initializeActor_ (0x7100e584fc). What it makes for the components (+0x4b8 to +0x4c8) is theirs.</summary>
    protected override bool InitializeActor(EngineHeap heap) { if (!base.InitializeActor(heap)) return false; Begin(); return true; }
    private void Begin()
    {
        if (HasSlot(128)) Box = (new(-0.5f), new(0.5f)); if (Game(31)?.GetStartPlace() is not var (at, sin, cos)) return;      // 128: RepresentedByHeightMap
        Transform = new(cos, 0, sin, 0, 1, 0, -sin, 0, cos, at ?? default);
    }

    /// <summary>
    /// finishInitialization (0x7100d6319c): what its tags, parameters and links say. What it writes into its components is theirs: the level of detail (bit 0x1000 of slot 22), the animation (slot 8), the size of what it wears (slot 65), fear (slot 112),
    /// and which actor the bodies of the physics belong to (0x7100d65310).
    /// </summary>
    protected internal override void FinishInitialization(ProcessResult result, ProcessArg arg)
    {
        base.FinishInitialization(result, arg); if (result == ProcessResult.Success && PreActor is { } p) ReadInfo(p);
    }
    private void ReadInfo(PreActor p)
    {
        bool imaginary = Name == "ImaginaryAutoBuildedActor"; Put(GameActorFlags.NeverPausesPhysics, HasTag("DisableOutOfCllisionPhysicalPose") || Blackboard?.GetBool("IsDisableOutOfCollisionPhysicalPause") == true); Put(GameActorFlags.IsOpeningEventActor, HasTag("OpeningEventActor")); Put(GameActorFlags.NoDeleteIfCulled, HasTag("NoDeleteIfCulledByBoundingBox"));
        if (imaginary) Put(GameActorFlags.NoAI, HasTag("NoCalcAIIfImaginaryAutoBuilded"));
        Put(GameActorFlags.NoCaveCulling, (p.Info.Flags & ActorInfoFlags.IsAreaCullingDisable) != 0 || HasSlot(52) || HasSlot(27)); Put(GameActorFlags.NoRemoveRigidBodyOnAreaCulling, HasTag("NoRemoveRigidBodyOnAreaCulling"));
        if (!Is(GameActorFlags.NoCaveCulling) && HasTag("DisableCaveCulling")) IsCaveCullingDisabled = true;
        CanDisableLODOnImpulse = HasTag("CanDisableLODOnImpulse"); bool own = Is(GameActorFlags.IsPouchActor); LiftsIfBuried = !own && HasTag("LiftingIfBuriedInDeep"); LiftsIfBuriedFlimsy = !own && HasTag("LiftingIfBuriedInDeepForFlimsy");
        if (Maker is ActorMaker.PreloadEvent or ActorMaker.Event || HasTag("NoDeleteOnSwitchingMainAndMinus")) p.Judge |= PreActorJudge.StaysOnSwitch; if (HasTag("DeleteOnSwitchingMainAndMinus")) p.Judge |= PreActorJudge.GoesOnSwitch;
        _rate = SpStepRateTarget(); PlacementFlag = LinkedActor is GameActor other ? other.PlacementFlag : _place?.GetPlacementFlag(p) ?? 0;
        Kinds = GetKinds(); FillKeepers(p);
    }
    /// <summary>+0x3e8.</summary>
    public ActorMaker Maker { get; private set; }
    /// <summary>+0x5ec bit 3, and +0x668 bits 20, 24 and 25: from the tags of the same names.</summary>
    public bool IsCaveCullingDisabled { get; private set; } public bool CanDisableLODOnImpulse { get; private set; } public bool LiftsIfBuried { get; private set; } public bool LiftsIfBuriedFlimsy { get; private set; }

    /// <summary>+0x5a8.</summary>
    public GameActorKinds Kinds { get; private set; }
    private GameActorKinds GetKinds()
    {
        GameActorKinds k = 0; ulong attention = Game(38)?.AttentionKinds ?? 0; bool wears = HasSlot(65);
        if (wears) k |= GameActorKinds.Wears;
        if (Parameter(0x50f3ee36) is { } cure && Int(cure, "HitPointRecover") > 0 && Yes(cure, "IsUsable", true) || HasTag("CookInsect")) k |= GameActorKinds.Food;
        if (!wears && HasSlot(133) && HasSlot(95)) k |= GameActorKinds.HasLife;
        if (HasSlot(96) && (attention >> 4 & 1) != 0) k |= GameActorKinds.Liftable;
        if ((attention & 0x300) != 0) k |= GameActorKinds.Attention8Or9;
        if ((attention >> 52 & 1) != 0) k |= GameActorKinds.Attention52;
        if (HasSlot(136)) k |= GameActorKinds.Shootable;
        if (HasSlot(129)) k |= GameActorKinds.Ridable;
        if (HasSlot(161) ? Game(161)?.IsWeaponLeftOut != true : HasSlot(42)) k |= GameActorKinds.Weapon;
        if (HasSlot(135)) k |= GameActorKinds.Shield;
        var enemy = Parameter(0x078a587d); if (enemy != null && Yes(enemy, "AbleTakeOrders", false)) k |= GameActorKinds.TakesOrders; if (enemy != null && Yes(enemy, "AbleGiveOrders", false)) k |= GameActorKinds.GivesOrders;
        if (Name.Contains("Golem_Fort_A", StringComparison.Ordinal)) k |= GameActorKinds.FortGolem;
        if (HasSlot(43)) k |= GameActorKinds.BSA;
        return k;
        static bool Yes(MSysROMSharp.Param.GeneralFormatDocument p, string name, bool otherwise) => p.MergedWithDefaults[name]?.Value is bool b ? b : otherwise; static int Int(MSysROMSharp.Param.GeneralFormatDocument p, string name) => p.MergedWithDefaults[name]?.Value is int i ? i : 0;
    }
    private MSysROMSharp.Param.GeneralFormatDocument? Parameter(uint hash) => Data?.Components.SelectMany(c => c.GameParameters).FirstOrDefault(g => g.Hash == hash)?.Document;

    private static readonly HashSet<string> GroundLayers = ["GroundObject", "GroundHighRes", "GroundHighResSmooth", "GroundHighResRough", "GroundStaticTree", "Tar", "LowTree"];
    private void FillKeepers(PreActor p)
    {
        int n = 0;
        foreach (var l in p.Links)
        {
            bool stands = l.Name == "StackInfo"; if (!stands && !(l.Name == "WaitCalc" && (p.Simultaneous == null || p.Simultaneous != l.To?.Simultaneous)) || n == Keepers.Length) continue;
            Keepers[n] = l.To; if (stands) { KeepersLeftOut |= 1u << n; if (l.To?.Info.GameRow?["MainRigidBodyLayer"]?.Value is string layer && GroundLayers.Contains(layer)) KeepersLeftOut |= 0x100u << n; }
            n++;
        }
    }
    /// <summary>+0x534 (<see cref="MSysEngineSharp.Game.TimeRateTarget"/>).</summary>
    public int TimeRateTarget => _rate;
    // game__actor__SpStepRateTargetParam: the time that counts for the actor
    private int SpStepRateTarget()
    {
        var param = Parameter(0x82938bed); if (param == null) return 0;
        return param.MergedWithDefaults["SpStepRateTarget"]?.Value is string s && Enum.TryParse<MSysEngineSharp.Game.TimeRateTarget>(s, out var t) ? (int)t : 0;
    }

    /// <summary>isReady_ (0x7100d3762c).</summary>
    protected override bool IsReadyActor() { foreach (int slot in (ReadOnlySpan<int>)[137, 97, 35, 25, 65, 64, 160, 105, 70, 130, 56]) if (Game(slot)?.IsReady() == false) return false; return true; }

    /// <summary>isIgnitable_ (0x7100d36898).</summary>
    protected override bool IsIgnitableActor()
    {
        bool ok = Game(AttachmentSlot)?.IsIgnitable() != false; var p = PreActor!; var pause = Actors.System.Pause;
        if (!Is(GameActorFlags.SleepsWhenFar | GameActorFlags.SleepsWhenFarKnown))
        {
            if (HasTag("CreateRadiusOffsetLong") && ReturnsToPreActor(p)) { GameFlags |= GameActorFlags.SleepsWhenFar; ActorFlags |= ActorFlags.Begins; RequestSleep(ActorSleepReasons.Far); return false; }
            GameFlags |= GameActorFlags.SleepsWhenFarKnown;
        }
        if ((p.Judge & PreActorJudge.Deletes) == 0) { Judge(p); if (p.Has(PreActorFlags.Absent)) { RequestSleep(ActorSleepReasons.Absent); return false; } }
        if (pause.IsPaused(CalcPauseExceptFarDelete) || pause.IsPaused(CalcPause) || IsPausedExcept(pause, false)) ok = false;
        if (HasTag("CraftSignboardNpc") || HasTag("CraftSignboard_Signboard")) StandIn("which signboards and their people are there (CraftSignboardMgrComponent)");
        return ok;
    }
    private bool ReturnsToPreActor(PreActor p) => Actors.HasPlacement && _place?.KeepsActors != true && p.Simultaneous is not { Stays: true } && IsReplaced(p);
    private static bool IsReplaced(PreActor p) => (p.Info.Flags & ActorInfoFlags.UsePreActorRenderer) != 0 && (p.MoreFlags & 0x200) == 0 && p.Has(PreActorFlags.UsesPlacement) && !p.Has(PreActorFlags.IsDynamic);
    private void Judge(PreActor p) { if (p.PresenceFlag != 0) p.JudgePresence(Actors); }

    /// <summary>+0x530, the time rate (getSpStepRateIndex, 0x71026b5a14). It is looked up in reset and in every frameStartCalc.</summary>
    public int TimeRateNow { get; protected internal set; }
    protected override int TimeRateIndex => TimeRateNow;
    // that of the actor that has it, the one of the shot, that of the actor on which it hangs, or its own
    // The time of another actor is taken only if that one cannot run at the same moment (see CanReach).
    private int? TimeOf(int slot) => Game(slot)?.TimeFrom is GameActor a && Actors.Processes.CanReach(a) ? a.TimeRateNow : null;
    private void UpdateTimeRate() => TimeRateNow = TimeOf(EquipmentSlot) ?? Game(ShootableSlot)?.TimeRate ?? TimeOf(AttachmentSlot) ?? (Is(GameActorFlags.IsPouchActor) ? (int)MSysEngineSharp.Game.TimeRateTarget.PouchActor : _rate);

    /// <summary>onReset (0x7100eb6cd4).</summary>
    protected internal override void OnReset() { if (PreActor is { } p) p.Judge &= ~PreActorJudge.IsAway; base.OnReset(); }
    /// <summary>reset_ (0x7100e45354).</summary>
    protected override void Reset()
    {
        if (PreActor is { } p) { uint old = (uint)p.Flags; p.Flags &= ~PreActorFlags.HeldBack; if ((old & (uint)PreActorFlags.OffReasons) == 1) Actors.Enable(p); }
        CallAll("reset"); GameFlags &= ~(GameActorFlags.ModelPlaced | GameActorFlags.PhysicsPaused); UpdateTimeRate();
    }
    /// <summary>reinitialize_ (0x7100e48704). What it does with drops (DropMgr, LimiterActorCountMgr) is left to who makes them.</summary>
    protected override void Reinitialize()
    {
        var w = Calls("reinitialize", default); if (_fadeMasked) { Game(ModelControllerSlot)?.Call("reinitialize", "game::component::GameModelController::setAlphaFade", default); _fadeMasked = false; }
        if (Is(GameActorFlags.IsPouchActor)) Game(75)?.Call("reinitialize", "game::component::ForceNoHit::setNoHitAllRigidBodies", default);
        w.Until(3, "shaft::baseproc::BaseProcLinkBase::getProc_"); var scale = new Vector3(float.NaN);
        if (ModelBind?.GetTransformSimple(3, ref scale) is { } to) { Transform = to; OnApplyModelBindRotation(false); if (!float.IsNaN(scale.X)) SetScale(scale); }
        w.Before(54, "FUN_7100e4d384"); UpdatePhysicsPause(); if (Has(ActorFlags.KeptByActor)) XLink?.Emit("Logic_Appear"); w.Rest();
    }
    /// <summary>onDelete_ (0x71011b85dc).</summary>
    protected override void OnDeleteActor()
    {
        var w = Calls("onDelete", default); var p = PreActor!; w.Before(49, "FUN_71011b8b40"); if (p.Has(PreActorFlags.OffReasons)) w.Skip(49, "FUN_71011b8b40"); w.Rest();
        if (Game(57)?.TurnsToPreActor == true) { p.ShowModel(Actors); if (!p.Has(PreActorFlags.OffReasons)) { Physics?.OnActorHidden(); if (XLink is { } x) { x.Flags |= XLinkComponent.XLinkFlags.ActorGoes; p.Flags &= ~PreActorFlags.EffectsAtEnd; } } }
        p.Judge &= ~PreActorJudge.IsAway;
    }
    /// <summary>onSleep_ (0x71012ca270).</summary>
    protected override void OnSleepActor()
    {
        if (Has(ActorFlags.LeavesToModel) && PreActor is { } p) { p.Flags |= PreActorFlags.ShowsModel; if (p.Has(PreActorFlags.HasRenderer)) Actors.UpdateVisibility(p); Physics?.LeaveStaticCompound(); }
        CallAll("onSleep"); SetSleepInterval();
    }
    /// <summary>onPause_ (0x7100efb3a4).</summary>
    protected override void OnPauseActor()
    {
        if (!Is(GameActorFlags.NoRemoveRigidBodyOnAreaCulling) && Game(31)?.KeepsBodiesInPause != true && !HasSlot(131)) _bodiesOut |= Physics?.LeaveWorld() ?? 0;
        CallAll("onPause"); SetSleepInterval(); if (_fadeMasked) ResetFade("onPause", default);
    }
    /// <summary>onCancelPause_ (0x7101407748).</summary>
    protected override void OnCancelPauseActor() { ReturnBodies(); CallAll("onCancelPause"); if (Game(ModelControllerSlot) is ModelController { HasLinkedActor: true } m) m.OnDrawnAgain(); GameFlags &= ~GameActorFlags.ModelPlaced; }
    // +0x5b8: those of its bodies that it took out of the world
    private uint _bodiesOut;
    private void ReturnBodies() { if (Is(GameActorFlags.NoRemoveRigidBodyOnAreaCulling) || _bodiesOut == 0) return; Physics?.ReturnToWorld(_bodiesOut); _bodiesOut = 0; }
    // How often it is looked at while it sleeps or is paused: in every frame if others could depend on it, or once in 16.
    private void SetSleepInterval()
    {
        if (SleepJob is not { } job) return; var p = PreActor!; bool often = HasSlot(60) || HasSlot(25) || HasSlot(ShootableSlot) || ((uint)Flags & (1u << ActorSleepReasons.Absent | 1u << ActorSleepReasons.Far)) != 0 || p.Presence != null || p.Simultaneous != null || p.AIGroup != null || Has(ActorFlags.InConstraintGroup | ActorFlags.Paired);
        job.Job.Interval = often ? (byte)1 : (byte)16;
    }
    /// <summary>onResetFadeOut (0x7100848bec).</summary>
    private void ResetFade(string method, in ActorCalcArg a) { if (ErasePauseMask(FadeMask)) Game(ModelControllerSlot)?.Call(method, "game::component::GameModelController::setAlphaFade", a); _fadeMasked = false; }
    private void Requested(string method, int reason, ActorStart? start = null) => new GameActorCalls.Walk(this, method, default, reason, start).Rest();
    /// <summary>onRequestDelete_ (0x7101217a54). What waits for the end of the actor (+0x5f0) is the affair of who made it.</summary>
    protected override void OnRequestDeleteActor(int reason)
    {
        var w = new GameActorCalls.Walk(this, "onRequestDelete", default, reason); w.Before(97, "game::component::Lifter::onRequestDelete"); if (reason == 6) XLink?.StopEmit(); else if (reason == 5) XLink?.Emit("Logic_Disappear");
        w.Before(25, "game::component::ActorHolder::setRequestedDeleteReason");
        if (HasSlot(121) && reason is 4 or 6) Game(121)?.CallRequest("onRequestDelete", "game::component::PointLight::onRequestDelete", reason, null); else if (reason == 0) Game(ModelControllerSlot)?.CallRequest("onRequestDelete", "game::component::GameModelController::onRequestDelete", reason, null);
        w.Rest();
    }
    /// <summary>onRequestCancelDelete_ (0x710140799c): somebody holds it, so it goes on without its map.</summary>
    protected override void OnRequestCancelDeleteActor(int reason) { if (reason is 4 or 6 && PreActor?.Has(PreActorFlags.IsDynamic) == false) PushStateRequest((ProcessFlags)(1u << 28)); }
    /// <summary>onRequestSleep_ (0x7101131238).</summary>
    protected override void OnRequestSleepActor(int reason) { if (State == ProcessState.Calc && reason == 3) XLink?.Emit("Logic_Disappear"); Requested("onRequestSleep", reason); }
    /// <summary>onRequestCancelSleep_ (0x7101263d00).</summary>
    protected override void OnRequestCancelSleepActor(int reason, ActorStart? start) { if (reason != 11) Requested("onRequestCancelSleep", reason, start); }
    protected override void OnRequestPauseActor(int reason) => Requested("onRequestPause", reason);
    protected override void OnRequestCancelPauseActor(int reason) => Requested("onRequestCancelPause", reason);
    protected override void LeaveAI() { CallAll("leaveAI"); if (!Is(GameActorFlags.NoAI)) AIController?.Leave(); }
    /// <summary>onCancelFadePause (0x71014094b4).</summary>
    protected override void OnCancelFadePause() => Game(ModelControllerSlot)?.Call("onCancelFadePause", "game::component::GameModelController::setAlphaFade", default);

    /// <summary>updateUserState (0x7101406cf8): when it leaves the map behind. Beside what the engine asks for, that is when it leaves its place to another one of its kind (bit 27), is held by something (28), or for the reasons 29 to 31.</summary>
    protected internal override ProcessFlags UpdateUserState(ProcessFlags state)
    {
        base.UpdateUserState(state); uint s = (uint)state;
        if ((s >> 27 & 1) != 0 && PreActor is { } left && ChangePreActor((p, old) => p.TakeOver(old, false, Actors))) { left.Judge = left.Judge & ~(PreActorJudge)0x10000 | PreActorJudge.MadeAnother; Actors.RequestActor(left); OnTakeOver(); }
        if ((s >> 28 & 1) != 0)
        {
            bool dynamic = PreActor?.Has(PreActorFlags.IsDynamic) == true;
            if (PreActor is { } held && (dynamic || ChangePreActor((p, old) => p.TakeOver(old, true, Actors)))) { PreActor.Flags |= PreActorFlags.KeepsActor; ActorFlags |= ActorFlags.StaysAwake; if (!dynamic) { held.Presence?.OnTakenOver(); OnTakeOver(); } }
            (Game(AttachmentSlot) as Attachable)?.HoldActor(false);
        }
        if (s >> 29 != 0 && PreActor?.Has(PreActorFlags.IsDynamic) == false && ChangePreActor((p, old) => p.TakeOver(old, true, Actors))) { OnTakeOver(); if ((s >> 29 & 1) != 0) GameFlags |= GameActorFlags.UnloadsGoingUp; else if ((s >> 30 & 1) != 0) UnloadsGoingDown = true; }
        return 0;
    }
    /// <summary>+0x668, bit 23: it came along out of the depths, and is deleted when the player goes there again.</summary>
    internal bool UnloadsGoingDown { get; private set; }
    private void OnTakeOver() { Game(26)?.Call("updateUserState", "game::component::ActorLogicNode::onTakeOver", default); Physics?.ResetToHome(); }

    // ---- pauses ----
    private bool IsPlayer => HasSlot(PlayerSlot) || HasSlot(NpcPlayerSlot);
    private bool IsPlayerEquipment => Game(EquipmentSlot)?.IsOfPlayer == true || Game(AttachmentSlot)?.IsOfPlayer == true || Game(ShootableSlot)?.IsOfPlayer == true;
    private bool IsPausedExcept(PauseInfo p, bool opening)
    {
        bool equipment = IsPlayerEquipment;
        return !Is(GameActorFlags.IsPouchActor) && p.IsPaused(ExceptPouchActor) || !Is(GameActorFlags.IsAutoBuilderActor) && p.IsPaused(ExceptAutoBuilderActor) || !IsPlayer && !equipment && !Is(GameActorFlags.IsPouchActor) && p.IsPaused(ExceptPlayer)
            || opening && !Is(GameActorFlags.IsOpeningEventActor) && p.IsPaused(ExceptOpeningEventActor) || !equipment && p.IsPaused(ExceptPlayerEquipment);
    }
    // once in each frame, by the first of its jobs
    private void UpdatePause(PauseInfo p)
    {
        if (_pauseFrame == Actors.CalcFrame) return; _pauseFrame = Actors.CalcFrame; bool paused = IsPausedExcept(p, true); Put(GameActorFlags.Paused, paused);
        Put(GameActorFlags.DrawPaused, paused && (Calculated & 0xf) == 0 || !Is(GameActorFlags.IsPouchActor) && p.IsPaused(ExceptPouchActor) || !Is(GameActorFlags.IsOpeningEventActor) && p.IsPaused(ExceptOpeningEventActor));
    }

    // ---- the frame ----
    protected AIComponent? AIController => Get<AIComponent>(ComponentSlots.AI);
    private bool RunsAI => (PauseMask & AI) == 0 && !Is(GameActorFlags.NoAI);
    // of an event that plays with it
    private void Perform(int part, in ActorCalcArg a) => Get<EventPerformerComponent>(ComponentSlots.EventPerformer)?.CalcAI(part, a.Frames, a.Seconds);
    // The body goes by the actor, by the model if that has a place of its own, or by what the actor rides.
    private BodyArg Body(float seconds, float frames)
    {
        var a = new BodyArg(seconds, frames); if (HasSlot(OwnMatrixSlot)) return a with { From = Model?.GetTransform() };
        return Game(130)?.CarriedBy is { } by ? a with { From = by.Transform, Own = Transform } : a;
    }
    // things of the pouch have the time of the game, whatever the rate of the actor
    private ActorCalcArg Time(in ActorCalcArg a) { if (!Is(GameActorFlags.IsPouchActor)) return a; var t = Actors.System.Time; return a with { Seconds = t.DeltaTime, Frames = t.DeltaFrame }; }
    private const uint Simple = 3;          // pause mask: only the least

    /// <summary>frameStartCalc_ (0x71008a6dc4).</summary>
    protected override void FrameStartCalc(in ActorCalcArg a)
    {
        uint lod = Game(31)?.KeepsCalculating == true || Game(125)?.KeepsCalculating == true ? 0 : LOD?.SimplePause ?? 0;
        if (lod != 0)
        {
            bool longer = (lod & 0x100) != 0; if (!Is(GameActorFlags.LodPause) || longer != Is(GameActorFlags.LodPauseLong)) PushPauseMask(LodCalcMask, lod);
            Put(GameActorFlags.LodPause, true); Put(GameActorFlags.LodPauseLong, longer);
        }
        else if (LOD != null && Is(GameActorFlags.LodPause)) { ErasePauseMask(LodCalcMask); GameFlags &= ~(GameActorFlags.LodPause | GameActorFlags.LodPauseLong); }
        // what the player wears and carries stands still in some pauses, but not before it has calculated once
        if (IsPlayerEquipment)
        {
            if (!a.Pause.IsPaused(ExceptPlayerEquipment)) ErasePauseMask(EquipmentMask); else if ((Calculated & 1) != 0) PushPauseMask(EquipmentMask, 0x51000);
            else { ActorFlags |= ActorFlags.BodiesResume; ErasePauseMask(EquipmentMask); }
        }
        bool hidden = (PauseMask & 0x20) != 0; var w = Calls("frameStartCalc", a); base.FrameStartCalc(a); UpdateTimeRate(); w.Rest(); UpdatePause(a.Pause);
        if (LOD?.SkipsCalc != true && (PauseMask & AI) == 0 && !a.Pause.IsPaused(CalcPauseExceptFarDelete) && !a.Pause.IsPaused(CalcPause) && !IsPausedExcept(a.Pause, true)) Physics?.FrameStartCalc(BodiesCalc);
        if (LOD is not { FixesPostCalcInterval: true, RunsEveryFrame: false } l) { bool simple = lod != 0 && LOD?.KeepsPostCalc != true; SetJobInterval(1, simple ? (byte)0 : (byte)1); SimpleJob.Job.Interval = simple ? (byte)1 : (byte)0; }
        if (lod != 0 && !Is(GameActorFlags.IsSimple)) { Game(40)?.Call("frameStartCalc", "game::component::BattlePresentation::clearBattlePresentation", a); GameFlags |= GameActorFlags.IsSimple | GameActorFlags.SimpleBegins; Game(43)?.Call("frameStartCalc", "game::component::BSA::invokeModelOnlyLOD", a); }
        else if (lod == 0 && Is(GameActorFlags.IsSimple)) { ReturnBodies(); Game(40)?.Call("frameStartCalc", "FUN_71013ff9e8", a); GameFlags &= ~GameActorFlags.IsSimple; }
        if (hidden && (PauseMask & 0x20) == 0 && Game(ModelControllerSlot) is ModelController { HasLinkedActor: true } m) m.OnDrawnAgain();
    }

    /// <summary>preCalc_ (0x710062da0c).</summary>
    protected override void PreCalc(ActorCalcArg raw)
    {
        UpdatePause(raw.Pause); if (Is(GameActorFlags.Paused)) { EndEarly(); return; } var a = Time(raw);
        if ((PauseMask & Simple) != 0) { SimplePreCalc(raw); EndEarly(); return; }
        if (Is(GameActorFlags.PlaceNotChecked) && !PreActor!.Has(PreActorFlags.IsDynamic) && _place?.IsPlaceKnown(PreActor, Transform) == true) { if (_place.IsInvalid(PreActor, Transform)) RequestDelete(0); GameFlags &= ~GameActorFlags.PlaceNotChecked; }
        var w = Calls("preCalc", a); bool animates = (PauseMask & Animation) == 0, stands = (HasSlot(65) || Game(AttachmentSlot)?.PausesWithEquipment == true) && a.Pause.IsPaused(ExceptPlayerEquipment);
        if (stands) { w.Before(57, "game::component::Death::preCalc"); w.Skip(57, "game::component::Death::preCalc"); }
        // An event can animate it while it is paused, but not against the bit 18. (In ActorBase the event wins, and it brings the retargeting along.)
        bool poses = (PauseMask & 0x40000) == 0 && ((PauseMask & AI) == 0 || Get<EventMemberComponent>(ComponentSlots.EventMember)?.IsAnimatedByEvent == true);
        w.Until(8, "as::Controller::calc"); if (poses && AS is { } anim) anim.Calc(Fz.Mul(a.Frames, anim.Speed));
        if ((PauseMask & AI) == 0) { w.Before(ShootableSlot, "FUN_71006ab694"); if (RunsAI) AIController?.Calc(0, a.Frames, a.Seconds); } else w.Before(90, "FUN_7100641f14");
        if (stands) { w.Before(57, "game::component::Death::updateDeathState"); w.Skip(57, "game::component::Death::updateDeathState"); }
        Perform(0, a);
        w.Until(1, "ve8"); if (poses) Model?.ApplyAnimation();
        w.Until(8, "as::Controller::calcRetarget"); if (animates) AS?.CalcRetarget();
        w.Until(8, "FUN_7100632e48"); if (animates) AS?.AfterRetarget();
        w.Until(10, "engine::component::PhysicsComponent::calcGraphics"); bool posed = poses && Model?.HasModel == true;
        Physics?.CalcGraphics(Body(raw.Seconds, a.Frames) with { Calc = BodiesCalc, NotPosed = !posed && !HasSlot(OwnMatrixSlot), OnlyDrawing = !posed && HasSlot(OwnMatrixSlot), Commits = true });
        w.Until(19, "ve8"); Get<BeforehandLoadEventComponent>(ComponentSlots.BeforehandLoadEvent)?.Calc(a.Frames);
        w.Until(ShootableSlot, "game::actor::ActorLinkBase::getReference"); if (ModelBind is { } bound) bound.PreCalc(a.Seconds); Physics?.PreUpdateMatrix(Transform, NextRotation.At(NextPosition));
        w.Until(AttachmentSlot, "game::component::Attachment::disconnectAvoidDeleteActorLink"); UpdateKeeper(); w.Rest(); EndEarly();
    }
    // of an actor that is far away, only what others could notice
    private void SimplePreCalc(in ActorCalcArg a)
    {
        var arg = a; void Do(int slot, string function) => Game(slot)?.Call("simplePreCalc", function, arg); bool Now(uint frames) => (uint)Actors.CalcFrame % frames == (uint)Id % frames;      // each actor in another frame
        Do(112, "FUN_71006346e4"); Do(103, "game::component::MiasmConversion::updateMiasmaEffect"); Do(ModelControllerSlot, "game::component::GameModelController::update"); if (Now(60)) Do(EquipmentSlot, "vf0"); Do(93, "game::component::JumpBoard::preCalc");
        if (Game(163) is { } info && Now(info.IsUpdatedOften ? 30u : 150u)) { Do(163, "FUN_710081e350"); Do(163, "FUN_710067da78"); Do(163, "game::component::WorldInfo::calcPrecipitation"); }
        if (Now(30)) Do(98, "FUN_71013ffa64"); Do(72, "FUN_71006a25fc"); if ((PauseMask & AI) == 0) Do(144, "FUN_7100b105b0");
        if (HasSlot(31)) { Do(31, "FUN_7100634840"); Do(31, "FUN_7100634968"); Do(153, "game::component::Traveler::countWaitFrame"); }
        Do(91, "thunk_FUN_7100e5de08"); Do(90, "FUN_7100641f14"); Do(54, "FUN_71006b97f8"); Do(ShootableSlot, "FUN_71006ab694");
    }
    // the end of the frame comes along with an earlier job, if nobody waits for its own one
    private void EndEarly()
    {
        GameFlags &= ~(GameActorFlags.EndsInPostCalc | GameActorFlags.EndsInPostSensor); if (LOD is not { RunsEveryFrame: true } lod) return;
        bool stopped = (PauseMask & 0xc7) != 0, alone = !HasSlot(PlayerSlot) && !HasSlot(CombinedSlot) && !HasSlot(DynamicActorsSlot) && _place?.HasEvent != true && (Game(ModelControllerSlot) as ModelController)?.HasLinkedActor != true;
        if (!alone && !stopped) return; if (stopped) Calculated |= 4;
        bool early = stopped && !HasSlot(SensorHitSlot) && SimpleJob.Job.Interval == 0; if (alone) GameFlags |= early ? GameActorFlags.EndsInPostCalc : GameActorFlags.EndsInPostSensor;
        if (early || !alone) SetJobInterval(2, 0); if (alone) SetJobInterval(3, 0); lod.LaterJobsAreOff = true;
    }

    // What holds the actor: as long as one of these does, it is not looked at for being far or asleep, and what it is attached to does not go either.
    private void UpdateKeeper()
    {
        var p = PreActor!; Attachable? equipment = Game(EquipmentSlot) as Attachable, attachment = Game(AttachmentSlot) as Attachable, shot = Game(ShootableSlot) as Attachable;
        while (true)
        {
            if (!Is(GameActorFlags.KeepsActor))
            {
                if (!HasSlot(EquipmentSlot) && !HasSlot(AttachmentSlot) && !HasSlot(ShootableSlot)) return;
                bool e = equipment?.KeepsActor == true, t = attachment?.KeepsActor == true, s = shot?.KeepsActor == true, dynamic = p.Has(PreActorFlags.IsDynamic);
                if (!e && !t && !s) { if (dynamic) p.Flags &= ~PreActorFlags.KeepsActor; ActorFlags &= ~ActorFlags.StaysAwake; attachment?.HoldActor(false); }
                else if (dynamic) { p.Flags |= PreActorFlags.KeepsActor; ActorFlags |= ActorFlags.StaysAwake; }
                else if (e || s || _place?.RecreatesAttached != true && (PlacementFlag & 0xff) != 6) PushStateRequest((ProcessFlags)(1u << 28)); else attachment?.HoldActor(true);
                return;
            }
            if (p.Has(PreActorFlags.KeepsActor) && Game(48)?.ReleasesActor != true) return;
            if (p.Has(PreActorFlags.IsDynamic)) p.Flags &= ~PreActorFlags.KeepsActor; ActorFlags &= ~ActorFlags.StaysAwake; GameFlags &= ~GameActorFlags.KeepsActor;
        }
    }

    /// <summary>postCalc_ (0x7100819f34).</summary>
    protected override void PostCalc(ActorCalcArg raw)
    {
        if (raw.Pause.IsPaused(ReverseRecorder)) Game(144)?.Call("pauseReverseRecorder", "game::component::SpecialPowerReceiver::pauseReverseRecorder", raw); UpdatePause(raw.Pause); var a = Time(raw);
        if (Is(GameActorFlags.Paused)) { StayNear(); if (HasSlot(PlayerSlot) && raw.Pause.IsPaused(ExceptPlayerEquipment)) Game(70)?.Call("postCalc", "FUN_710082b1ac", raw); }
        else if ((PauseMask & Simple) != 0) SimplePostCalc(raw, false);
        else
        {
            var before = Transform; bool stopped = (PauseMask & AI) != 0, moves = !stopped || (PauseMask & 0x40) == 0 || (PauseMask & 0x300) == 0; var to = Transform; if (stopped) a = raw; var w = Calls("postCalc", a);
            w.Until(-1, "postCalcAI"); if (!stopped) { if (RunsAI) AIController?.Calc(1, a.Frames, a.Seconds); w.Before(27, "game::component::ActorMerge::updateTransform"); Perform(1, raw); }
            if (moves) to = UpdateMatrix(ref w, a, stopped); else w.Skip(PlayerSlot, "FUN_7100830770");
            if (!stopped) { Perform(3, raw); if (Blackboard is { NeedsPostCalc: true } b) b.PostCalc(raw.Frames, this, to); }
            bool effects = (PauseMask >> 10 & 1) == 0 && !Has(ActorFlags.SkipsEffects) && (!stopped || HasSlot(83));
            if (stopped) { w.Until(13, "engine::component::XLinkComponent::updateTransformAndScale"); if (effects) XLink?.SetTransform(Transform, Scale); }
            w.Until(16, "engine::component::ReactionComponent::postCalc"); if (!stopped) Get<ReactionComponent>(ComponentSlots.Reaction)?.PostCalc(raw.Frames);
            w.Until(13, "engine::component::XLinkComponent::postCalc"); if (effects && XLink is { } x) { if (!stopped) x.SetTransform(to, Scale); x.PostCalc(); }
            w.Until(-1, "getDeleteReason");
            if (stopped) GameFlags |= GameActorFlags.WasSimple;
            else
            {
                UpdatePhysicsPause();
                Physics?.UpdateRigidBodyMatrix(before, Transform); HomeTimer = MathF.Max(0, HomeTimer - raw.Frames); if (!CheckRequestDelete()) CheckSleepActor(); CheckWantsDelete();
            }
        }
        if (Is(GameActorFlags.EndsInPostCalc) && (PauseMask & 0x20) == 0) { FrameEndCalc(raw); Calculated |= 8; }
    }
    // nothing that is paused is found to be far
    private void StayNear() { if (PreActor!.FarGroup is { } g) { FarDelete.Update(Actors.CalcFrame, false); g.Update(Actors.CalcFrame, false); } UpdateFarDeleteGroup(); ActorFlags &= ~(ActorFlags.InConstraintGroup | ActorFlags.PairedBefore); }
    private void CheckWantsDelete() { if (Is(GameActorFlags.WantsDelete) && !Has(ProcessFlags.Delete)) RequestDelete(0); }

    /// <summary>simplePostCalc_ (0x7100831370): only the model.</summary>
    private void SimplePostCalc(in ActorCalcArg a, bool own)
    {
        bool stopped = (PauseMask & AI) != 0; var arg = a; void Do(int slot, string function) => Game(slot)?.Call("simplePostCalc", function, arg);
        if (Model is { } m)
        {
            if (!stopped && AS is { } anim)
            {
                anim.SimpleCalc(Fz.Mul(a.Frames, anim.Speed)); Do(114, "FUN_7100833008"); Do(114, "FUN_7100832e44"); Do(114, "FUN_7100833e60"); Do(156, "game::component::PersonalityParam::getRace");
                m.ApplyAnimation(); Do(114, "v100"); anim.AfterRetarget();
            }
            var scale = new Vector3(float.NaN); if ((ModelBind?.GetTransformSimple(StateBits, ref scale) ?? ((PauseMask & 1) == 0 && !own ? Physics?.GetTransform()?.To : null)) is { } to)
            {
                m.SetTransform(to); if (float.IsNaN(scale.X)) scale = Scale; else m.SetScale(scale); XLink?.SetTransform(to, scale);
            }
            ClearVelocities(); Do(162, "FUN_710085f740"); Physics?.CalcGraphics(new(a.Seconds, a.Frames) { Calc = (PauseMask & 0x100c4) == 0, OnlyDrawing = true, NotPosed = stopped || AS == null, Rough = true, Commits = !own }); Do(156, "FUN_71009b7d34"); if (!stopped) Do(144, "FUN_7100f51394"); Do(85, "game::component::GeneralCounter::updateCountersLODDisable");
            m.UpdateWorldMatrix(); Physics?.UpdateGraphicsMatrix(new(a.Seconds, a.Frames) { Calc = BodiesCalc, OnlyDrawing = true, PausesCloth = (PauseMask >> 12 & 1) != 0, Rough = own, Moved = true });
            if (!stopped) Do(165, "FUN_7101404bac"); Do(156, "FUN_7100832114"); if (HasSlot(83) && XLink is { } x) { x.PostCalc(); Do(83, "FUN_7100831f4c"); } if (!stopped) Do(108, "FUN_7101404bb0");
        }
        Do(31, "FUN_710083334c"); Do(94, "FUN_710085e4d4"); if (Is(GameActorFlags.PhysicsPaused) && (Actors.CalcFrame % 60 == (uint)Id % 60 || _fieldChanges)) UpdatePhysicsPause(); GameFlags |= GameActorFlags.WasSimple;
    }

    // +0x668 bit 22: the body waits because the field changes. +0x538: where it is, seen from what carries it
    private bool _fieldChanges; private Transform? _onCarrier;
    /// <summary>updatePhysicsPause (0x7100e49e1c): while there is no ground yet (BancLoadMgr::getActorPhysicsPauseStatus), its physics waits.</summary>
    private void UpdatePhysicsPause()
    {
        if (Is(GameActorFlags.NeverPausesPhysics) || Physics is not { } body) return; bool waits = false, main = body.BodyTransform != null;
        if (main && _place?.GetBodyPause(this) is { } answer) { waits = answer != Maps.BodyPause.None; _fieldChanges = answer == Maps.BodyPause.FieldChanges; }
        bool busy = Get<EventMemberComponent>(ComponentSlots.EventMember)?.IsInEvent == true || HasSlot(PlayerSlot) && Game(43)?.KeepsBody == true, paused = Is(GameActorFlags.PhysicsPaused);
        if (waits && !paused && !busy)
        {
            PushPauseMask(PhysicsMask, 0x200); GameFlags |= GameActorFlags.PhysicsPaused; _onCarrier = body.Carrier is { } c ? c.Inverse * Transform : null; if (!main || !body.IsMainBodyFree || Model is not { HasModel: true } m) return;
            // by the way over the ground, and no farther than 200 m
            if (_place?.PlayerPosition is { } p && Fz.Add(Fz.Mul(Fz.Add(p.X, -Transform.Position.X), Fz.Add(p.X, -Transform.Position.X)), Fz.Mul(Fz.Add(p.Z, -Transform.Position.Z), Fz.Add(p.Z, -Transform.Position.Z))) is var d && Fz.F(MathF.Sqrt(d)) > 200) return;
            m.SetBodyPaused(true);
        }
        else if (waits && !(paused && busy)) { if (!busy && _onCarrier is { } at && body.Carrier is { } c) { Transform = c * at; OnApplyModelBindRotation(false); } }
        else if (paused) { ErasePauseMask(PhysicsMask); GameFlags &= ~GameActorFlags.PhysicsPaused; if (Model is { HasModel: true } m) m.SetBodyPaused(false); }
    }

    /// <summary>updateMatrix (0x710082133c): where the actor is now, for all that hangs on it.</summary>
    /// <returns>The place that all that follows goes by. It can be another one than that of the actor.</returns>
    private Transform UpdateMatrix(ref GameActorCalls.Walk w, in ActorCalcArg a, bool stopped)
    {
        bool changed = false, placed = Is(GameActorFlags.ModelPlaced), before = Has(ActorFlags.TransformChanged), updated = Is(GameActorFlags.ModelUpdated); Physics?.UpdateMatrixSensor(Body(a.Seconds, a.Frames) with { Calc = true });
        w.Until(0, "vf8"); w.Until(-1, "fix"); var to = Transform; if (!Is(GameActorFlags.WantsDelete)) changed = UpdateTransform(a.Frames, out to);
        w.Until(OwnMatrixSlot, "sead::Matrix34CalcCommon<float>::isWithin"); if (Game(OwnMatrixSlot)?.OwnTransform is { } mine) { changed |= !mine.IsNear(to); to = mine; }
        if (Game(124)?.Sinks is { } sinks) { if (Physics?.BodyTransform != null) to = to.At(to.Position with { Y = Fz.Add(to.Position.Y, -sinks.DepthAt(Transform.Position.Y)) }); changed = true; }
        w.Until(ShootableSlot, "game::component::Shootable::postUpdateMatrix"); if (!stopped && Game(ShootableSlot)?.PostUpdateMatrix(a) == true) { to = Transform; changed = true; }
        Set(ActorFlags.TransformChanged, changed);
        if (Game(162)?.ModelMovesItself == true) to = Model?.GetTransform() ?? to; else if (changed || !placed || Game(127)?.PlacesModel == true) Model?.SetTransform(to);
        if (changed && (PreActor!.Judge & PreActorJudge.IsAway) == 0 && IsAway(HomeNow)) PreActor.Judge |= PreActorJudge.IsAway;
        bool restarts = Has(ActorFlags.BodiesRestart | ActorFlags.BodiesResume); ActorFlags &= ~(ActorFlags.BodiesRestart | ActorFlags.BodiesResume);
        w.Until(10, "engine::component::PhysicsComponent::updateCharacterController"); if (!stopped) Physics?.UpdateCharacterController(Body(a.Seconds, a.Frames) with { Calc = (PauseMask >> 16 & 1) == 0, Restarts = restarts });
        w.Until(1, "gsys::Model::updateWorldMatrix"); bool moved = Physics?.MovesOtherThanModel == true; if (Model is { } m && (!placed || m.NeedsWorldMatrix(changed))) { m.UpdateWorldMatrix(); moved = true; } if (moved) GameFlags |= GameActorFlags.ModelUpdated; else GameFlags &= ~GameActorFlags.ModelUpdated;
        if (!stopped) AIController?.Calc(3, a.Frames, a.Seconds);
        w.Before(70, "FUN_710082b1ac"); if (!moved) w.Skip(70, "FUN_710082b1ac"); w.Until(3, "shaft::baseproc::BaseProcLinkBase::getProc_"); ModelBind?.UpdateMatrix(); Physics?.UpdateGraphicsMatrix(Body(a.Seconds, a.Frames) with { Calc = BodiesCalc, PausesCloth = (PauseMask >> 12 & 1) != 0, Moved = changed || moved || !placed || before || updated, Restarts = restarts });
        w.Before(28, "FUN_7100823808"); if (!changed && !moved) w.Skip(28, "FUN_7100823808");
        GameFlags |= GameActorFlags.ModelPlaced; return to;
    }
    // more than 0.1 from there, or turned by more than 10 degrees
    private bool IsAway(in Transform home)
    {
        var at = Transform; float x = home.Position.X - at.Position.X, y = home.Position.Y - at.Position.Y, z = home.Position.Z - at.Position.Z;
        return x * x + y * y + z * z > 0.01f || Home.R00 * at.R00 + Home.R10 * at.R10 + Home.R20 * at.R20 < 0.9848078f;
    }

    /// <summary>postSensor_ (0x71009dc7a8).</summary>
    protected override void PostSensor(ActorCalcArg raw)
    {
        UpdatePause(raw.Pause); if (Is(GameActorFlags.Paused)) return; var a = Time(raw);
        if ((PauseMask & Simple) == 0) { if ((PauseMask & AI) == 0) { if (RunsAI) AIController?.Calc(2, raw.Frames, raw.Seconds); Perform(2, raw); } CallAll("postSensor", a); }
        else if (Is(GameActorFlags.SimpleBegins)) { Game(111)?.Call("postSensor", "game::component::PerceptionEmitter::clearPerceptionInfo", a); GameFlags &= ~GameActorFlags.SimpleBegins; }
        if (Is(GameActorFlags.EndsInPostSensor) && (PauseMask & 0x20) == 0) { FrameEndCalc(raw); Calculated |= 8; }
    }

    /// <summary>frameEndCalc_ (0x7100838418).</summary>
    protected override void FrameEndCalc(ActorCalcArg raw)
    {
        UpdatePause(raw.Pause); if (Is(GameActorFlags.DrawPaused)) return; var a = Time(raw);
        bool whole = !Is(GameActorFlags.Paused) && (PauseMask & Simple) == 0; var w = Calls("frameEndCalc", a);
        if (whole) { w.Until(145, "game::component::SpFigure::updateModels"); }
        else { if ((PauseMask & AI) == 0) Game(CombinedSlot)?.Call("simpleFrameEndCalc", "combine::CombinedActorIntegrator::frameEndCalc", a); Game(24)?.Call("simpleFrameEndCalc", "game::component::ActiveCameraAlpha::frameEndCalc", a); Game(ModelControllerSlot)?.Call("simpleFrameEndCalc", "game::component::GameModelController::calc", a); }
        // while it fades out, it does not calculate
        if ((StateBits & 3) == 0 && _fadeMasked) ResetFade("frameEndCalc", a);
        base.FrameEndCalc(raw);
        if ((StateBits & 3) != 0 && !_fadeMasked) { PushPauseMask(FadeMask, 2); _fadeMasked = true; }
        if (Is(GameActorFlags.WasSimple) && (whole || !Is(GameActorFlags.Paused)))
        {
            if (Is(GameActorFlags.EndsInPostCalc | GameActorFlags.EndsInPostSensor) || !HasIdleJobs) MakeupCalc(raw);
            GameFlags &= ~GameActorFlags.WasSimple;
        }
        Game(147)?.Call("frameEndCalc", "", a); Game(145)?.Call("frameEndCalc", "game::component::SpFigure::updateModels", a);
    }

    /// <summary>makeupCalc_ (0x710084167c).</summary>
    protected override void MakeupCalc(ActorCalcArg a)
    {
        HomeTimer = MathF.Max(0, HomeTimer - Actors.System.Time.Current.DeltaFrame); base.MakeupCalc(a);
        if ((PauseMask & 2) == 0) CallAll("makeupCalc", a); CheckWantsDelete();
    }

    /// <summary>sleepCalc_ (0x7100aecbf4): what wakes it up.</summary>
    protected override void SleepCalc()
    {
        var p = PreActor!; CallAll("sleepCalc"); uint asleep = (uint)Flags;
        if ((asleep >> ActorSleepReasons.Absent & 1) != 0 && (p.Judge & PreActorJudge.Deletes) == 0) { Judge(p); if (!p.Has(PreActorFlags.Absent)) RequestCancelSleep(ActorSleepReasons.Absent, new ActorStart { Position = Home.Position, Rotation = Home }); }
        if ((asleep >> ActorSleepReasons.Far & 1) != 0) { UpdatePresence(); if ((ActorFlags & PresenceBit) != 0 || Actors.HasPlacement && _place is { } at && IsHeldInPlace(at) || _place?.IsWatched(Transform.Position, 2) == true || HasKeeper) { RequestCancelSleep(ActorSleepReasons.Far, new ActorStart()); HomeTimer = 30; } }
        if (State == ProcessState.Pause)
        {
            CalcAreaCulling((asleep >> 12 & 1) != 0); if (Game(48)?.ChecksGroundInPause == true) UpdatePhysicsPause(); Physics?.PauseCalc();
        }
        if ((asleep >> ActorSleepReasons.Culled & 1) != 0) StandIn("what is culled by system (SystemCullingMgr)");
        UpdateKeeper();
        // what a Shooter has ready sleeps until it is shot
        if ((asleep >> 12 & 1) != 0 || Maker != ActorMaker.Shooter) return;
        if (!Is(GameActorFlags.IsLooseAmmo | GameActorFlags.IsHeldAmmo))
        {
            if (LinkedActor is not { } linked) GameFlags |= GameActorFlags.IsLooseAmmo;
            else if (linked is not ActorBase by) return;
            else GameFlags |= by.GetComponent(EquipmentSlot) != null || by.GetComponent(AttachmentSlot) != null || by.GetComponent(ShootableSlot) != null ? GameActorFlags.IsHeldAmmo : GameActorFlags.IsLooseAmmo;
        }
        if (Is(GameActorFlags.IsLooseAmmo) && SleepJob is { } job) job.Job.Interval = 0;
    }
    /// <summary>calcAreaCulling (0x7100aed5f0), for an actor that is paused: whether the area that it is in is still hidden (AreaCullingMgr).</summary>
    /// <param name="alone">It is paused for no other reason than that.</param>
    protected virtual void CalcAreaCulling(bool alone)
    {
        StandIn("what is culled by area (AreaCullingMgr)");
    }

    // ---- whether it is there ----
    /// <summary>getDeleteReason (0x7100755dd4).</summary>
    protected override int? GetDeleteReason()
    {
        if (base.GetDeleteReason() is { } reason) return reason; var p = PreActor!; if ((p.Judge & PreActorJudge.Deletes) == 0) return null;
        Judge(p); return p.Has(PreActorFlags.Absent) ? GameDeleteReasons.Absent : null;
    }
    /// <summary>wantsSleep (0x71007ece00).</summary>
    protected override bool WantsSleep(out int reason)
    {
        var p = PreActor!; reason = 0; if ((p.Judge & PreActorJudge.Deletes) == 0) { Judge(p); if (p.Has(PreActorFlags.Absent)) { reason = ActorSleepReasons.Absent; return true; } }
        if (!Is(GameActorFlags.SleepsWhenFar) || HomeTimer > 0 || !Actors.HasPlacement || _place is not { } at || IsAway(HomeNow)) return false;
        if (Game(95)?.IsHurt == true || LOD is { } l && (l.IsKeptAwake || l.KeepsNear)) return false;
        if (StaysForView(at) || !at.HasStandInModel(p)) return false;
        ActorFlags |= ActorFlags.LeavesToModel; reason = ActorSleepReasons.Far; RequestSleep(reason); return true;
    }
    // somebody could see it go or come
    private bool StaysForView(IGameActorPlacement at) => IsHeldInPlace(at) || at.IsInView(this, 10) || at.IsWatched(Transform.Position, 2) || HasKeeper;
    private bool IsHeldInPlace(IGameActorPlacement at) => at.StayTime > 0 || at.StayPlace is { } s && (s - Transform.Position) is var d && !float.IsNaN(s.X) && Fz.Add(Fz.Add(Fz.Mul(d.X, d.X), Fz.Mul(d.Y, d.Y)), Fz.Mul(d.Z, d.Z)) < 16;
    /// <summary>+0x628 (up to 8, with the bits at +0x668): the first ones that it is linked to with "StackInfo" (it stands on them) or "WaitCalc" (it waits for them). While one of them is off, it stays awake.</summary>
    public PreActor?[] Keepers { get; } = new PreActor?[8];
    // 0x7100e48f98
    /// <summary>+0x668, bits 0 and 8 for the first and so on: it stands on this one, and this one is ground. Such a one does not have to calculate.</summary>
    public uint KeepersLeftOut { get; set; }
    /// <summary>In isCalc of the ActorPresenceJudge: an actor waits until all calculate that it depends on.</summary>
    internal bool KeepersCalculate()
    {
        for (int i = 0; i < Keepers.Length && Keepers[i] is { } k; i++)
        {
            if (((uint)k.Flags & 0xa00783) != 0 || (KeepersLeftOut >> i & 0x101) == 0x101) continue;
            if ((k.ActorMark & 1) != 0 || k.Actor is not { State: >= ProcessState.Initialized and < ProcessState.Delete } a || !(a.IsPresenceKnown && a.IsPresentBefore) && a.State != ProcessState.Calc) return false;
        }
        return true;
    }
    /// <summary>In isDelete of the ActorPresenceJudge: the tag NoDeleteIfCulledByBoundingBox, and whether it stays as long as its place is near.</summary>
    internal bool StaysWhenCulled => Is(GameActorFlags.NoDeleteIfCulled); internal bool ReturnsHome => HasSlot(31) && PreActor?.ExtraRadius > 0 || Game(89)?.StaysEnabledWhenFar == true || HasSlot(43) && Game(30)?.StaysEnabledWhenFar == true || HasSlot(93);
    private bool HasKeeper { get { if (PreActor!.Has(PreActorFlags.IsDynamic)) return false; foreach (var k in Keepers) { if (k == null) return false; if (((uint)k.Flags & 0xa00783) != 0 || ((uint)k.Judge >> 9 & 1) != 0) return true; } return false; } }
    /// <summary>isValidPresence (0x7101408144).</summary>
    protected override bool IsValidPresence()
    {
        var p = PreActor!; if (_place?.IsInvalid(p, Transform) != true) return true;
        p.Flags &= ~PreActorFlags.ShowsModel; if (p.Has(PreActorFlags.HasRenderer)) Actors.UpdateVisibility(p); return false;
    }
    /// <summary>isDisable (0x710126fbcc). One that went for being far comes back, unless it is one of a kind.</summary>
    protected override bool IsDisable(int reason) => reason switch { GameDeleteReasons.Absent => false, ActorDeleteReasons.Far => !(ReturnsHome || HasTag("NoSetDisableUntilUntraverseOnFarDelete")), _ => true };
    /// <summary>isFarDelete (0x7101408c8c).</summary>
    protected override bool IsFarDelete()
    {
        uint f = (uint)ActorFlags; if ((f >> 29 & 1) != 0 && (f >> 26 & 1) == 0 && !Is(GameActorFlags.PhysicsPaused)) return false;
        if ((StateBits & 0x3c0) == 0 && (f >> 26 & 1) != 0) return true; var p = PreActor!;
        if (_place != null && Actors.HasPlacement && !_place.KeepsActors && (p.Simultaneous is not { } all || Is(GameActorFlags.SleepsWhenFar) && !all.Stays) && IsReplaced(p) && !IsAway(HomeNow) && LOD?.KeepsNear != true && !_place.IsWithinCalcRange(p)) return true;
        return base.IsFarDelete();
    }
    /// <summary>updateFarDeleteGroup (0x7100ae2560).</summary>
    protected override void UpdateFarDeleteGroup()
    {
        base.UpdateFarDeleteGroup(); foreach (int slot in (ReadOnlySpan<int>)[96, 25, 130]) if (Game(slot) is { } c) foreach (var other in c.FarDeletePartners) Actors.MakePair(this, other);
    }
}

/// <summary>Reasons for which GameActor sleeps.</summary>
public static class ActorSleepReasons { public const int Absent = 7, Far = 9, Culled = 10; }
public static class GameDeleteReasons { public const int Absent = 10; }
