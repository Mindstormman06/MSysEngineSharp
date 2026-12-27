using System.IO.Compression;
using System.Runtime.CompilerServices;
using MSysROMSharp.FileSystem;
using MSysROMSharp.Messages;
using MSysEngineSharp.Frame;
using MSysEngineSharp.Game;
using MSysEngineSharp.Jobs;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Systems;

/// <summary>The cases of tools/ModuleTables/reference.py: whole startups, orders with made-up answers of the manager, and random calls to job graphs.</summary>
static class StartupCheck
{
    /// <summary>The romfs with some files left out or changed.</summary>
    sealed class CaseDevice(IFileDevice files, bool heaps, bool addresses, byte[]? mask) : IFileDevice
    {
        const string Mask = "System/RegionLangMask.txt";
        public string Name => files.Name;
        bool Hidden(string p) => (!heaps && p.Contains("System/HeapSize/")) || (!addresses && p.Contains("System/AddressTable/")) || (mask == null && p == Mask);
        public bool Exists(string path) => !Hidden(path) && (path == Mask || files.Exists(path));
        public bool TryRead(string path, out ReadOnlyMemory<byte> data) { data = default; if (Hidden(path)) return false; if (path == Mask) { data = mask; return true; } return files.TryRead(path, out data); }
        public IEnumerable<string> Enumerate(string directory, string searchPattern = "*", bool recursive = false) => files.Enumerate(directory, searchPattern, recursive);
    }

    /// <summary>A game that adds nothing to the engine.</summary>
    internal sealed class NoGame(ModuleMgr? manager = null) : GameSystem
    {
        public override ModuleMgr? GetModuleMgr() => manager;
        public override void RegisterActorClasses() { }
        public override void Initialize() { }
        public override void PostPrepareModule(int slot) { }
        public override void CalcController(PauseInfo pause) => System.Trace?.Invoke("GameSystem calcController");
        public override MSysEngineSharp.Scenes.Scene CreateScene(MSysEngineSharp.Scenes.SceneModule sceneModule, MSysROMSharp.Param.GeneralFormatDocument sceneParam, EngineHeap heap) => new(sceneModule);
        public override object? CreateRSDBMgr(EngineHeap heap) => null;
        public override void PostInitializeModules(EngineHeap heap) { }
    }

    sealed class EngineAnswers(byte defer, int consume) : ModuleMgr { public override byte DeferModuleIndex => defer; public override int ConsumeAllHeapOnPrepare => consume; }
    sealed class GameAnswers(byte defer, int consume) : GameModuleMgr { public override byte DeferModuleIndex => defer; public override int ConsumeAllHeapOnPrepare => consume; }

    /// <summary>Uses some of its heap in each method, by the formula of reference.py.</summary>
    sealed class HeapUser(ModuleSystem system, ModuleInfo info, int seed) : StandInModule(system, info)
    {
        void Use(PrepareArg arg, int phase)
        {
            if (arg.Heap == null) return;
            long n = System.HeapSizes?.GetHeapSize(ClassName) ?? 0, v = (Info.Slot * 7919L + phase * 104729L + seed * 15485863L) % 1000003;
            arg.Heap.Used = seed == 0 ? 0 : seed > 0 ? v % 3 == 0 ? 0 : v % 3 == 1 ? v % 4096 : v : n < 0x109 ? 5 : new[] { n, n - 0x108, n - 0x109, 0, n - 1, 5 }[(Info.Slot * 31 + phase / 8 - seed) % 6];
        }
        public override void Prepare(PrepareArg arg) => Use(arg, 0x28);
        public override void PreloadPrepare(PrepareArg arg) => Use(arg, 0x38);
        public override void PostPrepare(PrepareArg arg) => Use(arg, 0x40);
        public override void PostWorkerPrepare(PrepareArg arg) => Use(arg, 0x48);
        public override void ActorPrepare(PrepareArg arg) => Use(arg, 0x50);
    }

    /// <summary>
    /// The romfs with the table of the pauses as a file too. It is in the bootup pack, and the game crashes in the cases without that. In the emulator nothing read it there.
    /// </summary>
    sealed class PauseTableDevice(IFileDevice files) : IFileDevice
    {
        static readonly string Table = $"System/CombinationDataTableData/{PauseMgr.TableName}.pp__CombinationDataTableData.bgyml";
        byte[]? _table;
        public string Name => files.Name;
        public bool Exists(string p) => p == Table || files.Exists(p);
        public bool TryRead(string p, out ReadOnlyMemory<byte> data)
        {
            if (p != Table) return files.TryRead(p, out data);
            if (_table == null) { var r = new ResourceSystem(files); r.LoadZsDic(); _table = r.OpenArchive(ResourceSystem.BootupArchivePath).GetFile(Table).ToArray(); }
            data = _table; return true;
        }
        public IEnumerable<string> Enumerate(string directory, string searchPattern = "*", bool recursive = false) => files.Enumerate(directory, searchPattern, recursive);
    }

