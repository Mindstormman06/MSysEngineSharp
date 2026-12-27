using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using MSysROMSharp.AI;
using MSysROMSharp.FileSystem;
using MSysROMSharp.Param;
using MSysROMSharp.Messages;
using MSysEngineSharp.AI;
using MSysEngineSharp.Frame;
using MSysEngineSharp.Game;
using MSysEngineSharp.Game.Scenes;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Scenes;
using MSysEngineSharp.Systems;

/// <summary>The cases of tools/ModuleTables/sceneexe.py: changes of made-up scenes, whose components write down their calls and take their answers from the same row of numbers on both sides.</summary>
sealed class SceneCheck
{
    private readonly List<string> _out = []; private uint _row; private readonly SceneModule _module; private readonly Game _game; private readonly PauseInfo _pause = new(); private readonly ModuleCalcArg _arg;
    private static readonly string[] Names = ["initialize", "start", "finalize", "calc", "dispose"];

    private SceneCheck(ResourceSystem rom, uint seed, string boot, int waits)
    {
        _row = seed; _game = new(this, boot); var s = new ModuleSystem(_game, rom, SystemRegion.America, SystemLanguage.English); _game.System = s; s.StandIns.Trace = t => _out.Add(t); _arg = new(_pause);
        _pause.Targets[Scene.SequencePause] = 0; _pause.Targets[Murmur("Custom_Controller_Player")] = 1;
        _module = new Module(this, s) { ClearsCaches = true }; _module.SceneHeapCreated += _ => _out.Add("heap"); _module.SceneHeapDestroyed += () => _out.Add("heap gone"); _module.SceneChanged += () => _out.Add("scene changed");
        for (int k = 0; k < waits; k++) _module.CanDestroy.Add(() => { bool r = Next(4) != 0; _out.Add($"can destroy {(r ? 1 : 0)}"); return r; });
        foreach (var i in FormalScene.GameComponents.Concat(SceneComponentInfo.Engine)) _module.ComponentFactories[i.Name] = Make;
        _module.Prepare(new() { System = s, TemporaryHeap = new("test", 0) }); s.StandIns.Trace = t => _out.Add(t); s.Trace = t => { if (t.StartsWith("scene: ")) _out.Add(t); };
    }
    /// <summary>Component 0 by itself, with an AI file that only writes down its calls.</summary>
    private sealed class Steps(SceneCheck by) : AIController(new() { Files = [_file!], Random = new(0) })
    {
        public override bool SetCommand(string name, bool keepIfUnknown = false) { by._out.Add($"command {name} {(keepIfUnknown ? 1 : 0)}"); return true; }
        public override void Calc(float frames, float seconds) { by._out.Add($"step {BitConverter.SingleToUInt32Bits(frames):x8} {BitConverter.SingleToUInt32Bits(seconds):x8}"); if (by.Next(3) == 0) by._sequence!.WantsBackground = by.Next(2) != 0; }
        public override void LeaveAll() => by._out.Add("leave all");
        public override bool IsAllFinished() { bool r = by.Next(3) == 0; by._out.Add($"finished {(r ? 1 : 0)}"); return r; }
    }
    private static AIFile? _file; private SequenceComponent? _sequence;
    private void DoSequence(string line, string exit)
    {
        var w = line.Split(' '); if (_sequence == null) { _sequence = new(new Scene(_module), SceneComponentInfo.Engine[0], ""); _sequence.SetCommands("Enter", exit); _sequence.Controller = new Steps(this); }
        switch (w[0])
        {
            case "start": _sequence.Begin(); break;
            case "step": bool busy = _module.IsWorking, b = _sequence.CalculatesInBackground; _arg.DeltaFrame = float.Parse(w[1], System.Globalization.CultureInfo.InvariantCulture); _arg.DeltaTime = (float)(_arg.DeltaFrame / 30.0); _sequence.Calc(_arg); if (!busy && _module.IsWorking) _out.Add("to the background"); break;
            case "exit": _sequence.RunExitCommands(); break;
            case "finalize": _out.Add($"done {(_sequence.FinalizeComponent() ? 1 : 0)}"); break;
            case "work": _module.RunWork(); break;
        }
        _out.Add($"state {(_sequence.CalculatesInBackground ? 1 : 0)} {(_sequence.WantsBackground ? 1 : 0)}");
    }
    private static uint Murmur(string s) => new Pause(s, []).NameHash;
    private int Next(int n) { _row = _row * 1664525 + 1013904223; return (int)((_row >> 8) % (uint)n); }

    private SceneComponent? Make(Scene scene, SceneComponentInfo i, string path)
    {
        _out.Add($"make {i.Index} {(path == i.DefaultFile ? "" : path)}"); if (i.Index > 0 && Next(12) == 0) return null;
        return i.Index == 0 ? new First(this, scene, i) : new Any(this, scene, i);
    }
    private void Say(int k, string what) => _out.Add($"c{k} {what}");

