using System.Numerics;
using MSysEngineSharp.Frame;
using MSysEngineSharp.Jobs;
using MSysEngineSharp.Processes;

namespace MSysEngineSharp.Actors;

/// <summary>The time that a part of the frame counts for an actor.</summary>
public readonly record struct ActorCalcArg(float Seconds, float Frames, PauseInfo Pause);

public partial class ActorBase
{
    protected const uint AI = 0xc4, Animation = 0x400c4;          // pause mask: what stops the AI, and what the animation
    private const uint DrawPause = 0xfd709f05, LodMask = 0x69eb5887;        // "Custom_ActorDraw"; the second has no name in the exe

    // the argument that the jobs of all processes get in this frame
    private ActorCalcArg Arg { get { var t = Actors.System.Time; return new(t.DeltaTime, t.DeltaFrame, Actors.System.Pause); } }

    /// <summary>getSpStepRateIndex (0x1b8): which time rate counts for it.</summary>
    protected virtual int TimeRateIndex => 0;

    private void WithRate(int core, in ActorCalcArg a, Action<ActorCalcArg> calc)
    {
        var time = Actors.System.Time; int i = TimeRateIndex; TimeRate = i != 0 ? time.PushRate(core, i) : 1f;
        calc(a with { Seconds = Fz.Mul(TimeRate, a.Seconds), Frames = Fz.Mul(TimeRate, a.Frames) }); if (i != 0) time.PopRate(core);
    }

    // it should not be there: falls asleep, fading out if it can
    private void CheckSleep()
    {
        if (!IsUnwanted(out int reason)) return;
        if (reason == 3) Presence |= 1;
        if (!Has(ProcessFlags.Sleep) && IsDrawable && State == ProcessState.Calc && (PauseMask & 0x20) == 0) RequestFadeOutSleep(reason); else RequestSleep(reason);
    }
    /// <summary>0x120 (0x7102ad7c38).</summary>
    protected virtual bool IsUnwanted(out int reason) { reason = 0; if (Has(ActorFlags.StaysAwake) || PreActor!.Presence?.WantsSleep != true) return false; reason = 3; return true; }
    /// <summary>0x128: what the class above has against it.</summary>
    protected virtual bool WantsSleep(out int reason) { reason = 0; return false; }
    /// <summary>processRequestFadeSleep (0x7102452f58).</summary>
    protected bool CheckSleepActor() => WantsSleep(out int reason) && (Has(ProcessFlags.Sleep) ? RequestSleep(reason) : RequestFadeOutSleep(reason));

    // PreCalcJob::invoke (0x71007dd208)
    private void PreCalcJob(JobRun run)
    {
        var a = Arg; FrameStartCalc(a); if (LOD?.SkipsCalc == true) return;
        CheckSleep(); if ((PauseMask & 4) != 0 || a.Pause.IsPaused(CalcPauseExceptFarDelete) || a.Pause.IsPaused(CalcPause)) return;
        WithRate(run.Core, a, PreCalc); Calculated |= 1;
    }
    // PostCalcJob::invoke (0x7100f463a8)
    private void PostCalcJob(JobRun run)
    {
        var a = Arg;
        if ((PauseMask & 8) != 0) { if (PreActor!.FarGroup is { } g) { FarDelete.Update(Actors.CalcFrame, false); g.Update(Actors.CalcFrame, false); } UpdateFarDeleteGroup(); ActorFlags &= ~(ActorFlags.InConstraintGroup | ActorFlags.PairedBefore); return; }
        if (a.Pause.IsPaused(CalcPauseExceptFarDelete)) { UpdateFarDelete(); CheckRequestDelete(); return; }
        if (a.Pause.IsPaused(CalcPause)) return;
        WithRate(run.Core, a, PostCalc); Calculated |= 2;
    }
    // PostSensorCalcJob::invoke (0x7102456c44)
    private void PostSensorCalcJob(JobRun run)
    {
        var a = Arg; if ((PauseMask & 0x10) != 0 || a.Pause.IsPaused(CalcPauseExceptFarDelete) || a.Pause.IsPaused(CalcPause)) return;
        WithRate(run.Core, a, PostSensor); Calculated |= 4;
    }
    // FrameEndCalcJob::invoke (0x7102ad878c)
    private void FrameEndCalcJob(JobRun run)
    {
        var a = Arg; bool Left() => HasIdleJobs && !a.Pause.IsPaused(CalcPause);
        if ((PauseMask & 0x20) != 0) { if (Left()) MakeupCalc(a); return; }
        WithRate(run.Core, a, x => { FrameEndCalc(x); if (Left()) MakeupCalc(a); }); Calculated |= 8;
    }
    // SleepCalcJob::invoke (0x7100ccc134)
    private void SleepCalcJob(JobRun run)
    {
        var a = Arg; if (a.Pause.IsPaused(CalcPauseExceptFarDelete)) { UpdateFarDelete(); CheckRequestDelete(); return; }
        if (a.Pause.IsPaused(CalcPause)) return;
        SleepCalc(); if (((uint)Flags >> 3 & 1) != 0 && PreActor!.Presence?.IsPresent == true && IsValidPresence()) RequestCancelSleep(3, new ActorStart { FromHomePosition = true, FromHomeRotation = true });
        if (!CheckRequestDelete() && State is not (ProcessState.Ready or ProcessState.Sleep)) { CheckSleep(); CheckSleepActor(); }
        if (PreActor!.Presence != null || PreActor.Simultaneous != null) UpdatePresence();
    }

