using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Reflection;
using MSysROMSharp.Actor;
using MSysROMSharp.FileSystem;
using MSysROMSharp.Messages;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Game;
using MSysEngineSharp.Game.Actors;
using MSysEngineSharp.Game.Maps;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Processes;
using MSysEngineSharp.Systems;
using Transform = MSysEngineSharp.Actors.Transform;

/// <summary>The cases of tools/ModuleTables/rulereference.py: single methods of GameActor, on actors with components, places and pauses made by chance.</summary>
sealed class RuleCheck : IActorPlacement, IGameActorPlacement
{
    readonly Dictionary<string, string> _v; readonly List<string> _said = [];
    readonly Mgr _actors; readonly Test _a; readonly PreActor _pre; readonly Dictionary<int, Component> _slots = [];
    sealed class Mgr(ModuleSystem s, BaseProcMgr p) : ActorMgr(s, p, () => (_now, _now)) { static uint _now; public uint Now { set => _now = value; } public RuleCheck? Check; protected internal override void RequestActor(PreActor p) => Check!._said.Add($"makes {(p == Check._pre ? "old" : "new")}"); }

    // ---- what is asked ----
    bool Say(string t, bool v) { _said.Add(t); return v; } int N(string n) => int.Parse(_v[n]); uint X(string n) => uint.Parse(_v[n], NumberStyles.HexNumber); bool On(string n) => _v[n] == "1";
    static float F(string s) => BitConverter.UInt32BitsToSingle(uint.Parse(s, NumberStyles.HexNumber)); float[]? Floats(string n) => _v[n] == "-" ? null : [.. _v[n].Split(',').Select(F)];
    static Vector3 V(float[] f) => new(f[0], f[1], f[2]); static Transform T(float[] f) => new(f[3], f[4], f[5], f[6], f[7], f[8], f[9], f[10], f[11], V(f));
    static string B(params float[] f) => string.Join(' ', f.Select(x => BitConverter.SingleToUInt32Bits(x).ToString("x8")));
    static string Words(Transform t) => B(t.Position.X, t.Position.Y, t.Position.Z, t.R00, t.R01, t.R02, t.R10, t.R11, t.R12, t.R20, t.R21, t.R22);
    static string Matrix(Transform t) => B(t.R00, t.R01, t.R02, t.Position.X, t.R10, t.R11, t.R12, t.Position.Y, t.R20, t.R21, t.R22, t.Position.Z);

    bool _maps; int _status, _flag; bool _near, _recreates, _keeps; Vector3? _player, _stayPlace; float _stay; bool? _watched;
    bool IActorPlacement.IsWanted(PreActor p) => true; int IActorPlacement.GetPriority(PreActor p) => 0; bool IActorPlacement.IsPresent(ActorBase a) => Say("near?", _near); bool IActorPlacement.IsFar(PreActor p, ActorBase a) => false;
    bool IGameActorPlacement.IsInvalid(PreActor p, in Transform at) => false; bool IGameActorPlacement.IsPlaceKnown(PreActor p, in Transform at) => true; bool IGameActorPlacement.IsWithinCalcRange(PreActor p) => true; bool IGameActorPlacement.HasStandInModel(PreActor p) => false;
    bool IGameActorPlacement.IsInView(ActorBase a, float margin) => true; int IGameActorPlacement.GetPlacementFlag(PreActor p) => _flag;
    BodyPause? IGameActorPlacement.GetBodyPause(ActorBase a) { if (!_maps) return null; _said.Add("ground?"); return (BodyPause)_status; }
    Vector3? IGameActorPlacement.PlayerPosition => _player; bool IGameActorPlacement.RecreatesAttached => _recreates; bool IGameActorPlacement.KeepsActors => _keeps;
    float IGameActorPlacement.StayTime => _stay; Vector3? IGameActorPlacement.StayPlace => _stayPlace; bool IGameActorPlacement.IsWatched(Vector3 at, float margin) => _watched is { } w && Say("watched? " + B(margin), w);