    private sealed class Module(SceneCheck by, ModuleSystem s) : SceneModule(s, new(Slot, 0, "Scene", 0, new HashSet<string>()))
    {
        internal override GeneralFormatDocument? LoadDocument(string path) { by._out.Add("load " + SceneName(path)); return base.LoadDocument(path); }
    }
    private sealed class Game(SceneCheck by, string boot) : ZeldaGameSystem
    {
        public bool Quiet;
        public override string BootupScene => boot; public override bool UsesSceneSelector => false;
        public override Scene CreateScene(SceneModule m, GeneralFormatDocument d, EngineHeap heap) { by._out.Add("create scene"); return m.CurrentName.Split('/')[1][0] == 'F' ? new FormalScene(m, SceneJobs) : new Scene(m); }
        protected override void CalcControllers() { if (!Quiet) by._out.Add("controllers"); }
    }
    private sealed class Any(SceneCheck by, Scene scene, SceneComponentInfo i) : SceneComponent(scene, i, "")
    {
        protected internal override bool Initialize(EngineHeap heap) { by.Say(Info.Index, "initialize"); return true; }
        protected internal override void Start(in SceneArg arg) => by.Say(Info.Index, "start");
        protected internal override bool FinalizeComponent() { by.Say(Info.Index, "finalize"); return by.Next(3) != 0; }
        protected internal override void Dispose() => by.Say(Info.Index, "dispose");
        protected internal override void Calc(ModuleCalcArg arg) => by.Say(Info.Index, "calc");
        protected internal override bool Draws(SceneDraw what) { by.Say(Info.Index, $"draws {(int)what}"); return by.Next(4) == 0; }
        protected internal override void Draw(SceneDraw what, object renderInfo) => by.Say(Info.Index, $"draw {(int)what}");
    }
    private sealed class First(SceneCheck by, Scene scene, SceneComponentInfo i) : SequenceComponent(scene, i, "")
    {
        protected internal override bool Initialize(EngineHeap heap) { by.Say(0, "initialize"); return true; }
        protected internal override void Start(in SceneArg arg) => by.Say(0, "start");
        protected internal override bool FinalizeComponent() { by.Say(0, "finalize"); return by.Next(3) != 0; }
        protected internal override void Dispose() => by.Say(0, "dispose");
        protected internal override void Calc(ModuleCalcArg arg) { by.Say(0, "calc"); CalculatesInBackground = by.Next(4) == 0; }
        protected internal override bool Draws(SceneDraw what) { by.Say(0, $"draws {(int)what}"); return by.Next(4) == 0; }
        protected internal override void Draw(SceneDraw what, object renderInfo) => by.Say(0, $"draw {(int)what}");
        internal override void RunExitCommands() => by.Say(0, "exit commands");
    }

    private void Do(string line)
    {
        var w = line.Split(' '); bool loads = _module.IsLoading;
        switch (w[0])
        {
            case "frame":
                _pause.Bits[0] = (w[1] == "1" ? 1u : 0) | (w[2] == "2" ? 2u : 0); _game.Quiet = true; _game.CalcController(_pause); _game.Quiet = false; _module.Calc(_arg);
                if (_module.IsLoading && !loads) _out.Add("submitted");
                for (int k = 0; k < 3; k++) { _out.Add($"job {k}"); _game.SceneJobs.Run(_arg); }
                break;
            case "request": _out.Add($"asked {(_module.RequestChangeScene(w[1]) ? 1 : 0)}"); break;
            case "work": _module.RunWork(); break;
            case "draw":
                switch (w[1]) { case "0": _module.DrawTool2D(this); break; case "1": _module.DrawTool2DSuper(this); break; case "2": _module.Draw3DOpa(this); break; default: _module.Draw3DXlu(this); break; }
                break;
        }
        var s = _module.CurrentScene; string Name(string? n) => string.IsNullOrEmpty(n) ? "-" : n; static char B(bool b) => b ? '1' : '0'; var l = _game.SceneJobs;
        _out.Add($"state {Name(_module.CurrentName)} {Name(_module.NextName)} {B(_module.IsChangeRequested)}{B(_module.IsSameScene)}{B(_module.IsLoading)}{B(_module.LeavingScene != null)} map={Name(s?.StartupMap)} c={(s == null ? "" : string.Join(',', Enumerable.Range(0, s.Components.Count).Where(k => s.Components[k] != null)))} lists {string.Join(',', l[0])};{string.Join(',', l[1])};{string.Join(',', l[2])}");
    }

