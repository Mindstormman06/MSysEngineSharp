using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using MSysROMSharp.FileSystem;
using MSysROMSharp.Messages;
using MSysEngineSharp.Frame;
using MSysEngineSharp.Game;
using MSysEngineSharp.Jobs;
using MSysEngineSharp.Modules;

/// <summary>The cases of tools/ModuleTables/framereference.py: whole frames, job graphs that run, frame times, present intervals, and made-up tables.</summary>
static class FrameCheck
{
    /// <summary>The romfs with other files, or without some (null).</summary>
    sealed class TableDevice(IFileDevice files, Dictionary<string, byte[]?> tables) : IFileDevice
    {
        bool Mine(string p, out byte[]? t) => tables.TryGetValue(p, out t);
        public string Name => files.Name;
        public bool Exists(string p) => Mine(p, out var t) ? t != null : files.Exists(p);
        public bool TryRead(string p, out ReadOnlyMemory<byte> data) { if (!Mine(p, out var t)) return files.TryRead(p, out data); data = t; return t != null; }
        public IEnumerable<string> Enumerate(string d, string s = "*", bool r = false) => files.Enumerate(d, s, r);
    }
    const string Parent = "System/CombinationDataTable/P.pp__CombinationDataTableData.bgyml";
    static string PathOf(string table) => $"System/CombinationDataTableData/{table}.pp__CombinationDataTableData.bgyml";

    sealed class TracedGame : ZeldaGameSystem { protected override void CalcControllers() { base.CalcControllers(); System.Trace?.Invoke("sead ControllerMgr b0"); } }

    static string B(float v) => BitConverter.SingleToUInt32Bits(v).ToString("x8");
    static string B(uint[] v) => string.Join(' ', v.Select(x => x.ToString("x8")));
    static int Bit(bool b) => b ? 1 : 0;

    static void Time(List<string> o, FrameTime t, string arg)
    {
        o.Add($"time {arg}{B(t.DeltaFrame)} {B(t.DeltaTime)} {B(t.RawDeltaFrame)} {B(t.RawDeltaTime)}");
        o.Add("rates " + string.Join(' ', t.Rates.Select(r => $"{B(r.Current)} {B(r.Target)}"))); o.Add("cores " + string.Join(' ', t.Cores.Select(c => $"{B(c.DeltaFrame)} {B(c.DeltaTime)}")));
    }

    static void State(List<string> o, ModuleSystem s)
    {
        o.Add($"frame {s.FrameCount} flags {(uint)s.Flags:x} interval {s.Presentation.Interval}"); Time(o, s.Time, $"{B(s.CalcArg.DeltaTime)} {B(s.CalcArg.DeltaFrame)} ");
        var p = s.Physics; o.Add($"pause {B(s.Pause.Bits)} gsys {(int)s.GSysPause} physics {Bit(p.IsPaused):x8} {Bit(p.IsChanged):x8} {B(p.BaseStep)} {B(p.Step)} {B(p.Frequency)} {B(p.DeltaFrame)} {B(p.Rate)}");
        int c = Bit(s.Controllers.IsPaused); var g = s.Game as ZeldaGameSystem; o.Add($"controller {(uint)c << 11:x8} {B(s.Controllers.Bits)} {c} {c} {c} {c} {c} game {(g == null ? 0 : g.IsPlayerControllerPaused ? 2 : 1)} {(g?.SkipControllers == true ? 1 : 0)}");
    }

    static uint H(string s) => Convert.ToUInt32(s, 16);
    static float F(string s) => BitConverter.UInt32BitsToSingle(H(s));

    static bool? Request(string[] a, int i, PauseMgr? pause, TimeRateMgr? rates) => a[i] switch
    {
        "pause" => pause!.Request(H(a[i + 1])), "release" => pause!.Release(H(a[i + 1])),
        "rate" => rates!.SetFrames(int.Parse(a[i + 1]), uint.Parse(a[i + 2])), "rateOff" => rates!.ClearFrames(int.Parse(a[i + 1])),
        "hold" => rates!.Hold(int.Parse(a[i + 1])), "letGo" => rates!.Release(int.Parse(a[i + 1])), _ => null,
    };