    static ResourceSystem OpenWithPauses(IFileDevice device) => Open(new PauseTableDevice(device));
    internal static ResourceSystem Open(IFileDevice device) { var r = new ResourceSystem(device); r.LoadZsDic(); r.LoadResourceSizeTable(); return r; }

    static void Graph(List<string> o, string name, DependencyJobGraph g)
    {
        o.Add($"graph {name} {g.MaxJobs} {g.MaxLinks} {g.MaxLinks}"); var user = new Dictionary<ushort, int>(); for (int i = 0; i < 256; i++) if (g.GetId((byte)i) is var id and not DependencyJobGraph.NoJob) user[id] = i;
        foreach (var j in g.Jobs) o.Add($"job\t{j.Id}\t{j.Priority}\t{j.Count}\t{j.Kind}\t{j.CoreBits & 0x1f}\t{j.Held}\t{j.Tag}\t{j.Job.Name}\t{(user.TryGetValue(j.Id, out int u) ? u : "-")}\t{(j.Job is GSysStageJob s ? s.Flags.ToString("x") : "-")}");
        foreach (var d in g.Dependencies) o.Add($"dep {d.Parent} {d.Dependent}");
        foreach (var d in g.UserDependencies) o.Add($"user {d.Parent} {d.Dependent} {(d.Resolved ? 1 : 0)}");
    }

    static void Graphs(List<string> o, ModuleSystem s) { Graph(o, "system", s.SystemJobs); Graph(o, "background", s.BackgroundJobs); Graph(o, "gsysCalc", s.GSysCalcJobs); Graph(o, "gsysDraw", s.GSysDrawJobs); }

    static List<string> Full(string[] c, IFileDevice romfs)
    {
        bool game = c[2] == "1"; var r = OpenWithPauses(new CaseDevice(romfs, c[3] == "1", c[4] == "1", c[7] switch { "-" => null, "empty" => [], var h => Convert.FromHexString(h) }));
        var s = new ModuleSystem(game ? new ZeldaGameSystem() : new NoGame(), r, SystemRegion.Japan, SystemLanguage.Japanese) { Flags = (ModuleSystemFlags)(uint.Parse(c[6]) & ~0x10u) };
        // The two startups of the real game and of the engine find out by themselves how many loading threads there are.
        if (c[1] is not ("the game" or "the engine alone")) s.LoadingThreadsForTest = c[5] == "1" ? 2 : 1;
        var o = new List<string>(); s.Trace = t => o.Add("t " + t); s.Prepare((uint.Parse(c[6]) & 0x10) != 0); s.Trace = null; Graphs(o, s);
        foreach (var m in s.Modules) o.Add($"hash {m.Index} {m.NameHash} {m.Name}");
        if (game) { o.Add("value\t2\t" + s.Manager.GetModuleCreateArg(s, 2, s.Heap)!.Get<string>(0x108)); o.Add("value\t14\t" + s.Manager.GetModuleCreateArg(s, 14, s.Heap)!.Get<string>(0x18)); o.Add("value\t22\t" + s.Manager.GetModuleCreateArg(s, 22, s.Heap)!.Get<byte>(0x5c)); }
        o.Add($"calc {BitConverter.SingleToUInt32Bits(s.CalcArg.DeltaTime):x8} {BitConverter.SingleToUInt32Bits(s.CalcArg.DeltaFrame):x8}"); return o;
    }

    static List<string> Order(string[] c, ResourceSystem r)
    {
        var v = Array.ConvertAll(c[1..], int.Parse); ModuleMgr m = v[0] == 1 ? new GameAnswers((byte)v[4], v[5]) : new EngineAnswers((byte)v[4], v[5]);
        for (int i = 0; i < m.SlotCount; i++) m.Factories[i] = (s, info) => new HeapUser(s, info, v[7]);
        var o = new List<string>(); var s = new ModuleSystem(new NoGame(m), r, SystemRegion.Japan, SystemLanguage.Japanese) { Flags = (ModuleSystemFlags)v[3], CountForTest = v[6], LoadingThreadsForTest = v[2] == 1 ? 2 : 1 };
        if (v[1] == 0) s.HeapSizes = null;
        s.CreateModules(); s.Trace = t => o.Add("t " + t); s.InitializeModules(); return o;
    }

