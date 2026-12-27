using System.Numerics;

namespace MSysEngineSharp.Actors;

/// <summary>What the search around the player asks (engine::actor::IActorPresenceJudge, +0 of the ActorMgr). The game has the answers.</summary>
public interface ITraverseJudge
{
    /// <summary>+0x20 and +0x28.</summary>
    void OnStartTraverse(int id) { } void OnEndTraverse() { }
    /// <summary>+0x30.</summary>
    TraverseState GetTraverseState(PreActor actor, TraverseKind kind);
    /// <summary>+0x58: how far away it can matter. 0: it is never looked for. Less than 0: everywhere.</summary>
    float GetLoadRadius(PreActor actor);
    /// <summary>+0x88: what was deleted may come back although it was near all the time.</summary>
    bool ComesBack(PreActor actor);
    /// <summary>+0x60.</summary>
    bool IsWanted(PreActor actor);
    /// <summary>+0x48: its model without an actor may be drawn (isEnablePreActorXluAlpha).</summary>
    bool ShowsModel(PreActor actor) => false;
    /// <summary>The object at +0x90, +0x40 and +0x38: the positions around which things are.</summary>
    int PositionCount { get; } Vector3? GetPosition(int index);
}

/// <summary>What the exe asks its renderer of the models without actors (PreActorRenderer).</summary>
public interface IPreActorRenderer
{
    /// <summary>getStatus: 0, all is loaded. 3, something waits for room.</summary>
    int Status { get; }
    /// <summary>+0x680: it wants to be told soon.</summary>
    bool IsWaiting { get; }
    /// <summary>+0x600, bit 0, and processGroup: takes over what was found. False: not now.</summary>
    bool Process(TraverseGroup group);
    /// <summary>The models of what was found are there.</summary>
    bool IsReady(TraverseGroup group);
    /// <summary>+0x3c of its render info, bit 9: it was drawn before, and does not fade in.</summary>
    bool WasDrawn(PreActor actor) => false;
}

/// <summary>+0x11c of the PlacementMgr.</summary>
[Flags]
public enum PlacementFlags : uint
{
    None = 0, /// <summary>How many forbid the search.</summary>
    ForbidCount = 0xf, IsWorking = 0x10,
    RenderWanted = 0x20, RenderSent = 0x40, IsRendering = 0x80, DeleteWanted = 0x100, DeleteSent = 0x200, IsDeleting = 0x400, SearchWanted = 0x800, SearchSent = 0x1000, IsSearching = 0x2000,
    /// <summary>The PreActors are put into the squares anew before the next search.</summary>
    CollectWanted = 0x4000, IsCollecting = 0x8000, ResetWanted = 0x10000,
    /// <summary>Actors are made asleep, so that all can begin together.</summary>
    Together = 0x20000,
    /// <summary>TryTurnToActorEventIfActorExists.</summary>
    AlsoWithActor = 0xc0000,
    /// <summary>The positions are not looked at.</summary>
    IgnoresPositions = 0x100000,
}

/// <summary>
/// Finds what is around the player and makes the actors for it (engine::actor::PlacementMgr). <see cref="Calc"/> says when to look, and sends its thread a message.
/// On the console that thread goes on beside everything else. Here its work is done in <see cref="RunThread"/>, between two frames.
/// </summary>
public sealed class PlacementMgr
{
    private enum Message { Render, Delete, Search }
    private readonly ActorMgr _actors; private readonly PreActorMgr _pre; private readonly ITraverseJudge _judge; private readonly TraverseGroup[] _groups; private readonly Queue<Message> _messages = [];
    private readonly int[] _cells; private readonly Vector3[] _last; private readonly CellRing? _ring; private int _now; private readonly List<AIGroupId>[] _ai = [[], []]; private readonly int _aiRoom, _groupRoom;

