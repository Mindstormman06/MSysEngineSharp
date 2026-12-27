using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using MSysROMSharp.FileSystem;
using MSysROMSharp.Messages;
using MSysEngineSharp.Game;
using MSysEngineSharp.Jobs;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Processes;

/// <summary>The cases of tools/ModuleTables/processreference.py: random series of requests to made-up processes, in some of them with whole frames in between.</summary>
class ProcessCheck
{
    protected readonly List<string> _out = []; protected readonly BaseProcMgr _m; protected readonly ModuleSystem _s; protected readonly ActorModule _actor; bool _whole; protected readonly List<BaseProc> _procs = []; readonly Dictionary<BaseProc, int> _numbers = []; protected readonly HashSet<int> _dead = []; readonly Dictionary<string, string> _shown = []; protected readonly Dictionary<Job, string> _names = [];
    readonly SortedDictionary<int, ProcessHandle> _handles = []; readonly SortedDictionary<int, BaseProcLink> _links = []; readonly Dictionary<int, BaseProcReference> _references = []; readonly Dictionary<string, ProcessLinkData> _places = [];
    string _answers = "0"; int _answer; string[] _acts = ["-"]; int _act; protected int _budget; string _turns = "0"; int _ran; bool _acted;

    protected ProcessCheck(string head, ModuleSystem s)
    {
        _s = s; _actor = (ActorModule)s.Modules[ActorModule.Slot].Module; s.Trace = Traced;
        var v = head.Split('\t')[1].Split(' ').Select(int.Parse).ToArray();
        _actor.StartProcesses(new() { Links = v[0], Jobs = v[1], Dependencies = (ushort)v[2], DependencyQueue = (ushort)v[3], Units = v[4], Requests = v[5], DeleteQueue = v[6], WorkersOnly = true }, 0x200, 0x80); _m = _actor.Processes; _actor.PhysicsProcess = (null, 0, 3); _actor.SkipsSleepJobs = false; _actor.SystemJobsWithDraw = true; s.Flags &= ~(ModuleSystemFlags.SystemJobsWithDraw | ModuleSystemFlags.SystemJobsSubmitted); s.Threads.Stop();
        foreach (var p in s.PauseMgr.Pauses) while (p.Requests != 0) s.PauseMgr.Release(p.NameHash); s.PauseMgr.ProcessRequests();
        _m.Requests.Trace = _out.Add; _m.LeavesTurn = () => !_acted && _turns[_ran++ % _turns.Length] == '1';
    }

    void Traced(string t) { if (!_whole) return; var w = t.Split(' '); if (w[0] == "calc" && w[2] == "9") _out.Add($"calc {w[1]} 9"); else if (w[0] == "job" && w[2] is "StartBaseProc" or "EntryJobsBgGraphics" or "RunBaseProc") _out.Add(t); }

    protected void SetAnswers(string s) { _answers = s; _answer = 0; }
    protected int Answer() => _answers[_answer++ % _answers.Length] - '0';
    protected bool Live(int i) => i >= 0 && i < _procs.Count && !_dead.Contains(i);
    protected int No(BaseProc? p) => p == null ? -1 : _numbers[p];
    protected int Add(BaseProc p) { _procs.Add(p); return _numbers[p] = _procs.Count - 1; }
    protected static int Bit(bool b) => b ? 1 : 0;

    // the process asks for something from inside a method
    protected void Act()
    {
        _acted = false; if (_budget <= 0) return;
        var a = _acts[_act++ % _acts.Length]; if (a == "-") return;
        var v = a.Split(':'); if (!Can(v)) return;
        _budget--; _out.Add("act " + a); Request(v); _acted = true;
    }

    protected bool Can(string[] a)
    {
        int i = int.Parse(a[1]) % Math.Max(1, _procs.Count); if (!Live(i)) return false;
        if (a[0] is not ("dep" or "undep")) return true;
        int j = int.Parse(a[2]) % _procs.Count; return Live(j) && i != j;
    }

    protected virtual bool Request(string[] a)
    {
        var p = _procs[int.Parse(a[1]) % _procs.Count]; int v = a.Length > 2 ? int.Parse(a[2]) : 0;
        return a[0] switch
        {
            "delete" => p.RequestDelete(v), "sleep" => p.RequestSleep(v), "wake" => p.RequestCancelSleep((uint)v), "pause" => p.RequestPause(v), "unpause" => p.RequestCancelPause((uint)v), "reset" => p.RequestReset(),
            "push" => p.PushStateRequest((ProcessFlags)(1u << v)), "release" => p.ReleaseFromUnit(), "dep" => _m.TryAddDependency(p, _procs[v % _procs.Count]), "undep" => _m.TryRemoveDependency(p, _procs[v % _procs.Count]), _ => throw new InvalidDataException(a[0]),
        };
    }

