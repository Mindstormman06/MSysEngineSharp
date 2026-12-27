using System.Numerics;
using MSysEngineSharp.Frame;
using MSysROMSharp.Byml;

namespace MSysEngineSharp.GameData;

/// <summary>gmd::StructHandle: a struct flag, and which one of an array of structs.</summary>
/// <param name="Struct">null: no struct.</param>
/// <param name="IsArray">+0xc: this struct, or one around it, is in an array. Its members are arrays then, and have <see cref="Index"/> as their place.</param>
public readonly record struct StructHandle(GameDataStruct? Struct, int Index, bool IsArray);

/// <summary>gmd::GameDataStruct: names for flags. "DefaultValue" has the hash of each member's name and of the flag that it is.</summary>
public sealed class GameDataStruct
{
    public uint Hash { get; init; }
    /// <summary>+0x18, "Size". 1 if the file has none: no array.</summary>
    public int Size { get; init; } = 1;
    public required IReadOnlyDictionary<uint, uint> Members { get; init; }
    /// <summary>StructHandle::getValueByHash (0x71008d55b0). 0: there is no such member.</summary>
    public uint this[uint member] => Members.GetValueOrDefault(member);
}

public enum BoolExpOp : byte { Bool, Enum, EnumValue, And, Or, Not, BoolArray = 8, EnumArray, BoolExp, EnumAfter, EnumBefore, EnumArrayAfter, EnumArrayBefore }
/// <summary>One step of an expression. The steps work on a pile of bools.</summary>
public readonly record struct BoolExpStep(BoolExpOp Op, uint Value, int Index);
/// <summary>gmd::GameDataBoolExp: a flag that is worked out from others. It has no value of its own.</summary>
public sealed record GameDataBoolExp(uint Hash, BoolExpStep[] Steps);

/// <summary>
/// gmd::GameDataMgr: everything that the game remembers, from GameData/GameDataList. New values wait until <see cref="Calc"/>, once a frame; until then only the "Direct" getters see them.
/// </summary>
public sealed class GameDataMgr
{
    /// <summary>The start of every type's place among the settings: how many new values can wait. -1: as many as there are values.</summary>
    private readonly GameDataStore?[] _stores = new GameDataStore?[33];
    private readonly Dictionary<uint, GameDataStruct> _structs = []; private readonly Dictionary<uint, GameDataBoolExp> _exps = [];

    private static GameDataRules<T> Plain<T>() where T : IEquatable<T> => new() { Same = (a, b) => a.Equals(b) };
    private static readonly GameDataRules<int> IntRules = new() { Same = (a, b) => a == b, Add = (a, b) => unchecked(a + b), Overflows = (a, b) => (long)a + b is > int.MaxValue or < int.MinValue };
    private static readonly GameDataRules<uint> UIntRules = new() { Same = (a, b) => a == b, Add = (a, b) => unchecked(a + b), Overflows = (a, b) => (ulong)a + b > uint.MaxValue };
    private static readonly GameDataRules<long> Int64Rules = new() { Same = (a, b) => a == b, Add = (a, b) => unchecked(a + b), Overflows = (a, b) => (Int128)a + b > long.MaxValue || (Int128)a + b < long.MinValue };
    private static readonly GameDataRules<ulong> UInt64Rules = new() { Same = (a, b) => a == b, Add = (a, b) => unchecked(a + b), Overflows = (a, b) => (UInt128)a + b > ulong.MaxValue };
    private static readonly GameDataRules<float> FloatRules = new() { Same = (a, b) => Fz.F(a) == Fz.F(b), Add = Plus };
    private static float Plus(float a, float b) => Fz.F(Fz.F(a) + Fz.F(b));
    /// <summary>sead's isWithin: a difference of up to 2^-23 is none.</summary>
    private static bool Near(float a, float b) => a - b is >= -1.1920929e-07f and <= 1.1920929e-07f;
    private static readonly GameDataRules<Vector2> Vector2Rules = new() { Same = (a, b) => Near(a.X, b.X) && Near(a.Y, b.Y), Add = (a, b) => new(Plus(a.X, b.X), Plus(a.Y, b.Y)) };
    private static readonly GameDataRules<Vector3> Vector3Rules = new() { Same = (a, b) => Near(a.X, b.X) && Near(a.Y, b.Y) && Near(a.Z, b.Z), Add = (a, b) => new(Plus(a.X, b.X), Plus(a.Y, b.Y), Plus(a.Z, b.Z)) };
    /// <summary>A binary has a fixed room (<see cref="GameDataFlag{T}.Room"/>) and a length. The queue has the caller's own bytes, not a copy: they are copied, and compared, in calc.</summary>
    private static readonly GameDataRules<byte[]> BinaryRules = new() { Same = (a, b) => a.AsSpan().SequenceEqual(b), Take = v => [.. v] };
    /// <summary>Texts are UTF-8 in 16, 32 or 64 bytes, and "W" ones UTF-16 in as many units, each with a 0 at the end.</summary>
    private static GameDataRules<string> Text(int size, bool wide) => new() { Same = (a, b) => a == b, Keep = v => Cut(v, size - 1, wide) };
    private static string Cut(string v, int max, bool wide)
    {
        if (wide) return v.Length <= max ? v : v[..max];
        var b = System.Text.Encoding.UTF8.GetBytes(v); return b.Length <= max ? v : System.Text.Encoding.UTF8.GetString(b, 0, max);
    }

