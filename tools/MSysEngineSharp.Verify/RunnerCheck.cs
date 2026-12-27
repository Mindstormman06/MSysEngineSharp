using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using MSysROMSharp.AI;
using MSysROMSharp.Archive;
using MSysROMSharp.FileSystem;
using MSysEngineSharp.Actors;
using MSysEngineSharp.AI;
using MSysEngineSharp.Systems;

/// <summary>
/// The cases of tools/ModuleTables/runnerreference.py: AI files of the game in the AI runner. Nodes and attachments with a name are scripted stand-ins on both sides: they write down what they read, and take
/// their answers from the same row of numbers.
/// </summary>
sealed class RunnerCheck : IAINodeFactory
{
    private static readonly AIType[] BoardOrder = [AIType.String, AIType.Int, AIType.Float, AIType.Bool, AIType.Vector3, AIType.Pointer];
    private readonly List<string> _out = []; private readonly AIController _c; private readonly string[] _strings; private readonly float[] _limits; private uint _row;

    private RunnerCheck(uint seed, AIFile[] files)
    {
        _seed = _row = seed; _strings = files.SelectMany(f => f.Nodes).Where(n => n.Type == AINodeType.StringSelector).SelectMany(n => n.Children.SkipLast(1)).Where(c => c.Condition is { ValueBlackboard: null }).Select(c => (string)c.Condition!.Value!).Distinct().Order(StringComparer.Ordinal).ToArray();
        _limits = files.SelectMany(f => f.Nodes).Where(n => n.Type == AINodeType.F32Selector).SelectMany(n => n.Children.SkipLast(1)).SelectMany(c => new[] { c.Condition!.ValueBlackboard == null ? c.Condition.Value : null, c.Condition.MaxBlackboard == null ? c.Condition.Max : null })
            .OfType<float>().Where(v => v != 0).Distinct().Order().ToArray();
        // the actor: its home, its place, its rotation
        _row = seed ^ 0x33333333; Vector3 home = NextVector(), at = NextVector(); var r = Enumerable.Range(0, 9).Select(_ => NextFloat()).ToArray(); _row = seed;
        _c = new(new() { Actor = new Someone(new(r[0], r[1], r[2], r[3], r[4], r[5], r[6], r[7], r[8], at), Transform.Identity.At(home)), Files = files, Factory = this, SlotCount = 1 + (int)((seed >> 1) % 4), Shared = (seed & 1) != 0 ? Shared : null, Random = new(seed), Report = t => { if (!t.EndsWith("compiled into the exe")) _out.Add("not built: " + t); } });
    }

    // values that several AIs share: whether there is one, and which, comes from its name
    private readonly uint _seed; private readonly Dictionary<(AIType, string, string), AICell?> _shared = [];
    private AICell? Shared(AIBlackboardEntry e)
    {
        var k = (e.Type, e.Name, e.FileName!); if (_shared.TryGetValue(k, out var c)) return c;
        uint h = 0x811c9dc5; foreach (byte b in Encoding.UTF8.GetBytes($"{(int)e.Type}|{e.Name}|{e.FileName}")) h = (h ^ b) * 0x01000193; uint row = _row; _row = h ^ _seed;
        if (Next(4) != 0) { c = new(e.Type); if (e.Type != AIType.Pointer) c.Value = NextValue(e.Type); else c.Pointer = NextValue(e.Type); }
        _row = row; return _shared[k] = c;
    }

    private sealed record Someone(Transform Transform, Transform HomeNow) : IAIActor;
    private Vector3 NextVector() => new(NextFloat(), NextFloat(), NextFloat());
    private int Next(int n) { _row = _row * 1664525 + 1013904223; return (int)((_row >> 8) % (uint)n); }
    private object? NextValue(AIType t) => t switch
    {
        AIType.Int => Next(4) != 0 ? Next(6) - 1 : Next(200) - 100, AIType.Bool => Next(2) != 0, AIType.Float => _limits.Length > 0 && Next(3) == 0 ? _limits[Next(_limits.Length)] : NextFloat(), AIType.String => _strings.Length > 0 ? _strings[Next(_strings.Length)] : "",
        AIType.Vector3 => NextVector(), _ => Next(3) is var p and not 0 ? p : null,
    };
    private float NextFloat() => (Next(401) - 200) / 8f;

    private static string Hex(float f) => float.IsNaN(f) ? "7fc00000" : BitConverter.SingleToUInt32Bits(f).ToString("x8");
    private static string Text(AIType t, AIRef r) => t switch { AIType.Int => r.Int.ToString(CultureInfo.InvariantCulture), AIType.Bool => r.Bool ? "1" : "0", AIType.Float => Hex(r.Float), AIType.String => $"\"{r.String}\"", AIType.Vector3 => $"{Hex(r.Vector.X)} {Hex(r.Vector.Y)} {Hex(r.Vector.Z)}", _ => $"{r.Pointer ?? 0}" };