    sealed class Proc : BaseProc
    {
        readonly ProcessCheck _c; bool _adjusted; public int No { get; }
        public Proc(ProcessCheck c, ProcessArg arg, string jobs, string sleepJob) : base(c._m, arg)
        {
            _c = c; No = c.Add(this); c._out.Add($"made {No} id {Id} link {Bit(LinkData != null)}");
            if (jobs != "-") foreach (var j in jobs.Split(',')) { var v = j.Split('.').Select(int.Parse).ToArray(); Jobs[v[0], v[1]] = new(this, Make($"calc {No} {v[0]} {v[1]}", $"p{No}.{v[0]}.{v[1]}", v[2], v[3], v[4]), v[1], (ProcessJobFlags)v[5]); }
            if (sleepJob != "-") { var v = sleepJob.Split('.').Select(int.Parse).ToArray(); SleepJob = new(Make($"sleep {No}", $"z{No}", v[0], v[1], v[2])); }
        }
        ProcessJob Make(string name, string shortName, int interval, int offset, int core)
        {
            var j = new ProcessJob(name, r => { _c._out.Add($"job {r.Core} {name} {_c._m.CurrentPriority << 16 | _c._m.CurrentStage << 8:x}"); _c.Act(); }) { Interval = (byte)interval, Offset = (byte)offset, Core = (byte)core };
            _c._names[j] = shortName; return j;
        }
        void Say(string s) => _c._out.Add(s);
        bool Ask(string name, int below) { bool v = _c.Answer() < below; Say($"{name} {No} {Bit(v)}"); return v; }
        void Do(string name) { Say($"{name} {No}"); _c.Act(); }
        void Asked(string name, int reason, string more = "") { Say($"{name} {No} {reason}{more}"); _c.Act(); }
        protected internal override bool Prepare(ProcessArg arg) => Ask("prepare", 9);
        protected internal override long GetReservedInstanceHeapSize() => 0x100;
        protected internal override bool Initialize(MSysEngineSharp.Systems.EngineHeap heap) => Ask("initialize", 9);
        protected internal override ProcessResult PostInitialize(ProcessArg arg) { bool ok = _c.Answer() < 9; Say($"postInitialize {No} {(ok ? 1 : 3)}"); return ok ? ProcessResult.Success : ProcessResult.PostInitializeFailed; }
        protected internal override void FinishInitialization(ProcessResult result, ProcessArg arg) { if (Heap?.IsAdjusted == true && !_adjusted) { _adjusted = true; Say("heap.adjust"); } Say($"finishInitialization {No} {(int)result}"); base.FinishInitialization(result, arg); }
        protected internal override bool IsReady() => Ask("isReady", 6);
        protected internal override bool IsIgnitable() => Ask("isIgnitable", 7);
        protected internal override bool PreFinalize() => Ask("preFinalize", 7);
        protected internal override ProcessFlags UpdateUserState(ProcessFlags f) { uint d = (uint)_c.Answer() & 7; var v = f & (ProcessFlags)(d << 26 | d << 29); Say($"updateUserState {No} {(uint)f:x} {(uint)v:x}"); return v; }
        protected internal override void OnReset() => Do("onReset");
        protected internal override void OnSleep() => Do("onSleep");
        protected internal override void OnPause() => Do("onPause");
        protected internal override void OnCancelPause() => Do("onCancelPause");
        protected internal override void OnDelete() => Do("onDelete");
        protected internal override void OnFinalize() => Do("onFinalize");
        protected internal override void Destroy0() => Do("destroy0");
        protected internal override void Destroy1() => Do("destroy1");
        protected internal override void OnDeleted() => Do("onDeleted");
        protected internal override void Dispose() { _c._dead.Add(No); Say($"destroy {No}"); }
        protected internal override void OnRequestDelete(int r) => Asked("onRequestDelete", r);
        protected internal override void OnRequestCancelDelete(int r) => Asked("onRequestCancelDelete", r);
        protected internal override void OnRequestSleep(int r) => Asked("onRequestSleep", r);
        protected internal override void OnRequestCancelSleep(int r, object? arg) => Asked("onRequestCancelSleep", r, " 0");
        protected internal override void OnRequestPause(int r) => Asked("onRequestPause", r);
        protected internal override void OnRequestCancelPause(int r) => Asked("onRequestCancelPause", r);
    }