    public IReadOnlyList<GameDataStore?> Stores => _stores;
    public IReadOnlyDictionary<uint, GameDataStruct> Structs => _structs;
    public IReadOnlyDictionary<uint, GameDataBoolExp> BoolExps => _exps;
    /// <summary>+0xcb8: the kinds of reset that the next <see cref="Calc"/> does.</summary>
    public int RequestedReset { get; private set; }

    /// <summary>initializeGameData (0x7100c3a62c).</summary>
    /// <param name="document">The list, GameData/GameDataList.Product.110.byml in the game.</param>
    /// <param name="capacity">How many new values can wait for a type, by its number; the 64-bit keys are number 32. -1 for as many as it has values, all places of its arrays counted; for the keys that is 1024.</param>
    public GameDataMgr(ByamlDocument document, Func<int, int>? capacity = null)
    {
        var data = document.Root["Data"];
        Load(data, GameDataType.Bool, Plain<bool>(), i => i.TryGetBool(out var v) ? v : null);
        Load(data, GameDataType.Int, IntRules, i => i.TryGetS32(out var v) ? v : null);
        Load(data, GameDataType.Float, FloatRules, i => i.TryGetFloat(out var v) ? v : null);
        Load(data, GameDataType.Enum, UIntRules, i => i.TryGetU32(out var v) ? v : null);
        Load(data, GameDataType.Vector2, Vector2Rules, i => new Vector2(At(i, 0), At(i, 1)));
        Load(data, GameDataType.Vector3, Vector3Rules, i => new Vector3(At(i, 0), At(i, 1), At(i, 2)));
        for (int k = 0, size = 16; k < 3; k++, size *= 2)
        {
            LoadTexts(data, GameDataType.String16 + 2 * k, Text(size, false)); LoadTexts(data, GameDataType.WString16 + 2 * k, Text(size, true));
        }
        Load(data, GameDataType.UInt, UIntRules, i => i.TryGetU64(out var v) ? (uint)v : null);                 // 64-bit numbers in the arrays
        Load(data, GameDataType.Int64, Int64Rules, i => i.TryGetU64(out var v) ? (long)v : null);
        Load(data, GameDataType.UInt64, UInt64Rules, i => i.TryGetU64(out var v) ? v : null);
        LoadBinaries(data, GameDataType.Binary); LoadBinaries(data, GameDataType.BinaryArray);
        LoadKeys(data); LoadStructs(data); LoadExps(data);
        if (capacity is not null) for (int k = 0; k < 33; k++) if (_stores[k] is { } s) { int c = capacity(k); s.Capacity = c >= 0 ? c : k == 32 ? 1024 : s.ValueCount; }

        static float At(ByamlIter i, int k) => i.TryGetFloatByIndex(k, out var v) ? v : 0;
    }