    // a module comes from its file: in these recordings no module has a class in the exe
    public AIElement? CreateNode(AIContext context, AINode data) => data.Flags.HasFlag(AINodeFlags.ModuleCaller) ? null : new Node(this, context, data);
    public AIAttachmentElement CreateAttachment(AIContext context, AIAttachment data) => new Attached(this, context, data);

    private sealed class Node(RunnerCheck by, AIContext context, AINode data) : AIElement(context, data)
    {
        private readonly List<(char Kind, AIType Type, string Name, AIRef At)> _in = []; private AIResult _answer; private string Label => $"{Context.Index}.{Data.Index} {Data.Name}";
        protected internal override void Parse()
        {
            _in.Clear(); for (var t = AIType.Int; t <= AIType.Vector3; t++) foreach (var p in Data.Properties) if (p.Type == t) _in.Add(('p', t, p.Name, Property(t, p.Name)));
            for (var t = AIType.Int; t <= AIType.Pointer; t++) foreach (var i in Data.Inputs) if (i.Type == t && !i.IsMultiple) _in.Add(('i', t, i.Name, Input(t, i.Name)));
        }
        private void Answer(string what, bool first)
        {
            by._out.Add($"{what} {Label}{string.Concat(_in.Select(x => $" {x.Kind}{(int)x.Type} {x.Name}={Text(x.Type, x.At)}"))}");
            for (var t = AIType.Int; t <= AIType.Pointer; t++) foreach (var o in Data.Outputs) if (o.Type == t && by.Next(3) != 0) Output(t, o.Name)!.Value = by.NextValue(t);
            int r = by.Next(16); _answer = r < 10 ? AIResult.Busy : r < 13 ? AIResult.Success : r < 15 ? AIResult.None : AIResult.Failure;
            if (Data.Children.Count > 0 && (first || by.Next(8) == 0)) SetChild(by.Next(Data.Children.Count));
        }
        protected override void Enter(in AIStep step) => Answer("enter", true);
        protected override void Update(in AIStep step) => Answer("update", false);
        protected override void Leave(in AIStep step) => by._out.Add($"leave {Label}");
        protected internal override AIResult GetResult() => _answer;
    }

    private sealed class Attached(RunnerCheck by, AIContext context, AIAttachment data) : AIAttachmentElement(context, data)
    {
        private readonly List<(AIType Type, string Name, AIRef At)> _in = []; private string Label => $"{Context.Index}.{Context.AttachmentElements.ToList().IndexOf(this)} {Data.Name}";
        protected internal override void Parse() { _in.Clear(); for (var t = AIType.Int; t <= AIType.Vector3; t++) foreach (var p in Data.Properties) if (p.Type == t) _in.Add((t, p.Name, Property(t, p.Name))); }
        private void Write(string what) => by._out.Add($"attachment {what} {Label}{string.Concat(_in.Select(x => $" p{(int)x.Type} {x.Name}={Text(x.Type, x.At)}"))}");
        protected internal override void Enter(in AIStep step) => Write("enter");
        protected internal override void Update(in AIStep step) => Write("update");
        protected internal override void Leave(in AIStep step) => by._out.Add($"attachment leave {Label}");
    }

    private void State()
    {
        _out.Add($"result {(int)_c.Contexts[0].GetResult()}");
        foreach (var c in _c.Contexts)
        {
            for (int j = 0; j < c.Slots.Count; j++) if (c.Slots[j] is { State: not AISlotState.Empty } s) _out.Add($"active {c.Index}.{j} {(s.Node is { } n ? $"{c.Index}.{n.Data.Index}" : "-")} {(int)s.State}{(s.State is AISlotState.NextNow or AISlotState.NextFrame ? $" next {s.Next}" : "")}");
            var l = c.Elements.Where(e => e != null && (e.Flags & AIElementFlags.Entered) != 0).Select(e => $"{e!.Data.Index}:{(int)e.Result}{(e.Child != AIElement.NoChild ? $">{e.Child}" : "")}{(e.Skips != 0 ? $"!{e.Skips:x}" : "")}").ToArray();
            if (l.Length > 0) _out.Add($"in {c.Index} {string.Join(' ', l)}");
        }
    }

    private void Values()
    {
        foreach (var c in _c.Contexts)
        {
            foreach (var e in c.Elements) if (e is { Data.Outputs.Count: > 0 }) _out.Add($"out {c.Index}.{e.Data.Index} {string.Join(' ', Enumerable.Range(0, 6).SelectMany(t => e.Data.Outputs.Where(o => (int)o.Type == t).Select((_, k) => Text((AIType)t, new(e.OutputAt((AIType)t, k))))))}");
            var l = BoardOrder.SelectMany(t => Enumerable.Range(0, c.Blackboard.Count(t)).Select(k => Text(t, new(c.Blackboard[t, k])))).ToArray(); if (l.Length > 0) _out.Add($"board {c.Index} {string.Join(' ', l)}");
        }
    }

