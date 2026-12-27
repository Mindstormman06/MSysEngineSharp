using System.Numerics;

namespace MSysEngineSharp.Actors;

/// <summary>What a PreActor can be found for (the bits of +0x94, and the three lists of a <see cref="TraverseGroup"/>).</summary>
public enum TraverseKind { /// <summary>To get an actor.</summary>
    Actor = 0, /// <summary>To be drawn by the renderer of the forests.</summary>
    Forest = 1, /// <summary>The game waits for it when it loads (tag TraverseForLoadingPause).</summary>
    LoadingPause = 2 }

/// <summary>What the search asks about each PreActor (vfunc +0x30 of the presence judge).</summary>
public enum TraverseState { /// <summary>It is near enough.</summary>
    Near = 0, /// <summary>Not for this kind.</summary>
    Far = 1, /// <summary>Not at all.</summary>
    None = 2 }

/// <summary>What was found around the positions: one list for each <see cref="TraverseKind"/>.</summary>
public sealed class TraverseGroup
{
    private readonly List<PreActor>[] _lists = [[], [], []]; private readonly int[] _room;
    internal TraverseGroup(IReadOnlyList<int> room) => _room = [.. Enumerable.Range(0, 3).Select(i => room[i < room.Count ? i : 0])];
    public IReadOnlyList<PreActor> this[TraverseKind kind] => _lists[(int)kind];
    internal List<PreActor> Actors => _lists[0];
    internal void Add(int kind, PreActor p) { if (_lists[kind].Count < _room[kind]) _lists[kind].Add(p); }
    internal void Clear() { foreach (var l in _lists) l.Clear(); }
}

/// <summary>
/// The map as grids of squares (engine::actor::PlacementTraverser). Level 0 is one square as big as the map; each level after it has squares half as big. A PreActor is
/// in the level whose squares fit how far away it matters, so a search has to look at few squares only.
/// </summary>
public sealed class PlacementTraverser
{
    private readonly record struct Level(int MinX, int MinZ, int CountX, int CountZ, int Size, int Base)
    {
        // convert to int as the console does, then clamp
        public int X(float x) => Clamp((x - MinX) / (uint)Size, CountX); public int Z(float z) => Clamp((z - MinZ) / (uint)Size, CountZ);
        public static int Clamp(float v, int count) { if (count == 0) return 0; int i = ToInt(v); return i < 0 ? 0 : Math.Min(i, count - 1); }
    }
    private readonly Level[] _levels; private readonly int[] _cells, _next; private readonly PreActor?[] _nodes; private int _free; private readonly HashSet<uint>? _skip;

    public int MinX { get; } public int MinZ { get; } public int MaxX { get; } public int MaxZ { get; }
    public int LevelCount => _levels.Length;
    public int CellCount => _cells.Length;
    /// <summary>How far to each side a level reaches, for whoever wants to see it.</summary>
    public (int MinX, int MinZ, int CountX, int CountZ, int Size, int Base) this[int level] { get { var l = _levels[level]; return (l.MinX, l.MinZ, l.CountX, l.CountZ, l.Size, l.Base); } }

    /// <summary>initialize (0x7101167854).</summary>
    /// <param name="smallest">The size of the smallest squares.</param><param name="nodes">How many PreActors there is room for.</param><param name="skip">+0x48: names (murmur3) that are never found.</param>
    public PlacementTraverser(int minX, int minZ, int maxX, int maxZ, int smallest, int nodes, IEnumerable<uint>? skip = null)
    {
        (MinX, MinZ, MaxX, MaxZ) = (minX, minZ, maxX, maxZ); _skip = skip?.ToHashSet();
        uint larger = (uint)Math.Max(maxX - minX, maxZ - minZ), size = (uint)smallest; int n = 0; while (size < larger) { size <<= 1; n++; }
        _levels = new Level[n + 1]; int s = smallest;
        for (int i = n; i >= 1; i--, s <<= 1) { var (x, cx) = Side(minX, maxX, s); var (z, cz) = Side(minZ, maxZ, s); _levels[i] = new(x, z, cx, cz, s, 0); }
        _levels[0] = new(n > 0 ? _levels[1].MinX : 0, n > 0 ? _levels[1].MinZ : 0, 1, 1, s, 0);
        int at = 0; for (int i = 0; i <= n; i++) { _levels[i] = _levels[i] with { Base = at }; at += _levels[i].CountX * _levels[i].CountZ; }
        _cells = new int[at]; _next = new int[nodes]; _nodes = new PreActor?[nodes]; Clear();
        static (int, int) Side(int min, int max, int s) { int to = ((max >= 0 ? s - 1 : 1 - s) + max) / s * s, from = Math.Min(min / s * s, to); return (from, (to - from) / s); }
    }