    static List<string> Frames(string[] head, List<string> want, ResourceSystem r, IFileDevice romfs)
    {
        if (head[2] != "-") r = StartupCheck.Open(new TableDevice(romfs, new() { [PathOf(PauseMgr.TableName)] = head[1] == "2" ? null : Convert.FromBase64String(head[2]), [PathOf(PauseMgr.OtherTableName)] = head[1] == "2" ? Convert.FromBase64String(head[2]) : null, [PathOf(TimeRateMgr.TableName)] = Convert.FromBase64String(head[3]) }));
        var o = new List<string>(); var actions = new Dictionary<string, string[]>();
        var s = new ModuleSystem(head[1] == "0" ? new StartupCheck.NoGame() : new TracedGame(), r, SystemRegion.Japan, SystemLanguage.Japanese);
        s.Prepare(head[2] == "-"); s.Flags |= ModuleSystemFlags.LoadBootupPack;       // the game's own table for the pauses is in the bootup pack, which comes before other files
        var actor = (ActorModule)s.Modules[ActorModule.Slot].Module; actor.SystemJobsWithDraw = false; actor.WithoutProcesses = true;
        s.Trace = t => { o.Add(t); if (t.StartsWith("calc ") || t.StartsWith("gsysCalc ")) { var c = t.Split(' '); if (actions.TryGetValue(c[0] + " " + c[2], out var a)) Request(a, 3, s.PauseMgr, s.TimeRates); } };
        foreach (var l in want)
        {
            if (!l.StartsWith("> ")) continue;
            o.Add(l); var a = l[2..].Split(' ');
            switch (a[0])
            {
                case "process": s.PauseMgr.ProcessRequests(); break;
                case "controllers": s.UpdateControllerPause(); break;
                case "fix": s.SetFixedInterval(a[1] == "1"); break;
                case "multiplier": s.Time.Multiplier = F(a[1]); break;
                case "option": actor.SystemJobsWithDraw = a[1] == "1"; break;
                case "at": actions[a[1] + " " + a[2]] = a; break;
                case "frame": s.Presentation.Update(long.Parse(a[1])); s.Draw(); o.Add("calc phase"); s.Calc(); State(o, s); actions.Clear(); break;
                default: o.Add($"r {Bit(Request(a, 0, s.PauseMgr, s.TimeRates)!.Value)}"); break;
            }
        }
        return o;
    }

    static List<string> Times(List<string> want, ResourceSystem r)
    {
        var o = new List<string>(); var t = new FrameTime(); var m = new TimeRateMgr(CombinationTable.Load(r, TimeRateMgr.TableName), Enum.GetNames<TimeRateTarget>(), Enum.GetNames<TimeRateReason>());
        foreach (var l in want)
        {
            if (!l.StartsWith("> ")) continue;
            o.Add(l); var a = l[2..].Split(' ');
            if (a[0] == "update") { t.Update(int.Parse(a[1]), m); Time(o, t, ""); } else if (a[0] == "multiplier") t.Multiplier = F(a[1]); else o.Add($"r {Bit(Request(a, 0, null, m)!.Value)}");
        }
        return o;
    }

    static List<string> Presents(string[] c, List<string> want)
    {
        var p = new PresentationInfo { Min = int.Parse(c[1]), Max = int.Parse(c[2]), Margin = F(c[3]), WaitUp = int.Parse(c[4]), WaitDown = int.Parse(c[5]), Interval = int.Parse(c[6]), WantedInterval = int.Parse(c[6]) };
        return [want[0], string.Join(' ', want[0][2..].Split(' ').Select(t => { if (t is "on" or "off") p.SetFixed(t == "on"); else p.Update(long.Parse(t)); return $"{p.Interval}/{p.WantedInterval}/{p.SlowFrames}/{p.FramesToWait}"; }))];
    }

    static List<string> Queue(string turns, List<string> want)
    {
        var o = new List<string>(); var jobs = want.Where(l => l.StartsWith("> job")).ToArray(); var deps = want.Where(l => l.StartsWith("> dep")).ToArray(); var g = new DependencyJobGraph((ushort)jobs.Length, (ushort)(deps.Length + 1)); int ran = 0;
        foreach (var l in jobs) { int n = g.Jobs.Count; var a = l.Split(' '); o.Add(l); g.RegisterJob(new(new($"{n}", r => o.Add($"job {r.Core} {n}")), ushort.Parse(a[2]), null, byte.Parse(a[5])) { Count = ushort.Parse(a[3]), Kind = byte.Parse(a[4]) }); }
        foreach (var l in deps) { var a = l.Split(' '); o.Add(l); g.AddDependency(ushort.Parse(a[2]), ushort.Parse(a[3])); }
        var w = new JobWorkers { LeavesTurn = () => turns[ran++ % turns.Length] == '1' }; w.Submit(g);
        try { w.Run(); o.Add("end"); } catch (InvalidOperationException) { o.Add("hang"); }
        return o;
    }