    private void Do(string line)
    {
        var w = line.Split(' ', 3); static float F(string s) => BitConverter.UInt32BitsToSingle(Convert.ToUInt32(s, 16));
        switch (w[0].Split('\t')[0])
        {
            case "command": string name = w.Length > 2 ? w[2] : ""; _out.Add($"command {name} {(_c.SetCommand(name, w[1] == "1") ? 1 : 0)}"); break;
            case "calc": float f = F(w[1]); _c.Calc(f, (float)(f / 30.0)); State(); break;
            case "leave": _c.LeaveAll(); _out.Add("left"); State(); break;
            case "values": Values(); break;
            case "shared": var q = line.Split('\t'); var st = (AIType)int.Parse(q[1]); var u = q[4].Split(' '); if (!_shared.TryGetValue((st, q[2], q[3]), out var cell) || cell == null) { _out.Add("not shared"); break; }
                cell.Value = st switch { AIType.Int => int.Parse(q[4], CultureInfo.InvariantCulture), AIType.Bool => q[4] == "1", AIType.Float => F(q[4]), AIType.String => q[4][1..^1], _ => new Vector3(F(u[0]), F(u[1]), F(u[2])) }; break;
            // one function of expressions that asks the blackboard, by itself
            case "ask": var ask = line.Split('\t'); var mem = new ExpressionMemory(40); if (ask[3].StartsWith('#')) mem.SetInt(0, int.Parse(ask[3][1..])); else mem.SetString(0, ask[3]);
                ExpressionFunctions.All[ask[2]](mem, 0, new(_c.Contexts[int.Parse(ask[1])], false)); _out.Add("answer " + (ask[2].Contains("String, ") && ask[2].Split('(')[1].StartsWith(" String") ? $"\"{mem.GetString(0)}\"" : string.Join(' ', Enumerable.Range(0, ask[2].Contains("( Vector3F") ? 3 : 1).Select(x => ask[2].Contains("( Bool") ? (mem.GetInt(0) & 0xff).ToString() : mem.GetInt(4 * x).ToString("x8"))))); break;
            case "set":
                var a = line.Split(' ', 5); var t = (AIType)int.Parse(a[2]); var to = _c.Contexts[int.Parse(a[1])].Blackboard.Target(t, a[3])!; var v = a[4].Split(' ');
                to.Value = t switch { AIType.Int => int.Parse(a[4], CultureInfo.InvariantCulture), AIType.Bool => a[4] == "1", AIType.Float => F(a[4]), AIType.String => a[4][1..^1], _ => new Vector3(F(v[0]), F(v[1]), F(v[2])) }; break;
        }
    }

    // ---- files

    private static Dictionary<string, SarcArchive> _packs = [];
    private static AIFile Open(ResourceSystem rom, string at)
    {
        var w = at.Split('|'); var data = w[1].StartsWith('=') ? Convert.FromBase64String(w[1][1..]) : w[1].Length == 0 ? rom.Load(w[0]).Data : Pack(rom, w[1]).GetFile(w[0]); if (w.Length == 2) return new(data);
        // changed settings: offset=word
        var b = data.ToArray(); foreach (string x in w[2..]) { var p = x.Split('='); BitConverter.TryWriteBytes(b.AsSpan(Convert.ToInt32(p[0], 16)), Convert.ToUInt32(p[1], 16)); } return new(b);
    }
    private static SarcArchive Pack(ResourceSystem rom, string path) { if (_packs.Count > 300) { _packs = []; rom.ClearArchiveCache(); } return _packs.TryGetValue(path, out var p) ? p : _packs[path] = rom.OpenArchive(path); }

