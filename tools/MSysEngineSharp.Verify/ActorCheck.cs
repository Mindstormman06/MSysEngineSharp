using System.Numerics;
using System.Runtime.InteropServices;
using MSysROMSharp.Actor;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Game.Actors;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Processes;

/// <summary>The cases of tools/ModuleTables/actorreference.py: actors with made-up components and PreActors, in whole frames.</summary>
sealed class ActorCheck : ProcessCheck
{
    readonly Mgr _actors; readonly List<Pre> _pres = []; readonly Dictionary<int, FarDeleteNode> _groups = []; readonly Dictionary<int, ConstraintGroup> _ties = []; readonly Dictionary<int, int> _presOf = []; Transform _moved; readonly ActorInfo[] _infos; readonly bool _game;

    readonly bool _sleep; readonly HashSet<int> _hadTimer = [];
    ActorCheck(string head, ModuleSystem s, ActorInfo[] infos, bool game, bool sleep) : base(head, s)
    {
        _infos = infos; _game = game; _sleep = sleep; _actor.Actors = _actors = new(this, s, _m, () => (_actor.CalcFrame, _actor.PreviousCalcFrame)) { PairRoom = 4, ConstraintGroupRoom = 61, Infos = null }; s.Presentation.SetInterval(2); for (int i = 0; i < MSysEngineSharp.Frame.FrameTime.RateCount; i++) s.Time.SetRate(i, 1);
    }

    static string B(float f) => BitConverter.SingleToUInt32Bits(f).ToString("x8");
    static string B(Vector3 v) => $"{B(v.X)} {B(v.Y)} {B(v.Z)}";
    static string Turn(in Transform t) => string.Join(' ', new[] { t.R00, t.R01, t.R02, t.R10, t.R11, t.R12, t.R20, t.R21, t.R22 }.Select(B));
    static string Words(in Transform t) => $"{B(t.Position)} {Turn(t)}";
    static string Matrix(in Transform t) => string.Join(' ', new[] { t.R00, t.R01, t.R02, t.Position.X, t.R10, t.R11, t.R12, t.Position.Y, t.R20, t.R21, t.R22, t.Position.Z }.Select(B));
    static float[] F(string hex) => MemoryMarshal.Cast<byte, float>(Convert.FromHexString(hex)).ToArray();
    static Vector3 V(float[] f, int i = 0) => new(f[i], f[i + 1], f[i + 2]);
    static Transform T(float[] f, int i, Vector3 at) => new(f[i], f[i + 1], f[i + 2], f[i + 3], f[i + 4], f[i + 5], f[i + 6], f[i + 7], f[i + 8], at);

    sealed class Pre(ActorInfo info, int no) : PreActor(info) { public int No => no; }

    sealed class Mgr : ActorMgr, IActorPlacement, IGameActorPlacement
    {
        readonly ActorCheck _c;
        public Mgr(ActorCheck c, ModuleSystem s, BaseProcMgr m, Func<(uint, uint)> frame) : base(s, m, frame) { _c = c; SetPlacement(this); Trace = (t, p) => { if (t != "finish") c._out.Add(p == null ? t : $"{t} {((Pre)p).No}"); }; }
        bool Say(string t, int no, bool v) { _c._out.Add($"{t} {no} {Bit(v)}"); return v; }
        public bool IsWanted(PreActor p) => Say("wanted", ((Pre)p).No, _c.Answer() < 8);
        public int GetPriority(PreActor p) => 0;
        // what only the recordings with GameActor's own sleep methods ask
        bool Ask(string t, bool v) { _c._out.Add($"{t} {Bit(v)}"); return v; }
        public bool IsPlaceKnown(PreActor p, in Transform at) => false;
        public bool IsInvalid(PreActor p, in Transform at) => Ask("invalid", _c.Answer() >= 8);
        public bool IsWithinCalcRange(PreActor p) => Ask("within", _c.Answer() >= 6);
        public int GetPlacementFlag(PreActor p) => 0;
        public float StayTime { get; set; }
        public Vector3? StayPlace { get; set; } = new(float.NaN);
        public bool IsInView(ActorBase a, float margin) => Ask("inView", _c.Answer() >= 6);
        public bool IsWatched(Vector3 at, float margin) => Ask("watched", _c.Answer() >= 6);
        public bool HasStandInModel(PreActor p) => Ask("model", _c.Answer() < 6);
        public bool IsPresent(ActorBase a) => Say("near", _c.No(a), _c.Answer() < 8);
        public bool IsFar(PreActor p, ActorBase a) => Say("far", _c.No(a), _c.Answer() >= 7);
        protected internal override bool IsRemovedByTraverser(PreActor p) => p.Index is >= 0 and < 16 && p.Index % 5 == 4;
        protected internal override void UpdateVisibility(PreActor p) => Trace?.Invoke("visibility", p);
    }

    sealed class Presence(ActorCheck c, int no) : IActorPresence
    {
        bool Say(string t, bool v) { c._out.Add($"{t} {no} {Bit(v)}"); return v; }
        public bool IsPresent => Say("present", c.Answer() < 7);
        public bool WantsSleep => Say("sleeps", c.Answer() >= 8);
        public bool IsKeptByActor => Say("kept", c.Answer() >= 5);
        public void SetCalculating(bool on) => Say("calculates", on);
    }