    /// <summary>The settings (PlacementMgr::InitializeArg).</summary>
    public sealed record Settings
    {
        public int MinX { get; init; } = int.MaxValue; public int MinZ { get; init; } = int.MaxValue; public int MaxX { get; init; } = int.MinValue; public int MaxZ { get; init; } = int.MinValue;
        public int SmallestSquare { get; init; } public int PreActors { get; init; } /// <summary>How many can be found, for each <see cref="TraverseKind"/>.</summary>
        public IReadOnlyList<int> Found { get; init; } = [0]; public int AIGroups { get; init; } public float Distance { get; init; } = -1; public DistanceType DistanceType { get; init; } = DistanceType.EuclideanXZ; /// <summary>How many squares are noted so that no other position looks at them again.</summary>
        public int Squares { get; init; } public IReadOnlyCollection<uint>? NeverFound { get; init; }
        /// <summary>game::scene::SetupPlacementMgrInitArg (0x71011670cc).</summary>
        public static Settings Game { get; } = new() { MinX = -5000, MinZ = -4000, MaxX = 5000, MaxZ = 4000, SmallestSquare = 80, PreActors = 0x2224a, Found = [17550, 1150, 100], AIGroups = 500, Distance = 5, Squares = 0x100 };
    }

    /// <summary>initialize (0x7101167360).</summary>
    public PlacementMgr(ActorMgr actors, ITraverseJudge judge, Settings s, int lastId = 1)
    {
        _actors = actors; _pre = actors.PreActors; _judge = judge; Traverser = new(s.MinX, s.MinZ, s.MaxX, s.MaxZ, s.SmallestSquare, s.PreActors, s.NeverFound); _groups = [new(s.Found), new(s.Found)]; _aiRoom = s.AIGroups; _groupRoom = s.Found[0];
        int n = Math.Max(0, judge.PositionCount); _cells = [.. Enumerable.Repeat(-1, n)]; _last = [.. Enumerable.Repeat(new Vector3(float.NaN), n)]; (Distance, DistanceType) = (s.Distance, s.DistanceType); if (s.Squares != 0 && n > 1) _ring = new(s.Squares); TraverseId = lastId;
    }

    public PlacementTraverser Traverser { get; }
    public PlacementFlags Flags { get; internal set; }
    /// <summary>What the last search found.</summary>
    public TraverseGroup Found => _groups[_now];
    /// <summary>+0x90: the AI groups of the actors that were found, by set and number.</summary>
    public IReadOnlyList<AIGroupId> FoundAIGroups => _ai[_now];
    /// <summary>+0xd4: the number of the last search. <see cref="PreActor.TraverseId"/> has it for each that was found.</summary>
    public int TraverseId { get; private set; }
    /// <summary>+0xe8, +0xec: a position that moved this far since the last search asks for the next one.</summary>
    public float Distance { get; } public DistanceType DistanceType { get; }
    /// <summary>+0xf0: how many frames there are until the next search if nothing moves. +0xf4: how many there are after a search (setForceTraverseInterval). +0xf8: how many moving does not count for after one.</summary>
    public float UntilNext { get; private set; } = 300; public float Interval { get; set; } = 300; public float CoolDown { get; private set; } = 6;
    /// <summary>+0x118: how far around the squares of the positions is looked.</summary>
    public float Radius { get; init; } = 100;
    /// <summary>+0x120. 1: a search for a new place was asked for, 2 to 5: it is done, and the models of it are loaded. 6 or 0: all is there.</summary>
    public int State { get; internal set; }
    /// <summary>+0x124.</summary>
    public float RenderWait { get; private set; }
    /// <summary>+0x128. 1: the first search has yet to find everything, 2: it did.</summary>
    public int FirstSearch { get; private set; }
    /// <summary>+0x168: PreActors that are left out for now.</summary>
    public Func<PreActor, bool>? Skips { get; set; }
    /// <summary>The models without actors. Null: there are none, which counts as loaded.</summary>
    public IPreActorRenderer? Renderer { get; set; }
    /// <summary>+0x130: after each search, and when everything is forgotten.</summary>
    public event Action<TraverseGroup>? Searched; public event Action? Reset;
    internal IEnumerable<string> Messages => _messages.Select(m => m.ToString().ToLowerInvariant()); internal IReadOnlyList<int> Cells => _cells; internal IReadOnlyList<Vector3> LastPositions => _last;
    /// <summary>For the checker: the thread wakes up those that make actors.</summary>
    internal Action? OnUpdateQueue;