    /// <summary>One of its four jobs does not run in this frame (0x7101406308, which has the name hasAllCalcJobs in the exe).</summary>
    protected bool HasIdleJobs => Array.Exists(_jobs, l => l?.Job is { Id: DependencyJobGraph.NoJob, IsShared: false });

    /// <summary>sleepCalc_ (0x1a8).</summary>
    protected virtual void SleepCalc() { }

    /// <summary>makeupCalc_ (0x71008426f4): in frames in which not all of its jobs run.</summary>
    protected virtual void MakeupCalc(ActorCalcArg arg) { if (!CheckRequestDelete()) { CheckSleep(); CheckSleepActor(); } if (Has(ActorFlags.EffectsNeedCalc)) XLink?.RequestCalc(); }

    /// <summary>frameStartCalc_ (0x71008a9378): the pause masks.</summary>
    protected virtual void FrameStartCalc(in ActorCalcArg arg)
    {
        if (LOD is { } lod) { uint m = lod.GetPauseMask(); if (m != lod.PushedPause) { if (m == 0) ErasePauseMask(LodMask); else PushPauseMask(LodMask, m); lod.PushedPause = m; } Set(ActorFlags.SkipsEffects, lod.SkipsEffects); }
        bool waited = Has(ActorFlags.PauseMaskWaits); ActorFlags &= ~ActorFlags.PauseMaskWaits;
        if (waited || Has(ActorFlags.PauseMaskChanged))
        {
            uint mask = 0; foreach (uint m in _pauseMasks.Values) mask |= m;
            bool done = (Calculated & 7) != 0 || (~mask & 0x3c) == 0; PauseMask = done ? mask : mask & 0xfffffa23;       // an actor that did not calculate yet does so at least once
            Physics?.Pause((PauseMask & 0x300) != 0);
            if (XLink is { } x)
            {
                if ((PauseMask & 0x20) != 0 && (Presence & 4) != 0) { XLinkSub?.SetActive(false); Presence &= 0xfb; }
                XLinkSub?.Pause((PauseMask & 0x400) != 0); x.PauseSounds((PauseMask & 0x400) != 0); x.Pause((PauseMask & 0x80) != 0);
            }
            Get<ReactionComponent>(ComponentSlots.Reaction)?.Pause((PauseMask & 0x300) != 0); if (done) ActorFlags &= ~ActorFlags.PauseMaskChanged;
        }
        if (LOD != null) FrameStartLOD(arg);
    }
    /// <summary>frameStartLOD_ (0x1c0).</summary>
    protected virtual void FrameStartLOD(in ActorCalcArg arg) { }

    private bool Animates => (PauseMask & Animation) == 0 || Get<EventMemberComponent>(ComponentSlots.EventMember)?.IsAnimatedByEvent == true;

