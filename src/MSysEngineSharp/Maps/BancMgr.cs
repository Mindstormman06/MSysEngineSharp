using System.Numerics;
using MSysROMSharp;
using MSysROMSharp.Actor;
using MSysROMSharp.Banc;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Processes;

namespace MSysEngineSharp.Maps;

/// <summary>
/// Loads map files, makes PreActors of what is in them, and takes both away again (engine::banc::BancModule). Who uses it says which map goes where: <see cref="Request"/>, <see cref="Unload"/>.
/// <see cref="Calc"/> runs once in a frame. The exe has a thread that builds; here it does its work in <see cref="RunThread"/>, between two frames.
/// </summary>
public sealed class BancMgr
{
    private enum Message { Build, Unload }
    private const int Free = -2, Shared = -1;       // what the table of the sets has besides the numbers of entities
    private readonly ActorMgr _actors; private readonly BancEntity[] _entities; private readonly int[] _sets; private readonly Queue<Message> _messages = []; private int _retry; private Action? _unload;

    /// <summary>prepare_ (0x71012c4630).</summary>
    /// <param name="actors">Whose PreActors they become.</param><param name="files">Where the files come from.</param>
    /// <param name="entities">+8 of the settings: how many maps there is room for.</param><param name="sets">+0xc: how many sets there are.</param>
    public BancMgr(ActorMgr actors, IMapFiles files, int entities = 1011, int sets = 56) { _actors = actors; Files = files; _entities = [.. Enumerable.Range(0, entities).Select(i => new BancEntity(i))]; _sets = [.. Enumerable.Repeat(Free, sets)]; }

    public IMapFiles Files { get; }
    public IMapGame? Game { get; set; }
    public IReadOnlyList<BancEntity> Entities => _entities;
    /// <summary>The exe takes the first one for a number that is too high.</summary>
    public BancEntity this[int index] => _entities[(uint)index < _entities.Length ? index : 0];
    /// <summary>+0x158: which map has each set. -1: one that is shared. -2: none.</summary>
    public IReadOnlyList<int> Sets => _sets;
    /// <summary>+0x1a8: once a map was built, this is the place around which things are looked for, and then it is forgotten.</summary>
    public Vector3? NextPosition { get; set; }
    /// <summary>Tells <see cref="NextPosition"/> to who knows the positions (+0x20 of the object at +0x90 of the ActorMgr's judge).</summary>
    public Action<Vector3>? SetPosition { get; set; }
    /// <summary>+0x250, bit 3: what <see cref="RequestUnload"/> asked for is done.</summary>
    public bool IsUnloadDone { get; private set; } = true;
    /// <summary>How many frames the thread waits when there is no free set. In the exe it is a second.</summary>
    public int RetryFrames { get; init; } = 30;
    /// <summary>The thread still has something to do.</summary>
    public bool IsThreadBusy => _messages.Count != 0;
    private PlacementMgr? Around => _actors.Around;
    internal IEnumerable<string> Messages => _messages.Select(m => m == Message.Build ? "build" : "unload");

    // ---- asking for maps ----

    /// <summary>getBuildingStatusAsync (0x71013e614c). 1: a map is on the way, in or out. 2: none is, and there are some. 0: there are none.</summary>
    public int Status => _entities.Any(e => e.IsBusy) ? 1 : _entities.Any(e => e.IsBound) ? 2 : 0;
    /// <summary>getPreActorSetIndexByBcettIndex (0x7101955f14). <see cref="BancEntity.NoSet"/>: the map is not there. While it is on the way, in or out, the exe says 0.</summary>
    public int GetSet(int entity) => this[entity] is var e && e.IsBusy ? 0 : e.IsBound ? e.Set : BancEntity.NoSet;
    /// <summary>getPreActor (0x7100f040b4): an actor of a map by the number that the map gives it. Null also while the map is on the way.</summary>
    public PreActor? GetPreActor(int entity, ulong hash) => this[entity] is { IsBusy: false } e && e.Actors.GetValueOrDefault(hash) is { } p && p.Has(PreActorFlags.IsMade) ? p : null;

    /// <summary>findFreeBancEntity (0x7100b1b104). -1: all are taken.</summary>
    public int FindFree() => Array.FindIndex(_entities, e => e.IsFree);