    private bool Is(PlacementFlags f) => (Flags & f) != 0;
    private bool Take(PlacementFlags f) { bool had = Is(f); Flags &= ~f; return had; }

    /// <summary>calc (0x7100a874b8), once in a frame at the end of the actors.</summary>
    public void Calc()
    {
        if (State == 3)
        {
            float t = RenderWait; if (t > 0) RenderWait = t - 1;
            if (((uint)Flags & 0x1250) == 0)
            {
                int status = Renderer?.Status ?? 0;
                if (status == 3) { if (t <= 0) { Flags |= PlacementFlags.RenderWanted; RenderWait = 15; } }
                else if (status == 0) { State = 4; Flags |= PlacementFlags.RenderSent; _messages.Enqueue(Message.Render); }
            }
        }
        if (!Is(PlacementFlags.IgnoresPositions) && _cells.Length != 0)
        {
            bool wants = false; int n = _judge.PositionCount;
            for (int i = 0; i < n; i++)
            {
                if (_judge.GetPosition(i) is not { } at) { _cells[Slot(i)] = -1; continue; }
                int cell = Traverser.CellAt(at); if (_cells[Slot(i)] != cell) { wants = true; _cells[Slot(i)] = cell; }
                if (Distance >= 0 && _last[Slot(i)] is var last && !float.IsNaN(last.X) && !DistanceType.IsWithin(Distance, at, last)) wants = true;
            }
            if (CoolDown > 0) { wants = false; CoolDown--; }
            float next = UntilNext; if (Renderer?.IsWaiting == true && next > 90) next = 90; UntilNext = next -= 1;
            if (next < 0 || wants) { for (int i = 0; i < n; i++) if (_judge.GetPosition(i) is { } at) _last[Slot(i)] = at; CoolDown = 6; UntilNext = Interval; Flags |= PlacementFlags.SearchWanted; }
        }
        if (!Is(PlacementFlags.SearchSent | PlacementFlags.IsSearching) && !Is(PlacementFlags.ForbidCount) && Take(PlacementFlags.SearchWanted)) { Flags |= PlacementFlags.SearchSent; _messages.Enqueue(Message.Search); }
        if (!Is(PlacementFlags.DeleteSent | PlacementFlags.IsDeleting) && State is 6 or 0 && Take(PlacementFlags.DeleteWanted)) { Flags |= PlacementFlags.DeleteSent; _messages.Enqueue(Message.Delete); }
        if (!Is(PlacementFlags.RenderSent | PlacementFlags.IsRendering) && Take(PlacementFlags.RenderWanted)) { Flags |= PlacementFlags.RenderSent; _messages.Enqueue(Message.Render); }
    }
    private int Slot(int i) => i < _cells.Length ? i : 0;

