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
    /// <summary>The second copy of the values, from which a save is written: byte for byte as in the exe, since a short text leaves the end of a longer one behind it. null: the flag is not saved.</summary>
    internal byte[]? Saved { get; set; }
    /// <summary>The second copy is behind the values, because a save was being written when they changed.</summary>
    internal bool IsLate { get; set; }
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
    /// <summary>+0x48: how many changes the list can hold. What does not fit is not noted. 0: the game keeps no list for this type.</summary>
    public int ChangeRoom { get; internal set; } = int.MaxValue;
    protected readonly List<GameDataChange> Log = [];
    protected void Note(ulong hash, int index) { if (Log.Count < ChangeRoom) Log.Add(new(hash, index)); }
    /// <summary>What the last calc changed, in order.</summary>
    public IReadOnlyList<GameDataChange> Changes => Log;
    /// <summary>isChanged of a flag that is no array (such as 0x710241fadc) or of one place of an array (0x7100cdba8c). null: there is no such flag.</summary>
    public abstract bool? IsChanged(ulong hash, int index = -1);
    /// <param name="reset">The kinds of reset.</param>
    /// <param name="keep">New values go into the second copy as well. false while a save is being written.</param>
    internal abstract void Calc(int reset, bool keep);
    internal abstract void Write(SaveFileWriter file, int index);
    /// <summary>updateSaveData: brings the second copy up to date after a save.</summary>
    internal abstract void Update();
    /// <summary>One entry of a file, for a flag of this store. false: there is no such flag.</summary>
    internal abstract bool Read(SaveFileReader file, uint hash, int word);
    /// <summary>One entry from the part of the file of the other store of the pair: the flag was an array when the file was written, and is none now, or the other way round.</summary>
    internal abstract void ReadOther(SaveFileReader file, uint hash, int word);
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
    /// <summary>How many bytes one value has in the second copy, by the <see cref="GameDataFlag{T}.Room"/>.</summary>
    public required Func<int, int> Size { get; init; }
    public required Action<T, byte[], int> ToBytes { get; init; }
    /// <summary>A value of a save file: where it is and the room of the flag give the value and how many bytes it takes.</summary>
    public required Func<SaveFileReader, int, int, (T Value, int Length)> FromFile { get; init; }
    /// <summary>The value is in the entry itself, and not further back in the file.</summary>
    public bool IsInEntry { get; init; }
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
    internal void Register(GameDataFlag<T> flag)
    {
        if (flag.SaveFileIndex >= 0) { flag.Saved = new byte[flag.Values.Length * rules.Size(flag.Room)]; KeepAll(flag); }
        _flags.Add(flag); if (flag.Hash != 0) _byHash.TryAdd(flag.Hash, flag);
    }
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
    internal override void Calc(int reset, bool keep)
    {
        Log.Clear();
        if (reset != 0 && (ResetMask & reset) != 0)
        {
            foreach (var f in _order ??= InOrder())
            {
                if ((f.ResetType & reset) == 0 || !(f.Values is bool[] v && Type == GameDataType.Bool64bitKey ? v[0] : f.IsChanged)) continue;
                Array.Fill(f.Values, f.Default);
                f.IsChanged = false; if (f.Saved is not null) if (keep) KeepAll(f); else f.IsLate = true;
                if (Type != GameDataType.Bool64bitKey) Note(f.Hash, -1);
            }
            ResetMask ^= reset;                                                 // so in the exe: a kind of reset that no flag waited for is now waited for
        }
        foreach (var r in _requests)
        {
            var f = _byHash[r.Hash]; int at = (uint)r.Index < (uint)f.Values.Length ? r.Index : 0; var old = f.Values[at];
            if (!r.IsAdd) { if (rules.Same(old, r.Value)) continue; }
            else if (rules.Overflows(old, r.Value)) continue;
            if (r.Value is byte[] b && b.Length > f.Room) throw new InvalidOperationException($"{b.Length} bytes for the binary {f.Hash:x8}, which has room for {f.Room}. The game writes over what is behind it.");
            if (f.Choices.Length == 0 || r.Value is uint v && f.Choices.Contains(v)) Put(f, at, r.IsAdd ? rules.Add!(old, r.Value) : rules.Take(r.Value), keep);
            ResetMask |= f.ResetType; Note(r.Hash, IsArray ? r.Index : -1);                 // an enum's unknown value changes nothing, but is noted
        }
        _requests.Clear();
    }

    public override bool? IsChanged(ulong hash, int index = -1) => Find(hash) is null ? null : Log.Exists(c => c.Hash == hash && (!IsArray || c.Index == index || c.Index == -1));

    // ---- the second copy, and save files
    private void Put(GameDataFlag<T> f, int at, T value, bool keep)
    {
        f.Values[at] = value; f.IsChanged = true; if (f.Saved is null) return;
        if (keep) Keep(f, at);
        f.IsLate = !keep;                                                       // so in the exe: of an array only this place is copied, and others that are late stay behind
    }
    private void Keep(GameDataFlag<T> f, int at) => rules.ToBytes(f.Values[at], f.Saved!, at * rules.Size(f.Room));
    private void KeepAll(GameDataFlag<T> f) { for (int k = 0; k < f.Values.Length; k++) Keep(f, k); f.IsLate = false; }
    internal override void Update() { foreach (var f in _order ??= InOrder()) if (f.IsLate) KeepAll(f); }

    /// <summary>The part of serializeSaveData (0x710241469c) for one store: 0, the type, and an entry for each flag of this file: its hash, and its value or where that is.</summary>
    internal override void Write(SaveFileWriter w, int index)
    {
        w.Entry(0); w.Entry((uint)Type);
        foreach (var f in _order ??= InOrder())
        {
            if (f.SaveFileIndex != index || f.Saved is not { } s) continue;
            w.Entry((uint)f.Hash); int size = rules.Size(f.Room);
            if (!IsArray && rules.IsInEntry) { uint word = 0; for (int k = size - 1; k >= 0; k--) word = word << 8 | s[k]; w.Entry(word); continue; }
            w.Entry((uint)w.Data); if (IsArray) w.Back((uint)f.Values.Length);
            if (typeof(T) == typeof(bool)) for (int k = 0; k < s.Length; k += 32) { uint word = 0; for (int i = k; i < s.Length && i < k + 32; i++) word |= (uint)s[i] << (i - k); w.Back(word); }
            else if (typeof(T) == typeof(byte[])) for (int k = 0; k < f.Values.Length; k++) w.Back(s.AsSpan(k * size, 4 + BitConverter.ToInt32(s, k * size)));
            else w.Back(s);
        }
    }
    private void Take(GameDataFlag<T> f, int at, T value) { if (f.Choices.Length == 0 || value is uint v && f.Choices.Contains(v)) Put(f, at, value, true); }
    private void Done(GameDataFlag<T> f, int index) { Note(f.Hash, index); ResetMask |= f.ResetType; }
    private T Bit(SaveFileReader r, int start, int k) => (T)(object)((r.U32(start + k / 32 * 4) >> (k % 32) & 1) != 0);
    /// <summary>The first <paramref name="room"/> values of an array of the file.</summary>
    private void ReadArray(SaveFileReader r, GameDataFlag<T> f, int word, int room)
    {
        int n = Math.Min((int)r.U32(word), room), at = word + 4;
        for (int k = 0; k < n; k++) { if (typeof(T) == typeof(bool)) Take(f, k, Bit(r, word + 4, k)); else { var (v, length) = rules.FromFile(r, at, f.Room); Take(f, k, v); at += length; } }
    }
    /// <summary>Where the value of an entry starts: <paramref name="at"/> is the place of its second number.</summary>
    private int Start(SaveFileReader r, int at) => rules.IsInEntry ? at : (int)r.U32(at);
    internal override bool Read(SaveFileReader r, uint hash, int at)
    {
        if (Find(hash) is not { } f) return false;
        if (IsArray) ReadArray(r, f, (int)r.U32(at), f.Values.Length); else Take(f, 0, rules.FromFile(r, Start(r, at), f.Room).Value);
        Done(f, -1); return true;
    }
    internal override void ReadOther(SaveFileReader r, uint hash, int at)
    {
        if (Find(hash) is not { } f) return;
        if (IsArray) { Take(f, 0, rules.FromFile(r, Start(r, at), f.Room).Value); Done(f, 0); } else { ReadArray(r, f, (int)r.U32(at), 1); Done(f, -1); }
    }
    /// <summary>The 64-bit keys (0x710241b160): only the ones that are set are in the file, one after the other, with a 0 at the end.</summary>
    internal void WriteKeys(SaveFileWriter w, int index, uint file)
    {
        w.Entry(0); w.Entry((uint)SaveFile.Keys); w.Entry(file); if (!_flags.Exists(f => f.SaveFileIndex == index)) { w.Entry(0); return; }
        w.Entry((uint)w.Data); foreach (var f in _order ??= InOrder()) if (f.SaveFileIndex == index && f.Saved![0] != 0) w.Back(BitConverter.GetBytes(f.Hash));
        w.Back(new byte[8]);
    }
    /// <summary>0x7100ef4bfc. A key that is not in the file is not set, and one that is in it is, even if it belongs to another file.</summary>
    internal void ReadKeys(SaveFileReader r, int at, uint[] files)
    {
        uint file = r.U32(at); int index = -1, next = (int)r.U32(at + 4);
        if (file != SaveFile.AllFiles) { index = Array.IndexOf(files, file); if (index < 0 || !_flags.Exists(f => f.SaveFileIndex == index)) return; }
        ulong key = next == 0 ? 0 : Next();
        foreach (var f in (GameDataFlag<bool>[])(object)(_order ??= InOrder()))
        {
            while (key != 0 && key < f.Hash) key = Next();
            bool set = key == f.Hash; if (!set && (f.SaveFileIndex == -1 || index != -1 && index != f.SaveFileIndex)) continue;
            f.Values[0] = set; f.IsLate = false; if (f.Saved is not null) f.Saved[0] = set ? (byte)1 : (byte)0;
            if (set) { f.IsChanged = true; ResetMask |= f.ResetType; }
        }
        ulong Next() { ulong v = r.U64(next); next += 8; return v; }
    }
}
