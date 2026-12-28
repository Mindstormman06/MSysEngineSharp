using System.Numerics;
using MSysROMSharp.Actor;

namespace MSysEngineSharp.Actors;

/// <summary>+0x98 of a PreActor. The names are by what the exe does with each.</summary>
[Flags]
public enum PreActorFlags : uint
{
    None = 0,
    /// <summary>It is one that comes back only now and then (InitPreActorMapData, <see cref="PreActorMgr.SetAllowed"/>).</summary>
    HeldBack = 1 << 0,
    /// <summary>Its bool in the game data says that it should not be there (<see cref="PreActor.JudgePresence"/>).</summary>
    Absent = 1 << 1,
    /// <summary>One of these is enough for it to be out of use (0x800783).</summary>
    OffReasons = 0x800783,
    /// <summary>All that createPreActor puts into it is there.</summary>
    IsMade = 1 << 4,
    /// <summary>The actor went, and does not come back by itself.</summary>
    ActorDeleted = 1 << 7, /// <summary>The AI that it shares has it sleep.</summary>
    PutToSleep = 1 << 8, DeletedForGood = 1 << 9,
    /// <summary>Bit 5: an actor of it is not looked at for being far or asleep. Bit 6: whether it has an actor is up to the placement.</summary>
    KeepsActor = 1 << 5, UsesPlacement = 1 << 6,
    /// <summary>The actor that <see cref="PreActorMgr.Remake"/> made: it was near all the time.</summary>
    StaysMade = 1 << 16,
    /// <summary>The traversal works on it at the moment.</summary>
    IsLookedAt = 1 << 17,
    /// <summary>An actor was asked for. The next one: because it was near.</summary>
    ActorAsked = 1 << 18, AskedByPlacement = 1 << 15,
    /// <summary>The model without the actor is to be seen.</summary>
    ShowsModel = 1 << 11, /// <summary>The placement says that it is to be seen now.</summary>
    IsDrawn = 1 << 12,
    HasRenderer = 1 << 13,
    /// <summary>What it was asked for: an actor is being made, or is there.</summary>
    ActorReady = 1 << 19, ActorFailed = 1 << 20, ActorBits = 0x1c0000,
    /// <summary><see cref="ActorInfoFlags.IsNotTurnToActor"/>.</summary>
    IsNotTurnToActor = 1 << 21,
    /// <summary>It does not come from a map.</summary>
    IsDynamic = 1 << 22,
    /// <summary>Its actor went on without it. The next one: this is what that actor has instead.</summary>
    IsTakenOver = 1 << 23, TookOver = 1 << 24,
    /// <summary>The actor sleeps until all are there that were asked for in the same section (<see cref="PreActorMgr.EndTogether"/>).</summary>
    WaitsForOthers = 1 << 25,
    /// <summary>The actor is to wake up once it is there.</summary>
    WakesActor = 1 << 26,
    /// <summary>It is made asleep. Bit 26 and this one are also set by the actor before it.</summary>
    StartsAsleep = 1 << 27,
    /// <summary>The map says that it can be a part of the static compound.</summary>
    IsBakeable = 1 << 28,
    /// <summary>Its actor is to go (delete reason 5).</summary>
    DeletesActor = 1 << 29,
    EffectsAtEnd = 1 << 30,
    /// <summary>The nav mesh is never told that it is there.</summary>
    NoNavMesh = 1u << 31,
}

/// <summary>+0x14 of a PreActor.</summary>
[Flags]
public enum PreActorJudge : uint
{
    None = 0,
    /// <summary>The bool is asked for with getBoolExp. The actor is there while it is not set, instead of while it is.</summary>
    IsExp = 1, IsInverse = 2,
    /// <summary>When it should not be there, the actor is deleted. Without this it sleeps.</summary>
    Deletes = 4,
    /// <summary>The actor is not where it belongs.</summary>
    IsAway = 1 << 9,
    /// <summary>When the map changes from the main field to the depths or back, it stays, or goes. The names are from the tags NoDeleteOnSwitchingMainAndMinus and DeleteOnSwitchingMainAndMinus.</summary>
    StaysOnSwitch = 1 << 13, GoesOnSwitch = 1 << 14,
    /// <summary>Its first actor went on without it, and it has got another one.</summary>
    MadeAnother = 1 << 15,
    /// <summary>It is the actor of something in the pouch.</summary>
    IsPouchActor = 1 << 17,
}

/// <summary>What the actors ask the game data (gmd::GameDataMgr).</summary>
public interface IActorGameData { /// <summary>getBool, or getBoolExp. Null: there is no such bool.</summary>
    bool? GetBool(uint nameHash, bool exp); /// <summary>setBool: seen from the next frame on.</summary>
    void SetBool(uint nameHash, bool value) { } }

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
    /// <summary>For the presence that comes from the logic of a map (engine::actor::ActorLogicBinder, 0x7101407404): the actor goes on without its PreActor.</summary>
    void OnTakenOver() { }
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

