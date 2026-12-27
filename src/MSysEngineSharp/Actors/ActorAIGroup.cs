using MSysEngineSharp.Processes;

namespace MSysEngineSharp.Actors;

/// <summary>+0xb8 of an <see cref="ActorAIGroup"/> (getCalcType): how much of it there is at the moment.</summary>
public enum AIGroupStep : byte { None = 0, /// <summary>Nothing of it is near.</summary>
    Away = 1, /// <summary>Some actors are made or asleep.</summary>
    Made = 2, /// <summary>One of its actors was deleted near the player, or only models stand for them: the AI goes on without actors.</summary>
    Near = 3, /// <summary>Its actors are there and calculate.</summary>
    Calculates = 5 }

/// <summary>+0x90 and +0x94 of an <see cref="ActorAIGroup"/>. The lists hold these: when a map was replaced by another one, the same number is another group.</summary>
public readonly record struct AIGroupId(int Set, int Index) : IComparable<AIGroupId>
{
    public int CompareTo(AIGroupId o) => Set != o.Set ? Set.CompareTo(o.Set) : Index.CompareTo(o.Index);
}

/// <summary>An AI that several actors of a map share (engine::actor::AIGroup).</summary>
public class ActorAIGroup(int set, int index)
{
    /// <summary>+0x8: decides in which frames it calculates.</summary>
    public ulong Hash { get; init; } = ulong.MaxValue;
    /// <summary>+0x90, +0x94.</summary>
    public int Set { get; } = set; public int Index { get; } = index; public AIGroupId Id => new(Set, Index);
    /// <summary>+0x10. A null is an actor of the map that has no PreActor.</summary>
    public IReadOnlyList<PreActor?> Members { get; set; } = [];
    /// <summary>+0xb4: the last search that found one of its actors.</summary>
    internal int TraverseId;
    public AIGroupStep Step { get; set; }
    /// <summary>+0xb9.</summary>
    public AIGroupStep StepBefore { get; private set; }
    /// <summary>+0xba, bit 0: its actors are not deleted for being far away.</summary>
    public bool StaysNear { get; set; }
    /// <summary>+0xba, bit 1: it was asked to calculate also when no actor of it is near.</summary>
    public bool IsRequested { get; internal set; }
    /// <summary>+0xba, bit 2: no actor of it is missing.</summary>
    public bool IsComplete { get; private set; }

    /// <summary>+0x20. Without it, only <see cref="MetaCalc"/> does something.</summary>
    protected internal virtual bool HasLogic => false;
    /// <summary>+0x1dc and +0x1dd of the logic. The first is not 0: it waits for something before it can go on. The second: it was entered.</summary>
    protected internal virtual (byte Waits, byte Entered) LogicState => default;
    /// <summary>enter_ (+0x48): the AI begins.</summary>
    protected virtual void Enter(float rate, float seconds) { }
    /// <summary>In metaCalc: the AI over the actors, and what they share.</summary>
    protected virtual void CalcMeta() { }
    /// <summary>update_ (+0x50) and leave_ (+0x58): in postCalc, by the table at 0x710387a490. The AI calculates while its actors are near, and ends when they are not.</summary>
    protected virtual void Update() { } protected virtual void Leave() { }
    /// <summary>getFlag (+0x68): whether <see cref="StaysNear"/> is wanted.</summary>
    protected virtual bool KeepsNear() => false;
    /// <summary>updatePreActorVisibility (0x7100936d6c).</summary>
    private void UpdateVisibility(ActorMgr actors)
    {
        foreach (var p in Members)
        {
            if (p?.Presence is not { } at) continue; bool sleeps = at.WantsSleep; var old = p.Flags;
            if (sleeps) { p.Flags |= PreActorFlags.PutToSleep; if ((old & PreActorFlags.OffReasons) == 0) actors.Disable(p); else if ((old & PreActorFlags.PutToSleep) != 0) continue; }
            else { actors.PreActors.Clear(p, PreActorFlags.PutToSleep); if ((old & PreActorFlags.PutToSleep) == 0) continue; }
            actors.UpdateVisibility(p);
        }
    }
    /// <summary>+0x1de of the logic gets bit 2.</summary>
    protected virtual void OnPaused() { } protected virtual void SyncShared() { }

