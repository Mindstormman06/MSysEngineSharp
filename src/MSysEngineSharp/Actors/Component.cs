using System.Numerics;
using MSysROMSharp.Actor;

namespace MSysEngineSharp.Actors;

/// <summary>The places of the components that the engine itself works with. Those from 23 on belong to the game.</summary>
public static class ComponentSlots
{
    public const int Blackboard = 0, Model = 1, ModelInfo = 2, ModelBind = 3, ASInfo = 4, AS = 8, AI = 9, Physics = 10, ELink = 11, SLink = 12, XLink = 13, XLinkSub = 14, Reaction = 16, EventMember = 17,
        EventPerformer = 18, BeforehandLoadEvent = 19, Camera = 20, GameParameterTable = 21, LOD = 22, FirstOfGame = 23;
}

/// <summary>A part of an actor (engine::component::IComponent). The methods are those of the exe's method table, and do nothing by themselves.</summary>
public abstract class Component(ActorBase actor, ActorComponent? data)
{
    public ActorBase Actor { get; } = actor;
    /// <summary>What the actor's files say about it.</summary>
    public ActorComponent? Data { get; } = data;
    public virtual string Type => Data?.Name ?? GetType().Name;
    /// <summary>The components of the actor's files are made ready in steps (0x48), in between those of others. Null: the last one (0x50). False: there will be no actor.</summary>
    protected internal virtual bool Initialize(int? step) => true;
    /// <summary>0x60: once all are ready.</summary>
    protected internal virtual void PostInitialize() { }
    /// <summary>0xb8: takes over from another actor.</summary>
    protected internal virtual void ApplyCopyConfig(object config) { }
    /// <summary>0x68: the actor begins to calculate.</summary>
    protected internal virtual void Reset() { }
    /// <summary>0x70.</summary>
    protected internal virtual void OnScale(Vector3 from, Vector3 to) { }
    protected internal virtual void OnSleep() { }
    protected internal virtual void OnPause() { }
    protected internal virtual void OnCancelPause() { }
    /// <summary>0xe0: whether it can be taken down. Asked in each frame until it can.</summary>
    protected internal virtual bool PreFinalize() => true;
    /// <summary>0x58.</summary>
    protected internal virtual void Finalize_() { }
    /// <summary>The destructor.</summary>
    protected internal virtual void Dispose() { }
}

/// <summary>Holds the place of a component that is not built.</summary>
public sealed class StandInComponent(ActorBase actor, ActorComponent data) : Component(actor, data);

// The ones that ActorBase calls by themselves. Their methods are called at the same points as in the exe; what they do is left out, unless something derives from them.

public class BlackboardComponent(ActorBase actor, ActorComponent? data) : Component(actor, data)
{
    /// <summary>0xe8.</summary>
    protected internal virtual void Calc(float frames) { }
    /// <summary>+0x40, bit 1. GameActor calls <see cref="PostCalc"/> only with it.</summary>
    protected internal virtual bool NeedsPostCalc => false;
    /// <summary>0xf8: a place for the actor that comes from the blackboard. Teleports (0x100): it did not move there.</summary>
    protected internal virtual bool TryGetTransform(ref Transform to, out bool teleports) { teleports = false; return false; }
    /// <summary>0xf0.</summary>
    protected internal virtual void PostCalc(float frames, ActorBase actor, in Transform transform) { }
    /// <summary>0x7100d64db8: a value that is true or false. False if it has none of this name.</summary>
    protected internal virtual bool GetBool(string name) => false;
    /// <summary>bb::Blackboard::resetDefaults, and the values that the actor wakes up with.</summary>
    protected internal virtual void ResetValues(bool defaults, object? values) { }
}

public class ModelComponent(ActorBase actor, ActorComponent? data) : Component(actor, data)
{
    /// <summary>0xe8 gives a model.</summary>
    protected internal virtual bool HasModel => false;
    /// <summary>0x7100a06a84: how far the model itself goes.</summary>
    protected internal virtual (global::System.Numerics.Vector3 Min, global::System.Numerics.Vector3 Max) GetBox() => default;
    /// <summary>0x710085c520, option 14 of all its materials: the body of the actor waits for the ground.</summary>
    protected internal virtual void SetBodyPaused(bool on) { }
    /// <summary>gsys::Model::applyAnimation_.</summary>
    protected internal virtual void ApplyAnimation() { }
    /// <summary>The model gets its place, without calculating it.</summary>
    protected internal virtual void SetTransform(in Transform transform) { }
    /// <summary>+0x1f8: where the model is. It can have been moved by something else than the actor.</summary>
    protected internal virtual Transform? GetTransform() => null;
    /// <summary>+0x228.</summary>
    protected internal virtual void SetScale(Vector3 scale) { }
    /// <summary>Whether a part of the model has to follow (bit 4 at +0x1e of its units). Moved: the model got a new place. GameActor leaves the next one out without it.</summary>
    protected internal virtual bool NeedsWorldMatrix(bool moved) => true;
    /// <summary>gsys::Model::updateWorldMatrix.</summary>
    protected internal virtual void UpdateWorldMatrix() { }
    /// <summary>Both for the beginning (onReset).</summary>
    protected internal virtual void ResetTransform(in Transform transform) { }
    protected internal virtual void ResetMaterials() { }
}