    static List<string> Calls(string[] c, IEnumerable<string> lines)
    {
        var g = new DependencyJobGraph(ushort.Parse(c[1]), ushort.Parse(c[2])); var job = new Job("x"); var o = new List<string>();
        foreach (var l in lines)
        {
            if (!l.StartsWith("o ")) break;
            var a = l.Split(' '); byte B(int i) => byte.Parse(a[i]);
            switch (a[1])
            {
                case "job":
                    ushort id = g.RegisterJob(new(job, ushort.Parse(a[3]), a[2] == "-" ? null : B(2), B(6)) { Count = ushort.Parse(a[4]), Kind = B(5), Held = B(7), Tag = int.Parse(a[8]) });
                    o.Add(string.Join(' ', a[..9]) + " " + id); continue;
                case "user": g.AddUserDependency(B(2), B(3)); break;
                case "dep": g.AddDependency(B(2), B(3)); break;
                case "fromUser": g.AddDependencyByParentUserId(B(2), B(3)); break;
                case "toUser": g.AddDependencyByDependentUserId(B(2), B(3)); break;
                case "clear": g.Clear(); break;
            }
            o.Add(l);
        }
        Graph(o, "system", g); return o;
    }

    public static int Run(string[] args)
    {
        string path = args.Length > 2 ? args[2] : Path.Combine(Folder(), "Startup-1.2.1.txt.gz"); var lines = new List<string>();
        using (var z = new StreamReader(new GZipStream(File.OpenRead(path), CompressionMode.Decompress))) while (z.ReadLine() is { } l) lines.Add(l);
        var romfs = new RomfsDevice(args[1]); var shared = OpenWithPauses(romfs); var count = new SortedDictionary<string, (int Cases, int Lines, int Wrong)>(); static bool Head(string l) => l.StartsWith("full\t") || l.StartsWith("order\t") || l.StartsWith("ops ");
        for (int i = 0; i < lines.Count;)
        {
            string head = lines[i]; int end = i + 1; while (end < lines.Count && !Head(lines[end])) end++;
            var c = head.Split(head.StartsWith("ops") ? ' ' : '\t'); var want = lines[(i + 1)..end];
            var got = c[0] switch { "full" => Full(c, romfs), "order" => Order(c, shared), _ => Calls(c, want) };
            int at = 0; while (at < want.Count && at < got.Count && want[at] == got[at]) at++; bool ok = at == want.Count && at == got.Count;
            var n = count.GetValueOrDefault(c[0]); count[c[0]] = (n.Cases + 1, n.Lines + want.Count, n.Wrong + (ok ? 0 : 1));
            if (!ok && n.Wrong < 5) Console.WriteLine($"DIFFERENT: {head}\n  line {at} of {want.Count}: exe \"{want.ElementAtOrDefault(at)}\", library \"{got.ElementAtOrDefault(at)}\"");
            i = end;
        }
        foreach (var (k, n) in count) Console.WriteLine($"{k switch { "full" => "whole startups", "order" => "orders of the prepare calls", _ => "job graphs with random calls" }}: {n.Cases} cases, {n.Lines} lines, {n.Wrong} different");
        return count.Count == 3 && count.Values.All(n => n.Wrong == 0) ? 0 : 1;
    }

    static string Folder([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

    public static int Show(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8; bool game = args.Length < 3; var o = new List<string>();
        var s = new ModuleSystem(game ? new ZeldaGameSystem() : new NoGame(), ResourceSystem.OpenRomfs(args[1]), SystemRegion.America, SystemLanguage.English) { Trace = o.Add }; s.Prepare(); Graphs(o, s);
        for (int i = 0; i < 2; i++) { s.RunFrame(); o.Add($"frame {s.FrameCount}: {s.Time.DeltaTime} s, interval {s.Presentation.Interval}"); }
        foreach (var l in o) Console.WriteLine(l);
        Console.WriteLine($"stand-ins used: {s.StandIns.Used.Count}"); foreach (var (n, c) in s.StandIns.Used) Console.WriteLine($"  {n} ({c})");
        if (s.Game is ZeldaGameSystem z) Console.WriteLine($"boot flags: {z.BootFlags}");
        return 0;
    }
}