    /// <summary>getCalcType (0x71013f1ae0), and the same in metaCalc.</summary>
    /// <param name="before">In preCalc. An actor that is only being asked to sleep or wake counts as one that calculates.</param>
    internal (AIGroupStep Step, bool Complete) Judge(ActorMgr actors, bool before)
    {
        bool begins = false, present = false, near = false, models = false, sleeps = false, any = false, missing = false, all = true; int last = actors.Around?.TraverseId ?? 0;
        foreach (var p in Members)
        {
            if (p == null) return (AIGroupStep.Made, false); bool off = ((uint)p.Flags & 0xa00681) != 0;
            var a = (p.ActorMark & 1) != 0 || p.Actor is { State: >= ProcessState.Delete } ? null : p.Actor;
            if (p.Actor != null)
            {
                if (a == null) { any = true; if (!off) missing = true; }
                else
                {
                    if (a.State is ProcessState.Calc or ProcessState.Pause || before && ((uint)a.Flags & 0x500000) != 0) return (AIGroupStep.Calculates, false);
                    if (a.State == ProcessState.Sleep) sleeps = true; any = true;
                    if (!a.IsPresenceKnown) { if (!off) begins = true; } else if (a.IsPresentBefore) present = true;
                }
            }
            else if (!off) { if (p.Has(PreActorFlags.AskedByPlacement)) any = true; if (!p.Has(PreActorFlags.ActorReady)) missing = true; }
            if (p.Has(PreActorFlags.ActorDeleted) && unchecked((uint)(p.TraverseId - last)) <= 2) near = true;
            if (!p.Has(PreActorFlags.IsNotTurnToActor)) all = false; else models |= ((uint)p.Flags & 0x803681) == 0x3000;
        }
        var s = !missing && !begins && present ? AIGroupStep.Calculates : near || all && models ? AIGroupStep.Near
            : sleeps ? !before && StepBefore is AIGroupStep.Near or AIGroupStep.Calculates ? AIGroupStep.Near : AIGroupStep.Made : any ? AIGroupStep.Made : AIGroupStep.Away;
        return (s, !missing);
    }

    /// <summary>preCalc (0x710244db68).</summary>
    internal virtual void PreCalc(ActorMgr actors, float rate, float seconds, bool skips, bool paused)
    {
        if (!HasLogic || paused || LogicState != default || Step == AIGroupStep.Away && skips) return;
        (Step, IsComplete) = Judge(actors, true); if (Step is AIGroupStep.Calculates or AIGroupStep.Near) Enter(rate, seconds);
    }
    /// <summary>metaCalc (0x710244dc1c).</summary>
    internal virtual void MetaCalc(ActorMgr actors, bool skips)
    {
        if (Step == AIGroupStep.Away && skips || HasLogic && LogicState.Entered == 0) return;
        var (step, complete) = Judge(actors, false); (StepBefore, Step, IsComplete) = (Step, step, complete); if (step == AIGroupStep.Calculates) CalcMeta();
    }
    /// <summary>postCalc (0x710122e594).</summary>
    internal virtual void PostCalc(ActorMgr actors, bool paused)
    {
        if (HasLogic)
        {
            if (paused) { if (LogicState.Waits != 0) OnPaused(); }
            else
            {
                if (Step is AIGroupStep.Away or AIGroupStep.Made) Leave(); else if (Step is AIGroupStep.Near or AIGroupStep.Calculates) Update();
                bool runs = Step is AIGroupStep.Calculates or AIGroupStep.Near; if (runs || StaysNear) StaysNear = KeepsNear(); if (Step is AIGroupStep.Calculates or AIGroupStep.Near) UpdateVisibility(actors);
            }
        }
        if (Step == AIGroupStep.Calculates) SyncShared();
    }
}

/// <summary>Lets the AI groups calculate: those near the player in every fourth frame at least, and only once their map is there (engine::actor::ActorAIGroupMgr).</summary>
public sealed class ActorAIGroupMgr
{
    private sealed class Entry { public readonly List<ActorAIGroup> Groups = []; public int Room = 0x80; /// <summary>+0x14: as many as this were made when the map was ready, less one.</summary>
        public int Last = -1; /// <summary>+0x10: 0, the map is not ready.</summary>
        public bool IsReady; }
    private readonly PreActorMgr _pre; private readonly ActorMgr _actors; private readonly List<Entry> _sets = []; private List<AIGroupId> _list = []; private readonly Queue<AIGroupId> _requests = []; private ulong _mask; private bool _usesList;
    internal ActorAIGroupMgr(PreActorMgr pre, ActorMgr actors) { _pre = pre; _actors = actors; }

    /// <summary>+0x118: a group calculates everything only in one of so many frames. 0: in all. TotK has 4 (0x710109321c).</summary>
    public byte Interval { get; set; }
    /// <summary>How many can be in the list for a frame, and how many can be asked for in between. 0: there is no list, and all groups are looked at.</summary>
    public int ListRoom { get; set; } public int RequestRoom { get; set; }
    /// <summary>+0x119, bit 1: "ActorAIGroupMgr" is paused.</summary>
    public bool IsPaused { get; set; }
    /// <summary>What this frame looks at.</summary>
    public IReadOnlyList<AIGroupId> List => _list;
    /// <summary>Null: there is none with this number any more. The game would crash.</summary>
    public ActorAIGroup? Find(AIGroupId id) => id.Index < this[id.Set].Count ? _sets[id.Set].Groups[id.Index] : null;
    public IReadOnlyList<ActorAIGroup> this[int set] => set >= 0 && set < _sets.Count ? _sets[set].Groups : [];

