using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using MSysEngineSharp.GameData;
using MSysROMSharp.Byml;
using MSysROMSharp.FileSystem;
using T = MSysEngineSharp.GameData.GameDataType;

/// <summary>Does what tools/ModuleTables/savedatareference.py wrote down, with this library's GameDataMgr, and compares line by line: every byte of the save files, and what comes out of loading them.</summary>
static class SaveDataCheck
{
    private static GameDataMgr _m = null!; private static readonly List<byte[]> Files = []; private static readonly Dictionary<int, byte[]> Targets = []; private static bool _whole;

    public static int Run(string[] args)
    {
        var rom = ResourceSystem.OpenRomfs(args[1]); string file = args.Length > 2 ? args[2] : Path.Combine(GameDataCheck.Folder(), "SaveData-1.2.1.txt.gz"); int cases = 0, lines = 0, wrong = 0, files = 0, loads = 0; string name = ""; bool skip = false;
        using var r = new StreamReader(new GZipStream(File.OpenRead(file), CompressionMode.Decompress)); var before = new Queue<string>();
        while (r.ReadLine() is { } l)
        {
            if (l.StartsWith("case ")) { name = l[5..]; cases++; skip = false; Files.Clear(); continue; }
            if (skip) continue;
            lines++; string got;
            try
            {
                if (l.StartsWith("list")) { _whole = l.Length > 5; Targets.Clear(); var w = l.Split(' '); var notes = w[Math.Min(2, w.Length)..].Select(x => x.Split(':')).ToArray();
                    _m = new(new ByamlDocument(_whole ? Convert.FromBase64String(w[1]) : rom.Load("GameData/GameDataList.Product.110.byml").Data), _ => 4096, notes.Length == 0 ? _ => 4096 : t => GameDataModule.ChangeRoom(t, k => int.Parse(notes[k][0]), k => notes[k][1] == "1")); continue; }
                files += l.StartsWith("file") ? 1 : 0; loads += l.StartsWith("load") ? 1 : 0; got = Do(l);
            }
            catch (InvalidDataException e) { got = e.Message; }
            before.Enqueue(l.Length > 150 ? l[..150] : l); if (before.Count > 12) before.Dequeue();
            if (got == l) continue;
            skip = true; if (wrong++ >= 5) continue;
            int k = 0; while (k < got.Length && k < l.Length && got[k] == l[k]) k++; int s = Math.Max(0, k - 60); Console.WriteLine($"case {name}, at {k}\n  exe     {Part(l, s)}\n  library {Part(got, s)}"); if (args.Length > 3) File.AppendAllText(args[3], $"{name}\n{l}\n{got}\n"); if (args.Length > 3) foreach (var b in before) Console.WriteLine("    " + b);
        }
        Console.WriteLine($"save data: {cases} cases, {lines} lines, {files} files written, {loads} loaded, {wrong} different"); return wrong == 0 ? 0 : 1;
        static string Part(string l, int s) => l.Substring(Math.Min(s, l.Length), Math.Min(200, l.Length - Math.Min(s, l.Length)));
    }