    /// <summary>requestLoadBancEntity (0x7100b1f974, 0x7100b1b018): a map with a set of its own, which it takes when it is built.</summary>
    /// <param name="entity">Which place. -1: any that is free.</param><param name="path">Of the map.</param><param name="kind">Which sets it can have.</param><param name="transform">Where it stands.</param>
    /// <returns>The place. -1: it is not free.</returns>
    public int Request(int entity, string path, int kind = 0, Matrix34? transform = null) => Load(entity, path, transform, false, e => e.Kind = kind);
    /// <summary>tryRequestLoadBancEntity (0x71019571d8, 0x71019572b0): a map that shares a set.</summary>
    /// <param name="entity">Which place. -1: any that is free.</param><param name="path">Of the map.</param><param name="set">The set that it shares.</param><param name="onlyGroups">No actors yet, see <see cref="AddActors"/>.</param><param name="transform">Where it stands.</param>
    public int RequestShared(int entity, string path, int set, bool onlyGroups = false, Matrix34? transform = null) => Load(entity, path, transform, onlyGroups, e => { e.IsFixed = true; e.Set = set; });

    // requestLoadBancEntityImpl (0x7100b1ad9c)
    private int Load(int entity, string path, Matrix34? transform, bool onlyGroups, Action<BancEntity> set)
    {
        if (entity == -1 && (entity = FindFree()) == -1) return -1; var e = this[entity]; if (e.State != MapState.Ready || e.IsBound || !Files.Begin(e)) return -1;
        e.IsBound = true; e.Path = path; e.State = MapState.Loading; e.IsFixed = false; set(e); e.OnlyGroups = onlyGroups; e.Transform = transform; return entity;
    }

    /// <summary>0x71024612c8: a map that was loaded without its actors gets them. True also if it has them already.</summary>
    public bool AddActors(int entity) { var e = this[entity]; if (!e.IsLoaded) return false; if (!e.OnlyGroups) return true; e.OnlyGroups = false; e.State = MapState.Loading; return true; }

    /// <summary>
    /// unloadBancEntity (0x7100b1dcb4), and with another reason invalidateBancEntity (0x7100b1e300): takes a map away that has a set of its own. That takes some frames.
    /// </summary>
    /// <param name="entity">Which one.</param><param name="reason">What happens to its actors, see <see cref="JudgeActors"/>.</param>
    /// <returns>True: it is gone. False: not yet, or not now.</returns>
    public bool Unload(int entity, int reason = 2)
    {
        var e = this[entity]; if (e.IsFixed) return false;
        if (e.State is MapState.Loading or MapState.ToBuild) { e.Destroy(); return true; }
        if (e.State != MapState.Ready) return false; if (e.Set == BancEntity.NoSet) { e.Destroy(); return true; }
        e.State = MapState.Unloading; _actors.PreActors.Invalidate(e.Set); if (Around is { } p) p.Flags |= PlacementFlags.CollectWanted | PlacementFlags.SearchWanted; e.Reason = reason; e.Step = 1; return false;
    }

    /// <summary>requestUnloadBanc (0x71019598d0): the thread runs this, which gives back maps with <see cref="DestroyOwn"/> and <see cref="DestroyShared"/>. False: the last one is not done yet.</summary>
    public bool RequestUnload(Action unload) { if (!IsUnloadDone) return false; IsUnloadDone = false; _unload = unload; _messages.Enqueue(Message.Unload); return true; }

    // ---- once in a frame ----

    /// <summary>calc_ (0x7102460bcc).</summary>
    public void Calc()
    {
        bool changed = false;
        foreach (var e in _entities)
        {
            if (e.State == MapState.Loading)
            {
                if (e.Loaded == null) switch (Files.Poll(e, out e.Loaded)) { case MapFileState.Pending: continue; case MapFileState.Missing: e.State = MapState.Ready; continue; }
                e.State = MapState.ToBuild; changed = true;
            }
            else if (e.State == MapState.Unloading && !e.IsFixed) changed |= CalcUnload(e);
        }
        if (changed && !(_messages.TryPeek(out var first) && first == Message.Build)) _messages.Enqueue(Message.Build);
    }