    private static GameDataFlag<T> Flag<T>(ByamlIter it, T first, T[] values, bool array = false, int room = 0)
    {
        it.TryGetU32ByKey("Hash", out uint hash); it.TryGetS32ByKey("ResetTypeValue", out int reset); it.TryGetS32ByKey("SaveFileIndex", out int save); it.TryGetU32ByKey("OriginalSize", out uint size);
        uint[] choices = []; string[] names = [];
        if (it.TryGetIterByKey("Values", out var c)) choices = [.. c.Elements().Select(e => { e.TryGetU64(out var v); return (uint)v; })];
        if (it.TryGetIterByKey("RawValues", out var n)) names = [.. n.Elements().Select(e => e.TryGetString(out var v) ? v : "")];
        return new() { Hash = hash, ResetType = reset, SaveFileIndex = save, OriginalSize = array ? (int)size : 1, Default = first, Values = values, Room = room, Choices = choices, ChoiceNames = names };
    }
    private void Load<T>(ByamlIter data, GameDataType type, GameDataRules<T> rules, Func<ByamlIter, T?> read) where T : struct => LoadPair(data, type, rules, i => read(i) is { } v ? (true, v) : (false, default));
    private void LoadTexts(ByamlIter data, GameDataType type, GameDataRules<string> rules) => LoadPair(data, type, rules, i => i.TryGetString(out var v) ? (true, rules.Keep(v)) : (false, ""));
    private void LoadPair<T>(ByamlIter data, GameDataType type, GameDataRules<T> rules, Func<ByamlIter, (bool, T)> read)
    {
        var one = new GameDataStore<T>(type, false, rules); var many = new GameDataStore<T>(type + 1, true, rules); _stores[(int)type] = one; _stores[(int)type + 1] = many;
        if (data.TryGetIterByKey(type.ToString(), out var list)) foreach (var it in list.Elements()) { var v = read(it["DefaultValue"]).Item2; one.Register(Flag(it, v, [v])); }
        if (data.TryGetIterByKey(type + "Array", out list)) foreach (var it in list.Elements())
        {
            var d = it["DefaultValue"]; T[] values;
            if (it.TryGetU32ByKey("Size", out uint size)) { values = new T[size]; Array.Fill(values, read(d).Item2); }                // an enum's: one start value and a size
            else { values = new T[d.Size]; T last = read(default).Item2; for (int k = 0; k < values.Length; k++) { var (ok, v) = read(d[k]); values[k] = last = ok ? v : last; } if (type is GameDataType.Vector2 or GameDataType.Vector3) Array.Fill(values, values.FirstOrDefault()); }           // so in the exe: the first of the list for all places
            many.Register(Flag(it, values.Length > 0 ? values[0] : read(default).Item2, values, true));
        }
    }
    /// <summary>"DefaultValue" of a binary is its room. It starts with a length of 0.</summary>
    private void LoadBinaries(ByamlIter data, GameDataType type)
    {
        bool array = type == GameDataType.BinaryArray; var s = new GameDataStore<byte[]>(type, array, BinaryRules); _stores[(int)type] = s;
        if (!data.TryGetIterByKey(type.ToString(), out var list)) return;
        foreach (var it in list.Elements())
        {
            it.TryGetU32ByKey("DefaultValue", out uint bytes); uint n = 1; if (array) it.TryGetU32ByKey("ArraySize", out n);
            s.Register(Flag<byte[]>(it, [], [.. Enumerable.Range(0, (int)n).Select(_ => Array.Empty<byte>())], array, (int)bytes));
        }
    }
    private void LoadKeys(ByamlIter data)
    {
        var s = new GameDataStore<bool>(GameDataType.Bool64bitKey, false, Plain<bool>()); _stores[32] = s;
        if (!data.TryGetIterByKey("Bool64bitKey", out var list)) return;
        foreach (var it in list.Elements())
        {
            it.TryGetU64ByKey("Hash", out ulong hash); it.TryGetS32ByKey("ResetTypeValue", out int reset); it.TryGetS32ByKey("SaveFileIndex", out int save);
            s.Register(new() { Hash = hash, ResetType = reset, SaveFileIndex = save, Default = false, Values = [false] });
        }
    }
    private void LoadStructs(ByamlIter data)
    {
        if (!data.TryGetIterByKey("Struct", out var list)) return;
        foreach (var it in list.Elements())
        {
            it.TryGetU32ByKey("Hash", out uint hash); if (!it.TryGetU32ByKey("Size", out uint size)) size = 1; var members = new Dictionary<uint, uint>();
            foreach (var m in it["DefaultValue"].Elements()) { m.TryGetU32ByKey("Hash", out uint name); m.TryGetU32ByKey("Value", out uint flag); if (name != 0) members.TryAdd(name, flag); }
            _structs.TryAdd(hash, new() { Hash = hash, Size = (int)size, Members = members });
        }
    }
    private void LoadExps(ByamlIter data)
    {
        if (!data.TryGetIterByKey("BoolExp", out var list)) return;
        foreach (var it in list.Elements())
        {
            it.TryGetU32ByKey("Hash", out uint hash);
            _exps.TryAdd(hash, new(hash, [.. it["Values"].Elements().Select(e =>
            {
                e.TryGetU64ByIndex(0, out ulong op); ulong value = 0, index = 0; bool plain = (byte)op is 3 or 4 or 5;
                if (!plain) e.TryGetU64ByIndex(1, out value); if ((byte)op is 8 or 9 or 13 or 14) e.TryGetU64ByIndex(2, out index);
                return new BoolExpStep((BoolExpOp)(byte)op, (uint)value, (int)index);
            })]));
        }
    }