    ProcessHandle Handle(int i) => _handles.TryGetValue(i, out var h) ? h : _handles[i] = new(_m);
    BaseProcLink Link(int i) => _links.TryGetValue(i, out var l) ? l : _links[i] = new();
    protected void Result(bool r) => _out.Add($"r {Bit(r)}");

    void New(string[] v)
    {
        BaseProc? Held(string s) => Live(int.Parse(s)) ? _procs[int.Parse(s)] : null;
        ReservedPlace? place = null;
        if (v[11] != "-") { if (!_places.TryGetValue(v[11], out var d)) _places[v[11]] = d = new() { IsReserved = true }; if (d.Process == null) place = new(d, Handle(int.Parse(v[12])).Unit); }
        var arg = new ProcessArg { Linked = place, Name = "P" + v[0], HeapSize = 0x1000, StartsAsleep = v[4] == "1", Parent = Held(v[6]), Dependent = Held(v[7]), MakeHeap = (p, size) => { _out.Add($"heap {size}"); return v[3] == "1" ? null : new(p.Name, size); } };
        var unit = v[8] == "-" ? null : Handle(int.Parse(v[8])).Unit;
        var r = new ProcessCreateRequest(a => { if (v[5] == "1") { _out.Add("factory none"); AtWork(); return null; } return new Proc(this, a, v[9], v[10]); }, arg)
        {
            Unit = unit, Priority = int.Parse(v[2]), Created = (p, ok) => { _out.Add($"created {No(p)} {Bit(ok)}"); AtWork(); }, NotCreated = () => { _out.Add("not created"); AtWork(); }, Discard = _ => _out.Add("factory delete"),
            GetPriority = () => { int p = Answer() * 3 % 7; _out.Add($"priority {p}"); return p; }, Freed = () => { if (v[1] != "direct") _out.Add("request freed"); },
        };
        if (v[1] == "direct") { _out.Add($"gives {No(_m.Create(r))}"); r.Dispose(); } else Result(_m.Requests.Create(r, (ProcessQueueKind)int.Parse(v[1])));
    }

    void Graph(int[] v)
    {
        _m.Graph.Clear(); int end = _m.RegisterJobs(v[0], v[1] != 0, (v[0] >> v[3] & 1) != 0 && Live(v[2]) && _procs[v[2]].Jobs[v[3], v[4]] != null ? _procs[v[2]] : null, v[3], v[4], part: (GraphPart)v[5], split: v[6]); _out.Add($"end {end}");
        foreach (var j in _m.Graph.Jobs) _out.Add($"node {j.Id} {(_names.TryGetValue(j.Job, out var n) ? n : j.Job.Name == "group 254.254" ? "end" : j.Job.Name.Replace("group ", "g").Replace("shared ", "s"))} {j.Priority:x} {j.Count} {j.Kind} {j.CoreBits:x} {j.Tag}");
        _out.Add("edges" + string.Concat(_m.Graph.Dependencies.Select(d => $" {d.Parent}>{d.Dependent}")));
    }