public class ModelInfoComponent(ActorBase actor, ActorComponent? data) : Component(actor, data)
{
    /// <summary>+0xb8. Bit 2: the actor fades out before it goes. Bit 3: it does so. Bits 4 and 5: it is through.</summary>
    [Flags] public enum FadeFlags : byte { CanFade = 4, FadesOut = 8, Aborted = 0x10, Done = 0x20 }
    public FadeFlags Fade { get; set; }
}

public class ModelBindComponent(ActorBase actor, ActorComponent? data) : Component(actor, data)
{
    /// <summary>0x7102454a8c, in preCalc.</summary>
    protected internal virtual void PreCalc(float seconds) { }
    /// <summary>The place of what the actor is bound to, or null. Scale: NaN, it stays.</summary>
    protected internal virtual Transform? GetTransform(ref Vector3 scale, out bool teleports) { teleports = false; return null; }
    /// <summary>The same for an actor that is far away (0xe8). State: +0x444 of the actor.</summary>
    protected internal virtual Transform? GetTransformSimple(uint state, ref Vector3 scale) => GetTransform(ref scale, out _);
    /// <summary>updateMatrix.</summary>
    protected internal virtual void UpdateMatrix() { }
    /// <summary>+0x1a4, bit 3: it goes only together with the actor that it is bound to.</summary>
    protected internal virtual ActorBase? FarDeletePartner => null;
}

public class ASComponent(ActorBase actor, ActorComponent? data) : Component(actor, data)
{
    /// <summary>+0x98.</summary>
    public virtual float Speed { get; set; } = 1;
    protected internal virtual void Calc(float frames) { }
    /// <summary>as::Controller::simpleUpdate: for actors that are far away.</summary>
    protected internal virtual void SimpleCalc(float frames) => Calc(frames);
    protected internal virtual void CalcRetarget() { }
    /// <summary>0x71024553e8 and 0x7100632e48. Again: the pause mask has bit 17.</summary>
    protected internal virtual void PostCalc(bool again) { }
    /// <summary>0x7100632e48 by itself: GameActor has it in preCalc.</summary>
    protected internal virtual void AfterRetarget() { }
}

/// <summary>What the physics engine has tied together (a list in phive's constraint group). It is up to the physics library to fill it.</summary>
public sealed class ConstraintGroup { public List<ActorBase> Actors { get; } = []; }

/// <summary>What the actor tells its physics in each of the four steps where bodies and what is drawn come together (phive's update info, 0x90 bytes).</summary>
public readonly record struct BodyArg(float Seconds, float Frames)
{
    /// <summary>+0x79: the bodies calculate. Not with bit 16 of the pause mask, nor while the actor is paused, if a bit of 0x300 is set.</summary>
    public bool Calc { get; init; }
    /// <summary>+0x7a: only what is drawn follows, the bodies do not.</summary>
    public bool OnlyDrawing { get; init; }
    /// <summary>+0x7b: bit 12 of the pause mask.</summary>
    public bool PausesCloth { get; init; }
    /// <summary>+0x7c: the model has not been posed in this frame.</summary>
    public bool NotPosed { get; init; }
    /// <summary>+0x7d: an actor that is far away. Rag dolls and the like are left out.</summary>
    public bool Rough { get; init; }
    /// <summary>Only calcGraphics: what was put off until now is done first.</summary>
    public bool Commits { get; init; }
    /// <summary>In updateCharacterController and updateGraphicsMatrix: <see cref="ActorFlags.BodiesRestart"/> or <see cref="ActorFlags.BodiesResume"/>. Rag dolls have their full weight again (+0x290), and cloth begins anew where it is now.</summary>
    public bool Restarts { get; init; }
    /// <summary>+0xc: where it is, if that is not the place of the actor.</summary>
    public Transform? From { get; init; }
    /// <summary>+0x3c: the place of the actor itself, on something that moves.</summary>
    public Transform? Own { get; init; }
    /// <summary>Only updateGraphicsMatrix: the actor or its model has moved, or has to be done anyway. If not, it is up to the bodies whether there is something to do (0x71008236d0).</summary>
    public bool Moved { get; init; }
}