    public GameDataStore<T> Store<T>(GameDataType type) => (GameDataStore<T>)_stores[type == GameDataType.Bool64bitKey ? 32 : (int)type]!;

    // ---- one flag. The type is the one without "Array". Without an index the flags that are no arrays are looked at first, then the first place of the arrays; with an index the arrays are first, and the index does not matter for the others.
    public bool TryGet<T>(GameDataType type, uint hash, out T value) => Store<T>(type).TryGet(hash, 0, out value) || Store<T>(type + 1).TryGet(hash, 0, out value);
    public bool TryGet<T>(GameDataType type, uint hash, int index, out T value) => Store<T>(type + 1).TryGet(hash, index, out value) || Store<T>(type).TryGet(hash, 0, out value);
    /// <summary>The "Direct" getters: with what waits for the next <see cref="Calc"/>.</summary>
    public bool TryGetDirect<T>(GameDataType type, uint hash, out T value) => Store<T>(type).TryGetDirect(hash, 0, out value) || Store<T>(type + 1).TryGetDirect(hash, 0, out value);
    public bool TryGetDirect<T>(GameDataType type, uint hash, int index, out T value) => Store<T>(type + 1).TryGetDirect(hash, index, out value) || Store<T>(type).TryGetDirect(hash, 0, out value);
    public bool Set<T>(GameDataType type, uint hash, T value) => Store<T>(type).Set(hash, 0, value) || Store<T>(type + 1).Set(hash, 0, value);
    public bool Set<T>(GameDataType type, uint hash, int index, T value) => Store<T>(type + 1).Set(hash, index, value) || Store<T>(type).Set(hash, 0, value);
    public bool Add<T>(GameDataType type, uint hash, T value) => Store<T>(type).Add(hash, 0, value) || Store<T>(type + 1).Add(hash, 0, value);
    public bool Add<T>(GameDataType type, uint hash, int index, T value) => Store<T>(type + 1).Add(hash, index, value) || Store<T>(type).Add(hash, 0, value);

    public bool GetBool(uint hash) => TryGet(GameDataType.Bool, hash, out bool v) && v;
    public int GetInt(uint hash) => TryGet(GameDataType.Int, hash, out int v) ? v : 0;
    /// <summary>getBool64bitKey (0x71013f3300): "this one placed object".</summary>
    public bool TryGetKey(ulong hash, out bool value) => Store<bool>(GameDataType.Bool64bitKey).TryGet(hash, 0, out value);
    public bool SetKey(ulong hash, bool value) => Store<bool>(GameDataType.Bool64bitKey).Set(hash, 0, value);