    // ---- what is made up ----
    sealed class Test(ActorMgr m, ProcessArg a, RuleCheck c) : GameActor(m, a, c)
    {
        protected internal override void OnRequestSleep(int reason) => c._said.Add($"sleep {reason}");
        protected internal override void OnRequestCancelSleep(int reason, object? arg)
        {
            if (reason == ProcessReasons.CancelSleepStart) return; var s = (ActorStart)arg!; int bits = (s.Position != null ? 1 : 0) | (s.Rotation != null ? 2 : 0) | (s.Scale != null || s.FromHomePosition || s.FromHomeRotation || s.PreActorScale ? 0x100 : 0);
            c._said.Add($"wake {1u << reason:x} {bits:x}" + (bits == 3 ? " " + Words(s.Rotation!.Value.At(s.Position!.Value)) : ""));
        }
        protected override void CalcAreaCulling(bool alone) => c._said.Add($"culling {(alone ? 1 : 0)}");
        public void SetPresence(int bits) => ActorFlags = (ActorFlags)bits;
    }
    sealed class Part(RuleCheck c, int slot, ActorBase a, bool on, bool checks = false) : GameComponent(a, null)
    {
        protected internal override void Call(string method, string function, in ActorCalcArg arg) { if (method == "updateUserState") c._said.Add("logic"); }
        protected internal override bool IsReady() { c._said.Add($"{slot}"); return on; }
        protected internal override bool ReleasesActor => on; protected internal override bool ChecksGroundInPause => checks; protected internal override bool KeepsBody => on;
    }
    sealed class Hold(RuleCheck c, ActorBase a, bool on, bool player = false, bool can = true) : Attachable(a, null)
    {
        public bool Let; protected internal override bool KeepsActor => on; protected internal override bool IsOfPlayer => player; protected internal override bool IsIgnitable() => can;
        protected internal override void HoldActor(bool hold) { if (hold) c._said.Add("holds"); else Let = true; if (!hold && c._v.ContainsKey("logic")) c._said.Add("lets go"); }
    }
    sealed class Body(RuleCheck c, ActorBase a, bool main, bool free, Transform? carrier) : PhysicsComponent(a, null)
    {
        protected internal override Transform? BodyTransform => main ? Transform.Identity : null; protected internal override bool IsMainBodyFree => free; protected internal override Transform? Carrier => carrier; public bool InMap;
        protected internal override bool ForceSetTransform(in Transform to, bool teleports) { c._said.Add($"moves {(teleports ? 1 : 0)} {Matrix(to)}"); return false; }
        protected internal override void ResetToHome() => c._said.Add("home"); protected internal override void PauseCalc() { if (InMap) c._said.Add("body"); }
    }
    sealed class Shape(RuleCheck c, ActorBase a, bool has) : ModelComponent(a, null) { protected internal override bool HasModel => has; protected internal override void SetBodyPaused(bool on) => c._said.Add($"model {(on ? 1 : 0)}"); }
    sealed class Member(ActorBase a, bool busy) : EventMemberComponent(a, null) { public override bool IsInEvent => busy; }