    protected bool BodiesCalc => (PauseMask >> 16 & 1) == 0 && ((PauseMask & AI) == 0 || (PauseMask & 0x300) == 0);
    /// <summary>preCalc_ (0x7102454750): up to physics.</summary>
    protected virtual void PreCalc(ActorCalcArg a)
    {
        var (s, f, _) = a; Physics?.CommitPlacement((PauseMask & AI) != 0); Blackboard?.Calc(f); if (AS is { } anim && Animates) anim.Calc(Fz.Mul(f, anim.Speed));
        if ((PauseMask & AI) == 0) PreCalcAI(f, s);
        Get<EventPerformerComponent>(ComponentSlots.EventPerformer)?.CalcAI(0, f, s); Get<BeforehandLoadEventComponent>(ComponentSlots.BeforehandLoadEvent)?.Calc(f);
        if (Animates) { Model?.ApplyAnimation(); AS?.CalcRetarget(); }
        PreCalcAfterAnimation(f); Physics?.CalcGraphics(new(s, f) { Calc = true, Commits = true }); ModelBind?.PreCalc(s); Physics?.PreUpdateMatrix(Transform, NextRotation.At(NextPosition));
    }

    /// <summary>postCalc_ (0x710245500c): after physics.</summary>
    protected virtual void PostCalc(ActorCalcArg a)
    {
        var (s, f, _) = a; var before = Transform; var events = Get<EventPerformerComponent>(ComponentSlots.EventPerformer);
        if ((PauseMask & AI) == 0) PostCalcAI(f, s);
        events?.CalcAI(1, f, s); Physics?.UpdateMatrixSensor(new(s, f) { Calc = true }); bool changed = UpdateTransform(f, out var to); Set(ActorFlags.TransformChanged, changed); Model?.SetTransform(to);
        Physics?.UpdateCharacterController(new(s, f) { Calc = true }); if ((PauseMask & Animation) == 0) AS?.PostCalc((PauseMask >> 17 & 1) != 0);
        Model?.UpdateWorldMatrix(); ModelBind?.UpdateMatrix(); Physics?.UpdateGraphicsMatrix(new(s, f) { Calc = BodiesCalc, PausesCloth = (PauseMask >> 12 & 1) != 0, Moved = true });
        if ((PauseMask & AI) == 0) PostMatrixCalcAI(f, s);
        events?.CalcAI(3, f, s); Get<ReactionComponent>(ComponentSlots.Reaction)?.PostCalc(f); bool effects = (PauseMask >> 10 & 1) == 0 && !Has(ActorFlags.SkipsEffects);
        if (effects) XLinkSub?.PostCalc(); if (effects && XLink is { } x) { if (x.Flags.HasFlag(XLinkComponent.XLinkFlags.Follows)) x.SetTransform(to, Scale); x.PostCalc(); }
        Blackboard?.PostCalc(f, this, to); if (!CheckRequestDelete()) CheckSleepActor(); Physics?.UpdateRigidBodyMatrix(before, Transform);
    }

    /// <summary>postSensor_ (0x7102455b28).</summary>
    protected virtual void PostSensor(ActorCalcArg a)
    {
        Physics?.PostSensor(a.Seconds, a.Frames); if ((PauseMask & AI) == 0) PostSensorCalcAI(a.Frames, a.Seconds); Get<EventPerformerComponent>(ComponentSlots.EventPerformer)?.CalcAI(2, a.Frames, a.Seconds);
    }

    /// <summary>frameEndCalc_ (0x7101405c1c): what faded out goes, and the rest is drawn.</summary>
    protected virtual void FrameEndCalc(ActorCalcArg a)
    {
        if (LOD is { } lod && lod.SkipsDraw != lod.DrawSkipRequested) { lod.DrawSkipRequested = lod.SkipsDraw; if (lod.SkipsDraw) RequestDrawSkip(); else CancelDrawSkip(); }
        if (ModelInfo is { } m && ((m.Fade & (ModelInfoComponent.FadeFlags.Done | ModelInfoComponent.FadeFlags.Aborted)) != 0 || !m.Fade.HasFlag(ModelInfoComponent.FadeFlags.CanFade)))
        {
            int reason = (int)(_state >> 2 & 15); if ((_state & 3) switch { 1 => RequestDelete(reason), 2 => RequestSleep(reason), 3 => RequestPause(reason), _ => false }) _state &= ~0x3fu;
        }
        if (XLink != null)
        {
            bool on = IsDrawable && State == ProcessState.Calc && (PauseMask & 0x20) == 0;
            if (on != ((Presence & 4) != 0)) { XLinkSub?.SetActive(on); Presence = (byte)(Presence & ~4 | (on ? 4 : 0)); }
        }
        if (IsDrawable && !a.Pause.IsPaused(DrawPause)) RequestDraw();
        if (!Has(ActorFlags.HidesPreActor)) return;
        if (PreActor!.Has(PreActorFlags.HasRenderer) && IsAlive)
        {
            PreActor.Flags &= ~PreActorFlags.ShowsModel; Actors.UpdateVisibility(PreActor);
            PreActor.Flags = XLink?.Flags.HasFlag(XLinkComponent.XLinkFlags.EndsWithActor) == true ? PreActor.Flags & ~PreActorFlags.EffectsAtEnd : PreActor.Flags | PreActorFlags.EffectsAtEnd;
        }
        ActorFlags &= ~ActorFlags.HidesPreActor;
    }
    /// <summary>requestDraw (0x1f8).</summary>
    protected virtual void RequestDraw() { }
    /// <summary>requestDrawSkip (0x710085d6f0), up to 15 times.</summary>
    public void RequestDrawSkip() { if ((_state & 0xf000) != 0xf000) _state += 0x1000; }
    /// <summary>unrequestDrawSkip (0x710083b024).</summary>
    public void CancelDrawSkip() { if ((_state & 0xf000) != 0) _state -= 0x1000; }