/// <summary>A link of a map between two actors.</summary>
public sealed record PreActorLink(PreActor From, PreActor? To, string Name);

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
    /// <summary>+0xc: the bool of the game data that decides whether it is there. 0: none does.</summary>
    public uint PresenceFlag { get; set; }
    /// <summary>+0x14. The upper ten bits are the number of the map that it is from, 0x3ff: from none.</summary>
    public PreActorJudge Judge { get; set; } = (PreActorJudge)0xffc00000;
    /// <summary>+0x88: the number that the map file gives it.</summary>
    public ulong Hash { get; set; } = ulong.MaxValue;
    /// <summary>+0x40 and what follows: where it stands.</summary>
    public Transform Transform { get; set; } = Transform.Identity;
    /// <summary>+0x70.</summary>
    public Vector3 Scale { get; set; } = Vector3.One;
    /// <summary>+0xf8: the name that this one has, mostly empty. From a map it is "Name".</summary>
    public string InstanceName { get; set; } = "";
    /// <summary>+0xd0 (PreActorOverwriteParam): parameters of this one alone. The components know what is in it; the engine only passes it on, and lets it go with the request that comes to nothing.</summary>
    public object? Overwrite { get; set; }
    /// <summary>+0xb0: the values that its map gives this one alone ("Dynamic"). Not valid if there are none.</summary>
    public MSysROMSharp.Byml.ByamlIter Dynamic { get; set; }
    /// <summary>+0x80.</summary>
    public IActorPresence? Presence { get; set; }
    /// <summary>+0x98.</summary>
    public PreActorFlags Flags { get; set; }
    /// <summary>+0x9c. Bit 5: the system culls it. Bit 9: it does not go back to being only a PreActor.</summary>
    public uint MoreFlags { get; set; }
    /// <summary>+0x10: how much further away than others it is made (CreateRadius of the map). NaN: the map says nothing.</summary>
    public float ExtraRadius { get; set; } = float.NaN;
    /// <summary>+0xa4: the number of its set, or -1.</summary>
    public int Index { get; internal set; } = -1;
    internal PreActorSet? Home;
    /// <summary>+0x94: a bit for each <see cref="TraverseKind"/> that it is looked for.</summary>
    public uint TraverseKinds { get; set; } = 1;
    /// <summary>+0x9f: its level in the <see cref="PlacementTraverser"/>. 255: in none.</summary>
    public byte TraverseLevel { get; internal set; } = 0xff;
    /// <summary>+0xa0: the last search that found it.</summary>
    public int TraverseId { get; internal set; } = -1;
    /// <summary>+0x9e: how much of its model is to be seen, 0 to 255.</summary>
    public byte ModelAlpha { get; internal set; }
    /// <summary>+0xf0 and +0xf4: the links of the map from it, and to it.</summary>
    public IReadOnlyList<PreActorLink> Links => _links; public IReadOnlyList<PreActorLink> LinkedFrom => _from; private readonly List<PreActorLink> _links = [], _from = [];
    /// <summary>Links this one to another one of its map, which can be missing.</summary>
    public void Link(PreActor? to, string name) { var l = new PreActorLink(this, to, name); _links.Add(l); to?._from.Add(l); }
    /// <summary>getReferenceLinkPreActor (0x71012d6b94). The far actor of this one, or the one that this far actor stands for.</summary>
    internal PreActor? GetReference(bool far) => far ? _links.Find(l => l.Name == "Reference" && l.To is { } t && (t.Info.Flags & ActorInfoFlags.IsFarActor) != 0)?.To : _from.Find(l => l.Name == "Reference")?.From;
    /// <summary>+0x14 of the info.</summary>
    public uint NameHash => _nameHash ??= MSysROMSharp.Hashing.Murmur3.Hash(Info.Name); private uint? _nameHash;
    /// <summary>+0xd8: the AI that it shares with others of its map.</summary>
    public ActorAIGroup? AIGroup { get; set; }
    /// <summary>+0xe0: those it begins together with.</summary>
    public SimultaneousGroup? Simultaneous { get; set; }
    /// <summary>+0x28 of the group at +0xe8.</summary>
    public FarDeleteNode? FarGroup { get; set; }
    /// <summary>Whether something works with it. For one of a map this is counted for the whole set (<see cref="PreActorSet.ReferenceCount"/>).</summary>
    internal int References;
    internal void AddReference(int n) { if (Home != null) Home.ReferenceCount += n; else References += n; }

    /// <summary>In createPreActor: what its info says about it.</summary>
    internal void Begin()
    {
        bool renders = (Info.Flags & ActorInfoFlags.UsePreActorRenderer) != 0 && ((Info.Flags & ActorInfoFlags.UseForestRenderer) != 0 || Info.FmdbName.Length != 0);
        if (renders) Flags |= PreActorFlags.HasRenderer | PreActorFlags.ShowsModel; if ((Info.Flags & ActorInfoFlags.IsNotTurnToActor) != 0) Flags |= PreActorFlags.IsNotTurnToActor;
        TraverseKinds = (Info.HasLoadRadius ? 1u : 0) | ((Info.Flags & ActorInfoFlags.UseForestRenderer) != 0 ? 2u : 0) | (Info.TraverseForLoadingPause ? 4u : 0);
    }

    /// <summary>doPresenceJudge (0x71007ecfd0).</summary>
    public void JudgePresence(ActorMgr manager)
    {
        if (manager.GameData?.GetBool(PresenceFlag, (Judge & PreActorJudge.IsExp) != 0) is not { } v) return;
        var old = Flags;
        if (v == ((Judge & PreActorJudge.IsInverse) != 0)) { Flags |= PreActorFlags.Absent; if ((old & PreActorFlags.OffReasons) == 0) manager.Disable(this); return; }
        Flags &= ~PreActorFlags.Absent; if ((old & PreActorFlags.OffReasons) == PreActorFlags.Absent) manager.Enable(this);
        if ((old & PreActorFlags.Absent) != 0) manager.TryEnable(this);
    }
    /// <summary>takeOver (0x710140c724): this one, which is new, gets the actor of the other.</summary>
    internal bool TakeOver(PreActor from, bool disable, ActorMgr manager)
    {
        if (!CanTakeOver(from)) return false; Copy(from);
        if ((from.MoreFlags & 0x1000) != 0) { PresenceFlag = from.PresenceFlag; const PreActorJudge of = PreActorJudge.IsExp | PreActorJudge.IsInverse | PreActorJudge.Deletes; Judge = Judge & ~of | from.Judge & of; MoreFlags |= 0x1000; }
        Judge = Judge & ~PreActorJudge.StaysOnSwitch | from.Judge & PreActorJudge.StaysOnSwitch;         // copyPresence (0x7102459f74)
        if (disable) { Flags |= PreActorFlags.TookOver; from.DisableForTakeOver(manager); }
        return true;
    }
    /// <summary>copyToDynamic (0x710245739c), for an actor of the engine alone: only if it does not belong together with others.</summary>
    internal bool CopyToDynamic(PreActor from, ActorMgr manager)
    {
        if (!CanTakeOver(from) || from.Simultaneous != null || from.FarGroup != null || from.AIGroup != null) return false;
        Copy(from); InstanceName = from.InstanceName; Overwrite = from.Overwrite; from.Overwrite = null; PresenceFlag = from.PresenceFlag; ExtraRadius = from.ExtraRadius; Judge = from.Judge; Flags |= PreActorFlags.TookOver; from.DisableForTakeOver(manager); return true;
    }
    // it must be looked for in the same ways, which a map can change (IsLoadingPause)
    private bool CanTakeOver(PreActor from) => ((from.TraverseKinds ^ TraverseKinds) & 7) == 0 && !from.Has(PreActorFlags.IsDynamic) && Has(PreActorFlags.IsDynamic) && from.Has(PreActorFlags.IsMade) && !Has(PreActorFlags.IsMade) && from.Info == Info;
    private void Copy(PreActor from) { Scale = from.Scale; Transform = from.Transform; Hash = from.Hash; Flags = from.Flags | PreActorFlags.IsDynamic; Index = -1; Home = null; Actor = from.Actor; ActorMark = from.ActorMark; from.Actor = null; from.ActorMark = 0; }
    // disableForTakeOver (0x710078a0bc)
    private void DisableForTakeOver(ActorMgr manager) { var old = Flags; Flags |= PreActorFlags.IsTakenOver; if ((old & PreActorFlags.OffReasons) == 0) { manager.SetCollision(this, false); manager.SetNavMesh(this, false); Presence?.SetCalculating(false); } }
    /// <summary>disableNavMesh (0x7101ef8398) and enableNavMesh (0x7101ef8468). The nav mesh only hears of it if this changes anything: not while something else puts the PreActor out of use.</summary>
    public void SetNavMesh(bool on, ActorMgr manager)
    {
        const PreActorFlags Off = PreActorFlags.OffReasons | PreActorFlags.NoNavMesh; bool before = Has(Off);
        Flags = on ? Flags & ~PreActorFlags.NoNavMesh : Flags | PreActorFlags.NoNavMesh; if (Has(Off) != before) manager.SetNavMesh(this, before);
    }
    internal bool Has(PreActorFlags f) => (Flags & f) != 0;
    /// <summary>After an actor was made or is asked to go: its state bits begin anew, and its own model may be seen again.</summary>
    internal void ShowModel(ActorMgr? manager) { Flags = Flags & (PreActorFlags)0xffe375ff | PreActorFlags.ShowsModel; if (Has(PreActorFlags.HasRenderer)) manager?.UpdateVisibility(this); }
    internal void MarkAsked() { if (Actor != null) ActorMark |= 2; }
    internal void Set(PreActorFlags f, ActorMgr manager) { var old = Flags; Flags |= f; if ((old & PreActorFlags.OffReasons) == 0) manager.Disable(this); }
}