    public static int WriteFiles(string[] args)
    {
        var rom = ResourceSystem.OpenRomfs(args[1]); Directory.CreateDirectory(args[2]); var index = new SortedDictionary<string, string>(StringComparer.Ordinal);
        void Add(string path, string container, Func<ReadOnlyMemory<byte>> data) { if (index.TryAdd(path, container)) File.WriteAllBytes(Path.Combine(args[2], path.Replace('/', '_')), data().ToArray()); }
        foreach (string folder in new[] { "AI", "Logic", "Sequence" }) if (Directory.Exists(Path.Combine(args[1], folder)))
            foreach (string f in Directory.EnumerateFiles(Path.Combine(args[1], folder), "*.ainb*", SearchOption.AllDirectories)) { string p = Path.GetRelativePath(args[1], f).Replace('\\', '/').Replace(".zs", ""); Add(p, "", () => rom.Load(p).Data); }
        foreach (string f in Directory.EnumerateFiles(Path.Combine(args[1], "Pack"), "*.pack*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string p = Path.GetRelativePath(args[1], f).Replace('\\', '/').Replace(".zs", ""); SarcArchive a; try { a = rom.OpenArchive(p); } catch (Exception e) { Console.WriteLine($"{p}: {e.Message}"); continue; }
            foreach (var e in a.Entries) if (e.Name is { } n && n.EndsWith(".ainb")) Add(n, p, () => a.GetFile(n)); rom.ClearArchiveCache();
        }
        File.WriteAllLines(Path.Combine(args[2], "index.txt"), index.Select(x => $"{x.Key}\t{x.Value}")); Console.WriteLine($"{index.Count} files"); return 0;
    }

    public static int Run(string[] args)
    {
        string file = args.Length > 2 ? args[2] : Path.Combine(Folder(), "Runner-1.2.1.txt.gz"); int only = args.Length > 4 ? int.Parse(args[3]) : -1;
        var rom = ResourceSystem.OpenRomfs(args[1]); using var g = new StreamReader(new GZipStream(File.OpenRead(file), CompressionMode.Decompress), Encoding.UTF8);
        int cases = 0, bad = 0; long lines = 0; var clock = Stopwatch.StartNew(); var kinds = new Dictionary<string, int>(); var body = new List<string>(); string? head = g.ReadLine();
        // the functions of expressions one by one
        int calls = 0, badCalls = 0; var any = new AIController(new() { Files = [Open(rom, "Sequence/FormalSequence.root.ainb|")], Random = new(0) }); var names = new HashSet<string>();
        for (; head != null && head.StartsWith("function\t"); head = g.ReadLine(), calls++)
        {
            var w = head.Split('\t'); var m = new ExpressionMemory(40); byte[] before = Convert.FromHexString(w[3]), after = Convert.FromHexString(w[4]); names.Add(w[1]); for (int i = 0; i < 40; i += 4) m.SetInt(i, BitConverter.ToInt32(before, i));
            any.Random.Init(uint.Parse(w[2])); ExpressionFunctions.All[w[1]](m, 0, new(any.Contexts[0], false));
            for (int i = 0; i < 40; i += 4) if (m.GetInt(i) is var x && BitConverter.ToInt32(after, i) is var y && x != y && !(float.IsNaN(BitConverter.Int32BitsToSingle(x)) && float.IsNaN(BitConverter.Int32BitsToSingle(y)))) { if (badCalls++ < 20) Console.WriteLine($"{w[1]} {w[3]}: word {i / 4} exe {y:x8} here {x:x8}"); break; }
        }
        Console.WriteLine($"{names.Count} functions, {calls} calls, {badCalls} different"); bad = badCalls;
        while (head != null)
        {
            body.Clear(); string? l; while ((l = g.ReadLine()) != null && !l.StartsWith("case\t")) body.Add(l);
            var w = head.Split('\t'); lines += body.Count; string? wrong = null; List<string> mine = [];
            if (only < 0 || cases == only)
            {
                try
                {
                    var c = new RunnerCheck(uint.Parse(w[1]), w[2..].Select(p => Open(rom, p)).ToArray()); mine = c._out;
                    foreach (string b in body) if (b.StartsWith("> ")) { mine.Add(b); c.Do(b[2..]); }
                }
                catch (Exception e) { wrong = $"{e.GetType().Name}: {e.Message} {e.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}"; }
                int k = 0; while (k < body.Count && k < mine.Count && body[k] == mine[k]) k++;
                if (k < body.Count || k < mine.Count) { string x = k < body.Count ? body[k] : "-", y = k < mine.Count ? mine[k] : "-"; wrong = $"line {k}\n   exe  {Cut(x, y)}\n   here {Cut(y, x)}" + (wrong == null ? "" : "\n   " + wrong); }
                if (wrong != null) { bad++; if (bad <= 12) Console.WriteLine($"case {cases} {Cut(w[2], w[2])}: {wrong}"); }
                if (only >= 0) { File.WriteAllLines(args[4], mine); File.WriteAllLines(args[4] + ".exe", body); }
            }
            cases++; head = l;
        }
        Console.WriteLine($"{cases} cases ({lines} lines), {bad} different, {clock.Elapsed.TotalSeconds:0} s"); return bad == 0 ? 0 : 1;
    }

    // the part of a long line where the two differ
    private static string Cut(string a, string b) { int k = 0; while (k < a.Length && k < b.Length && a[k] == b[k]) k++; k = Math.Max(0, k - 60); return (k > 0 ? a[..Math.Min(30, k)] + " ... " : "") + a[k..Math.Min(a.Length, k + 160)]; }
    private static string Folder([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}