    sealed class TestActor : ActorBase
    {
        readonly ActorCheck _c; readonly int[] _slots; readonly int _rate; bool _adjusted; public int No { get; }
        public TestActor(ActorCheck c, ProcessArg arg, int[] slots, int rate) : base(c._actors, arg) { _c = c; _slots = slots; _rate = rate; No = c.Add(this); c._out.Add($"made {No} id {Id} link {Bit(LinkData != null)}"); }
        void Say(string s) => _c._out.Add(s);
        void Do(string name) { Say($"{name} {No}"); _c.Act(); }
        bool Ask(string name, int below, string more = "") { bool v = _c.Answer() < below; Say($"{name} {No} {Bit(v)}{more}"); return v; }
        void CalcOfAI(string name, float a, float b) { Say($"{name} {No} {B(a)} {B(b)}"); _c.Act(); }
        void Req(string name, int reason) { Say($"{name} {No} {reason}"); _c.Act(); }
        protected internal override ProcessFlags UpdateUserState(ProcessFlags state) { Say($"updateUserState {No} {(uint)state:x}"); return 0; }
        protected override bool InitializeActor(MSysEngineSharp.Systems.EngineHeap heap)
        {
            bool ok = _c.Answer() < 9; base.InitializeActor(heap);
            foreach (int x in _slots) AddComponent(x, x switch { 0 => new Blackboard(_c, this), 1 => new Model(_c, this), 2 => new ModelInfoComponent2(_c, this), 8 => new AS(_c, this), 10 => new Physics(_c, this), 13 => new XLink(_c, this), 14 => new XLinkSub(_c, this), 16 => new Reaction(_c, this), 17 => new EventMember(_c, this), 18 => new Performer(_c, this), 19 => new Beforehand(_c, this), 22 => new Lod(_c, this), _ => new Plain(_c, this, x) }, x == 23 ? [24] : []);
            Say($"initializeActor {No} {Bit(ok)}"); return ok;
        }
        protected internal override void FinishInitialization(ProcessResult result, ProcessArg arg)
        {
            if (Heap?.IsAdjusted == true && !_adjusted) { _adjusted = true; Say("heap.adjust"); }
            var old = Actors.Trace; Actors.Trace = (t, p) => { if (t == "finish") Say($"finishInitialization {No} {(int)result}"); else old!(t, p); }; try { base.FinishInitialization(result, arg); } finally { Actors.Trace = old; }
        }
        protected internal override void Dispose() { _c._dead.Add(No); Say($"destroy {No}"); base.Dispose(); }
        protected override bool IsReadyActor() => Ask("isReady", 6);
        protected override bool IsIgnitableActor() => Ask("isIgnitable", 7);
        protected override bool IsValidPresence() => Ask("isValidPresence", 6);
        protected override bool IsDisable(int reason) => Ask("isDisable", 5, $" {reason}");
        protected override bool WantsSleep(out int reason) { bool v = _c.Answer() >= 8; Say($"wantsSleep {No} {Bit(v)}"); reason = 5; return v; }
        protected override int TimeRateIndex => _rate;
        protected override bool FixTransform(float frames, ref Transform to) { bool v = _c.Answer() == 8; Say($"fix {No} {Bit(v)} {B(frames)} {Matrix(to)}"); if (v) to.Position = to.Position with { X = 7.5f }; return v; }
        protected override void Reset() => Do("reset");
        protected override void Reinitialize() => Do("reinitialize");
        protected override void SleepCalc() => Do("sleepCalc");
        protected override void LeaveAI() => Do("leaveAI");
        protected override void RequestDraw() => Do("requestDraw");
        protected override void OnDeleteActor() => Do("onDelete");
        protected override void OnSleepActor() => Do("onSleep");
        protected override void OnPauseActor() => Do("onPause");
        protected override void OnCancelPauseActor() => Do("onCancelPause");
        protected override void OnCancelFadePause() => Do("onCancelFadePause");
        protected override void ResetAutoAnimation() => Say($"resetAutoAnimation {No}");
        protected override void PreCalcAI(float a, float b) => CalcOfAI("preCalcAI", a, b);
        protected override void PostCalcAI(float a, float b) => CalcOfAI("postCalcAI", a, b);
        protected override void PostSensorCalcAI(float a, float b) => CalcOfAI("postSensorCalcAI", a, b);
        protected override void PostMatrixCalcAI(float a, float b) => CalcOfAI("postMatrixCalcAI", a, b);
        protected override void PreCalcAfterAnimation(float a) => Say($"afterAnimation {No} {B(a)}");
        protected override void OnRequestDeleteActor(int r) => Req("onRequestDelete", r);
        protected override void OnRequestCancelDeleteActor(int r) => Req("onRequestCancelDelete", r);
        protected override void OnRequestSleepActor(int r) => Req("onRequestSleep", r);
        protected override void OnRequestCancelSleepActor(int r, ActorStart? s) { Say($"onRequestCancelSleep {No} {r} {Bit(s != null)}"); _c.Act(); }
        protected override void OnRequestPauseActor(int r) => Req("onRequestPause", r);
        protected override void OnRequestCancelPauseActor(int r) => Req("onRequestCancelPause", r);
    }