    // calcBancEntityPreDestroy (0x7102460f4c). True: the thread is needed
    private bool CalcUnload(BancEntity e)
    {
        if (Around is not { } around) return false; var pre = _actors.PreActors;
        switch (e.Step)
        {
            case 0: e.Destroy(); break;
            case 1: if (((uint)around.Flags & 0xc000) != 0) break; JudgeActors(e.Set, e.Reason); _actors.Processes.Requests.CancelMap(e.Set); e.Step = 2; break;
            case 2:
                if (pre.HasReferences(e.Set)) break; pre.RequestDelete(e.Set, true); around.Flags |= PlacementFlags.DeleteWanted; SetOwner(e.Set, Free); e.Step = 3; return true;
            case 4: if (pre.FinishDelete(e.Set)) e.Step = 5; break;
            case 5: e.Destroy(); break;
        }
        return false;
    }
    private void SetOwner(int set, int to) => _sets[(uint)set < _sets.Length ? set : 0] = to;

    internal Action<int, int>? Judged;
    /// <summary>JudgeActorForBancEntity (0x7102461860): the actors of a set go.</summary>
    /// <param name="set">Whose actors.</param><param name="reason">0: all of them. 1: those stay that can go on without the map. 2: of these, only those that are not where they belong.</param>
    internal void JudgeActors(int set, int reason)
    {
        Judged?.Invoke(set, reason);
        foreach (var a in _actors.Processes.All.OfType<ActorBase>().ToArray())
        {
            if (a.State is < ProcessState.Initialized or > ProcessState.Sleep || a.PreActor is not { } p || p.Index != set) continue;
            if ((reason == 1 || reason == 2 && a.IsAwayFromHome) && PreActorMgr.CanTurnDynamic(p) && a.TurnDynamic()) continue; a.RequestDelete(6);
        }
    }

    // ---- the thread ----

    /// <summary>threadMain_ (0x7100b84e38), for all messages.</summary>
    public void RunThread()
    {
        if (_messages.Count == 0 && _retry > 0 && --_retry == 0) _messages.Enqueue(Message.Build);
        while (_messages.TryDequeue(out var m)) { _retry = 0; if (m == Message.Build) while (Build()) { } else { _unload?.Invoke(); _unload = null; IsUnloadDone = true; } }
    }

    // One pass. True: another one is needed at once
    private bool Build()
    {
        bool any = false, again = false, full = false, search = false; var pre = _actors.PreActors; List<BancEntity> built = [];
        foreach (var e in _entities)
        {
            if (e.State == MapState.ToBuild)
            {
                e.State = MapState.Building;
                if (!e.IsFixed) { if (e.Set == BancEntity.NoSet) { if (pre.Take(e.Kind) is not { } s) { e.State = MapState.ToBuild; full = true; continue; } e.Set = s.Index; SetOwner(s.Index, e.Index); } }
                else if (_sets[(uint)e.Set < _sets.Length ? e.Set : 0] != Shared) { pre.Take(pre.Find(e.Set)!); SetOwner(e.Set, Shared); }
                if (e.Loaded == null) { e.State = MapState.Ready; continue; } e.File = e.Loaded;
                if (!e.OnlyGroups && !MakeActors(e)) { e.State = MapState.ToBuild; again = true; continue; }
                any = true; built.Add(e); if (pre.Find(e.Set) is not { } set || (set.Flags & PreActorSetFlags.NotSearched) == 0) search = true;
            }
            else if (e.Step == 3) { pre.Groups.Clear(e.Set); e.Step = 4; }
        }
        if (any)
        {
            if (NextPosition is { } at) { SetPosition?.Invoke(at); NextPosition = null; }
            if (search && Around is { } p) p.Flags |= PlacementFlags.CollectWanted | PlacementFlags.SearchWanted;
            foreach (var e in _entities) if (e.State == MapState.Building) e.State = MapState.Ready; foreach (var e in built) Game?.OnBuilt(e);
        }
        if (!again && full) _retry = RetryFrames; return again;
    }

