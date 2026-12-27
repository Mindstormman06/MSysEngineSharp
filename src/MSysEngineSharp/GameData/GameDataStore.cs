using MSysROMSharp.Byml;

namespace MSysEngineSharp.GameData;

/// <summary>The stores of the GameDataMgr, in its order. For the first 32, the number is also the place of the store's settings.</summary>
public enum GameDataType
{
    Bool, BoolArray, Int, IntArray, Float, FloatArray, Enum, EnumArray, Vector2, Vector2Array, Vector3, Vector3Array, String16, String16Array, String32, String32Array, String64, String64Array,
    Binary, BinaryArray, UInt, UIntArray, Int64, Int64Array, UInt64, UInt64Array, WString16, WString16Array, WString32, WString32Array, WString64, WString64Array, Struct, BoolExp, Bool64bitKey,
}

/// <summary>What became different in the last <see cref="GameDataMgr.Calc"/>. Index: -1 for a flag that is not an array, and for an array that was reset as a whole.</summary>
public readonly record struct GameDataChange(ulong Hash, int Index);

/// <summary>One flag of the file. The values are those of the last <see cref="GameDataMgr.Calc"/>.</summary>
public sealed class GameDataFlag<T>
{
    public ulong Hash { get; init; }
    /// <summary>+8, "ResetTypeValue": a bit for each kind of reset that gives the flag its start value back.</summary>
    public int ResetType { get; init; }
    /// <summary>"SaveFileIndex", into the "MetaData" of the file. Below 0: it is not saved.</summary>
    public int SaveFileIndex { get; init; }
    /// <summary>"OriginalSize": how many values one struct of an array of structs has. 1: the member is no array by itself.</summary>
    public int OriginalSize { get; init; } = 1;
    /// <summary>What a reset gives it. For an array that is the first start value, for all elements, even if the file has another one for each: so in the exe.</summary>
    public required T Default { get; init; }
    public required T[] Values { get; init; }
    /// <summary>How many bytes a binary can have.</summary>
    public int Room { get; init; }
    /// <summary>"Values" of an enum: hashes of the names that it can have.</summary>
    public uint[] Choices { get; init; } = [];
    /// <summary>"RawValues" of an enum: the names.</summary>
    public string[] ChoiceNames { get; init; } = [];
    /// <summary>+0xc: it was set since the last reset.</summary>
    public bool IsChanged { get; internal set; }
}

/// <summary>All flags of one type (gmd::SavableGameDataStore). A new value waits in a queue until <see cref="GameDataMgr.Calc"/>.</summary>
public abstract class GameDataStore(GameDataType type)
{
    public GameDataType Type { get; } = type;
    /// <summary>+0x60: the kinds of reset that would do something here.</summary>
    public int ResetMask { get; protected set; }
    /// <summary>+0x28: how many new values can wait. One more, and the game stops.</summary>
    public int Capacity { get; internal set; } = int.MaxValue;
    public abstract int Count { get; }
    /// <summary>All places of all flags.</summary>
    public abstract int ValueCount { get; }
    public abstract int PendingCount { get; }
    protected readonly List<GameDataChange> Log = [];
    /// <summary>What the last calc changed, in order.</summary>
    public IReadOnlyList<GameDataChange> Changes => Log;
    internal abstract void Calc(int reset);
}

/// <summary>What the types do differently: when two values are the same, what adding is, and whether an add would leave the range (then nothing happens).</summary>
public sealed class GameDataRules<T>
{
    /// <summary>A new value that is the same as the old one does nothing at all.</summary>
    public required Func<T, T, bool> Same { get; init; }
    /// <summary>null: the type cannot be added to.</summary>
    public Func<T, T, T>? Add { get; init; }
    public Func<T, T, bool> Overflows { get; init; } = (_, _) => false;
    /// <summary>What a queue keeps of a value: texts are cut to their length.</summary>
    public Func<T, T> Keep { get; init; } = v => v;
    /// <summary>What calc makes of a value of the queue when it goes into the flag.</summary>
    public Func<T, T> Take { get; init; } = v => v;
}

public sealed class GameDataStore<T>(GameDataType type, bool isArray, GameDataRules<T> rules) : GameDataStore(type)
{
    private readonly record struct Request(ulong Hash, int Index, T Value, bool IsAdd);
    private readonly Dictionary<ulong, GameDataFlag<T>> _byHash = []; private readonly List<GameDataFlag<T>> _flags = []; private readonly List<Request> _requests = [];