    // ---- structs
    /// <summary>getStruct (0x7100ddbb04). Of an array of structs: the first.</summary>
    public bool TryGetStruct(uint hash, out StructHandle handle) { bool ok = _structs.TryGetValue(hash, out var s); handle = ok ? new(s, 0, s!.Size >= 2) : default; return ok; }
    /// <summary>getStructWithIndex (0x7100cbae34).</summary>
    public bool TryGetStruct(uint hash, int index, out StructHandle handle)
    {
        handle = default; if (!_structs.TryGetValue(hash, out var s)) return false;
        if (s.Size == 1) { handle = new(s, 0, false); return true; }
        if (index < 0 || index >= s.Size) return false;
        handle = new(s, index, true); return true;
    }
    /// <summary>getStructStruct (0x710080e6c4): a struct in a struct.</summary>
    public bool TryGetStruct(StructHandle from, uint member, out StructHandle handle)
    {
        handle = default; if (from.Struct is null || !_structs.TryGetValue(from.Struct[member], out var s)) return false;
        handle = new(s, s.Size == 1 ? from.Index : from.Index * s.Size, from.IsArray || s.Size >= 2); return true;
    }
    /// <summary>getStructStructByIndex (0x7100942fe8).</summary>
    public bool TryGetStruct(StructHandle from, uint member, int index, out StructHandle handle)
    {
        handle = default; if (from.Struct is null || !_structs.TryGetValue(from.Struct[member], out var s)) return false;
        if (s.Size == 1) { handle = new(s, from.Index, from.IsArray); return true; }
        if (index < 0 || index >= s.Size) return false;
        handle = new(s, from.Index * s.Size + index, true); return true;
    }
    /// <summary>A member that is one value. An array by itself (<see cref="GameDataFlag{T}.OriginalSize"/>) gives its first one.</summary>
    public bool TryGet<T>(GameDataType type, StructHandle from, uint member, out T value) { value = default!; return Member<T>(type, from, member, out var s, out uint flag, out int at) && s.TryGet(flag, at, out value); }
    public bool TryGetDirect<T>(GameDataType type, StructHandle from, uint member, out T value) { value = default!; return Member<T>(type, from, member, out var s, out uint flag, out int at) && s.TryGetDirect(flag, at, out value); }
    public bool Set<T>(GameDataType type, StructHandle from, uint member, T value) => Member<T>(type, from, member, out var s, out uint flag, out int at) && s.Set(flag, at, value);
    public bool Add<T>(GameDataType type, StructHandle from, uint member, T value) => Member<T>(type, from, member, out var s, out uint flag, out int at) && s.Add(flag, at, value);
    /// <summary>A member that is an array by itself (such as getStructBoolArray 0x7100f27028 and setStructBoolArray 0x71015b07fc): in an array of structs, those of all structs are in one array.</summary>
    public bool TryGet<T>(GameDataType type, StructHandle from, uint member, int index, out T value) { value = default!; return ArrayPlace<T>(type, from, member, index, out var s, out uint flag, out int at) && s.TryGet(flag, at, out value); }
    public bool Set<T>(GameDataType type, StructHandle from, uint member, int index, T value) => ArrayPlace<T>(type, from, member, index, out var s, out uint flag, out int at) && s.Set(flag, at, value);

    /// <summary>In an array of structs the members are arrays. Outside of one they are single flags, or arrays by themselves.</summary>
    private bool Member<T>(GameDataType type, StructHandle from, uint member, out GameDataStore<T> store, out uint flag, out int at)
    {
        flag = from.Struct?[member] ?? 0; at = 0; store = Store<T>(type); if (!from.IsArray && store.Find(flag) is not null) return true;
        store = Store<T>(type + 1); if (store.Find(flag) is not { } f || !from.IsArray && f.OriginalSize == 1) return false;
        if (from.IsArray) at = from.Index * f.OriginalSize; return true;
    }
    /// <summary>If the member is no array by itself, or has no such place, it is taken as one value, whatever the index is.</summary>
    private bool ArrayPlace<T>(GameDataType type, StructHandle from, uint member, int index, out GameDataStore<T> store, out uint flag, out int at)
    {
        flag = from.Struct?[member] ?? 0; store = Store<T>(type + 1); var f = store.Find(flag); at = index;
        if (f is not null && f.OriginalSize != 1) { if (from.IsArray) at += from.Index * f.OriginalSize; return true; }
        if (from.IsArray) { at = from.Index; return f is not null; }
        store = Store<T>(type); at = 0; return store.Find(flag) is not null;
    }