    protected virtual void Step(string line)
    {
        var a = line[2..].Split(' '); var v = a[1..]; int N(int i) => int.Parse(v[i]); _budget = 6;
        switch (a[0])
        {
            case "answers": _answers = v[0]; _answer = 0; _acts = v[1].Split(','); _act = 0; return;
            case "req": if (Can(v)) Result(Request(v)); else _out.Add("r -"); break;
            case "new": New(v); break;
            case "threads": _m.Requests.Run(); break;
            case "update": _m.Requests.Update(); break;
            case "lists": _m.ProcessLists(); _out.Add($"deleted {Bit(_m.AllDeleteRequestsDone)}"); break;
            case "limit": _m.RemovalLimit = N(0); break;
            case "safe": _m.IsSafeThread = v[0] == "1"; break;
            case "batch": _m.SetBatch(N(0), N(1), N(2)); break;
            case "prio": if (Live(N(0)) && _procs[N(0)].Jobs[N(1), N(2)] is { } job) { job.NextPriority = (byte)N(3); Result(_procs[N(0)].PushStateRequest(ProcessFlags.ChangePriority)); } break;
            case "ref": if (Live(N(1))) { if (!_references.TryGetValue(N(0), out var r)) _references[N(0)] = r = new(); Result(r.Set(_procs[N(1)])); } break;
            case "unref": if (_references.GetValueOrDefault(N(0)) is { } old) old.Set(null); break;
            case "link": var l = Link(N(0)); if (Live(N(1))) Result(l.Connect(_procs[N(1)], N(2))); break;
            case "unlink": Link(N(0)).Disconnect(); break;
            case "linkmask": Result(Link(N(0)).SetAvoidDelete(N(1))); break;
            case "valid": Result(Link(N(0)).IsValid); break;
            case "take": Result(Handle(N(0)).TryAcquire()); break;
            case "clear": Result(Handle(N(0)).Clear(v[1] == "1")); break;
            case "clearFailed": if (Handle(N(0)).Unit is { } u) Result(u.ClearFailure()); break;
            case "acquire": var h = Handle(N(0)); if (h.Unit?.Status == UnitStatus.Success) _out.Add($"acquired {No(h.Acquire(v[1] == "1"))}"); break;
            case "before":
                if (Live(N(0)) && Live(N(1))) { BaseProc x = _procs[N(0)], y = _procs[N(1)]; _out.Add($"before {Bit(_m.IsDependent(x, y))} {Bit(_m.IsDependent(y, x))} {Bit(_m.IsBefore(x, y))} {Bit(_m.HasDependencyRequest(x, y))} {Bit(_m.HasDependencyRequest(y, x))}"); } break;
            case "status": var ask = Handle(N(0)); _out.Add($"status {Bit(ask.IsInUse)} {Bit(ask.IsCreating)} {Bit(ask.IsSuccess)} {Bit(ask.IsFailure)} {Bit(ask.IsCancelled)}"); break;
            case "letHandle": if (v[1] == "1") Handle(N(0)).Cancel(); else Handle(N(0)).ClearOnFailure(); break;
            case "graph": Graph([.. v.Select(int.Parse)]); break;
            case "physics": int pi = N(0); _actor.PhysicsProcess = (Live(pi) && _procs[pi].Jobs[N(1), N(2)] != null ? _procs[pi] : null, N(1), N(2)); break;
            case "skip": _actor.SkipsSleepJobs = v[0] == "1"; break;
            case "hold": Result(_s.PauseMgr.Request(Convert.ToUInt32(v[0], 16))); break;
            case "letGo": Result(_s.PauseMgr.Release(Convert.ToUInt32(v[0], 16))); break;
            case "frame":
                _turns = v[0]; _ran = 0; _budget = 12; _whole = true;
                try { _s.Draw(); _out.Add("calc phase"); _s.Calc(); } catch (InvalidOperationException) { _out.Add("hang"); throw; } finally { _whole = false; }
                _out.Add("done"); break;
            case "run":
                _turns = v[0]; _ran = 0; _budget = 12; _m.Jobs.Register(_m.Graph);
                try { _m.Threads.Run(_m.Jobs.RunAll()); } catch (InvalidOperationException) { _out.Add("hang"); throw; }
                _out.Add("done"); break;
            default: throw new InvalidDataException(line);
        }
        Show();
    }

