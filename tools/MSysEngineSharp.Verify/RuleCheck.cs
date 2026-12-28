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
    sealed class Mgr(ModuleSystem s, BaseProcMgr p) : ActorMgr(s, p, () => (_now, _now)) { static uint _now; public uint Now { set => _now = value; } public RuleCheck? Check; protected internal override void RequestActor(PreActor p) => Check!._said.Add($"makes {(p == Check._pre ? "old" : "new")}");
        protected internal override void Enable(PreActor p) => Check?._said.Add("enable"); protected internal override void UpdateVisibility(PreActor p) => Check?._said.Add("visible"); }

    // ---- what is asked ----
    bool Say(string t, bool v) { _said.Add(t); return v; } int N(string n) => int.Parse(_v[n]); uint X(string n) => uint.Parse(_v[n], NumberStyles.HexNumber); bool On(string n) => _v[n] == "1";
    static float F(string s) => BitConverter.UInt32BitsToSingle(uint.Parse(s, NumberStyles.HexNumber)); float[]? Floats(string n) => _v[n] == "-" ? null : [.. _v[n].Split(',').Select(F)];
    static Vector3 V(float[] f) => new(f[0], f[1], f[2]); static Transform T(float[] f) => new(f[3], f[4], f[5], f[6], f[7], f[8], f[9], f[10], f[11], V(f));
    static string B(params float[] f) => string.Join(' ', f.Select(x => BitConverter.SingleToUInt32Bits(x).ToString("x8")));
    static string Words(Transform t) => B(t.Position.X, t.Position.Y, t.Position.Z, t.R00, t.R01, t.R02, t.R10, t.R11, t.R12, t.R20, t.R21, t.R22);
    static string Matrix(Transform t) => B(t.R00, t.R01, t.R02, t.Position.X, t.R10, t.R11, t.R12, t.Position.Y, t.R20, t.R21, t.R22, t.Position.Z);

    bool _wants, _turns, _maps; int _status, _flag; bool _near, _recreates, _keeps; Vector3? _player, _stayPlace; float _stay; bool? _watched;
    bool IActorPlacement.IsWanted(PreActor p) => true; int IActorPlacement.GetPriority(PreActor p) => 0; bool IActorPlacement.IsPresent(ActorBase a) => Say("near?", _near); bool IActorPlacement.IsFar(PreActor p, ActorBase a) => _wants && Say("far?", On("far"));
    bool IGameActorPlacement.IsInvalid(PreActor p, in Transform at) => false; bool IGameActorPlacement.IsPlaceKnown(PreActor p, in Transform at) => true; bool IGameActorPlacement.IsWithinCalcRange(PreActor p) => !_wants || Say("range?", On("within")); bool IGameActorPlacement.HasStandInModel(PreActor p) => _wants && Say("stands in?", On("stand"));
    bool IGameActorPlacement.IsInView(ActorBase a, float margin) => !_wants || Say("view? " + B(margin), On("view")); int IGameActorPlacement.GetPlacementFlag(PreActor p) => _flag;
    BodyPause? IGameActorPlacement.GetBodyPause(ActorBase a) { if (_turns) { _said.Add("ground"); return _v.ContainsKey("fades") && (_a.GameFlags & GameActorFlags.PhysicsPaused) != 0 ? BodyPause.NoGround : null; } if (!_maps) return null; _said.Add("ground?"); return (BodyPause)_status; }
    Vector3? IGameActorPlacement.PlayerPosition => _player; bool IGameActorPlacement.RecreatesAttached => _recreates; bool IGameActorPlacement.KeepsActors => _keeps;
    float IGameActorPlacement.StayTime => _stay; Vector3? IGameActorPlacement.StayPlace => _stayPlace; bool IGameActorPlacement.IsWatched(Vector3 at, float margin) => _watched is { } w && Say("watched? " + B(margin), w);

    // ---- what is made up ----
    sealed class Test(ActorMgr m, ProcessArg a, RuleCheck c) : GameActor(m, a, c)
    {
        protected internal override void OnRequestSleep(int reason) { if (Notes) base.OnRequestSleep(reason); else c._said.Add($"sleep {reason}"); }
        protected internal override void OnRequestCancelSleep(int reason, object? arg)
        {
            if (reason == ProcessReasons.CancelSleepStart) return; var s = (ActorStart)arg!; int bits = (s.Position != null ? 1 : 0) | (s.Rotation != null ? 2 : 0) | (s.Scale != null || s.FromHomePosition || s.FromHomeRotation || s.PreActorScale ? 0x100 : 0);
            c._said.Add($"wake {1u << reason:x} {bits:x}" + (bits == 3 ? " " + Words(s.Rotation!.Value.At(s.Position!.Value)) : ""));
        }
        protected override void CalcAreaCulling(bool alone) => c._said.Add($"culling {(alone ? 1 : 0)}");
        protected internal override void OnApplyModelBindRotation(bool moves) { if (c._turns) c._said.Add($"turned {(moves ? 1 : 0)}"); else base.OnApplyModelBindRotation(moves); }
        // in the parts of the frame these are only noted: they have checks of their own
        bool Notes => c._turns && c._v.ContainsKey("fades"); protected override void UpdateFarDeleteGroup() { if (Notes) c._said.Add("updateFarDeleteGroup"); else base.UpdateFarDeleteGroup(); }
        protected override int? GetDeleteReason() { if (!Notes) return base.GetDeleteReason(); c._said.Add("getDeleteReason"); return null; } protected override bool IsFarDelete() { if (!Notes) return base.IsFarDelete(); c._said.Add("isFarDelete"); return false; }
        protected override bool WantsSleep(out int reason) { if (!Notes) return base.WantsSleep(out reason); c._said.Add("wantsSleep"); reason = 0; return false; }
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
    sealed class Shape(RuleCheck c, ActorBase a, bool has) : ModelComponent(a, null) { protected internal override bool HasModel => has; protected internal override bool NeedsWorldMatrix(bool moved) => false; protected internal override void SetBodyPaused(bool on) => c._said.Add($"model {(on ? 1 : 0)}"); }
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

    // updateMatrix, with the components that have a say in it
    sealed class Says(RuleCheck c, ActorBase a, int slot) : GameComponent(a, null)
    {
        protected internal override Transform? OwnTransform => slot == 73 && c._v["own"] != "none" ? T(c.Floats("own")!) : null;
        protected internal override Sinking? Sinks { get { if (slot != 124) return null; var v = c._v["sink"].Split(',', 2); var f = v[1].Split(',').Select(F).ToArray(); uint bits = uint.Parse(v[0], NumberStyles.HexNumber); return (bits & 0x200) == 0 ? null : new Sinking(f[0], f[1], f[2], (bits & 0x400) != 0); } }
        protected internal override bool PostUpdateMatrix(in ActorCalcArg arg) { if (c._v["shot"] == "0") return false; JudgeCheck.Put(c._a, "Transform", c._a.Transform.At(V(c.Floats("shot")!))); return true; }
        protected internal override bool PlacesModel => slot == 127 && (c.X("kind") & 0x180) != 0; protected internal override bool ModelMovesItself => slot == 162 && c._v["alone"] == "1";
    }
    sealed class Moving(RuleCheck c, ActorBase a) : ModelComponent(a, null)
    {
        public Transform At = T(c.Floats("model")!); protected internal override bool HasModel => true; protected internal override Transform? GetTransform() => At; bool _set; protected internal override void SetTransform(in Transform t) { At = t; _set = true; }
        protected internal override bool NeedsWorldMatrix(bool moved) => _set && c.On("unit"); protected internal override void UpdateWorldMatrix() => c._said.Add("world");
    }
    sealed class Bodies(RuleCheck c, ActorBase a) : PhysicsComponent(a, null)
    {
        protected internal override Transform? BodyTransform => c.N("body") == 2 ? Transform.Identity : null; protected internal override bool MovesOtherThanModel => c.On("other");
        protected internal override Transform? Home => c.Floats("carrier") is { } f ? Transform.Identity.At(V(f)) : null; protected internal override void UpdateGraphicsMatrix(in BodyArg b) { if (c.N("body") == 2) c._said.Add(b.Moved ? "bodies" : "bodies?"); }
    }
    string Moves()
    {
        JudgeCheck.Put(_a, "Transform", T(Floats("at")!)); JudgeCheck.Put(_a, "Home", T(Floats("home")!)); JudgeCheck.Put(_a, "PauseMask", X("mask")); _a.SetPresence((int)X("on")); _a.GameFlags = (GameActorFlags)X("game"); _pre.Judge = (PreActorJudge)X("judge"); JudgeCheck.Put(_a, "Presence", (byte)(On("by") ? 2 : 0));
        JudgeCheck.Put(_a, "_nextPosition", Floats("next") is { } p ? V(p) : new Vector3(float.NaN, 0, 0)); JudgeCheck.Put(_a, "_nextRotation", Floats("turn") is { } q ? T([0, 0, 0, .. q]) : default(Transform) with { R00 = float.NaN }); _slots.Clear();
        foreach (var (slot, name) in new[] { (73, "own"), (124, "sink"), (136, "shot"), (127, "kind"), (162, "alone") }) if (_v[name] != "-") _slots[slot] = new Says(this, _a, slot);
        Moving? m = _v["model"] == "-" ? null : new(this, _a); if (m != null) _slots[1] = m; if (N("body") > 0) _slots[10] = new Bodies(this, _a);
        var arg = new ActorCalcArg { Seconds = 1 / 30f, Frames = 1 }; var w = new GameActorCalls.Walk(_a, "postCalc", arg); w.Skip(27, "game::component::ActorMerge::updateTransform"); var to = (Transform)Call(_a, "UpdateMatrix", w, arg, (_a.PauseMask & 0xc4) != 0)!;
        return $"= to {Matrix(to)} on {(uint)_a.ActorFlags:x} game {(uint)_a.GameFlags:x} judge {(uint)_pre.Judge:x} at {Words(_a.Transform)} model {(m == null ? "-" : Matrix(m.At))} {Done}";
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

    static readonly Dictionary<string, uint> Pauses = new() { ["calc"] = 0x9f0b75e7, ["exceptFar"] = 0x5de8c4a1, ["pouch"] = 0x7bf055fc, ["builder"] = 0xe2c8d2ec, ["player"] = 0xb95e7d6d, ["opening"] = 0xeb7181da, ["equipment"] = 0x0778e566, ["reverse"] = 0x4fe69c14 };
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

    // ---- wantsSleep, isFarDelete, isDisable ----
    sealed class Knows(RuleCheck c) : IActorGameData { public bool? GetBool(uint hash, bool exp) { c._said.Add("judge"); return !c.On("absent"); } }
    sealed class Asks(RuleCheck c, ActorBase a, int slot) : GameComponent(a, null) { protected internal override bool IsHurt => c.On("hurt"); protected internal override bool StaysEnabledWhenFar => slot == 89 ? c.On("stays") : slot == 30 && c.N("side") is 1 or 2 or 3 or 4 or 11; }
    sealed class Level(RuleCheck c, ActorBase a) : LODComponent(a, null) { protected internal override bool IsKeptAwake => (c.N("lod") & 1) != 0; protected internal override bool KeepsNear => (c.N("lod") & 2) != 0; }
    sealed class Stands(ActorBase a, Transform home) : PhysicsComponent(a, null) { protected internal override Transform? Home => home; }
    string Keep()
    {
        _pre.Flags = (PreActorFlags)X("pre"); _a.KeepersLeftOut = X("left"); var all = _actors.Processes; JudgeCheck.Put(all, "Frame", (uint)N("odd")); int i = 0;
        foreach (var x in _v["of"].Split(','))
        {
            var y = x.Split('.'); int n(int k) => int.Parse(y[k]); uint h(int k) => uint.Parse(y[k], NumberStyles.HexNumber); Test? a = null; if (n(2) == 1) { a = new Test(_actors, new ActorArg { Name = "A" }, this); JudgeCheck.Put(a, "State", (ProcessState)n(3)); a.SetPresence((int)h(4)); }
            _a.Keepers[i++] = new(_pre.Info) { Flags = (PreActorFlags)h(0), ActorMark = n(1), Actor = a };
        }
        return $"= {(new ActorPresenceJudge(_actors) { ShowsAll = true }.IsPresent(_a) ? 1 : 0)}";
    }
    string Wants(string what)
    {
        _wants = true; if (!On("placement")) _actors.SetPlacement(null); JudgeCheck.Put(_pre.Info, "Flags", (ActorInfoFlags)X("info")); _pre.Judge = (PreActorJudge)X("judge"); _pre.PresenceFlag = On("asks") ? 0x1234u : 0; _pre.Flags = (PreActorFlags)X("pre"); _pre.MoreFlags = X("more"); _pre.ExtraRadius = F(_v["extra"]); _actors.GameData = new Knows(this);
        _a.GameFlags = (GameActorFlags)X("game"); JudgeCheck.Put(_a, "_state", X("state")); _a.HomeTimer = F(_v["timer"]); _keeps = On("keeps"); if (_v["group"] != "-") _pre.Simultaneous = JudgeCheck.Put(JudgeCheck.Put(JudgeCheck.New<SimultaneousGroup>(), "Waits", (N("group") & 1) != 0), "Stays", (N("group") & 2) != 0);
        if (_v["ai"] != "-") { _pre.AIGroup = JudgeCheck.New<ActorAIGroup>(); _pre.AIGroup.StaysNear = On("ai"); }
        _stay = F(_v["stay"]); _stayPlace = Floats("place") is { } s ? V(s) : null; JudgeCheck.Put(_a, "Home", T(Floats("home")!)); JudgeCheck.Put(_a, "Transform", T(Floats("at")!)); _watched = _v["watch"] == "-" ? null : On("watch"); _a.SetPresence((int)X("on")); _a.Presence = (byte)N("bits");
        if (_v["others"] != "-") { int i = 0; foreach (var x in _v["others"].Split(',')) { var y = x.Split('.').Select(z => uint.Parse(z, NumberStyles.HexNumber)).ToArray(); _a.Keepers[i++] = new(_pre.Info) { Flags = (PreActorFlags)y[0], Judge = (PreActorJudge)y[1] }; } }
        if (_v["slots"] != "-") foreach (int x in L("slots")) _slots[x] = x switch { 10 => new Stands(_a, Transform.Identity.At(V(Floats("own")!))), 22 => new Level(this, _a), _ => new Asks(this, _a, x) };
        _actors.Infos = BeginCheck.Table("A", On("tag") ? ["NoSetDisableUntilUntraverseOnFarDelete"] : []); object?[] reason = [null]; bool ok = what switch { "sleep" => (bool)Call(_a, "WantsSleep", reason)!, "far" => (bool)Call(_a, "IsFarDelete")!, _ => (bool)Call(_a, "IsDisable", N("reason"))! };
        _said.RemoveAll(x => x is "enable" or "visible"); return $"= {(ok ? 1 : 0)} {(ok && what == "sleep" ? reason[0] : "-")} on {(uint)_a.ActorFlags:x} pre {(uint)_pre.Flags & ~0x800u:x} {Done}";          // bit 11: what judging does besides, which has a check of its own
    }

    // ---- tools/ModuleTables/turnreference.py: an actor starts over, sleeps, is paused, is asked for something, or begins a frame ----
    int[] L(string n) => [.. _v[n].Split(',').Select(int.Parse)]; int? Rate(int slot) => _v["by"].Split(',')[slot switch { 69 => 0, 36 => 1, _ => 2 }] is "-" or "n" ? null : int.Parse(_v["by"].Split(',')[slot switch { 69 => 0, 36 => 1, _ => 2 }]);
    readonly GameActor?[] _others = new GameActor?[2];
    GameActor Other(int i, int rate)
    {
        var n = _v["near"].Split(',')[i].Split('.').Select(int.Parse).ToArray(); var at = L("phase"); var by = new Test(_actors, new ActorArg { Name = "A" }, this); by.TimeRateNow = rate; JudgeCheck.Put(by, "State", (ProcessState)n[0]); Array.Clear(by.Jobs); if (at[0] != 0xfe && n[1] == 1) by.Jobs[at[0], at[1]] = new(by, new ProcessJob("", _ => { }), 0, default);
        if (n[2] != 0) Call(_actors.Processes, "AddDependency", n[2] == 1 ? [by, _a] : [_a, by]); return by;
    }
    sealed class Turned(RuleCheck c, ActorBase a, int slot) : Attachable(a, null)
    {
        protected internal override void Call(string method, string function, in ActorCalcArg arg) => c._said.Add($"{slot}:{function}"); protected internal override bool PausesWithEquipment => slot == 36 && c._v.ContainsKey("fades") && c.N("worn") == 1; protected internal override bool IsOfPlayer => slot is 69 or 36 or 136 && c.L("of")[slot switch { 69 => 0, 36 => 1, _ => 2 }] == 1;
        protected internal override bool KeepsCalculating => slot is 31 or 125 && c.L("held")[slot == 31 ? 0 : 1] == 1; protected internal override bool KeepsBodiesInPause => slot == 31 && c._slots.ContainsKey(10) && c.L("held")[2] == 1; protected internal override bool TurnsToPreActor => slot == 57 && c.On("turns");
        protected internal override ActorBase? TimeFrom { get { if (slot is not (69 or 36) || c.Rate(slot) is not { } v) return null; return c._others[slot == 69 ? 0 : 1] ??= c.Other(slot == 69 ? 0 : 1, v); } } protected internal override int? TimeRate => slot == 136 ? c.Rate(136) : null;
    }
    sealed class Shown(RuleCheck c, ActorBase a) : ModelController(a, null) { public bool Again; protected internal override bool HasLinkedActor => c.On("linked"); protected internal override void OnDrawnAgain() => Again = true; protected internal override void Call(string method, string function, in ActorCalcArg arg) => c._said.Add($"80:{function}"); }
    sealed class Distance(RuleCheck c, ActorBase a) : LODComponent(a, null)
    {
        protected internal override uint SimplePause => (c.L("far")[0] & 6) != 6 ? 0 : c.L("far")[1] == 1 || c._slots.ContainsKey(3) && c._v["bind"] != "-" ? 0x101u : 1; protected internal override bool SkipsCalc => c.L("far")[2] == 1; protected internal override bool KeepsPostCalc => c.L("far")[3] == 1;
        protected internal override bool FixesPostCalcInterval => c.L("far")[4] == 1; protected internal override bool RunsEveryFrame => c.L("far")[5] == 1 && c.L("far")[6] == 0;
    }
    sealed class Bound(RuleCheck c, ActorBase a) : ModelBindComponent(a, null) { protected internal override Transform? GetTransformSimple(uint state, ref Vector3 scale) { if (c._v.ContainsKey("fades") && c._v["bind"] != "-") c._said.Add($"bind {((state & 3) != 0 ? 0 : 3)}"); if (c.Floats("bind") is not { } f) return null; scale = new(f[3], f[4], f[5]); return new(0, 0, 1, 0, 1, 0, -1, 0, 0, V(f)); } }
    sealed class World(RuleCheck c, ActorBase a) : PhysicsComponent(a, null)
    {
        protected internal override (Transform To, Vector3 Velocity, Vector3 AngularVelocity, bool Teleports)? GetTransform() => c._v.TryGetValue("free", out var on) && on == "1" ? (Transform.Identity.At(new(77.5f, 78.5f, 79.5f)), default, default, false) : null; public int[] Asked = [0, 0]; protected internal override Transform? BodyTransform => Transform.Identity; protected internal override void FrameStartCalc(bool calculates) { if (calculates && c.On("char")) c._said.Add("character"); c._said.Add("placement"); }
        protected internal override uint LeaveWorld() { uint on = (uint)c.N("bodies"); for (int i = 0; i < 2; i++) if ((on >> i & 1) != 0) Asked[i] = 2; return on; } protected internal override void ReturnToWorld(uint bodies) { for (int i = 0; i < 2; i++) if ((bodies >> i & 1) != 0) Asked[i] = 1; }
        protected internal override void LeaveStaticCompound() => c._said.Add("compound"); protected internal override void OnActorHidden() => c._said.Add("hidden");
    }
    sealed class Sounds(RuleCheck c, ActorBase a) : XLinkComponent(a, null) { protected internal override void Emit(string name) => c._said.Add("emit " + name); protected internal override void StopEmit() => c._said.Add("stop"); }
    sealed class Model(ActorBase a) : ModelComponent(a, null) { public Transform? At; public Vector3 By; protected internal override bool HasModel => true; protected internal override void SetTransform(in Transform t) => At = t; protected internal override void SetScale(Vector3 scale) => By = scale; }
    bool IGameActorPlacement.HasEvent => _v.TryGetValue("event", out var on) && on == "1";
    sealed class Around : IActorPresence { public bool IsPresent => true; public bool WantsSleep => false; public void SetCalculating(bool on) { } public bool IsKeptByActor => false; }
    static readonly string[] Questions = ["isCreatedByPouch", "getEquipmentUserType", "::getProc", "::getProc_", "getReference", "isCreatedAsAttachment", "isCreatedByPlayer", "isTurnToPreActorOnDelete", "FUN_7100e4d0cc"];
    string Turns(string head, ref string want)
    {
        _turns = true; _actors.Check = this; string method = head.Split(' ')[1]; var masks = (System.Collections.IDictionary)typeof(ActorBase).GetField("_pauseMasks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_a)!; masks.Clear();
        if (_v["masks"] != "-") foreach (var m in _v["masks"].Split(',')) { var x = m.Split('.'); masks[uint.Parse(x[0], NumberStyles.HexNumber)] = uint.Parse(x[1], NumberStyles.HexNumber); }
        _a.State = (ProcessState)N("state"); _a.Flags = (ProcessFlags)X("flags"); _pre.Flags = (PreActorFlags)X("pre"); _pre.Judge = (PreActorJudge)X("judge"); _a.SetPresence((int)X("on")); _a.GameFlags = (GameActorFlags)X("game"); JudgeCheck.Put(_a, "PauseMask", X("mask")); JudgeCheck.Put(_a, "Calculated", (byte)X("done")); _a.TimeRateNow = L("rate")[0]; JudgeCheck.Put(_a, "_rate", L("rate")[1]);
        JudgeCheck.Put(_a, "_fadeMasked", masks.Contains(0xb0225ef5u)); JudgeCheck.Put(_a, "_bodiesOut", X("out")); _a.SleepJob = new(new("", _ => { }) { Interval = 77 }); _a.SimpleJob.Job.Interval = (byte)N("job"); var one = new ProcessJob("", _ => { }) { Interval = (byte)N("job") }; ((ProcessJobLink?[])typeof(ActorBase).GetField("_jobs", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_a)!)[1] = new(_a, one, 0, default);
        if (_v["with"][0] == '1') _pre.Presence = new Around(); if (_v["with"][1] == '1') _pre.Simultaneous = JudgeCheck.New<SimultaneousGroup>(); if (_v["with"][2] == '1') _pre.AIGroup = JudgeCheck.New<ActorAIGroup>();
        bool frame = _v.ContainsKey("fades"); var jobs = (ProcessJobLink?[])typeof(ActorBase).GetField("_jobs", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_a)!;
        if (frame) { _actors.Now = 8; JudgeCheck.Put(_a, "Id", N("id")); JudgeCheck.Put(_a, "LinkData", new ProcessLinkData()); _a.StateBits = (uint)N("fades"); int i = 0; foreach (var j in _v["jobs"].Split(',')) { var x = j.Split('.').Select(int.Parse).ToArray(); jobs[i++] = new(_a, new ProcessJob("", _ => { }) { Interval = (byte)x[2], Id = x[0] == 1 ? (ushort)5 : MSysEngineSharp.Jobs.DependencyJobGraph.NoJob, IsShared = x[1] == 1 }, 0, default); } }
        int[] slots = _v["slots"] == "-" ? [] : L("slots"); foreach (int x in slots) { Component? n = x switch { 3 => new Bound(this, _a), 10 => new World(this, _a), 1 when frame => new Model(_a), 8 when frame => new Anim(_a), 2 when frame => new ModelInfoComponent(_a, null), 13 => new Sounds(this, _a), 22 => new Distance(this, _a), 80 => new Shown(this, _a), >= ComponentSlots.FirstOfGame => new Turned(this, _a, x), _ => null }; if (n != null) _slots[x] = n; }
        var p = _actors.System.Pause; var old = p.Targets.ToArray(); var bits = p.Bits.ToArray(); p.Targets.Clear(); Array.Clear(p.Bits); byte at = 0; foreach (var (k, h) in Pauses) { p.Targets[k == "exceptFar" ? 0x0dd5a812 : h] = at; if (_v["paused"].Split(',').Contains(k)) p.Bits[at >> 5] |= 1u << (at & 31); at += 5; }
        _a.CalcPause = Pauses["calc"]; _a.CalcPauseExceptFarDelete = 0x0dd5a812; var scale = _a.Scale;
        var all = _actors.Processes; JudgeCheck.Put(all, "JobsRun", method == "frameStartCalc"); JudgeCheck.Put(all, "CurrentStage", L("phase")[0]); JudgeCheck.Put(all, "CurrentPriority", L("phase")[1]); JudgeCheck.Put(all, "CurrentProcess", _a);
        try { string m = method switch { "onRequestCancelDelete" => "OnRequestCancelDeleteActor", _ => Methods[method] }; Call(_a, m, method == "farJob" ? [null] : method is "frameStartCalc" or "postSensor" or "preCalc" or "postCalc" or "frameEndCalc" ? [new ActorCalcArg { Seconds = 1 / 30f, Frames = 1, Pause = p }] : m == "OnRequestCancelSleepActor" ? [N("reason"), null] : m.StartsWith("OnRequest") ? [N("reason")] : []); }
        finally { p.Targets.Clear(); foreach (var (k, b) in old) p.Targets[k] = b; bits.CopyTo(p.Bits, 0); JudgeCheck.Put(all, "JobsRun", false); JudgeCheck.Put(all, "CurrentStage", 0xfe); JudgeCheck.Put(all, "CurrentPriority", 0xfe); JudgeCheck.Put(all, "CurrentProcess", null); foreach (var n in _others) if (n != null) { Call(all, "RemoveDependency", n, _a); Call(all, "RemoveDependency", _a, n); } }
        bool Kept(string x) => !(frame && (Asked.Contains(x) || x is "postCalcAI" or "fix" || x.Contains("AttentionSender::") || x.EndsWith(':'))) && x != "frame" && x != "-" && !Array.Exists(Questions, x.EndsWith) && !(x == "ground" && !slots.Contains(10)) && !(x.IndexOf(':') is > 0 and var i && int.Parse(x[..i]) < ComponentSlots.FirstOfGame);
        if (_a.Scale != scale) _said.Insert(_said.IndexOf("turned 0") + 1, "scale " + B(_a.Scale.X, _a.Scale.Y, _a.Scale.Z).Replace(' ', ',')); if (((uint)_a.Flags >> 28 & 1) != 0 || frame && _a.RequestNode.List != null) _said.Add("asks"); string tail = want.IndexOf(" | ") is > 0 and var e ? want[e..] : ""; want = want[..^tail.Length]; int cut = want.IndexOf(": "); string Join(IEnumerable<string> l) => l.Where(Kept).ToList() is { Count: > 0 } k ? string.Join("; ", k) : "-"; var told = want[(cut + 2)..].Split("; ").ToList(); if (frame && told.RemoveAll(x => x == "asks") > 0) told.Add("asks"); want = want[..(cut + 2)] + Join(told) + tail;
        var world = _slots.GetValueOrDefault(10) as World; List<string> left = []; foreach (System.Collections.DictionaryEntry m in masks) left.Add($"{m.Key:x}.{m.Value:x}"); T Get<T>(string f) => (T)typeof(GameActor).GetField(f, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_a)!;
        var shape = _slots.GetValueOrDefault(1) as Model; string ends = !frame ? "" : $" | done {_a.Calculated:x} fades {_a.StateBits:x} every {string.Join(',', jobs.Select(j => j!.Job.Interval))} off {(_slots.GetValueOrDefault(22) is LODComponent { LaterJobsAreOff: true } ? 1 : 0)} model {(shape == null ? "-" : Matrix(shape.At ?? default).Replace(' ', ',') + "," + B(shape.By.X, shape.By.Y, shape.By.Z).Replace(' ', ','))}";
        return $"= on {(uint)_a.ActorFlags:x} game {(uint)_a.GameFlags & 0x7f77ffff:x} pre {(uint)_pre.Flags:x} judge {(uint)_pre.Judge:x} mask {_a.PauseMask:x} masks {(left.Count == 0 ? "-" : string.Join(',', left))} rate {_a.TimeRateNow} sleep {_a.SleepJob.Job.Interval} jobs {one.Interval} {_a.SimpleJob.Job.Interval} out {Get<uint>("_bodiesOut"):x} bodies {(world == null ? "-" : string.Concat(world.Asked))} "
            + $"again {((_slots.GetValueOrDefault(80) as Shown)?.Again == true ? 1 : 0)} fade {(Get<bool>("_fadeMasked") ? 1 : 0)} at {B(_a.Transform.Position.X, _a.Transform.Position.Y, _a.Transform.Position.Z).Replace(' ', ',')}: {Join(_said)}{ends}";
    }

    // ---- --calls: which components it calls ----
    sealed class Named(ActorBase a, int slot, List<string> to, bool often, ActorBase? by = null, Transform? own = null) : GameComponent(a, null)
    {
        protected internal override bool IsUpdatedOften => often; protected internal override Transform? OwnTransform => own; protected internal override ActorBase? CarriedBy => by;
        protected internal override void Call(string method, string function, in ActorCalcArg arg) { if (function.Length != 0) to.Add($"{slot}:{function} {When(arg.Seconds, arg.Frames)[0]}"); }
        protected internal override bool PostUpdateMatrix(in ActorCalcArg arg) { Call("", "game::component::Shootable::postUpdateMatrix", arg); return false; }
    }       // without a name: it goes through something that the component has, which is empty in the exe's run
    sealed class Anim(ActorBase a) : ASComponent(a, null) { }  sealed class Links(ActorBase a) : XLinkComponent(a, null) { }
    // r: the time of the frame, s: the system's
    static string When(float seconds, float frames) => (seconds == 1 / 30f ? "r" : seconds == .05f ? "s" : "-") + (frames == 1 ? "r" : frames == 1.5f ? "s" : "-");
    // what the AI and the body are told in a frame
    sealed class Mind(ActorBase a, List<string> to) : AIComponent(a, null) { protected internal override void Calc(int part, float frames, float seconds) => to.Add($"ai{part}{When(seconds, frames)}"); }
    sealed class Plays(ActorBase a, List<string> to, int at) : EventPerformerComponent(a, null) { protected internal override void CalcAI(int part, float frames, float seconds) { if (part == at) to.Add($"ev{When(seconds, frames)}"); } }
    sealed class Drawn(ActorBase a) : ModelComponent(a, null)
    {
        Transform _at = Transform.Identity.At(new(7, 0, 0)); protected internal override bool HasModel => true; protected internal override Transform? GetTransform() => _at; protected internal override void SetTransform(in Transform t) => _at = t;
        protected internal override bool NeedsWorldMatrix(bool moved) => false;
    }
    sealed class Told(ActorBase a, List<string> to) : PhysicsComponent(a, null)
    {
        protected internal override Transform? BodyTransform => Transform.Identity;
        static char At(Transform? t, char none) => t is not { } v ? none : v.Position.X switch { 5 => 'a', 7 => 'm', 9 => 'c', 3 => 'o', _ => '?' };
        void Say(string what, in BodyArg b, bool graphics = false) { int N(bool on) => on ? 1 : 0; to.Add($"{what}{When(b.Seconds, b.Frames)}{N(b.Calc)}{N(b.OnlyDrawing)}{N(b.PausesCloth)}{N(b.NotPosed)}{N(b.Rough)}{(graphics ? $"{N(b.Commits)}" : "-")}{At(b.From, 'a')}{At(b.Own, '0')}"); }
        protected internal override void CalcGraphics(in BodyArg b) => Say("graphics", b, true); protected internal override void UpdateMatrixSensor(in BodyArg b) => Say("sensor", b);
        protected internal override void UpdateCharacterController(in BodyArg b) => Say("controller", b); protected internal override void UpdateGraphicsMatrix(in BodyArg b) { if (b.Moved) Say("matrix", b); }
    }
    // these calls are asked of the component by a method with a name of its own, or (the second row) the exe looks into the component first
    static readonly HashSet<string> Asked = ["130:game::component::Rider::getRidableActor", "73:sead::Matrix34CalcCommon<float>::isWithin", "136:game::actor::ActorLinkBase::getReference", "36:game::component::Attachment::disconnectAvoidDeleteActorLink",
        "112:FUN_71006346e4", "103:game::component::MiasmConversion::updateMiasmaEffect", "156:FUN_71009b7d34", "156:game::component::PersonalityParam::getRace", "144:FUN_7100f51394", "85:game::component::GeneralCounter::updateCountersLODDisable", "52:combine::CombinedActorIntegrator::frameEndCalc", "31:game::component::AISchedule::isSimplifyActor", "31:FUN_710083334c"];
    static readonly Dictionary<string, string> Methods = new() { ["frameStartCalc"] = "FrameStartCalc", ["farJob"] = "SimplePostCalcJob", ["preCalc"] = "PreCalc", ["postCalc"] = "PostCalc", ["postSensor"] = "PostSensor", ["frameEndCalc"] = "FrameEndCalc", ["makeupCalc"] = "MakeupCalc", ["reset"] = "Reset", ["reinitialize"] = "Reinitialize", ["onReset"] = "OnReset", ["leaveAI"] = "LeaveAI",
        ["onDelete"] = "OnDeleteActor", ["onSleep"] = "OnSleepActor", ["onPause"] = "OnPauseActor", ["onCancelPause"] = "OnCancelPauseActor", ["onRequestDelete"] = "OnRequestDeleteActor", ["onRequestSleep"] = "OnRequestSleepActor", ["onRequestPause"] = "OnRequestPauseActor", ["onRequestCancelPause"] = "OnRequestCancelPauseActor", ["onRequestCancelSleep"] = "OnRequestCancelSleepActor" };
    /// <summary>--calls: which components GameActor calls in each of its methods, for components and pause masks made by chance (the last two arguments of tools/ModuleTables/gameactor.py). The table, and what the methods do with it.</summary>
    public static int RunCalls(string[] args)
    {
        var s = Start(args[1]); int all = 0, calls = 0, run = 0, bad = 0, no = 0, told = 0, timed = 0;
        using var r = new StreamReader(new GZipStream(File.OpenRead(args.Length > 2 ? args[2] : Path.Combine(JudgeCheck.Folder(), "ActorCalls-1.2.1.txt.gz")), CompressionMode.Decompress));
        while (r.ReadLine() is { } line)
        {
            var v = line.Split('\t'); all++; uint mask = uint.Parse(v[1], NumberStyles.HexNumber); int[] slots = [.. v[2].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse)];
            var want = v[3].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split(':', 3)).Select((x, i) => $"{x[0]}:{x[2]} {v[7][i]}").ToList(); calls += want.Count; timed += want.Count(x => x[^1] != '-'); List<string> got = []; int[] turn = v.Length > 4 ? [.. v[4].Split(' ').Select(int.Parse)] : [0, 0, 0];
            var c = new RuleCheck(s, "calls no=" + no++); var a = c._a; foreach (int x in slots) c._slots[x] = x switch { 1 => new Shape(c, a, true), 10 => new Body(c, a, true, true, null), 8 => new Anim(a), 13 => new Links(a), _ => new Named(a, x, got, turn[2] == 1) }; c._actors.Now = (uint)turn[0]; JudgeCheck.Put(a, "Id", turn[1]);
            var time = c._actors.System.Time; JudgeCheck.Put(time, "DeltaTime", .05f); JudgeCheck.Put(time, "DeltaFrame", 1.5f); var way = v[6].Split(' '); uint game = uint.Parse(way[0], NumberStyles.HexNumber); a.GameFlags = (GameActorFlags)game; JudgeCheck.Put(a, "_pauseFrame", (uint)turn[0]);
            JudgeCheck.Put(a, "PauseMask", mask); JudgeCheck.Put(a, "_place", null);
            if (Methods.TryGetValue(v[0], out var method))
            {
                run++; want = [.. want.Where(x => x[0] != '-' && int.Parse(x[..x.IndexOf(':')]) >= ComponentSlots.FirstOfGame && !Asked.Contains(x[..^2]))]; var arg = new ActorCalcArg { Seconds = 1 / 30f, Frames = 1, Pause = s.Pause };
                foreach (int x in slots) if (x < ComponentSlots.FirstOfGame && x is not (1 or 8 or 10 or 13)) c._slots.Remove(x);
                try { if (method == "OnReset") a.OnReset(); else Call(a, method, method.EndsWith("Calc") || method == "PostSensor" ? [arg] : method == "OnRequestCancelSleepActor" ? [0, null] : method.StartsWith("OnRequest") ? [99] : []); } catch (Exception e) { got.Add(string.Join(' ', (e.InnerException ?? e).ToString().Split('\n').Take(3))); }
            }
            else got = [.. GameActorCalls.Of(v[0]).Where(x => (x.Slot < 0 || slots.Contains(x.Slot)) && x.Counts(a)).Select(x => $"{x.Slot}:{x.Function} -")];
            if (method != null) got.RemoveAll(x => Asked.Contains(x[..^2])); else want = [.. want.Select(x => x[..^1] + "-")];
            for (int i = 0; i < want.Count && want.Count == got.Count; i++) if (want[i][^1] == '-') got[i] = got[i][..^1] + "-";      // the exe does not hand over a time here
            if (method != null && v[5] != "-" | v[0] is "preCalc" or "postCalc" or "postSensor" or "frameStartCalc" or "frameEndCalc" or "makeupCalc")
            {
                var tell = new List<string>(); c = new RuleCheck(s, "calls no=" + no); a = c._a; var by = new RuleCheck(s, "calls no=by" + no)._a; by.Transform = Transform.Identity.At(new(9, 0, 0)); a.Transform = Transform.Identity.At(new(5, 0, 0));
                foreach (int x in slots) if (x is 1 or 8 or 9 or 10 or 13 or 18 or >= ComponentSlots.FirstOfGame) c._slots[x] = x switch { 1 => new Drawn(a), 9 => new Mind(a, tell), 10 => new Told(a, tell), 18 => new Plays(a, tell, int.Parse(way[2])), 8 => new Anim(a), 13 => new Links(a), _ => new Named(a, x, [], turn[2] == 1, x == 130 && way[1] == "1" ? by : null, x == 73 ? Transform.Identity.At(new(3, 0, 0)) : null) };
                c._actors.Now = (uint)turn[0]; JudgeCheck.Put(a, "Id", turn[1]); a.GameFlags = (GameActorFlags)game; JudgeCheck.Put(a, "_pauseFrame", (uint)turn[0]); JudgeCheck.Put(a, "PauseMask", mask); JudgeCheck.Put(a, "_place", null);
                try { Call(a, method, new ActorCalcArg { Seconds = 1 / 30f, Frames = 1, Pause = s.Pause }); } catch (Exception e) { tell.Add((e.InnerException ?? e).Message); }
                string said = tell.Count == 0 ? "-" : string.Join(' ', tell); told += tell.Count; if (said != v[5] && (bad++ < 5 || Environment.GetEnvironmentVariable("ALL") == "1")) Console.WriteLine($"{v[0]} mask {v[1]} game {v[6]} turn {v[4]} slots {v[2]}\n  exe told {v[5]}\n  library  {said}");
            }
            if (got.SequenceEqual(want) || !(bad++ < 5 || Environment.GetEnvironmentVariable("ALL") == "1")) continue; Console.WriteLine($"{v[0]} mask {v[1]} game {v[6]} turn {v[4]} slots {v[2]}\n  only the exe: {string.Join(' ', want.Except(got))}\n  only the library: {string.Join(' ', got.Except(want))}\n  {want.Count} and {got.Count}");
        }
        Console.WriteLine($"{all} frames and events of actors ({run} with the methods themselves), {calls} calls ({timed} with a time), {told} things told to the body and the AI, {bad} different"); return bad == 0 && run > 0 ? 0 : 1;
    }
    static ModuleSystem Start(string romfs)
    {
        var s = new ModuleSystem(new ZeldaGameSystem(), ResourceSystem.OpenRomfs(romfs), SystemRegion.America, SystemLanguage.English); s.Prepare();
        ((ActorModule)s.Modules[ActorModule.Slot].Module!).StartProcesses(new() { Links = 100, Jobs = 100, Dependencies = 10, DependencyQueue = 10, Units = 10, Requests = 10, DeleteQueue = 10, WorkersOnly = true }, 0x200, 0x80); return s;
    }

    static IEnumerable<string> Pairs(string file) { using var r = new StreamReader(new GZipStream(File.OpenRead(file), CompressionMode.Decompress)); while (r.ReadLine() is { } head) yield return head + '\n' + r.ReadLine(); }
    public static int Run(string[] args)
    {
        var s = Start(args[1]); string[] files = args.Length > 2 ? args[2..] : [Path.Combine(JudgeCheck.Folder(), "Rules-1.2.1.txt.gz"), Path.Combine(JudgeCheck.Folder(), "Turns-1.2.1.txt.gz")]; int bad = 0; var count = new SortedDictionary<string, int>();
        foreach (string line in files.SelectMany(Pairs))
        {
            int cut = line.IndexOf('\n'); string head = line[..cut], want = line[(cut + 1)..], got, kind = head[..head.IndexOf(' ')]; count[kind] = count.GetValueOrDefault(kind) + 1;
            try { var c = new RuleCheck(s, head); got = kind switch { "ground" => c.Ground(), "asleep" => c.Asleep(), "ready" => c.Ready(head), "begin" => c.Begins(), "prepare" => c.Made(), "leave" => c.Leaves(), "moves" => c.Moves(), "turn" => c.Turns(head, ref want), "wants" => c.Wants(head.Split(' ')[1]), "keep" => c.Keep(), _ => throw new InvalidDataException(kind) }; }
            catch (Exception e) { got = string.Join(' ', (e.InnerException ?? e).ToString().Split('\n').Take(9)); }
            if (got != want && (bad++ < 5 || Environment.GetEnvironmentVariable("ALL") == "1")) Console.WriteLine($"{head}\n  exe     {want}\n  library {got}");
        }
        Console.WriteLine($"{string.Join(", ", count.Select(x => $"{x.Value} {x.Key}"))}, {bad} different"); return bad == 0 && count.Count > 0 ? 0 : 1;
    }
}