    // the same on top of GameActor, whose own part of these methods is run by the exe as well where it was not replaced
    sealed class TestGameActor : GameActor
    {
        readonly ActorCheck _c; readonly int[] _slots; readonly int _rate; bool _adjusted; public int No { get; }
        public TestGameActor(ActorCheck c, ProcessArg arg, int[] slots, int rate) : base(c._actors, arg, c._sleep ? c._actors : null) { _c = c; _slots = slots; _rate = rate; No = c.Add(this); c._out.Add($"made {No} id {Id} link {Bit(LinkData != null)}"); }
        void Say(string s) => _c._out.Add(s);
        void Do(string name) { Say($"{name} {No}"); _c.Act(); }
        bool Ask(string name, int below, string more = "") { bool v = _c.Answer() < below; Say($"{name} {No} {Bit(v)}{more}"); return v; }
        public void SetGoesHome() => GameFlags ^= GameActorFlags.SleepsWhenFar;
        void CalcOfAI(string name, float a, float b) { Say($"{name} {No} {B(a)} {B(b)}"); _c.Act(); }
        void Req(string name, int reason) { Say($"{name} {No} {reason}"); _c.Act(); }
        protected internal override ProcessFlags UpdateUserState(ProcessFlags state) { Say($"updateUserState {No} {(uint)state:x}"); return 0; }
        protected override bool InitializeActor(MSysEngineSharp.Systems.EngineHeap heap)
        {
            bool ok = _c.Answer() < 9; base.InitializeActor(heap);
            foreach (int x in _slots) AddComponent(x, x switch { 0 => new Blackboard(_c, this), 1 => new Model(_c, this), 2 => new ModelInfoComponent2(_c, this), 8 => new AS(_c, this), 10 => new Physics(_c, this), 13 => new XLink(_c, this), 14 => new XLinkSub(_c, this), 16 => new Reaction(_c, this), 17 => new EventMember(_c, this), 18 => new Performer(_c, this), 19 => new Beforehand(_c, this), 22 => new Lod(_c, this), _ => new Plain(_c, this, x) }, x == 23 ? [24] : []);
            Say($"initializeActor {No} {Bit(ok)}"); return ok;
        }
        protected internal override void FinishInitialization(ProcessResult result, ProcessArg arg)
        {
            if (Heap?.IsAdjusted == true && !_adjusted) { _adjusted = true; Say("heap.adjust"); }
            var old = Actors.Trace; Actors.Trace = (t, p) => { if (t == "finish") Say($"finishInitialization {No} {(int)result}"); else old!(t, p); }; try { base.FinishInitialization(result, arg); } finally { Actors.Trace = old; }
        }
        protected internal override void Dispose() { _c._dead.Add(No); Say($"destroy {No}"); base.Dispose(); }
        protected override bool IsReadyActor() => Ask("isReady", 6);
        protected override bool IsIgnitableActor() => Ask("isIgnitable", 7);
        protected override bool IsValidPresence() => _c._sleep ? base.IsValidPresence() : Ask("isValidPresence", 6);
        protected override bool IsDisable(int reason) => _c._sleep ? base.IsDisable(reason) : Ask("isDisable", 5, $" {reason}");
        protected override bool WantsSleep(out int reason) { if (_c._sleep) return base.WantsSleep(out reason); bool v = _c.Answer() >= 8; Say($"wantsSleep {No} {Bit(v)}"); reason = 5; return v; }
        protected override int TimeRateIndex => _rate;
        protected override bool FixTransform(float frames, ref Transform to) { bool v = _c.Answer() == 8; Say($"fix {No} {Bit(v)} {B(frames)} {Matrix(to)}"); if (v) to.Position = to.Position with { X = 7.5f }; return v; }
        protected override void Reset() => Do("reset");
        protected override void Reinitialize() => Do("reinitialize");
        protected override void SleepCalc() { if (_c._sleep) base.SleepCalc(); else Do("sleepCalc"); }
        protected override void LeaveAI() => Do("leaveAI");
        protected override void RequestDraw() => Do("requestDraw");
        protected override void OnDeleteActor() => Do("onDelete");
        protected override void OnSleepActor() => Do("onSleep");
        protected override void OnPauseActor() => Do("onPause");
        protected override void OnCancelPauseActor() => Do("onCancelPause");
        protected override void OnCancelFadePause() => Do("onCancelFadePause");
        protected override void ResetAutoAnimation() => Say($"resetAutoAnimation {No}");
        protected override void PreCalcAI(float a, float b) => CalcOfAI("preCalcAI", a, b);
        protected override void PostCalcAI(float a, float b) => CalcOfAI("postCalcAI", a, b);
        protected override void PostSensorCalcAI(float a, float b) => CalcOfAI("postSensorCalcAI", a, b);
        protected override void PostMatrixCalcAI(float a, float b) => CalcOfAI("postMatrixCalcAI", a, b);
        protected override void PreCalcAfterAnimation(float a) => Say($"afterAnimation {No} {B(a)}");
        protected override void OnRequestDeleteActor(int r) => Req("onRequestDelete", r);
        protected override void OnRequestCancelDeleteActor(int r) => Req("onRequestCancelDelete", r);
        protected override void OnRequestSleepActor(int r) => Req("onRequestSleep", r);
        protected override void OnRequestCancelSleepActor(int r, ActorStart? s) { Say($"onRequestCancelSleep {No} {r} {Bit(s != null)}"); _c.Act(); }
        protected override void OnRequestPauseActor(int r) => Req("onRequestPause", r);
        protected override void OnRequestCancelPauseActor(int r) => Req("onRequestCancelPause", r);
    }