    protected void Say(string k, string v) { if (_shown.GetValueOrDefault(k, "") != v) _out.Add($"= {k} {v}"); _shown[k] = v; }
    void AtWork() => _out.Add($"at work {_m.Requests.HighestPriority ?? int.MinValue}");
    protected virtual void Show()
    {
        static string L<T>(IEnumerable<T> v) => $"[{string.Join(' ', v)}]"; string U(ProcessUnit? u) => u == null ? "-" : _m.Units.Select((x, i) => (x, i)).First(t => t.x == u).i.ToString(); IEnumerable<int> P(IEnumerable<BaseProc> l) => l.Select(p => No(p));
        for (int n = 0; n < _procs.Count; n++) if (Live(n) && _procs[n] is var p) Say($"p{n}", $"{(int)p.State} {(uint)p.Flags:x} {(int)p.RequestList | Bit(p.StartsByItself):x} ref {p.ReferenceCount} mask {(p.LinkData == null ? "-" : p.LinkData.AvoidDelete.ToString("x"))} unit {U(p.Unit)} deps {L(p.Dependencies)}");
        Say("active", L(P(_m.Active))); Say("deleting", L(P(_m.Deleting))); Say("requests", $"{_m.CurrentRequestList} {L(P(_m.RequestsIn(0)))} {L(P(_m.RequestsIn(1)))} {L(P(_m.RequestsIn(2)))}");
        Say("calc", string.Join(' ', from s in Enumerable.Range(0, 4) from i in Enumerable.Range(0, 8) where _m.CalcList(s, i).Any() select $"{s}.{i}{L(P(_m.CalcList(s, i)))}"));
        Say("asleep", L(_m.SleepJobs.Select(l => _names[l.Job][1..]))); Say("dependencies", string.Join(' ', _m.Dependencies.Select(d => $"{No(d.A)}>{No(d.B)}"))); Say("frame", $"{_m.Frame} count {_m.Count} calc {_actor.CalcFrame} {_actor.PreviousCalcFrame}");
        var w = _m.Requests.Waiting; Say("queue", $"delete {_m.Requests.WaitingDeletes} create {w.First} {w.Priority} {w.Last}"); Say("units", string.Join(' ', _m.Units.Select(u => $"{(int)u.Status}.{u.Error:x}:{No(u.Process)}"))); Say("handles", string.Join(' ', _handles.Select(h => $"{h.Key}:{U(h.Value.Unit)}")));
        foreach (var (i, l) in _links) Say($"l{i}", $"{l.Id} 0 {l.AvoidDelete}");
        if (GetType() == typeof(ProcessCheck)) Say("busy", $"{Bit(_m.HasNoRequests)}{Bit(_m.IsDeleting)}{Bit(_m.IsCreating)}{Bit(_m.AllDeleteRequestsDone)} of {_m.Requests.WaitingCount} highest {_m.Requests.HighestPriority ?? int.MinValue}");
    }

    public static int Run(string[] args) => Run(args, "Processes-1.2.1.txt.gz", "series of requests to processes", (head, s) => new ProcessCheck(head, s));
    protected static int Run(string[] args, string file, string what, Func<string, ModuleSystem, ProcessCheck> make)
    {
        var s = new ModuleSystem(new ZeldaGameSystem(), ResourceSystem.OpenRomfs(args[1]), SystemRegion.America, SystemLanguage.English); s.Prepare();
        string path = args.Length > 2 ? args[2] : Path.Combine(Folder(), file); int cases = 0, wrong = 0, total = 0; var lines = new List<string>();
        using (var z = new StreamReader(new GZipStream(File.OpenRead(path), CompressionMode.Decompress), Encoding.UTF8)) while (z.ReadLine() is { } l) lines.Add(l);
        for (int i = 0; i < lines.Count;)
        {
            int end = i + 1; while (end < lines.Count && !lines[end].StartsWith("case\t")) end++;
            var want = lines[(i + 1)..end]; var c = make(lines[i], s); string? op = null;
            try { foreach (var l in want) if (l.StartsWith("> ")) { op = l; c._out.Add(l); c.Step(l); } }
            catch (InvalidOperationException) when (c._out[^1] == "hang") { }
            catch (Exception e) when (e is not OutOfMemoryException) { c._out.Add(e.ToString()); }
            var got = c._out; int at = 0; while (at < want.Count && at < got.Count && want[at] == got[at]) at++;
            if (args.Length > 3 && args[3] == cases.ToString()) File.WriteAllLines(args[4], got);
            if (at != want.Count || at != got.Count)
            {
                if (wrong++ < 3) { int from = at; while (from > 0 && !want[Math.Min(from, want.Count - 1)].StartsWith("> ")) from--; Console.WriteLine($"DIFFERENT: case {cases}, line {i + 2 + at}\n  exe \"{want.ElementAtOrDefault(at)}\"\n  library \"{got.ElementAtOrDefault(at)}\"\n  after:\n    {string.Join("\n    ", want.Skip(from).Take(at - from).TakeLast(14))}\n  then exe:\n    {string.Join("\n    ", want.Skip(at).Take(12))}\n  then library:\n    {string.Join("\n    ", got.Skip(at).Take(12))}"); }
            }
            cases++; total += want.Count; i = end;
        }
        Console.WriteLine($"{what}: {cases} cases, {total} lines, {wrong} different"); return cases > 0 && wrong == 0 ? 0 : 1;
    }

    static string Folder([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