    // the AI, in four parts of the frame (0x1c8 to 0x1e0), and what comes between the animation and physics (0x1e8)
    protected virtual void PreCalcAI(float frames, float seconds) { }
    protected virtual void PostCalcAI(float frames, float seconds) { }
    protected virtual void PostSensorCalcAI(float frames, float seconds) { }
    protected virtual void PostMatrixCalcAI(float frames, float seconds) { }
    protected virtual void PreCalcAfterAnimation(float frames) { }
    /// <summary>0x2a0: a last change of the place. True: it did.</summary>
    protected virtual bool FixTransform(float frames, ref Transform to) => false;

    private void MoveTo(float frames, in Transform to)
    {
        float k = 30f / frames; var from = Transform; Velocity = LastVelocity = new(k * (to.Position.X - from.Position.X), k * (to.Position.Y - from.Position.Y), k * (to.Position.Z - from.Position.Z));
        AngularVelocity = LastAngularVelocity = Transform.AngularVelocity(frames, from, to); Transform = to;
    }

    /// <summary>updatePositionAndRotation (0x7100823fd8): the blackboard goes first, then what it is bound to, then physics, and then what was asked for. True if it moved.</summary>
    protected bool UpdateTransform(float frames, out Transform to)
    {
        to = Transform; var scale = new Vector3(NaN); bool changed; var p = Physics;
        if (Blackboard?.TryGetTransform(ref to, out bool teleports) == true) { Set(ActorFlags.Teleported, teleports); MoveTo(frames, to); p?.ForceSetTransform(to, teleports); changed = true; }
        else if (ModelBind?.GetTransform(ref scale, out teleports) is { } bound) { to = bound; Set(ActorFlags.Teleported, teleports); MoveTo(frames, to); if (!float.IsNaN(scale.X)) SetScale(scale); p?.ForceSetTransform(to, teleports); changed = true; }
        else if (p?.GetTransform() is { } by)
        {
            to = by.To; Velocity = LastVelocity = by.Velocity; AngularVelocity = LastAngularVelocity = by.AngularVelocity; changed = !to.IsNear(Transform) || by.Teleports; if (!to.IsNear(Transform)) Transform = to; Set(ActorFlags.Teleported, by.Teleports);
        }
        else
        {
            bool moves = Has(ActorFlags.Moves), place = !float.IsNaN(_nextPosition.X), turn = !float.IsNaN(_nextRotation.R00); changed = place || turn; Set(ActorFlags.Moves, false); Set(ActorFlags.Teleported, changed && !moves);
            float k = 30f / frames; var now = Transform; Vector3 v = default, w = default;
            if (place) { if (moves) v = new(k * (_nextPosition.X - now.Position.X), k * (_nextPosition.Y - now.Position.Y), k * (_nextPosition.Z - now.Position.Z)); now.Position = _nextPosition; _nextPosition.X = NaN; }
            if (turn) { if (moves) w = Transform.AngularVelocity(frames, Transform, _nextRotation); now = _nextRotation.At(now.Position); _nextRotation.R00 = NaN; }
            Velocity = LastVelocity = v; AngularVelocity = LastAngularVelocity = w; to = Transform = now;
        }
        bool forced = Has(ActorFlags.ForcesTransformChanged); ActorFlags &= ~ActorFlags.ForcesTransformChanged; return FixTransform(frames, ref to) | forced | changed;
    }
}