    /// <summary>setForbidTraverse (0x7101959754) and resetForbidTraverse (0x7101156b98).</summary>
    public void Forbid(bool on) { uint n = (uint)Flags & 15; if (on ? n != 15 : n != 0) Flags = (PlacementFlags)((uint)Flags + (on ? 1 : uint.MaxValue)); }
    /// <summary>isTraverseFinished (0x7101156b2c): it is forbidden, and the last one is over.</summary>
    public bool IsFinished => Is(PlacementFlags.ForbidCount) && !Is(PlacementFlags.IsCollecting | PlacementFlags.IsSearching);
    /// <summary>executeTraverseAround (0x7100b237cc): everything around the positions is to be there. False: the last time is not over yet.</summary>
    public bool SearchAround(bool refresh)
    {
        if (State is not (6 or 0)) return false; State = 1;
        if (refresh) for (int i = 0; i < _judge.PositionCount; i++) _cells[Slot(i)] = _judge.GetPosition(i) is { } at ? Traverser.CellAt(at) : -1;
        RenderWait = 0; Flags |= PlacementFlags.SearchWanted; return true;
    }
    /// <summary>What the maps do before they ask for a new place: the last search counts as over.</summary>
    internal void ResetState() { if (State == 6) State = 0; }
    /// <summary>isFinishedInitialTraverse (0x7102484824): asks for <see cref="IsFirstSearchDone"/>. False: it was asked for already.</summary>
    public bool BeginFirstSearch() { if (FirstSearch != 0) return false; FirstSearch = 1; return true; }
    /// <summary>isHighestPriorityTraverseComplete (0x7100ea5f78).</summary>
    public bool IsFirstSearchDone(bool giveUp) { int s = FirstSearch; if (giveUp || s == 2) FirstSearch = 0; return s != 1; }
    /// <summary>registerPreActor (0x7100b92220).</summary>
    public void Register(PreActor p) { if (IsFinished) Traverser.Register(p, _judge.GetLoadRadius(p)); }
    /// <summary>resetTraverseState (0x71008cb504): nothing is found any more.</summary>
    public void ResetFound() { if (IsFinished) Forget(); }
    private void Forget() { Traverser.Clear(); foreach (var g in _groups) g.Clear(); foreach (var l in _ai) l.Clear(); Reset?.Invoke(); }

    // ---- the thread ----

    /// <summary>The thread still has something to do.</summary>
    public bool IsBusy => _messages.Count != 0;
    /// <summary>threadMain_ (0x71008c38f0), for all messages.</summary>
    public void RunThread() { while (_messages.Count != 0) RunOne(); }
    internal void RunOne()
    {
        var m = _messages.Dequeue(); Flags |= PlacementFlags.IsWorking;
        if (m == Message.Search) Search(); else if (m == Message.Delete) Delete(); else Render();
        Flags &= ~PlacementFlags.IsWorking;
    }
    private void Delete() { Flags = Flags & ~(PlacementFlags.DeleteSent | PlacementFlags.IsDeleting) | PlacementFlags.IsDeleting; if (_pre.ProcessDeletions(false)) Flags |= PlacementFlags.CollectWanted; Flags &= ~PlacementFlags.IsDeleting; }
    private void Render()
    {
        Flags = Flags & ~PlacementFlags.RenderSent | PlacementFlags.IsRendering; if (State == 4) State = 5;
        foreach (var p in Found.Actors) if (p.Has(PreActorFlags.HasRenderer)) ShowModel(p, false);
        for (int i = 0; i < 16; i++) if (Renderer?.Process(Found) != false) break;      // the exe waits a bit longer after each time
        if (State == 5) State = 6; Flags &= ~PlacementFlags.IsRendering;
    }
    private void Search()
    {
        if (Is(PlacementFlags.ForbidCount)) { Flags = Flags & ~PlacementFlags.SearchSent | PlacementFlags.SearchWanted; return; }
        Flags = Flags & ~PlacementFlags.SearchSent | PlacementFlags.IsSearching; bool first = FirstSearch == 1; if (Take(PlacementFlags.ResetWanted)) Forget();
        bool begins = State == 1; if (begins) State = 2;
        if (Take(PlacementFlags.CollectWanted)) { Flags |= PlacementFlags.IsCollecting; Traverser.Clear(); _pre.Collect(Traverser, _judge); Flags &= ~PlacementFlags.IsCollecting; }
        if (begins) Judge(); Judge(); foreach (var p in Found.Actors) Make(p);
        if (OnUpdateQueue != null) OnUpdateQueue(); else _actors.Processes.Requests.Update();
        if (Renderer?.Process(Found) != false) { if (first && Renderer?.IsReady(Found) != false) FirstSearch = 2; } else Flags |= PlacementFlags.SearchWanted;
        Searched?.Invoke(Found); if (State == 2) State = 3; Flags &= ~PlacementFlags.IsSearching;
    }