    internal void Initialize(IEnumerable<int> room) { _sets.Clear(); _sets.AddRange(room.Select(r => new Entry { Room = r })); }
    /// <summary>createGroup (0x7100b89f4c). Null: there is no room.</summary>
    public ActorAIGroup? Create(int set, Func<int, ActorAIGroup> make) { var e = _sets[set]; if (e.Groups.Count >= e.Room) return null; var g = make(e.Groups.Count); e.Groups.Add(g); return g; }
    /// <summary>The map of the set is ready.</summary>
    public void Publish(int set) { var e = _sets[set]; e.Last = e.Groups.Count - 1; e.IsReady = true; }
    /// <summary>destroyAIGroupSet (0x7100b92780).</summary>
    internal void Clear(int set) { if (set < _sets.Count) { _sets[set].Groups.Clear(); _sets[set].Last = -1; _sets[set].IsReady = false; } }
    /// <summary>pushCalcRequest (0x7100a1c1cc).</summary>
    public void Request(ActorAIGroup g) { if (RequestRoom == 0) return; g.IsRequested = true; if (_requests.Count < RequestRoom) _requests.Enqueue(g.Id); }

    // prepareCalc (0x7100a8685c)
    private void Prepare(bool first)
    {
        if (first) _usesList = ListRoom != 0; if (!_usesList || _actors.Around is not { } around) return;
        if (!first) { ulong off = 0; for (int i = 0; i < _sets.Count; i++) if ((_mask >> i & 1) != 0 && !IsFree(i)) off |= 1UL << i; if (off != 0) { _list.RemoveAll(g => (off >> g.Set & 1) != 0); _mask &= ~off; } return; }
        _mask = 0; for (int i = 0; i < _sets.Count; i++) if (IsFree(i)) _mask |= 1UL << i;
        var old = _list; var near = around.FoundAIGroups; var to = new List<AIGroupId>(); int a = 0, b = 0;
        while ((a < old.Count || b < near.Count) && to.Count < ListRoom)
        {
            int c = a == old.Count ? 1 : b == near.Count ? -1 : old[a].CompareTo(near[b]);
            if (c < 0) { var g = old[a++]; if (Has(g) && Find(g) is { } o && (o.IsRequested || o.Step > AIGroupStep.Made)) to.Add(g); }       // it stays until it has nothing more to do
            else { if (c == 0) a++; var g = near[b++]; if (Has(g)) to.Add(g); }
        }
        while (_requests.Count != 0 && to.Count < ListRoom) { var g = _requests.Dequeue(); int at = to.FindIndex(x => x.CompareTo(g) >= 0); if (at < 0) to.Add(g); else if (to[at] != g) to.Insert(at, g); }
        _list = to;
        bool Has(AIGroupId g) => (_mask >> g.Set & 1) != 0;
    }
    private bool IsFree(int set) => _sets[set].IsReady && _pre.Find(set)?.IsSkipped != true;

    // invokeCalc (0x7100a8964c) and calcLogic (0x71007d35b0), which three cores share
    private IEnumerable<ActorAIGroup> All()
    {
        if (_usesList && _actors.Around != null) return _list.Select(Find).OfType<ActorAIGroup>();
        return _sets.Where((e, i) => e.Last >= 0 && IsFree(i)).SelectMany(e => e.Groups.Take(e.Last + 1));
    }
    private bool Skips(ActorAIGroup g, uint frame) => Interval != 0 && (g.Hash - frame) % Interval != 0;

    /// <summary>preCalc (SetupJob, 0x71008ef20c), among the jobs before the actors.</summary>
    public void PreCalc() { Prepare(true); uint f = unchecked(_actors.Processes.Frame + 1); foreach (var g in All().ToArray()) g.PreCalc(_actors, 0, 0, Skips(g, f), IsPaused); }
    /// <summary>metaCalc (0x7100a85e04), when all actors calculated.</summary>
    public void MetaCalc() { Prepare(false); uint f = _actors.Processes.Frame; foreach (var g in All().ToArray()) g.MetaCalc(_actors, Skips(g, f)); }
    /// <summary>postCalc (0x7100a870c8), right after it.</summary>
    public void PostCalc() { Prepare(false); foreach (var g in All().ToArray()) g.PostCalc(_actors, IsPaused); }
}