    /// <summary>All squares are empty again.</summary>
    internal void Clear() { Array.Fill(_cells, -1); Array.Clear(_nodes); for (int i = 0; i < _next.Length; i++) _next[i] = i + 1 < _next.Length ? i + 1 : -1; _free = _next.Length == 0 ? -1 : 0; }

    /// <summary>The console's float to int: what does not fit becomes the largest number, and NaN 0.</summary>
    internal static int ToInt(float v) => float.IsNaN(v) ? 0 : v >= 2147483648f ? int.MaxValue : v <= -2147483648f ? int.MinValue : (int)v;

    private int LevelFor(float radius)
    {
        if (radius < 0 || (uint)_levels[0].Size <= radius) return 0;
        int bits = 32 - BitOperations.LeadingZeroCount((uint)ToInt((radius + radius) / (uint)_levels[^1].Size)), last = _levels.Length - 1; return bits <= last ? last - bits : 0;
    }

    /// <summary>registerActor (0x7102459cb4). With a radius of 0 it is never found.</summary>
    internal void Register(PreActor p, float radius)
    {
        if (radius == 0) { p.TraverseLevel = 0xff; return; }
        if (_free < 0) throw new InvalidOperationException("The placement has no room for more PreActors; the game would crash here.");
        int node = _free; _free = _next[node]; int level = LevelFor(radius); p.TraverseLevel = (byte)level; ref readonly var l = ref _levels[level]; int cell = l.Base + l.X(p.Transform.Position.X) + l.Z(p.Transform.Position.Z) * l.CountX;
        _nodes[node] = p; _next[node] = _cells[cell]; _cells[cell] = node;
    }

    /// <summary>The smallest square with this place.</summary>
    public int CellAt(Vector3 position) { ref readonly var l = ref _levels[^1]; return l.Base + l.X(position.X) + l.Z(position.Z) * l.CountX; }

    /// <summary>judgePreActorsForTraverse (0x71008c5ea4): all that is around one square.</summary>
    /// <param name="ring">Squares that were looked at for another position already; null if there is only one.</param>
    internal void Find(float radius, TraverseGroup to, int cell, Func<PreActor, TraverseKind, TraverseState> judge, Func<PreActor, bool>? skip, uint kinds, CellRing? ring)
    {
        int level = 0; while (level < _levels.Length - 1 && _levels[level].Base < cell) level++;       // right for the smallest squares, and the exe only asks for those
        ref readonly var own = ref _levels[level]; int at = cell - own.Base, cx = own.CountX == 0 ? 0 : at % own.CountX, cz = own.CountX == 0 ? 0 : at / own.CountX;
        float wide = own.Size, left = own.Size * cx, near = own.Size * cz; float x0 = left + own.MinX - radius, z0 = near + own.MinZ - radius, x1 = wide + left + own.MinX + radius, z1 = wide + near + own.MinZ + radius;
        x0 = Math.Clamp(x0, MinX, MaxX); x1 = Math.Clamp(x1, MinX, MaxX); z0 = Math.Clamp(z0, MinZ, MaxZ); z1 = Math.Clamp(z1, MinZ, MaxZ);
        for (int i = 0; i <= level; i++)
        {
            var l = _levels[i]; float half = l.Size * 0.5f, size = l.Size;
            int ax = Level.Clamp((x0 - l.MinX - half) / size, l.CountX), az = Level.Clamp((z0 - l.MinZ - half) / size, l.CountZ), bx = Level.Clamp((half + (x1 - l.MinX)) / size, l.CountX), bz = Level.Clamp((half + (z1 - l.MinZ)) / size, l.CountZ);
            for (int z = az; z <= bz; z++) for (int x = ax; x <= bx; x++) { int c = l.Base + z * l.CountX + x; if (ring?.Visit(c) == false) continue; for (int n = _cells[c]; n >= 0; n = _next[n]) Look(_nodes[n]!, to, judge, skip, kinds); }
        }
    }
    private void Look(PreActor p, TraverseGroup to, Func<PreActor, TraverseKind, TraverseState> judge, Func<PreActor, bool>? skip, uint kinds)
    {
        if (p.Has(PreActorFlags.IsTakenOver) || skip?.Invoke(p) == true) return;
        for (int k = 0; k < 3; k++)
        {
            if ((kinds >> k & 1) == 0 || (p.TraverseKinds >> k & 1) == 0) continue; if (_skip?.Contains(p.NameHash) == true) return;
            var s = judge(p, (TraverseKind)k); if (s == TraverseState.Near) to.Add(k, p); else if (s == TraverseState.None) return;
        }
    }
}

/// <summary>+0x100 of the PlacementMgr: the squares looked at in this search.</summary>
internal sealed class CellRing(int room) { private readonly HashSet<int> _cells = []; public void Clear() => _cells.Clear(); public bool Visit(int cell) { if (_cells.Contains(cell)) return false; if (_cells.Count < room) _cells.Add(cell); return true; } }
