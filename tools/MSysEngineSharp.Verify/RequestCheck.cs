using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using MSysROMSharp;
using MSysROMSharp.Actor;
using MSysROMSharp.FileSystem;
using MSysROMSharp.Messages;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Game;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Processes;

/// <summary>The cases of tools/ModuleTables/requestreference.py: an actor is asked for, now or for later, and then it is made or not.</summary>
sealed class RequestCheck : IActorPlacement
{
    sealed class Mgr(ModuleSystem s, BaseProcMgr p, Action<string> say) : ActorMgr(s, p, () => (0, 0)) { protected internal override void UpdateVisibility(PreActor p) => say("visible"); }

    sealed class Woken(ActorArg arg) : ActorBase(null!, arg) { internal Action<string>? Say; protected internal override void OnRequestCancelSleep(int reason, object? arg) => Say!($"wake {1 << reason:x}"); }

    static uint Crc(ReadOnlySpan<byte> d) { uint c = ~0u; foreach (byte b in d) { c ^= b; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xedb88320 ^ c >> 1 : c >> 1; } return ~c; }

    List<string> _log = []; int _priority;
    int IActorPlacement.GetPriority(PreActor actor) { _log.Add("priority"); return _priority; }
    bool IActorPlacement.IsWanted(PreActor actor) => true; bool IActorPlacement.IsPresent(ActorBase actor) => true; bool IActorPlacement.IsFar(PreActor p, ActorBase actor) => false;

    static ActorBase Actor(PreActor? p) { var a = JudgeCheck.New<ActorBase>(); JudgeCheck.Put(a, "LinkData", new ProcessLinkData()); if (p != null) a.PreActor = p; return a; }