    // ---- components that say what is called ----
    readonly struct Teller(ActorCheck c, ActorBase a, int slot)
    {
        /// <summary>For calls that GameActor has written out in its own code: the recording cannot show them.</summary>
        public void DoIfCalled(string name, string more = "") { if (!c._game) Do(name, more); }
        public bool IsGame => c._game;
        public void Do(string name, string more = "") => c._out.Add($"c{slot} {name} {c.No(a)}{(more == "" ? "" : " " + more)}");
        public bool Ask(string name, bool v) { Do(name, $"{Bit(v)}"); return v; }
        public int Answer() => c.Answer();
        public bool Finalize() => Ask("preFinalize", c.Answer() < 7);
        public void Scale(Vector3 from, Vector3 to) => Do("scale", $"{B(from)} {B(to)}");
        public Transform Moved => c._moved;
        public void Raw(string t) => c._out.Add(t);
    }
    sealed class Plain(ActorCheck c, ActorBase a, int slot) : Component(a, null)
    {
        readonly Teller _say = new(c, a, slot);
        protected internal override void PostInitialize() => _say.Do("postInitialize");
        protected internal override void Reset() => _say.Do("reset");
        protected internal override void OnScale(Vector3 from, Vector3 to) => _say.Scale(from, to);
        protected internal override void OnSleep() => _say.Do("sleep");
        protected internal override void OnPause() => _say.Do("pause");
        protected internal override void OnCancelPause() => _say.Do("cancelPause");
        protected internal override bool PreFinalize() => _say.Finalize();
        protected internal override void Finalize_() => _say.Do("finalize");
        protected internal override void Dispose() => _say.Do("dispose");
    }
    // what the component of the exe has worked out is given; the rules that ActorBase and GameActor make of it are the ones compared
    sealed class Lod(ActorCheck c, ActorBase a) : LODComponent(a, null)
    {
        readonly Teller _say = new(c, a, 22); readonly int _pre = ((Pre)a.PreActor!).No; public ulong Bits; public uint Low, Far, Every = 0; public int Own, Hold;
        bool B(int i) => (Bits >> i & 1) != 0; bool L(int i) => (Low >> i & 1) != 0;
        public override bool ForbidsSleepJob => _pre % 3 == 0;
        protected internal override bool FixesPostCalcInterval => _pre % 2 == 1;
        protected internal override bool RunsEveryFrame => Every == 1 && Own == 0;
        protected internal override bool KeepsPostCalc => (Far >> 3 & 1) != 0;
        protected internal override bool KeepsNear => (Far >> 17 & 1) != 0;
        protected internal override bool IsKeptAwake => B(39);
        protected internal override bool SkipsCalc => B(53);
        protected internal override bool SkipsEffects => L(10);
        protected internal override bool SkipsDraw => L(11);
        protected internal override uint SimplePause => L(1) && L(2) ? B(19) ? 0x101u : 1 : 0;
        protected internal override uint GetPauseMask() => (L(4) ? 0xe040u : 0) | (L(12) && B(19) || L(13) ? 0x100u : 0) | (L(5) && !B(62) ? (Hold & 4) != 0 ? 0x1000u : 0x800 : 0) | (L(7) ? 0x2000u : 0) | (L(8) ? 0x20000u : 0);
        public string Shown => $"{Bit(DrawSkipRequested)} {Bit(LaterJobsAreOff)} {PushedPause:x} jobs {string.Join(' ', Enumerable.Range(0, 4).Select(j => Actor.JobInterval(j)?.ToString() ?? "-"))}";
        protected internal override void PostInitialize() => _say.Do("postInitialize");
        protected internal override void Reset() => _say.Do("reset");
        protected internal override void OnScale(Vector3 from, Vector3 to) => _say.Scale(from, to);
        protected internal override void OnSleep() => _say.Do("sleep");
        protected internal override void OnPause() => _say.Do("pause");
        protected internal override void OnCancelPause() => _say.Do("cancelPause");
        protected internal override bool PreFinalize() => _say.Finalize();
        protected internal override void Finalize_() => _say.Do("finalize");
        protected internal override void Dispose() => _say.Do("dispose");
    }
    sealed class Blackboard(ActorCheck c, ActorBase a) : BlackboardComponent(a, null)
    {
        readonly Teller _say = new(c, a, 0);
        protected internal override void PostInitialize() => _say.Do("postInitialize");
        protected internal override void Reset() => _say.Do("reset");
        protected internal override void OnScale(Vector3 from, Vector3 to) => _say.Scale(from, to);
        protected internal override void OnSleep() => _say.Do("sleep");
        protected internal override void OnPause() => _say.Do("pause");
        protected internal override void OnCancelPause() => _say.Do("cancelPause");
        protected internal override bool PreFinalize() => _say.Finalize();
        protected internal override void Finalize_() => _say.Do("finalize");
        protected internal override void Dispose() => _say.Do("dispose");
        protected internal override void Calc(float f) => _say.Do("calc", B(f));
        protected internal override void PostCalc(float f, ActorBase x, in Transform t) => _say.Do("postCalc", $"{B(f)} {Matrix(t)}");
        protected internal override bool TryGetTransform(ref Transform to, out bool teleports) { bool v = _say.Ask("get", _say.Answer() == 8); teleports = v && _say.Ask("teleports", (_say.Answer() & 1) != 0); if (v) to = _say.Moved; return v; }
        protected internal override void ResetValues(bool defaults, object? values) { if (defaults) _say.Raw("c0 resetValues"); }
    }
    sealed class Model(ActorCheck c, ActorBase a) : ModelComponent(a, null)
    {
        readonly Teller _say = new(c, a, 1);
        protected internal override void PostInitialize() => _say.Do("postInitialize");
        protected internal override void Reset() => _say.Do("reset");
        protected internal override void OnScale(Vector3 from, Vector3 to) => _say.Scale(from, to);
        protected internal override void OnSleep() => _say.Do("sleep");
        protected internal override void OnPause() => _say.Do("pause");
        protected internal override void OnCancelPause() => _say.Do("cancelPause");
        protected internal override bool PreFinalize() => _say.Finalize();
        protected internal override void Finalize_() => _say.Do("finalize");
        protected internal override void Dispose() => _say.Do("dispose");
        protected internal override void ApplyAnimation() { if (c._simple) _say.Do("applyAnimation"); else _say.DoIfCalled("applyAnimation"); c._simple = false; }          // simplePostCalc_ calls it, preCalc_ of GameActor has it inlined
        protected internal override bool NeedsWorldMatrix(bool moved) => !_say.IsGame;          // it has no units
        protected internal override void UpdateWorldMatrix() => _say.Do("updateWorldMatrix");
        protected internal override void ResetTransform(in Transform t) => _say.Do("updateWorldMatrix_");
    }
    sealed class ModelInfoComponent2(ActorCheck c, ActorBase a) : ModelInfoComponent(a, null)
    {
        readonly Teller _say = new(c, a, 2);
        protected internal override void PostInitialize() => _say.Do("postInitialize");
        protected internal override void Reset() => _say.Do("reset");
        protected internal override void OnScale(Vector3 from, Vector3 to) => _say.Scale(from, to);
        protected internal override void OnSleep() => _say.Do("sleep");
        protected internal override void OnPause() => _say.Do("pause");
        protected internal override void OnCancelPause() => _say.Do("cancelPause");
        protected internal override bool PreFinalize() => _say.Finalize();
        protected internal override void Finalize_() => _say.Do("finalize");
        protected internal override void Dispose() => _say.Do("dispose");
    }
    bool _simple;
    sealed class AS(ActorCheck c, ActorBase a) : ASComponent(a, null)
    {
        protected internal override void SimpleCalc(float frames) { Calc(frames); c._simple = true; }
        readonly Teller _say = new(c, a, 8);
        protected internal override void PostInitialize() => _say.Do("postInitialize");
        protected internal override void Reset() => _say.Do("reset");
        protected internal override void OnScale(Vector3 from, Vector3 to) => _say.Scale(from, to);
        protected internal override void OnSleep() => _say.Do("sleep");
        protected internal override void OnPause() => _say.Do("pause");
        protected internal override void OnCancelPause() => _say.Do("cancelPause");
        protected internal override bool PreFinalize() => _say.Finalize();
        protected internal override void Finalize_() => _say.Do("finalize");
        protected internal override void Dispose() => _say.Do("dispose");
        public override float Speed { get; set; } = 1.5f;
        protected internal override void Calc(float f) => _say.Do("calc", B(f));
        protected internal override void CalcRetarget() => _say.Do("calcRetarget");
        protected internal override void PostCalc(bool again) => _say.Do("postCalc", $"{Bit(again)}");
    }
    sealed class Physics(ActorCheck c, ActorBase a) : PhysicsComponent(a, null)
    {
        readonly Teller _say = new(c, a, 10);
        protected internal override void PostInitialize() => _say.Do("postInitialize");
        protected internal override void Reset() => _say.Do("reset");
        protected internal override void OnScale(Vector3 from, Vector3 to) => _say.Scale(from, to);
        protected internal override void OnSleep() => _say.Do("sleep");
        protected internal override void OnPause() => _say.Do("pause");
        protected internal override void OnCancelPause() => _say.Do("cancelPause");
        protected internal override bool PreFinalize() => _say.Finalize();
        protected internal override void Finalize_() => _say.Do("finalize");
        protected internal override void Dispose() => _say.Do("dispose");
        public ConstraintGroup? Tie; public Transform? At; protected internal override Transform? BodyTransform => At; protected internal override ConstraintGroup? ConstraintGroup => Tie;
        public bool ClothPaused; protected internal override void OnActorHidden() => ClothPaused = true;
        protected internal override void CommitPlacement(bool stopped) => _say.DoIfCalled("commitPlacement", $"{Bit(stopped)}");
        protected internal override void CalcGraphics(in BodyArg a) => _say.Do("calcGraphics", $"{B(a.Seconds)} {B(a.Frames)}");
        protected internal override void UpdateMatrixSensor(in BodyArg a) => _say.DoIfCalled("updateMatrixSensor", $"{B(a.Seconds)} {B(a.Frames)}");
        protected internal override void UpdateCharacterController(in BodyArg a) => _say.DoIfCalled("updateCharacterController", $"{B(a.Seconds)} {B(a.Frames)}");
        protected internal override void PostSensor(float s, float f) => _say.DoIfCalled("postSensor", $"{B(s)} {B(f)}");
        protected internal override void PreUpdateMatrix(in Transform now, in Transform next) => _say.DoIfCalled("preUpdateMatrix", $"{Matrix(now)} {Matrix(next)}");
        protected internal override void UpdateRigidBodyMatrix(in Transform from, in Transform to) => _say.DoIfCalled("updateRigidBodyMatrix", $"{Matrix(from)} {Matrix(to)}");
        protected internal override void UpdateGraphicsMatrix(in BodyArg a) => _say.DoIfCalled("updateGraphicsMatrix", $"{B(a.Seconds)} {B(a.Frames)} {Bit(a.PausesCloth)} {Bit(a.Calc)}");
        protected internal override bool ForceSetTransform(in Transform to, bool teleports) { bool v = _say.Answer() >= 6; _say.Do("forceSetMatrix", $"{Matrix(to)} {Bit(teleports)} {Bit(v)}"); return v; }
        protected internal override void StopCharacter(Vector3 forward) { if (At != null) c._out.Add($"stop {c.No(Actor)} {B(forward.X)} {B(forward.Y)} {B(forward.Z)}"); }
        protected internal override bool TrySetPosition(Vector3 to, bool teleports) { bool v = _say.Answer() >= 6; _say.Do("setPosition", $"{Bit(teleports)} {Bit(v)}"); return v; }
        protected internal override bool TrySetRotation(in Transform to, bool teleports) { bool v = _say.Answer() >= 6; _say.Do("setRotation", $"{Bit(teleports)} {Bit(v)}"); return v; }
        protected internal override void Pause(bool on) => _say.Do(on ? "pausePhysics" : "unpausePhysics", "-69ef28f8");
    }
    sealed class XLink(ActorCheck c, ActorBase a) : XLinkComponent(a, null)
    {
        readonly Teller _say = new(c, a, 13);
        protected internal override void PostInitialize() => _say.Do("postInitialize");
        protected internal override void Reset() => _say.Do("reset");
        protected internal override void OnScale(Vector3 from, Vector3 to) => _say.Scale(from, to);
        protected internal override void OnSleep() => _say.Do("sleep");
        protected internal override void OnPause() => _say.Do("pause");
        protected internal override void OnCancelPause() => _say.Do("cancelPause");
        protected internal override bool PreFinalize() => _say.Finalize();
        protected internal override void Finalize_() => _say.Do("finalize");
        protected internal override void Dispose() => _say.Do("dispose");
        protected internal override void PostCalc() => _say.Do("postCalc");
        protected internal override void RequestCalc() => _say.Do("requestCalc");
        protected internal override void Pause(bool on) => _say.Do(on ? "pause" : "unpause");
    }
    sealed class XLinkSub(ActorCheck c, ActorBase a) : XLinkSubComponent(a, null)
    {
        readonly Teller _say = new(c, a, 14);
        protected internal override void PostInitialize() => _say.Do("postInitialize");
        protected internal override void Reset() => _say.Do("reset");
        protected internal override void OnScale(Vector3 from, Vector3 to) => _say.Scale(from, to);
        protected internal override void OnSleep() => _say.Do("sleep");
        protected internal override void OnPause() => _say.Do("pause");
        protected internal override void OnCancelPause() => _say.Do("cancelPause");
        protected internal override bool PreFinalize() => _say.Finalize();
        protected internal override void Finalize_() => _say.Do("finalize");
        protected internal override void Dispose() => _say.Do("dispose");
        protected internal override void PostCalc() => _say.Do("postCalc");
        protected internal override void SetActive(bool on) => _say.Do("active", $"{Bit(on)}");
        protected internal override void Pause(bool on) => _say.Do(on ? "pause" : "unpause");
    }
    sealed class Reaction(ActorCheck c, ActorBase a) : ReactionComponent(a, null)
    {
        readonly Teller _say = new(c, a, 16);
        protected internal override void PostInitialize() => _say.Do("postInitialize");
        protected internal override void Reset() => _say.Do("reset");
        protected internal override void OnScale(Vector3 from, Vector3 to) => _say.Scale(from, to);
        protected internal override void OnSleep() => _say.Do("sleep");
        protected internal override void OnPause() => _say.Do("pause");
        protected internal override void OnCancelPause() => _say.Do("cancelPause");
        protected internal override bool PreFinalize() => _say.Finalize();
        protected internal override void Finalize_() => _say.Do("finalize");
        protected internal override void Dispose() => _say.Do("dispose");
        public bool IsPaused;
        protected internal override void Pause(bool on) => IsPaused = on;
        protected internal override void PostCalc(float f) => _say.Do("postCalc", B(f));
    }
    sealed class EventMember(ActorCheck c, ActorBase a) : EventMemberComponent(a, null)
    {
        readonly Teller _say = new(c, a, 17);
        protected internal override void PostInitialize() => _say.Do("postInitialize");
        protected internal override void Reset() => _say.Do("reset");
        protected internal override void OnScale(Vector3 from, Vector3 to) => _say.Scale(from, to);
        protected internal override void OnSleep() => _say.Do("sleep");
        protected internal override void OnPause() => _say.Do("pause");
        protected internal override void OnCancelPause() => _say.Do("cancelPause");
        protected internal override bool PreFinalize() => _say.Finalize();
        protected internal override void Finalize_() => _say.Do("finalize");
        protected internal override void Dispose() => _say.Do("dispose");
    }
    sealed class Performer(ActorCheck c, ActorBase a) : EventPerformerComponent(a, null)
    {
        readonly Teller _say = new(c, a, 18);
        protected internal override void PostInitialize() => _say.Do("postInitialize");
        protected internal override void Reset() => _say.Do("reset");
        protected internal override void OnScale(Vector3 from, Vector3 to) => _say.Scale(from, to);
        protected internal override void OnSleep() => _say.Do("sleep");
        protected internal override void OnPause() => _say.Do("pause");
        protected internal override void OnCancelPause() => _say.Do("cancelPause");
        protected internal override bool PreFinalize() => _say.Finalize();
        protected internal override void Finalize_() => _say.Do("finalize");
        protected internal override void Dispose() => _say.Do("dispose");
        protected internal override void CalcAI(int part, float f, float s) => _say.DoIfCalled("calcAI", $"{part} {B(f)} {B(s)}");
    }
    sealed class Beforehand(ActorCheck c, ActorBase a) : BeforehandLoadEventComponent(a, null)
    {
        readonly Teller _say = new(c, a, 19);
        protected internal override void PostInitialize() => _say.Do("postInitialize");
        protected internal override void Reset() => _say.Do("reset");
        protected internal override void OnScale(Vector3 from, Vector3 to) => _say.Scale(from, to);
        protected internal override void OnSleep() => _say.Do("sleep");
        protected internal override void OnPause() => _say.Do("pause");
        protected internal override void OnCancelPause() => _say.Do("cancelPause");
        protected internal override bool PreFinalize() => _say.Finalize();
        protected internal override void Finalize_() => _say.Do("finalize");
        protected internal override void Dispose() => _say.Do("dispose");
        protected internal override void Calc(float f) => _say.Do("calc", B(f));
    }