public class PhysicsComponent(ActorBase actor, ActorComponent? data) : Component(actor, data)
{
    /// <summary>Where its main body is going (if that was asked for in this step) or is. Null: it has none.</summary>
    protected internal virtual Transform? BodyTransform => null;
    /// <summary>Neither bit 6 nor bit 7 at +0x68 of the main body: it can move by itself.</summary>
    protected internal virtual bool IsMainBodyFree => false;
    /// <summary>+0x140 of the controllers, by its number at +0xc: something that moves and carries the actor along. Null: there is none.</summary>
    protected internal virtual Transform? Carrier => null;
    /// <summary>In sleepCalc of a paused actor (setStaticCompoundBodyByHandle): a body that is in the collision of the map gets its place there again.</summary>
    protected internal virtual void PauseCalc() { }
    /// <summary>RigidBodyEntity::getConstraintGroup (0x7100756374) of its main body.</summary>
    protected internal virtual ConstraintGroup? ConstraintGroup => null;
    protected internal virtual void Pause(bool on) { }
    /// <summary>In frameStartCalc (phive::Placement::updateTransform): what the bodies did in the last step is taken over. Calculates: also what waits in the controllers for the actor (0x7100aa3a00).</summary>
    protected internal virtual void FrameStartCalc(bool calculates) { }
    /// <summary>In onPause: those of the first 32 bodies that are in the world leave it. Gives which ones, as bits.</summary>
    protected internal virtual uint LeaveWorld() => 0;
    /// <summary>These come back.</summary>
    protected internal virtual void ReturnToWorld(uint bodies) { }
    /// <summary>releaseStaticCompoundHandle ("SleepToPreActor"): the actor has no part in the collision of the map any more.</summary>
    protected internal virtual void LeaveStaticCompound() { }
    protected internal virtual void CommitPlacement(bool stopped) { }
    protected internal virtual void CalcGraphics(in BodyArg a) { }
    protected internal virtual void PreUpdateMatrix(in Transform now, in Transform next) { }
    protected internal virtual void UpdateMatrixSensor(in BodyArg a) { }
    /// <summary>phive::ControllerSet::getMtxAndVelocity: physics moves the actor. Null if there is nothing in physics that could.</summary>
    protected internal virtual (Transform To, Vector3 Velocity, Vector3 AngularVelocity, bool Teleports)? GetTransform() => null;
    /// <summary>forceSetMatrix (0x71008ae878): true if physics takes care of it.</summary>
    protected internal virtual bool ForceSetTransform(in Transform to, bool teleports) => false;
    /// <summary>In setTransform (0x71014d5880), of a body that walks by itself: it looks this way, and stands still.</summary>
    protected internal virtual void StopCharacter(Vector3 forward) { }
    /// <summary>forceSetPosition and its likes: true if physics takes care of it.</summary>
    protected internal virtual bool TrySetPosition(Vector3 to, bool teleports) => false;
    protected internal virtual bool TrySetRotation(in Transform to, bool teleports) => false;
    protected internal virtual void UpdateCharacterController(in BodyArg a) { }
    protected internal virtual void UpdateGraphicsMatrix(in BodyArg a) { }
    /// <summary>+0x188, bit 6: something of the actor moves with physics that its model does not have.</summary>
    protected internal virtual bool MovesOtherThanModel => false;
    protected internal virtual void UpdateRigidBodyMatrix(in Transform from, in Transform to) { }
    protected internal virtual void PostSensor(float seconds, float frames) { }
    /// <summary>The bodies go back to where the actor begins. First: it did not calculate before.</summary>
    protected internal virtual void ResetControllers(in Transform to, bool first, ActorFlags home) { }
    protected internal virtual void SetHome(in Transform home) { }
    /// <summary>resetToHome: the actor has a new PreActor.</summary>
    protected internal virtual void ResetToHome() { }
    protected internal virtual void RemoveFromWorld() { }
    protected internal virtual void OnActorHidden() { }
    /// <summary>+0x140 of the controllers: they have a home of their own.</summary>
    protected internal virtual Transform? Home => null;
}

public class XLinkComponent(ActorBase actor, ActorComponent? data) : Component(actor, data)
{
    /// <summary>searchAndEmit: the effect or sound of that name.</summary>
    protected internal virtual void Emit(string name) { }
    protected internal virtual void StopEmit() { }
    /// <summary>+0x88. Bit 2: it follows the actor. Bit 3: the actor is asked to go. Bit 7: it ends with the actor.</summary>
    [Flags] public enum XLinkFlags : uint { Follows = 4, ActorGoes = 8, EndsWithActor = 0x80 }
    public XLinkFlags Flags { get; set; } = XLinkFlags.Follows;
    protected internal virtual void SetTransform(in Transform transform, Vector3 scale) { }
    protected internal virtual void PostCalc() { }
    protected internal virtual void RequestCalc() { }
    /// <summary>0x7100861408 and its likes, by the pause mask.</summary>
    protected internal virtual void Pause(bool on) { }
    protected internal virtual void PauseSounds(bool on) { }
}