    public bool IsArray { get; } = isArray;
    public IReadOnlyList<GameDataFlag<T>> Flags => _flags;
    private GameDataFlag<T>[]? _order;
    /// <summary>The order in which a reset goes through the flags: that of the exe's hash map, which has twice as many places as there are flags; and the 64-bit keys are sorted.</summary>
    private GameDataFlag<T>[] InOrder()
    {
        if (Type == GameDataType.Bool64bitKey) return [.. _flags.OrderBy(f => f.Hash)];
        var places = new GameDataFlag<T>?[2 * _flags.Count];
        foreach (var f in _byHash.Values) { int at = (int)(f.Hash % (ulong)places.Length); while (places[at] is not null) at = at + 1 < places.Length ? at + 1 : 0; places[at] = f; }
        return [.. places.OfType<GameDataFlag<T>>()];
    }
    public override int Count => _flags.Count;
    public override int ValueCount => _flags.Sum(f => f.Values.Length);
    public override int PendingCount => _requests.Count;

    /// <summary>In a hash map the first flag with a hash stays, as in the exe.</summary>
    internal void Register(GameDataFlag<T> flag) { _flags.Add(flag); if (flag.Hash != 0) _byHash.TryAdd(flag.Hash, flag); }
    public GameDataFlag<T>? Find(ulong hash) => hash == 0 ? null : _byHash.GetValueOrDefault(hash);

    /// <summary>getFlag: the value of the last calc. An index outside of the array: there is none.</summary>
    public bool TryGet(ulong hash, int index, out T value)
    {
        if (Find(hash) is { } f && index >= 0 && index < f.Values.Length) { value = f.Values[index]; return true; }
        value = default!; return false;
    }
    /// <summary>getChangeRequestValue (+0x20 of the store): what the flag will be, or false if nothing waits for it.</summary>
    public bool TryGetPending(ulong hash, int index, out T value)
    {
        value = default!; if (hash == 0) return false;
        T sum = default!; bool adds = false;
        for (int k = _requests.Count - 1; k >= 0; k--)
        {
            var r = _requests[k]; if (r.Hash != hash || r.Index != index) continue;
            if (!r.IsAdd) { value = adds ? rules.Add!(r.Value, sum) : r.Value; return true; }
            sum = adds ? rules.Add!(r.Value, sum) : r.Value; adds = true;
        }
        if (!adds || Find(hash) is not { } f) return false;
        value = rules.Add!(f.Values[(uint)index < (uint)f.Values.Length ? index : 0], sum); return true;
    }
    public bool TryGetDirect(ulong hash, int index, out T value) => TryGetPending(hash, index, out value) || TryGet(hash, index, out value);

    /// <summary>setFlag: puts the value into the queue. false: there is no such flag, or no such place in the array.</summary>
    public bool Set(ulong hash, int index, T value) => Find(hash) is { } f && index >= 0 && index < f.Values.Length && Push(hash, index, value, false);
    /// <summary>addFlag: the exe does not look at the index here, and a place outside of the array is the first one.</summary>
    public bool Add(ulong hash, int index, T value) => rules.Add is not null && Push(hash, index, value, true);
    private bool Push(ulong hash, int index, T value, bool add)
    {
        if (Find(hash) is null) return false;
        if (_requests.Count >= Capacity) throw new InvalidOperationException($"More than {Capacity} new values of type {Type} in one frame. The game stops here (sead::system::Halt).");
        _requests.Add(new(hash, index, rules.Keep(value), add)); return true;
    }

    /// <summary>The part of GameDataMgr::calc (0x7100ee9704) for one store: first the resets, then the queue.</summary>
    internal override void Calc(int reset)
    {
        Log.Clear();
        if (reset != 0 && (ResetMask & reset) != 0)
        {
            foreach (var f in _order ??= InOrder())
            {
                if ((f.ResetType & reset) == 0 || !f.IsChanged) continue;
                Array.Fill(f.Values, f.Default);
                f.IsChanged = false; if (Type != GameDataType.Bool64bitKey) Log.Add(new(f.Hash, -1));
            }
            ResetMask ^= reset;                                                 // so in the exe: a kind of reset that no flag waited for is now waited for
        }
        foreach (var r in _requests)
        {
            var f = _byHash[r.Hash]; int at = (uint)r.Index < (uint)f.Values.Length ? r.Index : 0; var old = f.Values[at];
            if (!r.IsAdd) { if (rules.Same(old, r.Value)) continue; }
            else if (rules.Overflows(old, r.Value)) continue;
            if (r.Value is byte[] b && b.Length > f.Room) throw new InvalidOperationException($"{b.Length} bytes for the binary {f.Hash:x8}, which has room for {f.Room}. The game writes over what is behind it.");
            if (f.Choices.Length == 0 || r.Value is uint v && f.Choices.Contains(v)) { f.Values[at] = r.IsAdd ? rules.Add!(old, r.Value) : rules.Take(r.Value); f.IsChanged = true; }
            ResetMask |= f.ResetType; Log.Add(new(r.Hash, IsArray ? r.Index : -1));                 // an enum's unknown value changes nothing, but is noted
        }
        _requests.Clear();
    }
}