    List<string> Case(ModuleSystem s, string head)
    {
        var h = head.Split(' '); bool now = h[2] == "now"; string name = h[3] == "-" ? "" : h[3]; var v = h.Skip(4).Where(x => x.Contains('=')).Select(x => x.Split('=', 2)).ToDictionary(x => x[0], x => x[1]); int N(string k) => int.Parse(v[k]); bool? Maybe(string k) => v[k] == "-" ? null : v[k] == "1";
        bool asked = v.ContainsKey("at"); int fills = 0; ProcessCreateRequest? got = null; ProcessUnit? unit = null; _priority = N("priority"); int end = N("end"); bool takes = N("takes") != 0;
        void Say(string x) { if (unit is { Status: UnitStatus.Free }) { unit = null; _log.Add("cancel"); } _log.Add(x); }
        var procs = new BaseProcMgr(new() { Units = v["unit"] == "none" ? 0 : 4, Links = 4 }); var m = new Mgr(s, procs, Say) { Infos = s.Resources.ActorInfos, Loader = null, IsBlocked = N("blocked") != 0, InstanceHeapSize = 0x20000, HasFrameHeaps = v["mgr"][0] == '1', AdjustsHeaps = v["mgr"][1] == '1', DynamicRoom = 1 }; m.SetPlacement(this); m.RegisterClass("GameActor", (_, _) => null);
        var source = s.Resources.ActorInfos.Find(name); ActorInfo? info = source; if (source != null) { JudgeCheck.Put(source, "ClassName", v["class"]); JudgeCheck.Put(source, "ActorName", v["as"] == "-" ? "" : v["as"]); JudgeCheck.Put(source, "InstanceHeapSize", Convert.ToInt32(v["heap"], 16)); }
        // the PreActor that is handed in
        var g = v["given"].Split(':'); PreActor? p = null; if (N("room") == 0) m.DynamicRoom = 0;
        if (g[0] != "-") { p = new(info ?? s.Resources.ActorInfos.Find("GameActor") ?? s.Resources.ActorInfos.Find("Item_Fruit_A")!) { Flags = (PreActorFlags)Convert.ToUInt32(g[1], 16), Transform = Transform.Identity.At(new(1, 2, 3)), TraverseKinds = 0, Overwrite = g[2] == "0" ? null : g[2] }; if (g[0] == "own") m.AddDynamic(p); else JudgeCheck.Put(p, "Index", 2); }
        int before = m.DynamicPreActors.Count;
        // how it is asked for
        var tied = v["parents"].Select(c => c == '-' ? null : Actor(c == 'n' ? null : new PreActor(s.Resources.ActorInfos.Find("Item_Fruit_A")!) { Flags = c == '1' ? PreActorFlags.UsesPlacement : 0 })).ToArray(); string Tie(BaseProc? x) { int i = Array.IndexOf(tied, x); return x == null ? "-" : v["parents"][i].ToString(); }
        var handle = v["unit"] == "-" ? null : new ProcessHandle(procs); var kind = (ProcessQueueKind)N("queue"); PreActor? seen = p; Func<PreActor, bool>? last = null;
        if (v["fills"] != "-") last = q => { fills++; return v["fills"] == "1"; };
        ActorCreateRequest r = new() { Handle = handle, Queue = kind, OnPreActor = last, Begins = false };
        if (asked)
        {
            var at = v["at"].Split(':'); int bits = int.Parse(at[0]); var f = at[1].Split(',').Select(float.Parse).ToArray(); int[] ties = [0, 1, 2];
            r = new()
            {
                Handle = handle, Queue = kind, OnPreActor = last, Parent = tied[0], Dependent = tied[1], LinkTo = tied[2], Maker = (ActorMaker)N("maker"), StartsAsleep = N("asleep") != 0, WaitsForOthers = N("others") != 0, KeepsActor = N("keeps") != 0, MayBegin = N("may") != 0,
                Begins = Maybe("begins"), UsesPlacement = Maybe("placement"), InstanceName = v["name"] == "-" ? "" : v["name"], Overwrite = v["over"] == "0" ? null : v["over"],
                Position = (bits & 1) != 0 ? new(f[0], f[1], f[2]) : null, Rotation = (bits & 2) != 0 ? new(f[3], f[4], f[5], f[6], f[7], f[8], f[9], f[10], f[11], new(9, 9, 9)) : null, Scale = (bits & 4) != 0 ? new(2, .5f, 3) : null,
            };
        }
        void Note(ProcessCreateRequest q, string k)
        {
            var a = (ActorArg)q.Arg; got = q; unit = q.Unit; seen = a.PreActor;
            Say($"request {a.Name} {(int)(a.CalcPriority ?? a.PreActor!.Info.CalcPriority)} heap {a.HeapSize:x} bytes {Bit(a.StartsAsleep)} {Bit(a.HasFrameHeap)}{Bit(a.AdjustsHeap)} parents {Tie(a.Parent)}{Tie(a.Dependent)}{Tie(a.Other)} maker {(int)a.Maker} set {(q.Set is { } n ? n : "-")} priority {q.Priority} kind {k}");
        }
        static int Bit(bool b) => b ? 1 : 0;
        procs.Requests.Taker = (q, k) => { Note(q, ((int)k).ToString()); return takes; };
        // it sleeps for two reasons; the one is to be taken back
        var actor = JudgeCheck.New<Woken>(); actor.Say = Say; JudgeCheck.Put(JudgeCheck.Put(actor, "State", ProcessState.Initializing), "Flags", (ProcessFlags)0x7ff); procs.Maker = q => { Note(q, "now"); return end == 2 ? actor : null; };
        ActorCreateResult result; if (now) m.Create(name, out result, r, p); else result = m.RequestCreate(name, r, p);
        if (unit is { Status: UnitStatus.Free } && !_log.Contains("cancel")) _log.Add("cancel");
        var o = new List<string> { $"= gives {(int)result}" + (last != null ? $" asked {fills}" : "") }; Show(got != null ? "then" : "now");
        if (got != null && !now && takes)
        {
            if (end != 0) got.Created!(actor, end == 2); else got.NotCreated!();
            o.Add($"= actor {(uint)actor.ActorFlags & 0x300:x} {Bit(actor.PreActor != null)}"); Show("end");
        }
        return o;
        void Show(string what)
        {
            o.AddRange(_log.Select(x => "- " + x)); _log = []; var q = seen ?? (m.DynamicPreActors.Count > before ? m.DynamicPreActors[^1] : null); string t = "none"; if (q != null && p == null && !m.DynamicPreActors.Contains(q)) q = null;
            if (q != null)
            {
                var x = q.Transform; float[] d = [x.Position.X, x.Position.Y, x.Position.Z, x.R00, x.R01, x.R02, x.R10, x.R11, x.R12, x.R20, x.R21, x.R22, q.Scale.X, q.Scale.Y, q.Scale.Z];
                t = $"flags {(uint)q.Flags:x} judge {(uint)q.Judge:x} ways {q.TraverseKinds:x} at {Crc(MemoryMarshal.AsBytes<float>(d)):x8} name {(q.InstanceName.Length == 0 ? "-" : q.InstanceName)} over {q.Overwrite ?? 0}";
            }
            o.Add($". {what} {t} own {m.DynamicPreActors.Count - before} set {(p != null && g[0] == "map" ? p.References : 0)}");
        }
    }

    public static int Run(string[] args)
    {
        string file = args.Length > 2 ? args[2] : Path.Combine(JudgeCheck.Folder(), "Request-1.2.1.txt.gz"); using var z = new StreamReader(new GZipStream(File.OpenRead(file), CompressionMode.Decompress), Encoding.UTF8); var lines = z.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var s = new ModuleSystem(new ZeldaGameSystem(), ResourceSystem.OpenRomfs(args[1]), SystemRegion.America, SystemLanguage.English); int cases = 0, all = 0, bad = 0, wrong = 0;
        for (int i = 0; i < lines.Length;)
        {
            string head = lines[i++]; var want = new List<string>(); while (i < lines.Length && !lines[i].StartsWith("case ")) want.Add(lines[i++]);
            List<string> have; try { have = new RequestCheck().Case(s, head); } catch (Exception e) { have = [e.ToString()]; }
            cases++; all += want.Count; bool ok = true;
            for (int k = 0; k < Math.Max(want.Count, have.Count); k++) if (k >= want.Count || k >= have.Count || want[k] != have[k]) { bad++; ok = false; if (wrong < 8) Console.WriteLine($"{head}\n  exe     {(k < want.Count ? want[k] : "(nothing)")}\n  library {(k < have.Count ? have[k] : "(nothing)")}"); break; }
            if (!ok) wrong++;
        }
        Console.WriteLine($"asking for actors: {cases} cases, {all} lines, {wrong} cases different"); return wrong == 0 ? 0 : 1;
    }
}