public class XLinkSubComponent(ActorBase actor, ActorComponent? data) : Component(actor, data)
{
    /// <summary>0x140: its effects and sounds run, or stop.</summary>
    protected internal virtual void SetActive(bool on) { }
    /// <summary>0x180 and 0x188.</summary>
    protected internal virtual void Pause(bool on) { }
    /// <summary>0xe8.</summary>
    protected internal virtual void PostCalc() { }
}

public class ReactionComponent(ActorBase actor, ActorComponent? data) : Component(actor, data)
{
    protected internal virtual void Pause(bool on) { }
    protected internal virtual void PostCalc(float frames) { }
}

public class EventMemberComponent(ActorBase actor, ActorComponent? data) : Component(actor, data)
{
    /// <summary>One of the four links at +0x18 is there: it is in an event.</summary>
    public virtual bool IsInEvent => false;
    /// <summary>+0x20, bit 4: an event moves the actor, even while it is paused.</summary>
    public bool IsAnimatedByEvent { get; set; }
}

public class EventPerformerComponent(ActorBase actor, ActorComponent? data) : Component(actor, data)
{
    /// <summary>calcAI, in all four parts of the frame: 0 pre, 1 post, 2 after the sensors, 3 after the matrix.</summary>
    protected internal virtual void CalcAI(int part, float frames, float seconds) { }
}

/// <summary>engine::component::AIComponent, which runs the .ainb files of an actor.</summary>
public class AIComponent(ActorBase actor, ActorComponent? data) : Component(actor, data)
{
    /// <summary>In all four parts of the frame: 0 pre, 1 post, 2 after the sensors, 3 after the matrix.</summary>
    protected internal virtual void Calc(int part, float frames, float seconds) { }
    /// <summary>The actor falls asleep or goes.</summary>
    protected internal virtual void Leave() { }
}

public class BeforehandLoadEventComponent(ActorBase actor, ActorComponent? data) : Component(actor, data) { protected internal virtual void Calc(float frames) { } }

public class LODComponent(ActorBase actor, ActorComponent? data) : Component(actor, data)
{
    /// <summary>LODParam AlwaysForbidCalcOnSleepJob.</summary>
    public virtual bool ForbidsSleepJob => false;
    /// <summary>+0xb6, bit 5: the actor does not calculate.</summary>
    protected internal virtual bool SkipsCalc => false;
    /// <summary>+0xae is 1 and +0x83 is 0: its jobs run in every frame, and none of them has an interval of its own. Then GameActor may end its frame early, see <see cref="LaterJobsAreOff"/>.</summary>
    protected internal virtual bool RunsEveryFrame => false;
    /// <summary>+0x5c, bit 3: postCalc runs also while the actor calculates only the least.</summary>
    protected internal virtual bool KeepsPostCalc => false;
    /// <summary>LODParam IsFixPostCalcJobInterval: the actor leaves the interval of that job alone.</summary>
    protected internal virtual bool FixesPostCalcInterval => false;
    /// <summary>+0xb6, bit 4: the actor took the later jobs out of this frame. Who sets the intervals puts them back.</summary>
    public bool LaterJobsAreOff { get; set; }
    /// <summary>+0xb8: what the actor's pause was last set to. It is remembered even if there was no room for it.</summary>
    internal uint PushedPause;
    /// <summary>What the actor should leave out for being far away. 0: nothing.</summary>
    protected internal virtual uint GetPauseMask() => 0;
    /// <summary>+0xbc, bit 10.</summary>
    protected internal virtual bool SkipsEffects => false;
    /// <summary>+0xbc, bit 11: not to be drawn.</summary>
    protected internal virtual bool SkipsDraw => false;
    /// <summary>+0xb7, bit 4: the actor knows about that.</summary>
    internal bool DrawSkipRequested;
    /// <summary>+0xbc, bits 1 and 2: the actor calculates only the least. 1 or 0x101, and 0 if not.</summary>
    protected internal virtual uint SimplePause => 0;
    /// <summary>+0xb4, bit 7: the actor does not sleep for being far.</summary>
    protected internal virtual bool IsKeptAwake => false;
    /// <summary>+0x5e, bit 1.</summary>
    protected internal virtual bool KeepsNear => false;
    /// <summary>The end of onReset.</summary>
    protected internal virtual void ResetFlags() { }
    protected internal virtual void RemoveFromList() { }
}