    static object? Call(object o, string method, params object?[] args) { for (var t = o.GetType(); t != null; t = t.BaseType) if (t.GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) is { } m) return m.Invoke(o, args); throw new MissingMethodException(method); }
    static Dictionary<string, string> Read(string head) => head.Split(' ').Where(x => x.Contains('=')).Select(x => x.Split('=', 2)).ToDictionary(x => x[0], x => x[1]);

    RuleCheck(ModuleSystem s, string head)
    {
        _v = Read(head); var module = (ActorModule)s.Modules[ActorModule.Slot].Module!; _actors = new Mgr(s, module.Processes); _a = new Test(_actors, new ActorArg { Name = "A" }, this); JudgeCheck.Put(_a, "_slots", _slots); JudgeCheck.Put(_a, "_maskRoom", 8); _a.PushPauseMask(0x992ea573, 0x200);
        if (head.StartsWith("leave ")) _pre = new(s.Resources.ActorInfos.Find("Weapon_Sword_001")!); else { _pre = new(JudgeCheck.New<ActorInfo>()); JudgeCheck.Put(_pre.Info, "Name", "A"); } _a.PreActor = _pre; _a.State = ProcessState.Calc; _actors.SetPlacement(this);
    }
    string Done => _said.Count == 0 ? "-" : string.Join("; ", _said);

    string Ground()
    {
        _a.GameFlags = (GameActorFlags)((uint)N("never") << 11 | (uint)N("paused") << 10 | 0x20); _a.State = (ProcessState)N("state"); JudgeCheck.Put(_a, "_fieldChanges", On("field")); _maps = On("maps"); _status = N("status"); _a.SetPresence(0); if (!On("paused")) { _a.ErasePauseMask(0x992ea573); _a.SetPresence(0); } _player = Floats("near") is { } n ? V(n) : null;
        JudgeCheck.Put(_a, "Transform", T(Floats("at")!)); JudgeCheck.Put(_a, "_onCarrier", Floats("local") is { } l ? T(l) : null); if (On("body")) _slots[10] = new Body(this, _a, On("main"), _v["kind"] == "0", Floats("carrier") is { } c ? T(c) : null);
        if (_v["event"] != "-") _slots[17] = new Member(_a, _v["event"] != "0"); if (_v["model"] != "-") _slots[1] = new Shape(this, _a, On("model")); if (_v["player"] != "-") { var p = _v["player"].Split(','); _slots[117] = new Part(this, 117, _a, false); _slots[43] = new Part(this, 43, _a, (p[0] == "11c" ? p[1] : p[0]) == "3e"); }
        Call(_a, "UpdatePhysicsPause"); bool now = (_a.GameFlags & GameActorFlags.PhysicsPaused) != 0; if (now != On("paused")) _said.Insert(_said.FindIndex(x => x.StartsWith("model")) is >= 0 and var at ? at : _said.Count, now ? $"push {((SortedDictionary<uint, uint>)typeof(ActorBase).GetField("_pauseMasks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_a)!).GetValueOrDefault(0x992ea573u):x}" : "erase");
        var on = (Transform?)typeof(GameActor).GetField("_onCarrier", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_a); bool field = (bool)typeof(GameActor).GetField("_fieldChanges", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_a)!;
        return $"= {(now ? 1 : 0)} {(field ? 1 : 0)} {(uint)(_a.ActorFlags & ~ActorFlags.PauseMaskChanged):x} {Done} at {Words(_a.Transform)} local {(on is { } w ? Matrix(w) : "-")}";
    }

    string Asleep()
    {
        uint flags = X("flags"); _a.State = (ProcessState)N("state"); JudgeCheck.Put(_a, "Flags", (ProcessFlags)flags); _pre.Judge = (PreActorJudge)N("judge"); _pre.Flags = (PreActorFlags)X("pre"); _near = On("near"); _stay = F(_v["stay"]); _stayPlace = Floats("place") is { } s ? V(s) : new Vector3(float.NaN, 0, 0);
        _watched = _v["watch"] == "-" ? null : On("watch"); _a.SetPresence((int)X("on")); _a.GameFlags = (GameActorFlags)X("game"); JudgeCheck.Put(_a, "PlacementFlag", unchecked((int)X("flag"))); _recreates = On("setting"); _maps = true;
        int n = 0; if (_v["others"] != "-") foreach (var x in _v["others"].Split(',')) { var y = x.Split('.').Select(z => uint.Parse(z, NumberStyles.HexNumber)).ToArray(); _a.Keepers[n++] = new(JudgeCheck.New<ActorInfo>()) { Flags = (PreActorFlags)y[0], Judge = (PreActorJudge)y[1] }; }
        _a.KeepersLeftOut = (1u << n) - 1; int extra = N("extra"), body = N("body"); if (_v["parts"] != "-") foreach (var x in _v["parts"].Split(',')) { var y = x.Split('.').Select(int.Parse).ToArray(); _slots[y[0]] = y[0] == 48 ? new Part(this, 48, _a, y[1] == 1, (extra & 1) != 0) : new Hold(this, _a, y[1] == 1); }
        if (body != 0) _slots[10] = new Body(this, _a, true, true, null) { InMap = body == 2 }; JudgeCheck.Put(_a, "Maker", On("shooter") ? ActorMaker.Shooter : ActorMaker.Other); JudgeCheck.Put(_a, "Home", T(Floats("home")!)); JudgeCheck.Put(_a, "Transform", T(Floats("at")!));
        if (_v["link"] != "-") { var other = new Test(_actors, new ActorArg { Name = "B" }, this) { State = ProcessState.Calc }; var slots = new Dictionary<int, Component>(); JudgeCheck.Put(other, "_slots", slots); JudgeCheck.Put(other, "LinkData", new ProcessLinkData { Process = other, Id = other.Id }); if (N("link") is > 0 and var c) slots[c] = new Hold(this, other, false); ((BaseProcLink)typeof(ActorBase).GetField("_link", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_a)!).Connect(other); }
        _a.SleepJob = new(new("", _ => { }) { Interval = 1 }); Call(_a, "SleepCalc"); bool asks = ((uint)_a.Flags >> 28 & 1) != 0; if (asks) _said.Add("asks");
        return $"= {flags | (asks ? 1u << 28 : 0):x} on {(uint)_a.ActorFlags:x} pre {(uint)_pre.Flags:x} game {(uint)_a.GameFlags:x} timer {B(_a.HomeTimer)} job {_a.SleepJob.Job.Interval} let {(_slots.TryGetValue(36, out var t) ? ((Hold)t).Let ? "1" : "0" : "-")} {Done}";
    }

    string Ready(string head)
    {
        var v = head.Split(' '); int[] L(string s) => s == "-" ? [] : [.. s.Split(',').Select(int.Parse)]; foreach (int s in L(v[1])) _slots[s] = new Part(this, s, _a, !L(v[3]).Contains(s));
        bool ok = (bool)Call(_a, "IsReadyActor")!; return $"= {(ok ? 1 : 0)} {(_said.Count == 0 ? "-" : string.Join(' ', _said))}";
    }

    static readonly Dictionary<string, uint> Pauses = new() { ["calc"] = 0x9f0b75e7, ["exceptFar"] = 0x5de8c4a1, ["pouch"] = 0x7bf055fc, ["builder"] = 0xe2c8d2ec, ["player"] = 0xb95e7d6d, ["opening"] = 0xeb7181da, ["equipment"] = 0x0778e566 };
    string Begins()
    {
        _a.GameFlags = (GameActorFlags)X("game"); _keeps = N("placement") == 2; if (N("placement") == 0) _actors.SetPlacement(null); _a.SetPresence(0); JudgeCheck.Put(_pre.Info, "Flags", (ActorInfoFlags)X("info")); _pre.MoreFlags = X("more"); _pre.Flags = (PreActorFlags)X("pre"); _pre.Judge = (PreActorJudge)N("judge");
        _actors.Infos = BeginCheck.Table("A", On("tag") ? ["CreateRadiusOffsetLong"] : []); if (_v["group"] != "-") _pre.Simultaneous = JudgeCheck.Put(JudgeCheck.Put(JudgeCheck.New<SimultaneousGroup>(), "Waits", (N("group") & 1) != 0), "Stays", (N("group") & 2) != 0);
        if (_v["slots"] != "-") foreach (var x in _v["slots"].Split(',')) { var y = x.Split('.').Select(int.Parse).ToArray(); _slots[y[0]] = y[0] is 117 or 118 ? new Part(this, y[0], _a, true) : new Hold(this, _a, false, y[1] == 1, y[0] != 36 || On("can")); }
        var p = _actors.System.Pause; var old = p.Targets.ToArray(); var bits = p.Bits.ToArray(); p.Targets.Clear(); Array.Clear(p.Bits); byte at = 0; foreach (var (k, h) in Pauses) { p.Targets[h] = at; if (_v["paused"].Split(',').Contains(k)) p.Bits[at >> 5] |= 1u << (at & 31); at += 5; }
        _a.CalcPause = Pauses["calc"]; _a.CalcPauseExceptFarDelete = Pauses["exceptFar"]; bool ok;
        try { ok = (bool)Call(_a, "IsIgnitableActor")!; } finally { p.Targets.Clear(); foreach (var (k, b) in old) p.Targets[k] = b; bits.CopyTo(p.Bits, 0); }
        return $"= {(ok ? 1 : 0)} game {(uint)_a.GameFlags:x} on {(uint)_a.ActorFlags:x} {Done}";
    }

    string Made()
    {
        if (_v["flag"] == "-") _actors.SetPlacement(null); else _flag = (int)X("flag"); _pre.Flags = (PreActorFlags)X("pre"); _pre.Judge = (PreActorJudge)X("judge"); _a.GameFlags = (GameActorFlags)X("game"); _a.SetPresence((int)X("on")); JudgeCheck.Put(_a, "_state", X("state"));
        bool ok = _a.Prepare(new ActorArg { Name = "A", PreActor = _pre }); return $"= {(ok ? 1 : 0)} game {(uint)_a.GameFlags:x} on {(uint)_a.ActorFlags:x} state {(uint)typeof(ActorBase).GetField("_state", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_a)!:x}";
    }

    string Leaves()
    {
        _pre.Flags = (PreActorFlags)X("pre"); _pre.Judge = (PreActorJudge)X("judge"); _a.SetPresence((int)X("on")); _a.GameFlags = (GameActorFlags)X("game"); if (!On("there")) _a.PreActor = null; _actors.DynamicRoom = On("room") ? 100 : 0; _actors.Check = this; _actors.Infos = _actors.System.Resources.ActorInfos;
        if (On("logic")) _slots[26] = new Part(this, 26, _a, true); if (On("body")) _slots[10] = new Body(this, _a, true, true, null); if (On("held")) _slots[36] = new Hold(this, _a, false);
        _a.UpdateUserState((ProcessFlags)X("bits")); var n = _a.PreActor;
        return $"= {(n == null ? "none" : n == _pre ? "old" : "new")} on {(uint)_a.ActorFlags:x} game {(uint)_a.GameFlags:x} down {(_a.UnloadsGoingDown ? 1 : 0)} old judge {(uint)_pre.Judge:x} off {(_pre.Has(PreActorFlags.IsTakenOver) ? 1 : 0)} new {(n == null || n == _pre ? "-" : ((uint)n.Flags & 0x400070).ToString("x"))} {Done}";
    }

    // ---- --calls: which components it calls ----
    sealed class Named(ActorBase a, int slot, List<string> to, bool often) : GameComponent(a, null) { protected internal override bool IsUpdatedOften => often; protected internal override void Call(string method, string function, in ActorCalcArg arg) { if (function.Length != 0) to.Add($"{slot}:{function}"); } }       // without a name: it goes through something that the component has, which is empty in the exe's run
    sealed class Anim(ActorBase a) : ASComponent(a, null) { }  sealed class Links(ActorBase a) : XLinkComponent(a, null) { }
    // these calls are asked of the component by a method with a name of its own, or (the second row) the exe looks into the component first
    static readonly HashSet<string> Asked = ["136:game::actor::ActorLinkBase::getReference", "36:game::component::Attachment::disconnectAvoidDeleteActorLink",
        "112:FUN_71006346e4", "103:game::component::MiasmConversion::updateMiasmaEffect", "156:FUN_71009b7d34", "156:game::component::PersonalityParam::getRace", "144:FUN_7100f51394", "85:game::component::GeneralCounter::updateCountersLODDisable", "52:combine::CombinedActorIntegrator::frameEndCalc", "31:game::component::AISchedule::isSimplifyActor", "31:FUN_710083334c"];
    static readonly Dictionary<string, string> Methods = new() { ["frameStartCalc"] = "FrameStartCalc", ["preCalc"] = "PreCalc", ["postCalc"] = "PostCalc", ["postSensor"] = "PostSensor", ["frameEndCalc"] = "FrameEndCalc", ["makeupCalc"] = "MakeupCalc", ["reset"] = "Reset", ["reinitialize"] = "Reinitialize", ["onReset"] = "OnReset", ["leaveAI"] = "LeaveAI",
        ["onDelete"] = "OnDeleteActor", ["onSleep"] = "OnSleepActor", ["onPause"] = "OnPauseActor", ["onCancelPause"] = "OnCancelPauseActor", ["onRequestDelete"] = "OnRequestDeleteActor", ["onRequestSleep"] = "OnRequestSleepActor", ["onRequestPause"] = "OnRequestPauseActor", ["onRequestCancelPause"] = "OnRequestCancelPauseActor", ["onRequestCancelSleep"] = "OnRequestCancelSleepActor" };
    /// <summary>--calls: which components GameActor calls in each of its methods, for components and pause masks made by chance (the last two arguments of tools/ModuleTables/gameactor.py). The table, and what the methods do with it.</summary>
    public static int RunCalls(string[] args)
    {
        var s = Start(args[1]); int all = 0, calls = 0, run = 0, bad = 0, no = 0;
        using var r = new StreamReader(new GZipStream(File.OpenRead(args.Length > 2 ? args[2] : Path.Combine(JudgeCheck.Folder(), "ActorCalls-1.2.1.txt.gz")), CompressionMode.Decompress));
        while (r.ReadLine() is { } line)
        {
            var v = line.Split('\t'); all++; uint mask = uint.Parse(v[1], NumberStyles.HexNumber); int[] slots = [.. v[2].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse)];
            var want = v[3].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split(':', 3)).Select(x => $"{x[0]}:{x[2]}").ToList(); calls += want.Count; List<string> got = []; int[] turn = v.Length > 4 ? [.. v[4].Split(' ').Select(int.Parse)] : [0, 0, 0];
            var c = new RuleCheck(s, "calls no=" + no++); var a = c._a; foreach (int x in slots) c._slots[x] = x switch { 1 => new Shape(c, a, true), 10 => new Body(c, a, true, true, null), 8 => new Anim(a), 13 => new Links(a), _ => new Named(a, x, got, turn[2] == 1) }; c._actors.Now = (uint)turn[0]; JudgeCheck.Put(a, "Id", turn[1]);
            JudgeCheck.Put(a, "PauseMask", mask); JudgeCheck.Put(a, "_place", null);
            if (Methods.TryGetValue(v[0], out var method))
            {
                run++; want = [.. want.Where(x => x[0] != '-' && int.Parse(x[..x.IndexOf(':')]) >= ComponentSlots.FirstOfGame && !Asked.Contains(x))]; var arg = new ActorCalcArg { Seconds = 1 / 30f, Frames = 1, Pause = s.Pause };
                foreach (int x in slots) if (x < ComponentSlots.FirstOfGame && x is not (1 or 8 or 10 or 13)) c._slots.Remove(x);
                try { if (method == "OnReset") a.OnReset(); else Call(a, method, method.EndsWith("Calc") || method == "PostSensor" ? [arg] : method == "OnRequestCancelSleepActor" ? [0, null] : method.StartsWith("OnRequest") ? [0] : []); } catch (Exception e) { got.Add(string.Join(' ', (e.InnerException ?? e).ToString().Split('\n').Take(3))); }
            }
            else got = [.. GameActorCalls.Of(v[0]).Where(x => (x.Slot < 0 || slots.Contains(x.Slot)) && x.Counts(a)).Select(x => $"{x.Slot}:{x.Function}")];
            if (method != null) got.RemoveAll(Asked.Contains); if (got.SequenceEqual(want) || !(bad++ < 5 || Environment.GetEnvironmentVariable("ALL") == "1")) continue; Console.WriteLine($"{v[0]} mask {v[1]} slots {v[2]}\n  only the exe: {string.Join(' ', want.Except(got))}\n  only the library: {string.Join(' ', got.Except(want))}\n  {want.Count} and {got.Count}");
        }
        Console.WriteLine($"{all} frames and events of actors ({run} with the methods themselves), {calls} calls, {bad} different"); return bad == 0 && run > 0 ? 0 : 1;
    }
    static ModuleSystem Start(string romfs)
    {
        var s = new ModuleSystem(new ZeldaGameSystem(), ResourceSystem.OpenRomfs(romfs), SystemRegion.America, SystemLanguage.English); s.Prepare();
        ((ActorModule)s.Modules[ActorModule.Slot].Module!).StartProcesses(new() { Links = 100, Jobs = 100, Dependencies = 10, DependencyQueue = 10, Units = 10, Requests = 10, DeleteQueue = 10, WorkersOnly = true }, 0x200, 0x80); return s;
    }

    public static int Run(string[] args)
    {
        var s = Start(args[1]);
        using var r = new StreamReader(new GZipStream(File.OpenRead(args.Length > 2 ? args[2] : Path.Combine(JudgeCheck.Folder(), "Rules-1.2.1.txt.gz")), CompressionMode.Decompress)); int bad = 0; var count = new SortedDictionary<string, int>();
        while (r.ReadLine() is { } head)
        {
            string want = r.ReadLine()!, got, kind = head[..head.IndexOf(' ')]; count[kind] = count.GetValueOrDefault(kind) + 1;
            try { var c = new RuleCheck(s, head); got = kind switch { "ground" => c.Ground(), "asleep" => c.Asleep(), "ready" => c.Ready(head), "begin" => c.Begins(), "prepare" => c.Made(), "leave" => c.Leaves(), _ => throw new InvalidDataException(kind) }; }
            catch (Exception e) { got = string.Join(' ', (e.InnerException ?? e).ToString().Split('\n').Take(4)); }
            if (got != want && bad++ < 5) Console.WriteLine($"{head}\n  exe     {want}\n  library {got}");
        }
        Console.WriteLine($"{string.Join(", ", count.Select(x => $"{x.Value} {x.Key}"))}, {bad} different"); return bad == 0 && count.Count > 0 ? 0 : 1;
    }
}