    // ---- expressions
    /// <summary>getBoolExp (0x71008773c8), and with <paramref name="direct"/> getBoolExpDirect (0x71007d72c8). false: there is none, or its steps do not leave exactly one value.</summary>
    public bool TryGetBoolExp(uint hash, out bool value, bool direct = false)
    {
        value = false; if (!_exps.TryGetValue(hash, out var exp) || hash == 0) return false;
        var s = exp.Steps; Span<bool> pile = stackalloc bool[32]; int n = 0;
        for (int k = 0; k < s.Length; k++)
        {
            var (op, v, index) = s[k]; bool next = s[k + 1 < s.Length ? k + 1 : 0].Op == BoolExpOp.EnumValue; uint with = s[k + 1 < s.Length ? k + 1 : 0].Value, e; int order;
            switch (op)
            {
                case BoolExpOp.Bool: if (First(GameDataType.Bool, v, out bool b)) Push(pile, b); break;
                case BoolExpOp.BoolArray: if (Place(GameDataType.Bool, v, index, out b)) Push(pile, b); break;
                case BoolExpOp.BoolExp: if (TryGetBoolExp(v, out b, direct)) Push(pile, b); break;
                case BoolExpOp.Enum: if (First(GameDataType.Enum, v, out e) && next) { Push(pile, e == with); k++; } break;
                case BoolExpOp.EnumArray: if (Place(GameDataType.Enum, v, index, out e) && next) { Push(pile, e == with); k++; } break;
                case BoolExpOp.EnumAfter or BoolExpOp.EnumBefore: if (next) { k++; if (Compare(v, with, out order)) Push(pile, op == BoolExpOp.EnumAfter ? order > 0 : order < 0); } break;
                case BoolExpOp.EnumArrayAfter or BoolExpOp.EnumArrayBefore: if (next) { k++; if (CompareAt(v, index, with, out order)) Push(pile, op == BoolExpOp.EnumArrayAfter ? order > 0 : order < 0); } break;
                case BoolExpOp.Not: if (n == 0) return false; pile[n - 1] = !pile[n - 1]; break;
                case BoolExpOp.And or BoolExpOp.Or:
                    if (n < 2) return false;
                    bool y = pile[--n], x = pile[--n]; Push(pile, op == BoolExpOp.And ? x & y : x | y); break;
            }
        }
        if (n != 1) return false; value = pile[0]; return true;

        void Push(Span<bool> p, bool b) { if (n < 32) p[n++] = b; }
        bool First<T>(GameDataType type, uint h, out T x) => direct ? TryGetDirect(type, h, out x) : TryGet(type, h, out x);
        bool Place<T>(GameDataType type, uint h, int i, out T x) => direct ? TryGetDirect(type, h, i, out x) : TryGet(type, h, i, out x);
        bool Compare(uint h, uint want, out int order)
        {
            var one = Store<uint>(GameDataType.Enum); var many = Store<uint>(GameDataType.EnumArray); uint waits = 0; order = 0;
            if (direct && !one.TryGetPending(h, 0, out waits)) many.TryGetPending(h, 0, out waits);
            if ((one.Find(h) ?? many.Find(h)) is not { } f) return false;
            order = Order(f, waits != 0 ? waits : f.Values[0], want); return true;
        }
        bool CompareAt(uint h, int i, uint want, out int order)                                      // 0x7100877f34, direct 0x71007dd014. Place 0 is only looked for in the flags that are no arrays
        {
            var one = Store<uint>(GameDataType.Enum); var many = Store<uint>(GameDataType.EnumArray); uint waits = 0; order = 0;
            if (direct && !many.TryGetPending(h, i, out waits)) one.TryGetPending(h, 0, out waits);
            var f = i == 0 ? one.Find(h) : many.Find(h) ?? throw new InvalidOperationException($"An expression compares place {i} of {h:x8}, which is no array of enums. The game reads a bad address here.");
            if (f is null) return false;
            order = Order(f, waits != 0 ? waits : f.Values[(uint)i < (uint)f.Values.Length ? i : 0], want); return true;
        }
        static int Order(GameDataFlag<uint> f, uint have, uint want)                                // 0x71007d7d58: which of the two is first in the list of the enum
        {
            if (have == want) return 0;
            foreach (uint c in f.Choices) { if (c == have) return 1; if (c == want) return -1; }
            return 1;
        }
    }

    // ---- resets, and the frame
    /// <summary>What the node SeqExecuteResetGameData does: in the next <see cref="Calc"/> the flags of this kind get their start values back.</summary>
    public void RequestReset(int kind) => RequestedReset |= 1 << kind;
    /// <summary>calc (0x7100ee9704).</summary>
    public void Calc() { foreach (var s in _stores) s?.Calc(RequestedReset); RequestedReset = 0; }
}