    // ---- steps ----
    void New(string[] v)
    {
        int no = _pres.Count, pr = int.Parse(v[2]); var place = F(v[12]); var at = T(place, 3, V(place));
        var p = new Pre(_infos[(pr >> 3 & 1) + (_sleep && (no & 1) != 0 ? 2 : 0)], no) { Flags = (PreActorFlags)Convert.ToUInt32(v[3], 16), Index = int.Parse(v[4]), Presence = v[5] == "1" ? new Presence(this, no) : null, Transform = at, Scale = new(1, 2, .5f) }; _pres.Add(p);
        if (v[6] != "-") { var a = v[6].Split('.'); p.AIGroup = new(0, 0) { Step = (AIGroupStep)byte.Parse(a[0]), StaysNear = a[1] == "1" }; }
        if (v[7] != "-") p.FarGroup = _groups.TryGetValue(int.Parse(v[7]), out var g) ? g : _groups[int.Parse(v[7])] = new();
        var slots = v[1] == "-" ? [] : v[1].Split(',').Select(int.Parse).ToArray();
        var arg = new ActorArg { Name = v[8], HeapSize = 0x1000, StartsAsleep = v[10] == "1", CalcPriority = (ActorCalcPriority)(pr & 7), MakeHeap = (q, size) => { _out.Add($"heap {size}"); return new(q.Name, size); } };
        var r = new ProcessCreateRequest(a => _game ? new TestGameActor(this, a, slots, int.Parse(v[9])) : new TestActor(this, a, slots, int.Parse(v[9])), arg) { Created = (q, ok) => { if (q is ActorBase a) { _presOf[No(a)] = no; a.PreActor = p; a.ActorFlags |= (ActorFlags)(int.Parse(v[11]) << 8); _out.Add($"created {No(a)} {Bit(ok)}"); } }, NotCreated = () => _out.Add("not created"), Discard = _ => _out.Add("factory delete") };
        _out.Add($"gives {No(_m.Create(r))}"); r.Dispose();
    }