    static List<string> Table(string[] c, IFileDevice romfs)
    {
        var o = new List<string>(); bool pause = c[1] == "pause"; string name = pause ? PauseMgr.TableName : TimeRateMgr.TableName;
        var r = new ResourceSystem(new TableDevice(romfs, new() { [PathOf(name)] = Convert.FromBase64String(c[2]), [Parent] = c[3] == "-" ? null : Convert.FromBase64String(c[3]) }));
        try
        {
            var table = CombinationTable.Load(r, name)!;
            if (!pause) { var m = new TimeRateMgr(table, Enum.GetNames<TimeRateTarget>(), Enum.GetNames<TimeRateReason>()); o.Add($"rates {m.Requests.Count}"); for (int i = 0; i < m.Requests.Count; i++) o.Add($"rate {i} {m.Requests[i].Name} {string.Join(' ', m.Requests[i].Rates.Select(B))}"); return o; }
            var info = new PauseInfo(); var p = new PauseMgr(r, info); foreach (var x in p.Pauses) o.Add($"pause {x.Name} {x.NameHash:x8} {B(x.Targets)}");
            // the exe's hash table
            int size = p.Pauses.Count == 0 ? 0 : table.Rows.Count * 2; var at = new uint[size]; foreach (uint h in info.Targets.OrderBy(t => t.Value).Select(t => t.Key)) { uint i = h % (uint)size; while (at[i] != 0) i = (i + 1) % (uint)size; at[i] = h; }
            o.Add($"targets {info.Targets.Count} {size}"); for (int i = 0; i < size; i++) if (at[i] != 0) o.Add($"target {i} {at[i]:x8} {info.Targets[at[i]]}");
            return o;
        }
        catch (InvalidDataException) { return ["crash"]; }
    }

    public static int Run(string[] args)
    {
        string path = args.Length > 2 ? args[2] : Path.Combine(Folder(), "Frames-1.2.1.txt.gz"); var lines = new List<string>();
        using (var z = new StreamReader(new GZipStream(File.OpenRead(path), CompressionMode.Decompress), Encoding.UTF8)) while (z.ReadLine() is { } l) lines.Add(l);
        var romfs = new RomfsDevice(args[1]); var shared = StartupCheck.Open(romfs); var count = new SortedDictionary<string, (int Cases, int Lines, int Wrong)>();
        static bool Head(string l) => l == "times" || l.StartsWith("table\t") || l.StartsWith("present\t") || l.StartsWith("queue\t") || l.StartsWith("frames\t") || l.StartsWith("option\t");
        for (int i = 0; i < lines.Count;)
        {
            string head = lines[i]; int end = i + 1; while (end < lines.Count && !Head(lines[end])) end++;
            var c = head.Split('\t'); var want = lines[(i + 1)..end]; List<string> got;
            try
            {
                got = c[0] switch { "option" => [], "table" => Table(c, romfs), "times" => Times(want, shared), "present" => Presents(c, want), "queue" => Queue(c[1], want), _ => Frames(c, want, shared, romfs) };
                if (c[0] == "option") { var s = new ModuleSystem(new ZeldaGameSystem(), shared, SystemRegion.Japan, SystemLanguage.Japanese); s.Prepare(); if (Bit(((ActorModule)s.Modules[ActorModule.Slot].Module).SystemJobsWithDraw).ToString() != c[1]) got = ["other"]; }
            }
            catch (Exception e) when (e is not OutOfMemoryException) { got = [e.ToString()]; }
            int at = 0; while (at < want.Count && at < got.Count && want[at] == got[at]) at++; bool ok = at == want.Count && at == got.Count;
            var n = count.GetValueOrDefault(c[0]); count[c[0]] = (n.Cases + 1, n.Lines + want.Count, n.Wrong + (ok ? 0 : 1));
            if (!ok && n.Wrong < 3) Console.WriteLine($"DIFFERENT: {(head.Length > 200 ? head[..200] : head)} (line {i + 1})\n  line {at} of {want.Count}: exe \"{want.ElementAtOrDefault(at)}\", library \"{got.ElementAtOrDefault(at)}\"");
            i = end;
        }
        foreach (var (k, n) in count) Console.WriteLine($"{k switch { "frames" => "runs of whole frames", "option" => "setting of the actor module", "present" => "runs of the present interval", "queue" => "job graphs on three cores", "table" => "made-up tables", _ => "runs of the frame time" }}: {n.Cases} cases, {n.Lines} lines, {n.Wrong} different");
        return count.Count == 6 && count.Values.All(n => n.Wrong == 0) ? 0 : 1;
    }

    static string Folder([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
