using System.IO.Compression;
using System.Reflection;
using System.Runtime.CompilerServices;
using MSysROMSharp;
using MSysROMSharp.Banc;
using MSysROMSharp.Byml;
using MSysROMSharp.FileSystem;
using MSysROMSharp.Messages;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Game;
using MSysEngineSharp.Game.Actors;
using MSysEngineSharp.Game.Maps;
using MSysEngineSharp.GameData;
using MSysEngineSharp.Maps;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Processes;

/// <summary>Loads maps of the game with made-up save data, and compares what is in each PreActor then. The reference is made by tools/ModuleTables/fillreference.py.</summary>
sealed class FillCheck(ModuleSystem system)
{
    const uint Rows = 8, Columns = 10; static readonly uint[] Lists = [0xce0c4dfe, 0x9c549e51, 0xed6b585d]; const ulong Format = 0x8800;     // the bits of +0x9c that another function puts in (--ranges has them)
    readonly Dictionary<PreActor, string> _events = [];

    static uint Mix(ulong h, uint seed, uint n) => (uint)((h ^ h >> 32 ^ (ulong)seed * 0x9e3779b1) * 0x85ebca6b >> 13 & 0xffff) % n;       // the same as in the recorder
    static T New<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
    static void Put(object o, string name, object? value)
    {
        for (var t = o.GetType(); t != null; t = t.BaseType) foreach (var n in new[] { name, $"<{name}>k__BackingField" }) if (t.GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) is { } f) { f.SetValue(o, value); return; }
        throw new MissingFieldException(o.GetType().Name, name);
    }
    static string Folder([CallerFilePath] string f = "") => Path.GetDirectoryName(f)!;
    static uint Crc(ReadOnlySpan<byte> b) { uint c = ~0u; foreach (byte x in b) { c ^= x; for (int i = 0; i < 8; i++) c = c >> 1 ^ ((c & 1) != 0 ? 0xedb88320 : 0); } return ~c; }

    static readonly ByamlDocument Empty = new((byte[])[(byte)'Y', (byte)'B', 7, 0, .. new byte[12]]);
    /// <summary>The save data: what a seed says about each number that the map could ask for.</summary>
    static GameDataMgr Data(BancFile file, uint seed)
    {
        var d = new GameDataMgr(Empty); var bools = d.Store<bool>(GameDataType.Bool); var keys = d.Store<bool>(GameDataType.Bool64bitKey); var exps = (Dictionary<uint, GameDataBoolExp>)d.BoolExps; var structs = (Dictionary<uint, GameDataStruct>)d.Structs;
        void Flag(GameDataStore<bool> s, ulong hash, bool v) { if (s.Find(hash) == null) s.Register(new() { Hash = hash, Default = v, Values = [v] }); }
        Flag(bools, 1, false); Flag(bools, 2, true); void Name(uint h) { if (h == 0 || Mix(h, seed, 6) is < 2 and var _) return; uint v = Mix(h, seed, 6); if (v < 4) Flag(bools, h, (v & 1) != 0); else exps.TryAdd(h, new(h, [new(BoolExpOp.Bool, 1 + (v & 1), 0)])); }
        Name(MSysROMSharp.Hashing.Murmur3.Hash("SageOfFire_IsAfter_TouchSecretStone_Exp")); var members = Lists.Select(_ => new Dictionary<uint, uint>()).ToArray();
        foreach (var a in file.Actors)
        {
            foreach (ulong h in new[] { a.Hash, a.Hash ^ 2 }) if (h != 0 && Mix(h, seed + 7, 5) is >= 2 and var v) Flag(keys, h, v == 2);
            if (a.Presence is { FlagName.Length: > 0 } s) Name(s.Hash); for (int k = 0; k < 3; k++) if (a.GameDataHash != 0 && Mix(a.GameDataHash, seed + 11 + (uint)k, 7) == 0) members[k].TryAdd(a.GameDataHash, 1);
        }
        for (int k = 0; k < 3; k++) structs[Lists[k]] = new() { Hash = Lists[k], Members = members[k] }; return d;
    }

    sealed class Mgr(FillCheck c, ModuleSystem s, BaseProcMgr m) : ActorMgr(s, m, () => (m.Frame, m.Frame))
    {
        protected internal override void Disable(PreActor p) => c._events[p] = c._events.GetValueOrDefault(p) + "d"; protected internal override void Enable(PreActor p) => c._events[p] = c._events.GetValueOrDefault(p) + "e";
    }
    sealed class File(BancFile f) : IMapFiles { public MapFileState Poll(BancEntity map, out BancFile? file) { file = f; return MapFileState.Ready; } }

    IEnumerable<string> Go(string head)
    {
        var a = head[2..].Split('|'); uint seed = uint.Parse(a[1]); var b = a[2].Split(' ').Select(int.Parse).ToArray(); _events.Clear(); var file = system.Resources.LoadBanc(a[0], null)!; var data = Data(file, seed);
        var actors = new Mgr(this, system, ((ActorModule)system.Modules[ActorModule.Slot].Module!).Actors.Processes); actors.PreActors.Initialize([(20000, 0, 1024)]); var judge = new ActorPresenceJudge(actors) { ShowsAll = b[2] != 0 }; var filler = new MapFiller(actors, judge) { Data = () => data };
        if (b[1] >= 0)
        {
            var skies = Enumerable.Range(0, 65).Select(_ => { var k = New<BancLoadMgr.SkyMap>(); Put(k, "State", new PlacementMaps.Sky()); Put(k, "Merged", new List<PreActor>()); return k; }).ToArray(); var load = New<BancLoadMgr>(); Put(load, "_skies", skies); Put(load, "Forest", b[1]); Put(load, "_farDungeons", new PreActor?[4]); Put(load, "_frames", new List<PreActor>());
            Put(load, "Maps", new PlacementMaps { DeepHoles = 41, Columns = (int)Columns, Rows = (int)Rows, Caves = 202, Skies = [.. skies.Select(k => k.State)] }); filler.Maps = load;
        }
        var banc = new BancMgr(actors, new File(file)) { Game = filler }; if (banc.Request(b[0], a[0]) != b[0]) yield return "! not taken"; banc.Calc(); banc.RunThread(); var set = actors.PreActors.Find(banc[b[0]].Set)!; var at = new Dictionary<PreActor, int>(); foreach (var p in set.Actors) at[p] = at.Count;
        var no = new Dictionary<object, int>(ReferenceEqualityComparer.Instance); int Number(object? o) => o == null ? -1 : no.TryGetValue(o, out int n) ? n : no[o] = no.Count; var raw = new float[15];
        foreach (var p in set.Actors)
        {
            var t = p.Transform; raw = [t.Position.X, t.Position.Y, t.Position.Z, t.R00, t.R01, t.R02, t.R10, t.R11, t.R12, t.R20, t.R21, t.R22, p.Scale.X, p.Scale.Y, p.Scale.Z]; var bytes = new byte[60]; Buffer.BlockCopy(raw, 0, bytes, 0, 60);
            string links = string.Join('|', p.Links.Select(l => $"{(l.To == null ? -1 : at[l.To])} {l.Name}")), events = _events.GetValueOrDefault(p) ?? "-";
            yield return $"{p.Hash:x} {(uint)p.Flags & ~0x2800u:x} {(uint)p.Judge:x} {p.MoreFlags & ~Format & 0xffff:x} {p.TraverseKinds:x} {p.PresenceFlag:x} {(float.IsNaN(p.ExtraRadius) ? 0x7fc00000 : BitConverter.SingleToUInt32Bits(p.ExtraRadius)):x8} {events} {Crc(bytes):x8} {Number(p.AIGroup)} {Number(p.Simultaneous)} {Number(p.FarGroup)} {(links == "" ? 0 : Crc(System.Text.Encoding.UTF8.GetBytes(links))):x8}";
        }
        yield return filler.Maps is { } maps ? $"dungeon {string.Join(',', maps.FarDungeons.Select(p => p == null ? -1 : at[p]))} {(maps.DungeonFrames.Count == 0 ? "-" : string.Join(',', maps.DungeonFrames.Select(p => at[p])))}" : "dungeon none -";
    }

    public static int Run(string[] args)
    {
        var s = new ModuleSystem(new ZeldaGameSystem(), ResourceSystem.OpenRomfs(args[1]), SystemRegion.America, SystemLanguage.English); s.Prepare(); var c = new FillCheck(s); int maps = 0, all = 0, wrong = 0; var kinds = new SortedDictionary<string, (int N, string First)>();
        string[] names = ["hash", "flags", "judge", "more", "kinds", "presence", "radius", "events", "place", "ai", "together", "far", "links"];
        using var r = new StreamReader(new GZipStream(System.IO.File.OpenRead(args.Length > 2 ? args[2] : Path.Combine(Folder(), "Fill-1.2.1.txt.gz")), CompressionMode.Decompress)); string? line = r.ReadLine();
        while (line != null)
        {
            string head = line; var want = new List<string>(); while ((line = r.ReadLine()) != null && line[0] != '#') want.Add(line); maps++; all += want.Count - 1; List<string> got;
            try { got = [.. c.Go(head)]; } catch (Exception e) { got = []; Note("stopped: " + e.GetType().Name, $"{head}: {e}"); }
            if (got.Count != want.Count) Note("count", $"{head}: {want.Count} {got.Count}");
            for (int i = 0; i < Math.Min(got.Count, want.Count); i++) if (got[i] != want[i]) { wrong++; var x = want[i].Split(' '); var y = got[i].Split(' '); for (int k = 0; k < x.Length; k++) if (x[k] != y[k]) Note(names[k], $"{head} {i}\n    exe  {want[i]}\n    here {got[i]}"); }
        }
        foreach (var (k, v) in kinds) Console.WriteLine($"{k}: {v.N}, first {v.First}"); Console.WriteLine($"filled from maps: {maps} maps, {all} PreActors, {wrong + (kinds.ContainsKey("count") || kinds.Keys.Any(k => k[0] == 's') ? 1 : 0)} different"); return kinds.Count == 0 ? 0 : 1;
        void Note(string k, string t) => kinds[k] = kinds.TryGetValue(k, out var v) ? (v.N + 1, v.First) : (1, t);
    }
}