    static readonly HashSet<string> OfActor = ["pos", "rot", "scale", "home", "mask", "unmask", "pre", "bits", "state", "fades", "xlink", "event", "fadeDelete", "fadeSleep", "fadePause", "cancelFade", "farpause", "pair", "wake", "force", "teleport", "direct", "homepos", "unignore", "skip", "use", "asks", "lod"];
    protected override bool Request(string[] a)
    {
        if (a[0] is not ("mask" or "unmask")) return base.Request(a);
        var p = (ActorBase)_procs[int.Parse(a[1]) % _procs.Count]; uint name = uint.Parse(a[2]); return a[0] == "mask" ? p.PushPauseMask(name, uint.Parse(a[3])) : p.ErasePauseMask(name);
    }

    protected override void Step(string line)
    {
        var w = line[2..].Split(' '); var v = w[1..]; string k = w[0]; uint H(int i) => Convert.ToUInt32(v[i], 16); int N(int i) => int.Parse(v[i]); ActorBase? a = null; _budget = 6;
        if (OfActor.Contains(k)) { if (!Live(N(0))) return; a = (ActorBase)_procs[N(0)]; }
        switch (k)
        {
            case "actor": New(v); break;
            case "home?": if (Live(N(0))) ((TestGameActor)_procs[N(0)]).SetGoesHome(); return;
            case "timer": if (Live(N(0))) ((TestGameActor)_procs[N(0)]).HomeTimer = F(v[1])[0]; return;
            case "stay": var y = F(v[0]); _actors.StayTime = y[0]; _actors.StayPlace = new(y[1], y[2], y[3]); return;
            case "moved": var m = F(v[0]); _moved = new(m[0], m[1], m[2], m[4], m[5], m[6], m[8], m[9], m[10], new(m[3], m[7], m[11])); return;
            case "interval": _s.Presentation.SetInterval(N(0)); return;
            case "raterow": _s.Time.SetRate(N(0), F(v[1])[0]); return;
            case "pos": a!.SetPosition(V(F(v[1])), v[2] == "1"); break;
            case "rot": a!.SetRotation(T(F(v[1]), 0, default), v[2] == "1"); break;
            case "scale": a!.SetScale(V(F(v[1]))); break;
            case "home": var h = F(v[1]); a!.SetHome(T(h, 3, V(h))); break;
            case "force": var fo = F(v[1]); a!.SetTransform(T(fo, 3, V(fo)), v[2] == "1"); break;
            case "teleport": fo = F(v[1]); a!.Teleport(T(fo, 3, V(fo))); break;
            case "direct": fo = F(v[2]); a!.SetTransformDirect(F(v[1])[0], T(fo, 3, V(fo))); break;
            case "homepos": a!.SetHomePosition(V(F(v[1]))); break;
            case "unignore": a!.ReleaseIgnoreFarDelete(); break;
            case "skip": if (v[1] == "1") a!.RequestDrawSkip(); else a!.CancelDrawSkip(); break;
            case "use": if (v[1] == "1") a!.LinkData?.Increment(8); else a!.LinkData?.Decrement(8); break;
            case "asks": var able = a!.GetEventAbility(v[1] == "1"); bool leaves = a.IsLeaving(v[1] == "1", out bool alone); _out.Add($"r {(int)able} {Bit(leaves)} {Bit(alone)} {Bit(a.IsLODPaused)}"); break;
            case "mask": a!.PushPauseMask(H(1), H(2)); break;
            case "unmask": a!.ErasePauseMask(H(1)); break;
            case "pre": a!.PreActor!.Flags ^= (PreActorFlags)H(1); break;
            case "bits": a!.ActorFlags ^= (ActorFlags)H(1); break;
            case "state": a!.StateBits = a.StateBits & ~H(1) | H(2); break;
            case "fades": if (a!.GetComponent(ComponentSlots.ModelInfo) is ModelInfoComponent mi) mi.Fade = (ModelInfoComponent.FadeFlags)N(1); break;
            case "xlink": if (a!.GetComponent(ComponentSlots.XLink) is XLinkComponent x) x.Flags = (XLinkComponent.XLinkFlags)N(1); break;
            case "lod": if (a!.GetComponent(ComponentSlots.LOD) is Lod l) { l.Bits = Convert.ToUInt64(v[1], 16); l.Low = Convert.ToUInt32(v[2], 16); l.Hold = N(3); l.Every = (uint)N(4); l.Own = N(5); l.Far = Convert.ToUInt32(v[6], 16); } break;
            case "event": if (a!.GetComponent(ComponentSlots.EventMember) is EventMemberComponent e) e.IsAnimatedByEvent = v[1] == "1"; break;
            case "fadeDelete": Result(a!.RequestFadeOutDelete(N(1))); break;
            case "fadeSleep": Result(a!.RequestFadeOutSleep(N(1))); break;
            case "fadePause": Result(a!.RequestFadeOutPause(N(1))); break;
            case "cancelFade": Result(a!.RequestCancelFadePause(N(1))); break;
            case "judge": new MSysEngineSharp.Maps.BancMgr(_actors, null!).JudgeActors(N(0), N(1)); break;
            case "farpause": a!.PauseFarDelete(v[1] == "1"); break;
            case "pair": if (Live(N(1)) && v[0] != v[1]) _actors.MakePair(a!, (ActorBase)_procs[N(1)]); break;
            case "tie":
                if (!_ties.TryGetValue(N(0), out var tie)) _ties[N(0)] = tie = new();
                foreach (int j in v[1].Split(',').Select(int.Parse)) if (Live(j) && _procs[j] is ActorBase one && one.GetComponent(10) is Physics body) { foreach (var t in _ties.Values) t.Actors.Remove(one); tie.Actors.Add(one); body.Tie = tie; body.At = one.Transform; }
                break;
            case "simul":
                var pres = v[1].Split(',').Select(j => (PreActor)_pres[_presOf[int.Parse(j)]]).ToArray(); var with = new SimultaneousGroup(pres); foreach (var one in pres) { one.Simultaneous = with; one.Flags |= (PreActorFlags)0x10; } break;
            case "wake":
                int b = N(2); var q = F(v[3]);
                Result(a!.RequestCancelSleep((uint)N(1), new ActorStart { Position = (b & 1) != 0 ? V(q) : null, Rotation = (b & 2) != 0 ? T(q, 3, default) : null, Scale = (b & 4) != 0 ? V(q, 12) : null, FromHomePosition = (b & 8) != 0, FromHomeRotation = (b & 16) != 0, PreActorScale = (b & 32) != 0, ChangesPreActor = (b & 64) != 0 })); break;
            default: base.Step(line); return;
        }
        Show();
    }

