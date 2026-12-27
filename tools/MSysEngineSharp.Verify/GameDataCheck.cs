using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using MSysEngineSharp.GameData;
using MSysROMSharp.Byml;
using MSysROMSharp.FileSystem;
using T = MSysEngineSharp.GameData.GameDataType;

/// <summary>Does the same as tools/ModuleTables/gamedatareference.py, with this library's GameDataMgr, and compares line by line.</summary>
static class GameDataCheck
{
    private const string ListFile = "GameData/GameDataList.Product.110.byml";
    private static readonly T[] Kinds = [T.Bool, T.BoolArray, T.Int, T.IntArray, T.Float, T.FloatArray, T.Enum, T.EnumArray, T.Vector3, T.Vector3Array, T.String64, T.String64Array, T.UInt, T.UIntArray, T.UInt64,
        T.Vector2, T.Vector2Array, T.String16, T.String32, T.Binary, T.BinaryArray, T.UInt64Array, T.WString16, T.WString16Array, T.Bool64bitKey];
    private static readonly string[] Texts = ["", "a", "Weapon_Sword_001", "Npc_Zelda", new('x', 63), new('y', 64), new('z', 90), new('x', 15), new('y', 16), new('x', 31), new('y', 32), new('\u00e9', 40)];
    private static readonly byte[][] Bytes = [[], [0], [.. "abc"u8], [.. "abd"u8], [.. "abcd"u8], [.. Enumerable.Range(0, 100).Select(k => (byte)k)]];
    private static readonly float[] Floats = [0f, -0f, 1f, -1.5f, 100.25f, 1e-8f, 3e38f, float.NaN, 1e-39f, -3e-39f, 1.5e-38f, -1.4e-38f, 1.0000001f];

    private sealed class Script(uint seed) { private uint _x = seed; public int Next(int n) { _x = unchecked(_x * 1664525 + 1013904223); return (int)((_x >> 8) % (uint)n); } }