    /// <summary>The files of the made-up scenes: "Scene/F3" and "Scene/P3" are there, and what they name depends on the number. "Scene/N3" is not.</summary>
    private sealed class Files(IFileDevice rom) : IFileDevice
    {
        public string Name => rom.Name;
        private static int Number(string p) => p.StartsWith("Scene/", StringComparison.Ordinal) && p.Length > 7 && p[6] is 'F' or 'P' && p.EndsWith(".engine__scene__SceneParam.bgyml", StringComparison.Ordinal) && int.TryParse(p[7..p.IndexOf('.')], out int n) ? n : -1;
        public bool Exists(string path) => Number(path) >= 0 || rom.Exists(path);
        public IEnumerable<string> Enumerate(string directory, string searchPattern = "*", bool recursive = false) => rom.Enumerate(directory, searchPattern, recursive);
        public bool TryRead(string path, out ReadOnlyMemory<byte> data)
        {
            int n = Number(path); if (n < 0) return rom.TryRead(path, out data);
            var c = FormalScene.GameComponents.Concat(SceneComponentInfo.Engine).Where(i => (i.Key.Sum(x => x) + n) % 3 == 0).ToDictionary(i => i.Key, i => $"Work/Case/{i.Key}.gyml"); if ((n & 1) != 0) c["StartupMap"] = "Banc/Case.bcett.byml";
            data = Byml(c); return true;
        }
        // {Components: {key: text}}
        private static byte[] Byml(Dictionary<string, string> c)
        {
            var keys = c.Keys.Append("Components").Order(StringComparer.Ordinal).ToList(); var texts = c.Values.Distinct().Order(StringComparer.Ordinal).ToList(); var o = new List<byte>(new byte[16]);
            void U32(int v) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteInt32LittleEndian(b, v); o.AddRange(b); }
            void Head(int type, int count) => U32(type | count << 8);
            int Table(List<string> l) { int at = o.Count, p = 8 + 4 * l.Count; Head(0xc2, l.Count); foreach (string t in l) { U32(p); p += Encoding.UTF8.GetByteCount(t) + 1; } U32(p); foreach (string t in l) { o.AddRange(Encoding.UTF8.GetBytes(t)); o.Add(0); } while (o.Count % 4 != 0) o.Add(0); return at; }
            int k = Table(keys), s = Table(texts), root = o.Count; Head(0xc1, 1); U32(keys.IndexOf("Components") | 0xc1 << 24); U32(root + 12); Head(0xc1, c.Count);
            foreach (var (key, v) in c.OrderBy(x => x.Key, StringComparer.Ordinal)) { U32(keys.IndexOf(key) | 0xa0 << 24); U32(texts.IndexOf(v)); }
            var d = o.ToArray(); d[0] = (byte)'Y'; d[1] = (byte)'B'; d[2] = 7; BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(4), k); BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(8), s); BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(12), root); return d;
        }
    }

    public static int Run(string[] args)
    {
        string file = args.Length > 2 ? args[2] : Path.Combine(Folder(), "Scenes-1.2.1.txt.gz"); int only = args.Length > 4 ? int.Parse(args[3]) : -1; var rom = new ResourceSystem(new Files(new RomfsDevice(args[1])));
        using var g = new StreamReader(new GZipStream(File.OpenRead(file), CompressionMode.Decompress), Encoding.UTF8); int cases = 0, bad = 0; long lines = 0; var clock = Stopwatch.StartNew(); var body = new List<string>(); string? head = g.ReadLine();
        _file = new AIFile(rom.Load("Sequence/FormalSequence.root.ainb").Data);
        while (head != null)
        {
            body.Clear(); string? l; while ((l = g.ReadLine()) != null && !l.StartsWith("case ")) body.Add(l);
            var w = head.Split(' '); lines += body.Count; string? wrong = null; List<string> mine = [];
            if (only < 0 || cases == only)
            {
                try { var c = new SceneCheck(rom, uint.Parse(w[3]), w[5][0] is '-' or '%' ? "" : w[5], int.Parse(w[7])); mine = c._out; foreach (string b in body) if (b.StartsWith("> ")) { mine.Add(b); if (w[5][0] == '%') c.DoSequence(b[2..], w[5][1..]); else c.Do(b[2..]); } }
                catch (Exception e) { wrong = $"{e.GetType().Name}: {e.Message} {e.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}"; }
                int k = 0; while (k < body.Count && k < mine.Count && body[k] == mine[k]) k++;
                if (k < body.Count || k < mine.Count) wrong = $"line {k}\n   exe  {(k < body.Count ? body[k] : "-")}\n   here {(k < mine.Count ? mine[k] : "-")}{(wrong == null ? "" : "\n   " + wrong)}";
                if (wrong != null && ++bad <= 8) Console.WriteLine($"case {cases}: {wrong}");
                if (only >= 0) { File.WriteAllLines(args[4], mine); File.WriteAllLines(args[4] + ".exe", body); }
            }
            cases++; head = l;
        }
        Console.WriteLine($"{cases} cases ({lines} lines), {bad} different, {clock.Elapsed.TotalSeconds:0} s"); return bad == 0 ? 0 : 1;
    }
    private static string Folder([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}