    /// <summary>judgePreActors (0x71008c53e0): one search.</summary>
    private void Judge()
    {
        int next = 1 - _now, last = TraverseId, id = unchecked(last + 1); var to = _groups[next]; var ai = _ai[next]; to.Clear(); ai.Clear(); _judge.OnStartTraverse(id); _ring?.Clear();
        foreach (int cell in _cells) if (cell != -1) Traverser.Find(Radius, to, cell, _judge.GetTraverseState, Skips, 7, _ring);
        PreferPartners(to.Actors, _groupRoom);
        foreach (var p in to.Actors)
        {
            bool returns = p.TraverseId != id && p.TraverseId != last; if (_judge.ComesBack(p)) _pre.Clear(p, PreActorFlags.ActorDeleted);
            if (p.TraverseId != id) { if (p.TraverseId != last) _pre.Clear(p, PreActorFlags.ActorDeleted); p.TraverseId = id; }       // it was away in between
            if (p.PresenceFlag != 0 && !p.Has(PreActorFlags.HasRenderer) && p.Has(PreActorFlags.IsNotTurnToActor)) p.JudgePresence(_actors);
            if (p.Has(PreActorFlags.HasRenderer)) ShowModel(p, returns);
            if (_aiRoom != 0 && p.AIGroup is { } g && g.TraverseId != id) { g.TraverseId = id; if (ai.Count < _aiRoom) ai.Add(g.Id); }
        }
        ai.Sort(); _judge.OnEndTraverse(); TraverseId = id; _now = next;
    }

    // The model of an actor that has a far one as its "Reference" is drawn with that one
    private void ShowModel(PreActor p, bool returns)
    {
        var far = p.GetReference(true); if (!_judge.ShowsModel(far != null && _pre.UsesPartner(p) ? far : p)) { p.Flags &= ~PreActorFlags.IsDrawn; return; }
        if (((uint)p.Flags & 0x803681) != 0x3000 || returns) p.ModelAlpha = far != null && ((uint)far.Flags & 0x803681) == 0x3000 || Renderer?.WasDrawn(p) == true || _pre.StartsVisible.Contains(p.Info) ? (byte)255 : (byte)0;
        p.Flags |= PreActorFlags.IsDrawn;
    }
    // Instead of a far actor, the one that it stands for is there
    private void PreferPartners(List<PreActor> list, int room)
    {
        if (_pre.PartnerMode == 0) return; int end = list.Count;
        for (int i = 0; i < end; i++)
        {
            var p = list[i]; if ((p.Info.Flags & MSysROMSharp.Actor.ActorInfoFlags.IsFarActor) == 0 || p.GetReference(false) is not { } near || !_pre.UsesPartner(near)) continue; int at = list.IndexOf(near);
            if (at < 0) { list[i] = near; if (list.Count < room) list.Add(p); }
            else if (at > i) { (list[i], list[at]) = (list[at], list[i]); end--; (list[at], list[end]) = (list[end], list[at]); }
        }
    }

    // In the thread, for each that was found: it gets its actor, or all of its group do
    private void Make(PreActor p)
    {
        p.Flags |= PreActorFlags.IsLookedAt; var flags = Flags; bool together = (flags & PlacementFlags.Together) != 0; TurnToActorResult? r;
        if (!p.Has(PreActorFlags.IsNotTurnToActor) && (!p.Has(PreActorFlags.UsesPlacement) || _judge.IsWanted(p)) && ((r = PreActorMgr.Check(p)) == null || (flags & PlacementFlags.AlsoWithActor) != 0 && r is (TurnToActorResult.HasActor or TurnToActorResult.Busy)))
        {
            if (p.Simultaneous is not { } g) _pre.Turn(p, together);
            else if (g.Members.Count == 0) g.IsNew = false;
            else
            {
                bool any = false;
                foreach (var m in g.Members) { if (m.ActorMark != 0) any = true; if (m.TraverseId != TraverseId || ((uint)m.Flags & 0xa48601) == 0 && m.Has(PreActorFlags.ActorDeleted)) _pre.Clear(m, PreActorFlags.ActorDeleted); }
                if (!any) { g.IsNew = false; foreach (var m in g.Members) _pre.Turn(m, together); }
            }
        }
        p.Flags &= ~PreActorFlags.IsLookedAt;
    }
}