    internal static string Folder([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
    public static int WriteFile(string[] args) { File.WriteAllBytes(args[3], ResourceSystem.OpenRomfs(args[1]).Load(args[2]).Data.ToArray()); return 0; }

    public static int Run(string[] args)
    {
        var rom = ResourceSystem.OpenRomfs(args[1]); string file = args.Length > 2 ? args[2] : Path.Combine(Folder(), "GameData-1.2.1.txt.gz");
        var list = new ByamlDocument(rom.Load(ListFile).Data); var m = new GameDataMgr(list, _ => 4096); int cases = 0, wrong = 0, lines = 0; List<string>? want = null; string name = ""; var structs = m.Structs.Values.ToArray(); var exps = m.BoolExps.Values.ToArray();
        void Finish()
        {
            if (want is null) return; cases++; lines += want.Count; var got = name == "starts" ? Starts(m) : name.StartsWith("rooms ") ? Rooms(new(list, _ => int.Parse(name[6..]))) : Case(m, structs, exps, uint.Parse(name)); int k = 0; while (k < got.Count && k < want.Count && got[k] == want[k]) k++;
            if (k == got.Count && k == want.Count) return;
            if (wrong++ < 5) Console.WriteLine($"case {name}, line {k + 1}\n  exe     {(k < want.Count ? want[k] : "(end)")}\n  library {(k < got.Count ? got[k] : "(end)")}");
        }
        using (var r = new StreamReader(new GZipStream(File.OpenRead(file), CompressionMode.Decompress)))
            while (r.ReadLine() is { } l) if (l.StartsWith("list"))
                {
                    Finish(); want = null; var made = l.Length > 5 ? new ByamlDocument(Convert.FromBase64String(l[5..])) : list; m = new(made, _ => 4096); structs = [.. m.Structs.Values]; exps = [.. m.BoolExps.Values];
                }
                else if (l.StartsWith("case ")) { Finish(); name = l[5..]; want = []; } else want!.Add(l);
        Finish(); Console.WriteLine($"game data: {cases} cases, {lines} lines, {wrong} different"); return wrong == 0 ? 0 : 1;
    }

    internal static T One(T t) => t is T.Bool64bitKey ? t : (T)((int)t & ~1);
    private static bool IsArray(T t) => t != T.Bool64bitKey && ((int)t & 1) != 0;
    // For which kinds the exe has a function by itself, that looks among the flags with and without "Array"
    private static readonly HashSet<T> GetOf = [T.Bool, T.BoolArray, T.Int, T.IntArray, T.Float, T.FloatArray, T.Enum, T.EnumArray, T.Vector3, T.String64, T.UInt, T.UIntArray, T.UInt64, T.String32], DirectOf = [T.Bool, T.BoolArray, T.Int, T.IntArray, T.Float, T.FloatArray, T.Enum, T.String64, T.String64Array],
        SetOf = [T.Bool, T.Int, T.IntArray, T.Float, T.Enum, T.Vector3, T.String64, T.UInt, T.UInt64, T.Vector2Array, T.String32], AddOf = [T.Int, T.IntArray, T.Float, T.FloatArray, T.Vector3, T.Vector3Array];
    private static T? Other(T t, HashSet<T> of) => t != T.Bool64bitKey && of.Contains((T)((int)t ^ 1)) ? (T)((int)t ^ 1) : null;
    private static string Bits(float f) => float.IsNaN(f) ? "7fc00000" : BitConverter.SingleToUInt32Bits(f).ToString("x8");
    internal static string Show(object? v) => v switch { null => "-", bool b => b ? "1" : "0", int i => i.ToString(CultureInfo.InvariantCulture), uint u => u.ToString("x8"), ulong l => l.ToString("x"), float f => Bits(f), Vector3 x => $"{Bits(x.X)} {Bits(x.Y)} {Bits(x.Z)}", Vector2 x => $"{Bits(x.X)} {Bits(x.Y)}", byte[] b => Convert.ToHexStringLower(b), string s => $"\"{SaveDataCheck.Shown(s)}\"", _ => v.ToString()! };
    private static string Room(GameDataMgr m, T t, uint h, object? v) => v is byte[] ? $" of {m.Store<byte[]>(t).Find(h)!.Room}" : "";

    private static (ulong Hash, int Count, uint[] Choices) Look(GameDataMgr m, T t, ulong hash, int at)
    {
        (ulong, int, uint[]) F<V>() { var s = m.Store<V>(t); var f = at >= 0 ? s.Flags[at] : s.Find(hash)!; return (f.Hash, f.Values.Length, f.Choices); }
        return One(t) switch { T.Bool or T.Bool64bitKey => F<bool>(), T.Int => F<int>(), T.Float => F<float>(), T.Enum or T.UInt => F<uint>(), T.Vector3 => F<Vector3>(), T.UInt64 => F<ulong>(), T.Vector2 => F<Vector2>(), T.Binary => F<byte[]>(), _ => F<string>() };
    }
    private static object? Get(GameDataMgr m, T t, uint h, int i, bool direct)
    {
        object? G<V>() where V : notnull => (i == int.MinValue ? direct ? m.TryGetDirect<V>(t, h, out var v) : m.TryGet(t, h, out v)
            : t is T.Vector2 or T.Vector3 or T.Binary or T.UInt64 or T.WString16 ? m.Store<V>(t + 1).TryGet(h, i, out v)      // the exe has no getter of the manager for these arrays, only that of the list
            : direct ? m.TryGetDirect(t, h, i, out v) : m.TryGet(t, h, i, out v)) ? v : null;
        return t switch { T.Bool => G<bool>(), T.Int => G<int>(), T.Float => G<float>(), T.Enum or T.UInt => G<uint>(), T.Vector2 => G<Vector2>(), T.Vector3 => G<Vector3>(), T.UInt64 => G<ulong>(), T.Binary => G<byte[]>(), _ => G<string>() };
    }
    private static object? Waiting(GameDataMgr m, T t, uint h, int i)
    {
        object? G<V>() where V : notnull => m.Store<V>(t).TryGetPending(h, i, out var v) ? v : null;
        return One(t) switch { T.Bool => G<bool>(), T.Int => G<int>(), T.Float => G<float>(), T.Enum or T.UInt => G<uint>(), T.Vector2 => G<Vector2>(), T.Vector3 => G<Vector3>(), T.UInt64 => G<ulong>(), T.Binary => G<byte[]>(), _ => G<string>() };
    }
    private static object? Get(GameDataMgr m, T t, StructHandle s, uint name)
    {
        object? G<V>() where V : notnull => (t is T.String16 or T.Binary ? m.TryGetDirect<V>(t, s, name, out var v) : m.TryGet(t, s, name, out v)) ? v : null;
        return t switch { T.Bool => G<bool>(), T.Int => G<int>(), T.Float => G<float>(), T.Enum or T.UInt => G<uint>(), T.Vector3 => G<Vector3>(), T.UInt64 => G<ulong>(), T.Binary => G<byte[]>(), _ => G<string>() };
    }
    private static object Value(T t, Script r, uint[] choices) => t switch
    {
        T.Bool or T.Bool64bitKey => r.Next(2) != 0,
        T.Int => r.Next(3) is var a && a != 0 ? r.Next(5) - 2 : new[] { 2147483647, -2147483648, 1000000 }[r.Next(3)],
        T.UInt => r.Next(3) != 0 ? (uint)r.Next(5) : new uint[] { 0xffffffff, 1000000 }[r.Next(2)],
        T.UInt64 => (ulong)(uint)r.Next(5) | (ulong)(uint)r.Next(3) << 40,
        T.Enum => choices.Length > 0 && r.Next(6) != 0 ? choices[r.Next(choices.Length)] : 0x1234567u,
        T.Float => Floats[r.Next(13)],
        T.Vector2 => new Vector2(Floats[r.Next(13)], Floats[r.Next(13)]),
        T.Binary => Bytes[r.Next(6)],
        T.Vector3 => new Vector3(Floats[r.Next(13)], Floats[r.Next(13)], Floats[r.Next(13)]),
        _ => Texts[r.Next(Texts.Length)],
    };
    private static bool Set(GameDataMgr m, T t, uint h, int i, object v, bool add, bool both = false) => v switch
    {
        bool x => Do(m, t, h, i, add, both, x), int x => Do(m, t, h, i, add, both, x), uint x => Do(m, t, h, i, add, both, x), ulong x => Do(m, t, h, i, add, both, x), float x => Do(m, t, h, i, add, both, x), Vector2 x => Do(m, t, h, i, add, both, x), Vector3 x => Do(m, t, h, i, add, both, x), byte[] x => Do(m, t, h, i, add, both, x), _ => Do(m, t, h, i, add, both, (string)v),
    };
    private static bool Do<V>(GameDataMgr m, T t, uint h, int i, bool add, bool both, V v) => i == int.MinValue ? add ? m.Add(t, h, v) : t == T.Vector2 ? m.Set(t, h, 0, v) /* the exe has only the setter with an index */ : m.Set(t, h, v) : add ? m.Add(t, h, i, v) : both ? m.Set(t, h, i, v) : m.Store<V>(t + 1).Set(h, i, v);
    private static void Set(GameDataMgr m, T t, StructHandle s, uint name, object v, bool add) { switch (v) { case bool x: m.Set(t, s, name, x); break; case int x: if (add) m.Add(t, s, name, x); else m.Set(t, s, name, x); break; case float x: if (add) m.Add(t, s, name, x); else m.Set(t, s, name, x); break; case ulong x: m.Set(t, s, name, x); break; case Vector2 x: m.Set(t, s, name, x); break; case byte[] x: m.Set(t, s, name, x); break; case uint x: m.Set(t, s, name, x); break; case Vector3 x: m.Set(t, s, name, x); break; case string x: m.Set(t, s, name, x); break; } }

    internal static string Changes(GameDataMgr m)
    {
        var o = new List<string>();
        foreach (var s in m.Stores)
        {
            if (s is null || s.Changes.Count == 0 && s.ResetMask == 0) continue;
            o.Add($"{s.Type} {s.ResetMask:x} [{string.Join(' ', s.Changes.Select(c => s.Type == T.Bool64bitKey ? c.Hash.ToString("x") : IsArray(s.Type) ? $"{c.Hash:x8}:{c.Index}" : c.Hash.ToString("x8")))}]");
        }
        return string.Join(' ', o);
    }

    private static List<string> Starts(GameDataMgr m)
    {
        var o = new List<string>();
        foreach (var t in Kinds)
            if (IsArray(t)) for (int k = 0; k < m.Stores[(int)t]!.Count; k++)
            {
                var (hash, _, _) = Look(m, t, 0, k); int n = Look(m, t, hash, -1).Count;
                o.Add($"start {t} {hash:x} {string.Join(", ", Enumerable.Range(0, n).Select(i => { var v = Get(m, One(t), (uint)hash, i, false); return Show(v) + Room(m, t, (uint)hash, v); }))}");
            }
        return o;
    }

    /// <summary>How many new values wait at most, and that one more stops the game.</summary>
    private static List<string> Rooms(GameDataMgr m)
    {
        var o = new List<string>(); foreach (var s in m.Stores) if (s is { Count: > 0 } && s.Type != T.Bool64bitKey) o.Add($"room {s.Type} {s.Capacity}");
        foreach (var t in Kinds)
        {
            if (t is T.String16 or T.WString16 || t != T.Bool64bitKey && m.Stores[(int)t]!.Capacity > 100) continue;
            ulong h = Look(m, t, 0, 0).Hash; var r = new Script(1); int n = 0;
            try { while (true) { var v = Value(One(t), r, []); if (t == T.Bool64bitKey) m.SetKey(h, (bool)v); else Set(m, One(t), (uint)h, IsArray(t) ? 0 : int.MinValue, v, false); n++; } } catch (InvalidOperationException) { }
            o.Add($"full {t} {n}");
        }
        return o;
    }

    private static List<string> Case(GameDataMgr m, GameDataStruct[] all, GameDataBoolExp[] allExps, uint seed)
    {
        var r = new Script(seed); var pool = new List<(T T, ulong H)>(); var o = new List<string>(); var structs = new List<GameDataStruct>(); var exps = new List<GameDataBoolExp>();
        bool Has(T t, uint h) => One(t) switch { T.Bool => m.Store<bool>(t).Find(h) is not null, T.Int => m.Store<int>(t).Find(h) is not null, T.Float => m.Store<float>(t).Find(h) is not null, T.Enum or T.UInt => m.Store<uint>(t).Find(h) is not null,
            T.Vector3 => m.Store<Vector3>(t).Find(h) is not null, T.UInt64 => m.Store<ulong>(t).Find(h) is not null, T.Vector2 => m.Store<Vector2>(t).Find(h) is not null, T.Binary => m.Store<byte[]>(t).Find(h) is not null, _ => m.Store<string>(t).Find(h) is not null };
        for (int k = 0; k < 8; k++) { var t = Kinds[r.Next(Kinds.Length)]; int n = m.Stores[t == T.Bool64bitKey ? 32 : (int)t]!.Count; pool.Add((t, Look(m, t, 0, r.Next(n)).Hash)); }
        for (int k = 0; k < 2; k++)
        {
            var e = allExps[r.Next(allExps.Length)]; exps.Add(e);
            foreach (var s in e.Steps)
            {
                T[] both = (int)s.Op switch { 0 => [T.Bool, T.BoolArray], 8 => [T.BoolArray, T.Bool], 1 or 11 or 12 => [T.Enum, T.EnumArray], 9 or 13 or 14 => [T.EnumArray, T.Enum], _ => [] };
                foreach (var t in both) if (Has(t, s.Value)) { pool.Add((t, s.Value)); break; }
            }
        }
        for (int k = 0; k < 3; k++) structs.Add(all[r.Next(all.Length)]);
        for (int step = 0; step < 60; step++)
        {
            int what = r.Next(16);
            if (what < 5)
            {
                var (t, h) = pool[r.Next(pool.Count)]; var (_, n, c) = Look(m, t, h, -1); int i = n > 0 ? r.Next(Math.Min(n, 4)) : 0; bool add = r.Next(3) == 0 && (t is T.Int or T.IntArray or T.Float or T.FloatArray or T.Vector3 or T.Vector3Array);
                if (IsArray(t) && t is not (T.Vector3Array or T.FloatArray) && r.Next(8) == 0) i = n + 1;
                var v = Value(One(t), r, c);
                if (r.Next(4) == 0 && Other(t, add ? AddOf : SetOf) is { } w)
                {
                    if (IsArray(w)) i = r.Next(3) - 1; bool did = Set(m, One(t), (uint)h, IsArray(w) ? i : int.MinValue, v, add, true);
                    o.Add($"{(add ? "add" : "set")} {t} as {w} {h:x} {i} {(IsArray(w) ? did ? "1" : "0" : "")}"); continue;
                }
                bool ok = t == T.Bool64bitKey ? m.SetKey(h, (bool)v) : Set(m, One(t), (uint)h, IsArray(t) ? i : int.MinValue, v, add);
                o.Add($"{(add ? "add" : "set")} {t} {h:x} {i} {(IsArray(t) ? ok ? "1" : "0" : "")}");
            }
            else if (what < 8)
            {
                var (t, h) = pool[r.Next(pool.Count)]; int n = Look(m, t, h, -1).Count, i = IsArray(t) ? r.Next(n + 2) - 1 : 0; bool direct = r.Next(2) != 0;
                if (r.Next(4) == 0 && Other(t, direct ? DirectOf : GetOf) is { } w) { if (IsArray(w)) i = r.Next(3) - 1; o.Add($"get{(direct ? "Direct" : "")} {t} as {w} {h:x} {i} {Show(Get(m, One(t), (uint)h, IsArray(w) ? i : int.MinValue, direct))}"); continue; }
                if (direct ? t is not (T.Bool or T.BoolArray or T.Int or T.IntArray or T.Float or T.FloatArray or T.Enum or T.String64 or T.String64Array) : t is T.String64Array) continue;
                var value = t == T.Bool64bitKey ? m.TryGetKey(h, out bool k) ? k : null : Get(m, One(t), (uint)h, IsArray(t) ? i : int.MinValue, direct);
                o.Add($"get{(direct ? "Direct" : "")} {t} {h:x} {i} {Show(value)}{(t == T.Bool64bitKey ? "" : Room(m, t, (uint)h, value))}");
            }
            else if (what < 11) { var e = exps[r.Next(2)]; bool direct = r.Next(2) != 0; o.Add($"exp{(direct ? "Direct" : "")} {e.Hash:x8} {(m.TryGetBoolExp(e.Hash, out bool v, direct) ? Show(v) : "-")}"); }
            else if (what < 14)
            {
                var s = structs[r.Next(3)]; var l = new StringBuilder($"struct {s.Hash:x8}"); bool ok; StructHandle hd; int i;
                if (r.Next(2) != 0) { i = r.Next(s.Size + 2) - 1; ok = m.TryGetStruct(s.Hash, i, out hd); l.Append($" [{i}]"); } else ok = m.TryGetStruct(s.Hash, out hd);
                while (ok)
                {
                    var st = hd.Struct!; l.Append($" ({st.Size} {hd.Index} {(hd.IsArray ? 1 : 0)})"); var names = st.Members.OrderBy(x => x.Key).ToArray(); if (names.Length == 0) break;
                    var (member, flag) = names[r.Next(names.Length)]; l.Append($" {member:x8}");
                    if (m.Structs.TryGetValue(flag, out var sub))
                    {
                        if (r.Next(2) != 0) { i = r.Next(sub.Size + 2) - 1; ok = m.TryGetStruct(hd, member, i, out hd); l.Append($" [{i}]"); } else ok = m.TryGetStruct(hd, member, out hd);
                        continue;
                    }
                    int at = Array.FindIndex(Kinds, 0, Kinds.Length - 1, x => Has(x, flag)); l.Append(at < 0 ? " None" : $" {Kinds[at]}"); if (at < 0) break;
                    var t = Kinds[at]; var k = One(t);
                    if (t == T.BoolArray && r.Next(2) != 0)
                    {
                        i = r.Next(4);
                        if (r.Next(2) != 0) { bool v = r.Next(2) != 0; l.Append($" array set {i} {(m.Set(T.Bool, hd, member, i, v) ? 1 : 0)}"); }
                        else l.Append($" array get {i} {(m.TryGet(T.Bool, hd, member, i, out bool v) ? Show(v) : "-")}");
                        break;
                    }
                    if (k is not (T.Bool or T.Int or T.Enum or T.UInt or T.Vector3 or T.String64 or T.UInt64 or T.WString16 or T.Vector2 or T.Float or T.String16 or T.Binary)) break;
                    if (r.Next(2) != 0 || k == T.Vector2) { var v = Value(k, r, k == T.Enum ? Look(m, t, flag, -1).Choices : []); bool add = k is T.Int or T.Float && r.Next(3) == 0; Set(m, k, hd, member, v, add); l.Append(add ? " add" : " set"); } else l.Append($" get {Show(Get(m, k, hd, member))}");
                    break;
                }
                o.Add(l.ToString());
            }
            else if (what == 15 && r.Next(2) != 0)
            {
                var (t, h) = pool[r.Next(pool.Count)]; if (t == T.Bool64bitKey) continue;
                int i = IsArray(t) ? r.Next(Look(m, t, h, -1).Count + 2) - 1 : 0; var v = Waiting(m, t, (uint)h, i); o.Add($"waiting {t} {h:x} {i} {Show(v)}{Room(m, t, (uint)h, v)}");
            }
            else if (what == 14 && r.Next(3) == 0) { int v = r.Next(10); m.RequestReset(v); o.Add($"reset {v}"); }
            else
            {
                m.Calc(); o.Add("calc " + Changes(m)); static string B(bool v) => v ? "1" : "0";
                foreach (var (t, h64) in pool)
                {
                    uint h = (uint)h64;
                    if (One(t) == T.Int) o.Add($"changed {t} {h:x} {B(m.IsChanged<int>(T.Int, h))} {B(m.IsChanged<int>(T.Int, h, 0))} {B(m.IsChanged<int>(T.Int, h, 1))} {B(m.IsChanged<int>(T.Int, h, -1))}");
                    else if (One(t) == T.Enum) o.Add($"changed {t} {h:x} {B(m.IsChanged<uint>(T.Enum, h))} {B(m.IsChanged<uint>(T.Enum, h, 0))} {B(m.IsChanged<uint>(T.Enum, h, 1))} {B(m.IsChanged<uint>(T.Enum, h, -1))}");
                }
                foreach (var s in structs)
                    for (int i = 0; i < Math.Min(s.Size, 3); i++)
                    {
                        if (!m.TryGetStruct(s.Hash, i, out var hd)) continue;
                        foreach (var (member, flag) in hd.Struct!.Members.OrderBy(x => x.Key)) if (Has(T.Int, flag) || Has(T.IntArray, flag)) o.Add($"changed {s.Hash:x} {i} {member:x} {B(m.IsChanged<int>(T.Int, hd, member))}");
                    }
            }
        }
        m.Calc(); o.Add("calc " + Changes(m)); return o;
    }
}
