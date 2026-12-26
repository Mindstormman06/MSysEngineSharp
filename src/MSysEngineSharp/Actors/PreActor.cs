using System.Numerics;
using MSysROMSharp.Actor;

namespace MSysEngineSharp.Actors;

/// <summary>+0x98 of a PreActor. The names are by what the exe does with each.</summary>
[Flags]
public enum PreActorFlags : uint
{
    None = 0,
    /// <summary>One of these is enough for it to be out of use (0x800783).</summary>
    OffReasons = 0x800783,
    /// <summary>The actor went, and does not come back by itself.</summary>
    ActorDeleted = 1 << 7, DeletedForGood = 1 << 9,
    /// <summary>Bit 5: an actor of it is not looked at for being far or asleep. Bit 6: whether it has an actor is up to the placement.</summary>
    KeepsActor = 1 << 5, UsesPlacement = 1 << 6,
    /// <summary>The model without the actor is to be seen.</summary>
    ShowsModel = 1 << 11,
    HasRenderer = 1 << 13,
    /// <summary>What it was asked for: an actor is being made, or is there.</summary>
    ActorReady = 1 << 19, ActorFailed = 1 << 20, ActorBits = 0x1c0000,
    /// <summary>It does not come from a map.</summary>
    IsDynamic = 1 << 22,
    /// <summary>The actor is to wake up once it is there.</summary>
    WakesActor = 1 << 26,
    /// <summary>Its actor is to go (delete reason 5).</summary>
    DeletesActor = 1 << 29,
    EffectsAtEnd = 1 << 30,
}

/// <summary>Says whether an actor should calculate at the moment (+0x80 of the PreActor, engine::actor::IActorPresenceJudge).</summary>
public interface IActorPresence
{
    /// <summary>+0x20.</summary>
    bool IsPresent { get; }
    /// <summary>+0x28.</summary>
    bool WantsSleep { get; }
    /// <summary>+0x38: the actor begins or ends to calculate.</summary>
    void SetCalculating(bool on);
    /// <summary>+0x40.</summary>
    bool IsKeptByActor { get; }
}

/// <summary>What the actors ask the placement. In TotK this is the PlacementMgr (interface at +0 of the ActorMgr).</summary>
public interface IActorPlacement
{
    /// <summary>+0x60: whether the actor may still be made.</summary>
    bool IsWanted(PreActor actor);
    /// <summary>+0x68: how much it hurries.</summary>
    int GetPriority(PreActor actor);
    /// <summary>+0x70.</summary>
    bool IsPresent(ActorBase actor);
    /// <summary>+0x78: whether it is so far away that it can go.</summary>
    bool IsFar(PreActor preActor, ActorBase actor);
}

/// <summary>
/// What there is of an actor before it is made and after it is gone (engine::actor::PreActor, 0x100 bytes). Actors that are asked for by name have one as well.
/// </summary>
public class PreActor(ActorInfo info)
{
    /// <summary>+0x18.</summary>
    public ActorInfo Info { get; } = info;
    /// <summary>+0x20.</summary>
    public ActorBase? Actor { get; internal set; }
    /// <summary>The low bits of +0x20: 1, the actor is being deleted. 2, it is asked to.</summary>
    internal int ActorMark;
    /// <summary>+0x40 and what follows: where it stands.</summary>
    public Transform Transform { get; set; } = Transform.Identity;
    /// <summary>+0x70.</summary>
    public Vector3 Scale { get; set; } = Vector3.One;
    /// <summary>+0x80.</summary>
    public IActorPresence? Presence { get; set; }
    /// <summary>+0x98.</summary>
    public PreActorFlags Flags { get; set; }
    /// <summary>+0xa4: its place in the map, or -1.</summary>
    public int Index { get; internal set; } = -1;
    /// <summary>+0xd8, for one whose neighbourhood is loaded step by step: how far that is (+0xb8), and whether the actor stays near (+0xba, bit 0).</summary>
    public (byte Step, bool StaysNear)? Area { get; set; }
    /// <summary>+0xe0: those it begins together with.</summary>
    public SimultaneousGroup? Simultaneous { get; set; }
    /// <summary>+0x28 of the group at +0xe8.</summary>
    public FarDeleteNode? FarGroup { get; set; }
    /// <summary>How many work with it.</summary>
    public int ReferenceCount { get; internal set; }

    internal bool Has(PreActorFlags f) => (Flags & f) != 0;
    /// <summary>After an actor was made or is asked to go: its state bits begin anew, and its own model may be seen again.</summary>
    internal void ShowModel(ActorMgr? manager) { Flags = Flags & (PreActorFlags)0xffe375ff | PreActorFlags.ShowsModel; if (Has(PreActorFlags.HasRenderer)) manager?.UpdateVisibility(this); }
    internal void MarkAsked() { if (Actor != null) ActorMark |= 2; }
    internal void Set(PreActorFlags f, ActorMgr manager) { var old = Flags; Flags |= f; if ((old & PreActorFlags.OffReasons) == 0) manager.Disable(this); }
}