    protected override void Show()
    {
        for (int i = 0; i < _procs.Count; i++) if (Live(i) && ((ActorBase)_procs[i]).SleepJob is { } z) _names[z.Job] = $"z{i}";
        base.Show();
        for (int i = 0; i < _procs.Count; i++)
        {
            if (!Live(i)) continue; var a = (ActorBase)_procs[i]; var (at, turn) = a.Asked;
            Say($"a{i}", $"{(uint)a.ActorFlags:x} {a.StateBits:x} mask {a.PauseMask:x} calc {a.Calculated:x} {a.Presence:x} no {a.Number} far {a.FarDelete.Status:x} {Bit(a.FarDelete.Parent != null)} rate {B(a.TimeRate)}");
            Say($"m{i}", $"{Words(a.Transform)} home {Words(a.Home)}"); Say($"v{i}", $"{B(a.Velocity)} {B(a.AngularVelocity)} last {B(a.LastVelocity)} {B(a.LastAngularVelocity)} scale {B(a.Scale)}"); Say($"n{i}", $"{B(at)} {Turn(turn)}");
            Say($"c{i}", $"{(int)((a.GetComponent(2) as ModelInfoComponent)?.Fade ?? 0):x} {(uint)((a.GetComponent(13) as XLinkComponent)?.Flags ?? 0):x} {Bit((a.GetComponent(16) as Reaction)?.IsPaused == true)} {Bit((a.GetComponent(10) as Physics)?.ClothPaused == true)}");
            if (a.GetComponent(ComponentSlots.LOD) is Lod l) Say($"l{i}", l.Shown);
        }
        foreach (var p in _pres) Say($"pre{p.No}", $"{(uint)p.Flags:x} mark {p.ActorMark} far {(p.FarGroup is { } g ? g.Status.ToString("x") : "-")}{(p.Simultaneous is { } w ? $" with {w.Checked:x} {Bit(w.Waits)}" : "")} place {Words(p.Transform)} {B(p.Scale)}");
        if (_sleep) for (int i = 0; i < _procs.Count; i++) if (Live(i) && B(((GameActor)_procs[i]).HomeTimer) + ((((GameActor)_procs[i]).GameFlags & GameActorFlags.SleepsWhenFar) != 0 ? " home" : "") is var h && (h != "00000000" || _hadTimer.Contains(i))) { _hadTimer.Add(i); Say($"t{i}", h); }
    }

    public new static int Run(string[] args)
    {
        ActorInfo[]? infos = null; bool sleep = args[0] == "--sleepingactors", game = sleep || args[0] == "--gameactors";
        return Run(args, sleep ? "SleepingActors-1.2.1.txt.gz" : game ? "GameActors-1.2.1.txt.gz" : "Actors-1.2.1.txt.gz", "series of steps with actors" + (sleep ? " of the class GameActor with its own rules for sleeping" : game ? " of the class GameActor" : ""), (head, s) =>
        {
            infos ??= [Find(s, false, false), Find(s, true, false), Find(s, false, true), Find(s, true, true)]; return new ActorCheck(head, s, infos, game, sleep);
            static ActorInfo Find(ModuleSystem s, bool back, bool returns) => s.Resources.ActorInfos.Names.Select(n => s.Resources.ActorInfos.Find(n)!).First(i => i.Flags.HasFlag(ActorInfoFlags.IsCalcNodePushBack) == back && i.Flags.HasFlag(ActorInfoFlags.UsePreActorRenderer) == returns);
        });
    }
}