    // initializeMapUnits (0x7100b85d98). False: only its AI groups were made, the rest comes in the next pass
    private bool MakeActors(BancEntity e)
    {
        var file = e.File!; var pre = _actors.PreActors; var groups = pre.Groups;
        if (e.AIGroups.First < 0 && file.AIGroups.Count != 0)
        {
            int first = -1, end = -1;
            foreach (var g in file.AIGroups) { if (groups.Create(e.Set, i => Game?.CreateGroup(e, g, i) ?? new(e.Set, i) { Hash = g.Hash }) is not { } made) { _actors.System.StandIns.Report("maps: more AI groups than there is room for"); break; } if (first < 0) first = made.Index; end = made.Index + 1; }
            if (first >= 0) { e.AIGroups = (first, end); return false; }
        }
        if (pre.Find(e.Set) is not { } set) return true; var of = new Dictionary<BancActor, PreActor>(ReferenceEqualityComparer.Instance); int begin = set.Actors.Count;
        foreach (var a in file.Actors)
        {
            var p = pre.Create(set, a.Info, p => { p.Hash = a.Hash; p.InstanceName = a.Name; p.Transform = ToTransform(a.Transform); p.Scale = a.Scale; p.Dynamic = a.Dynamic; Place(p, a); Game?.Fill(e, a, p); }); if (p == null) continue; of[a] = p; e.Actors.TryAdd(a.Hash, p);
        }
        e.Range = set.Actors.Count > begin ? (begin, set.Actors.Count - 1) : (-1, -1);
        foreach (var g in file.SimultaneousGroups) { var m = Members(g); var made = new SimultaneousGroup(m) { CreatePriority = g.CreatePriority ?? ActorCreatePriority.Normal, HasAIGroup = g.HasAIGroup }; foreach (var p in m) p.Simultaneous = made; }
        foreach (var g in file.FarDeleteGroups) { var node = new FarDeleteNode(); foreach (var p in Members(g)) p.FarGroup = node; }
        foreach (var a in file.Actors) if (of.TryGetValue(a, out var p)) foreach (var l in a.Links) p.Link(l.Target != null && of.TryGetValue(l.Target, out var to) ? to : null, l.Name);
        for (int i = e.AIGroups.First; i >= 0 && i < e.AIGroups.End; i++)
        {
            var from = file.AIGroups[i - e.AIGroups.First]; var g = groups[e.Set][i]; g.Members = [.. from.References.Select(r => r.Actor != null && of.TryGetValue(r.Actor, out var p) ? p : null)]; foreach (var p in g.Members) if (p != null) p.AIGroup = g;
        }
        groups.Publish(e.Set); return true;
        List<PreActor> Members(BancActorGroup g) => [.. g.Members.Where(of.ContainsKey).Select(a => of[a])];
    }

    // the second half of 0x71024618fc
    private static void Place(PreActor p, BancActor a) { if ((p.Info.Flags & ActorInfoFlags.NoUseIActorPresenceJudgeIfBanc) == 0) p.Flags |= PreActorFlags.UsesPlacement; if (a.IsBakeable) p.Flags |= PreActorFlags.IsBakeable; }

    /// <summary>The same matrix in the form of the processes.</summary>
    public static Transform ToTransform(Matrix34 m) => new(m.M(0, 0), m.M(0, 1), m.M(0, 2), m.M(1, 0), m.M(1, 1), m.M(1, 2), m.M(2, 0), m.M(2, 1), m.M(2, 2), m.Translation);

    // ---- for a change of the whole map ----

    /// <summary>destroyBancEntities (0x710195d78c): gives back the maps with a set of their own right away.</summary>
    public void DestroyOwn(Func<BancEntity, bool>? which = null)
    {
        foreach (var e in _entities) if (!e.IsFixed && e.Set != BancEntity.NoSet && which?.Invoke(e) != false) { FreeSet(e.Set); e.Destroy(); }
        Finish();
    }
    /// <summary>0x710195d8ac and 0x710195d9cc: the same for those that share a set. Those with only groups may stay, but the set is empty then.</summary>
    public void DestroyShared(int set, Func<BancEntity, bool>? onlyGroups = null) { foreach (var e in _entities) if (e.IsFixed && e.Set == set && (!e.OnlyGroups || onlyGroups?.Invoke(e) != false)) e.Destroy(); FreeSet(set); Finish(); }
    /// <summary>destroyMap (0x7101156c2c): everything.</summary>
    public void DestroyAll()
    {
        foreach (var e in _entities) { if (!e.IsFixed && e.Set != BancEntity.NoSet) FreeSet(e.Set); e.Destroy(); } for (int i = 0; i < _sets.Length; i++) if (_sets[i] == Shared) FreeSet(i); Finish();
    }
    private void FreeSet(int set) { _actors.PreActors.RequestDelete(set, false); SetOwner(set, Free); _actors.PreActors.Groups.Clear(set); }
    private void Finish() { _actors.PreActors.ProcessDeletions(true); Around?.ResetFound(); }
}