    private static string Do(string l)
    {
        var w = l.Split(' '); T type = w.Length > 1 && char.IsUpper(w[1][0]) ? Enum.Parse<T>(w[1]) : T.Bool; ulong Hash() => ulong.Parse(w[2], NumberStyles.HexNumber); int N(int k) => int.Parse(w[k]);
        switch (w[0])
        {
            case "meta": return $"meta {_m.FormatVersion:x} {string.Join(' ', _m.SaveFiles.Select((f, k) => $"{f.Name}:{f.Size:x}:{f.DataStart:x}:{_m.SaveFileHashes[k]:x}"))}";
            case "set": Set(type, Hash(), N(3), w[5] == "." ? [] : Convert.FromHexString(w[5]), w[4] == "1"); return l;
            case "reset": _m.RequestReset(N(1)); return l;
            case "calc": _m.Calc(); return $"calc = {GameDataCheck.Changes(_m)} | {_m.SavesRunning} {(_m.IsUpdating ? 1 : 0)} {_m.LoadedVersion:x} [{string.Join(' ', _m.SaveFiles.Select(f => $"{(f.IsSaving ? 1 : 0)}{(f.IsLoading ? 1 : 0)}{(f.IsLoadGood ? 1 : 0)}"))}]";
            case "save": { var b = new byte[_m.SaveFiles.Max(f => f.Size)]; bool ok = _m.RequestSave(b, N(1)); if (ok) Targets[N(1) < _m.SaveFiles.Count ? N(1) : 0] = b; return $"save {w[1]} = {(ok ? 1 : 0)}"; }
            case "thread":
                {
                    var writing = _m.SaveFiles.Select(f => f.IsWritten).ToArray(); _m.RunThreadOnce(); int at = -1; for (int k = 0; k < writing.Length; k++) if (_m.SaveFiles[k].IsWritten && !writing[k]) at = k;
                    if (at >= 0) { Files.Add(Targets[at]); _last = at; }
                    return $"thread = {(at >= 0 ? 1 : 2)} {Math.Max(at, 0)}";
                }
            case "file":
                {
                    var b = Files[^1]; int n = b.Length; while (n > 0 && b[n - 1] == 0) n--;
                    return $"file {_m.SaveFiles[_last].WrittenSize:x} {(_whole ? Convert.ToHexStringLower(b, 0, n) : string.Join(' ', Enumerable.Range(0, (b.Length + 0x3fff) / 0x4000).Select(k => Crc(b.AsSpan(k * 0x4000, Math.Min(0x4000, b.Length - k * 0x4000))).ToString("x8"))))}";
                }
            case "load":
                {
                    var b = new byte[Files[N(2)].Length + 4096]; Files[N(2)].CopyTo(b, 0); foreach (var c in w[3..].TakeWhile(x => x != "=")) if (c.Split(':') is [var at, var v]) BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(Convert.ToInt32(at, 16)), Convert.ToUInt32(v, 16));
                    return $"{l[..l.LastIndexOf('=')]}= {(_m.RequestLoad(b, N(1)) ? 1 : 0)}";
                }
            case "changed": return $"changed {w[1]} {w[2]} {w[3]} = {(_m.Stores[(int)type]!.IsChanged(Hash(), N(3)) switch { null => "-", true => "1", _ => "0" })}";
            case "get": return $"get {w[1]} {w[2]} {w[3]} = {Get(type, Hash(), N(3))}";
            case "all": return $"all {w[1]} {w[2]} = {string.Join(", ", Enumerable.Range(0, Count(type, Hash())).Select(i => Get(type, Hash(), i)))}";
        }
        return "?";
    }
    private static int _last;
    private static uint Crc(ReadOnlySpan<byte> v) { uint c = 0xffffffff; foreach (byte b in v) { c ^= b; for (int k = 0; k < 8; k++) c = (c >> 1) ^ (0xedb88320 & (0 - (c & 1))); } return ~c; }

    private static R Of<R>(T t, Func<R> b, Func<R> i, Func<R> u, Func<R> l, Func<R> f, Func<R> v2, Func<R> v3, Func<R> bin, Func<R> s) => GameDataCheck.One(t) switch { T.Bool or T.Bool64bitKey => b(), T.Int => i(), T.Enum or T.UInt => u(), T.UInt64 => l(), T.Float => f(), T.Vector2 => v2(), T.Vector3 => v3(), T.Binary => bin(), _ => s() };
    private static int Count(T t, ulong h) { int C<V>() => _m.Store<V>(t).Find(h)!.Values.Length; return Of(t, C<bool>, C<int>, C<uint>, C<ulong>, C<float>, C<Vector2>, C<Vector3>, C<byte[]>, C<string>); }
    private static string Get(T t, ulong h, int i)
    {
        string G<V>() { var s = _m.Store<V>(t); return (t == T.String64Array ? s.TryGetDirect(h, i, out var v) /* the only getter that the exe has */ : s.TryGet(h, i, out v)) ? GameDataCheck.Show(v) + (v is byte[] ? $" of {s.Find(h)!.Room}" : "") : "-"; }
        return Of(t, G<bool>, G<int>, G<uint>, G<ulong>, G<float>, G<Vector2>, G<Vector3>, G<byte[]>, G<string>);
    }
    /// <summary>The bytes that are left of a character show as one broken character.</summary>
    internal static string Shown(string v) => Encoding.UTF8.GetString(GameDataText.Encode(v, false));
    private static void Set(T t, ulong h, int i, byte[] b, bool add)
    {
        bool P<V>(V v) => add ? _m.Store<V>(t).Add(h, i, v) : _m.Store<V>(t).Set(h, i, v); bool S<V>() where V : struct => P(MemoryMarshal.Read<V>(b));
        Of(t, () => P(b[0] != 0), S<int>, S<uint>, S<ulong>, S<float>, () => t == T.Vector2 ? _m.Set(t, (uint)h, 0, MemoryMarshal.Read<Vector2>(b)) /* the exe has only the setter that looks at the arrays first */ : S<Vector2>(), S<Vector3>, () => P(b), () => P(GameDataText.Decode(b, t >= T.WString16)));
    }
}
