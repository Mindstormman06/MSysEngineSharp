using System.Globalization;
using System.Numerics;
using System.Text;
using MSysEngineSharp.Actors;
using MSysEngineSharp.AI;
using MSysEngineSharp.Game.Maps;
using MSysEngineSharp.Modules;
using MSysEngineSharp.GameData;
using MSysEngineSharp.Scenes;
using MSysROMSharp.AI;
using MSysROMSharp.Banc;
using MSysROMSharp.Byml;
using MSysROMSharp.Hashing;

namespace MSysEngineSharp.Game.Sequence;

/// <summary>
/// Makes the nodes of the main sequence. A node that is not in the table here is a stand-in: it changes nothing, is done at the moment at which the exe's could be done at the earliest,
/// and is reported as "sequence: ..." with what it calls in the exe.
/// </summary>
public sealed class SequenceNodes(MainSequence sequence, SequenceComponent component) : IAINodeFactory
{
    private const uint Pouch = 0xef4dd7ae, ShopInfo = 0x2cf32658, LoadList = 0x73033aab, LoadingFade = 0x012ea343, EventFade = 0xf7450aa2;
    private readonly record struct Steps(SequenceNode.Work? Enter, SequenceNode.Work? Update = null, Action<SequenceNode>? Leave = null);
    private readonly Dictionary<string, Steps> _steps = []; private bool _filled;

    public AIElement? CreateNode(AIContext context, AINode data)
    {
        if (CompiledModules.Create(context, data, sequence) is { } compiled) return compiled;
        if (!SequenceNodeInfo.All.TryGetValue(data.Name, out var info)) return null;
        if (!_filled) { _filled = true; Fill(); }
        return new SequenceNode(context, data, info, sequence, Entering(info, _steps.TryGetValue(info.Name, out var s) ? s : s = StandIn(info)), s.Update, s.Leave);
    }
    public AIAttachmentElement? CreateAttachment(AIContext context, AIAttachment data) => null;
    /// <summary>These have the exe's behaviour. The other names of <see cref="SequenceNodeInfo.All"/> are stand-ins.</summary>
    public IEnumerable<string> Built { get { if (!_filled) { _filled = true; Fill(); } return _steps.Keys; } }

    private SequenceNode.Work Entering(SequenceNodeInfo info, Steps s) => n => { sequence.Entered(n); return s.Enter?.Invoke(n); };
    private Steps StandIn(SequenceNodeInfo info)
    {
        string what = $"sequence: {info.Name}" + (info.Calls.Length != 0 ? $" ({info.Calls})" : "");
        // questions if something is ready are answered with yes
        string[] ready = [.. info.Parameters.Where(p => p.Kind == 'o' && p.Name is "IsFinish" or "IsFinished").Select(p => p.Name)];
        return new(n => { sequence.System.StandIns.Report(what); foreach (string r in ready) n.Set(r, true); return info.Done == SequenceDone.AtEnter ? true : null; }, n => info.Done == SequenceDone.InUpdate ? true : null);
    }

    private GameDataMgr? Data => sequence.Data;
    private Screens Screens => sequence.Screens;
    private Scene Scene => component.Scene;
    private void Do(string name, Action<SequenceNode> work, bool? done = true) => _steps[name] = new(n => { work(n); return done; });
    private void Ask(string name, Action<SequenceNode> work) => Do(name, work, null);

    private void Fill()
    {
        GameDataNodes(); ValueNodes(); MapNodes(); PlacementNodes(); ScreenNodes(); EventNodes(); SystemNodes();
    }

    // ---- game data. A name becomes its hash; an index below 0 is none

    private static uint Hash(SequenceNode n, string name) => Murmur3.Hash(n.Text(name));

    private void GameDataNodes()
    {
        Kind<bool>("Bool", GameDataType.Bool, (n, v) => n.Set("Value", v), n => n.Bool("Value"));
        Kind<int>("Int", GameDataType.Int, (n, v) => n.Set("Value", v), n => n.Int("Value"));
        Kind<float>("Float", GameDataType.Float, (n, v) => n.Set("Value", v), n => n.Float("Value"));
        Kind<uint>("Enum", GameDataType.Enum, (n, v) => n.SetPointer("Value", v), n => n.Pointer("Value") is uint u ? u : 0);
        Kind<Vector3>("Vector3", GameDataType.Vector3, (n, v) => n.Set("Value", v), n => n.Vector("Value"));
        Kind<string>("String16", GameDataType.String16, (n, v) => n.Set("Value", v ?? ""), n => n.Text("Value"));
        Kind<string>("String64", GameDataType.String64, (n, v) => n.Set("Value", v ?? ""), n => n.Text("Value"));
        Ask("SeqQueryGetNonStructGameDataBoolDirect", n => { if (Data is { } d && d.TryGetDirect(GameDataType.Bool, Hash(n, "GameDataFullName"), Math.Max(0, n.Int("GameDataIndex")), out bool v)) n.Set("Value", v); });
        Ask("SeqQueryGetNonStructGameDataIntDirect", n => { if (Data is { } d && d.TryGetDirect(GameDataType.Int, Hash(n, "GameDataFullName"), Math.Max(0, n.Int("GameDataIndex")), out int v)) n.Set("Value", v); });
        Ask("SeqQueryGetNonStructGameDataBoolExp", n => { if (Data is { } d && d.TryGetBoolExp(Hash(n, "GameDataFullName"), out bool v)) n.Set("Value", v); });
        Ask("SeqQueryGetNonStructGameDataStruct", n => { int k = n.Int("GameDataIndex"); if (Data is { } d && (k < 0 ? d.TryGetStruct(Hash(n, "GameDataFullName"), out var v) : d.TryGetStruct(Hash(n, "GameDataFullName"), k, out v))) n.SetPointer("Value", v); });
        Ask("SeqQueryGetGameDataStruct", n =>
        {
            if (Data is not { } d) return; int k = n.Int("GameDataIndex"); uint h = Hash(n, "GameDataName"); StructHandle v; bool there = n.Pointer("ParentStruct") is StructHandle from
                ? k < 0 ? d.TryGetStruct(from, h, out v) : d.TryGetStruct(from, h, k, out v) : k < 0 ? d.TryGetStruct(h, out v) : d.TryGetStruct(h, k, out v);
            if (there) n.SetPointer("Value", v);
        });
        Do("SeqOneShotAddNonStructGameDataInt", n => Data?.Add(GameDataType.Int, Hash(n, "GameDataFullName"), Math.Max(0, n.Int("GameDataIndex")), n.Int("Value")));
        SequenceNode.Work add = n => { Data?.Add(GameDataType.Float, Hash(n, "GameDataFullName"), Math.Max(0, n.Int("GameDataIndex")), n.Float("Value")); return null; }; _steps["SeqExecuteAddNonStructGameDataFloat"] = new(null, add);
        _steps["SeqExecuteResetGameData"] = new(n => { Data?.RequestReset(n.Int("ResetType")); return null; }, n => Data is null || Data.RequestedReset == 0 ? true : null);
        _steps["SeqExecuteResetGameDataAllForDebug"] = new(_ => false);
    }

    private void Kind<T>(string name, GameDataType type, Action<SequenceNode, T> put, Func<SequenceNode, T> take)
    {
        Ask($"SeqQueryGetNonStructGameData{name}", n => { if (Data is { } d && d.TryGet(type, Hash(n, "GameDataFullName"), Math.Max(0, n.Int("GameDataIndex")), out T v)) put(n, v); });
        Do($"SeqOneShotSetNonStructGameData{name}", n => Data?.Set(type, Hash(n, "GameDataFullName"), Math.Max(0, n.Int("GameDataIndex")), take(n)));
        if (SequenceNodeInfo.All.ContainsKey($"SeqQueryGetGameData{name}")) Ask($"SeqQueryGetGameData{name}", n =>
        {
            if (Data is not { } d) return; int k = n.Int("GameDataIndex"); uint h = Hash(n, "GameDataName"); T v;
            if (n.Pointer("ParentStruct") is StructHandle from ? k < 0 ? d.TryGet(type, from, h, out v) : d.TryGet(type, from, h, k, out v) : d.TryGet(type, h, Math.Max(0, k), out v)) put(n, v);
        });
        if (SequenceNodeInfo.All.ContainsKey($"SeqOneShotSetGameData{name}")) Do($"SeqOneShotSetGameData{name}", n =>
        {
            if (Data is not { } d) return; int k = n.Int("GameDataIndex"); uint h = Hash(n, "GameDataName"); T v = take(n);
            if (n.Pointer("ParentStruct") is StructHandle from) { if (k < 0) d.Set(type, from, h, v); else d.Set(type, from, h, k, v); } else d.Set(type, h, Math.Max(0, k), v);
        });
    }

    // ---- values

    private void ValueNodes()
    {
        SequenceNode.Work sum = n => { n.Set("Result", unchecked(n.Int("InputA") + n.Int("InputB"))); return null; }; _steps["QueryMathAddS32"] = new(sum, n => n.WasUpdated ? sum(n) : null);
        Ask("SeqCalcSavePlayerForward", n => n.Set("forwad", new Vector3(0, n.Float("rad"), 0)));
        Ask("SeqQueryCalcStringHashMurMur3", n => { if (!n.Bool("IsCalcHashOnInit")) n.State = Hash(n, "String"); n.SetPointer("MurMur3Hash", n.State ?? 0u); });
        Do("SeqQueryExtractFileName", n => n.Set("FileName", FileName(n.Text("Path"))));
        Ask("SeqQueryGenericConcatString", n => n.Set("Output", Cut(n.Text("Input0") + n.Text("Input1") + n.Text("Input2"), 255)));
        Ask("SeqQueryInvertBool", n => n.Set("Bool", !n.Bool("Bool")));
        Ask("SeqQueryIsEqualU32", n => { if (n.Pointer("ValueA") is uint a && n.Pointer("ValueB") is uint b) n.Set("IsEqual", a == b); });
        Ask("SeqQueryLogicalConjunction", n => n.Set("Result", n.Bool("ValueA") && n.Bool("ValueB")));
        Ask("SeqQueryLogicalDisjunction", n => n.Set("Result", n.Bool("ValueA") || n.Bool("ValueB")));
        SequenceNode.Work less = n => { n.Set("Bool", n.Float("F32") < n.Float("F32Base")); return null; }; _steps["SeqQueryMathLessF32"] = new(less, less);
        Ask("SeqQueryMathLessS32", n => n.Set("Bool", n.Int("S32") < n.Int("S32Base")));
        Ask("SeqQueryStringFormatInt", n => n.Set("FormatString", Cut(Format(n.Text("BaseString"), n.Int("Int")), 255)));
        Ask("SeqQueryGetGameFrameStepRate", n => n.Set("GameFrameStepRate", sequence.System.Time.DeltaFrame));
        SequenceNode.Work compare = n => { int a = n.Int("ValueA"), b = n.Int("ValueB"); n.Choose(a > b ? "Bigger" : a == b ? "Equal" : "Smaller"); return null; }; _steps["SeqSelectorMathCompareInt"] = new(compare, compare);
        SequenceNode.Work compareU = n => { if (n.Pointer("InputA") is uint a && n.Pointer("InputB") is uint b) n.Choose(a > b ? "Large" : a == b ? "Equal" : "Small"); return null; }; _steps["SeqSelectorU32"] = new(compareU, compareU);
        // one that waits 0 frames is never done
        SequenceNode.Work wait = n => { float t = n.State is float x ? x : 0; if (t >= n.Int("Frame")) return null; n.State = t += n.Frames; return t >= n.Int("Frame") ? true : null; };
        _steps["SeqExecuteGenericWaitFrame"] = new(n => { n.State = 0f; return null; }, wait);
        foreach (string s in (string[])["SeqExecuteGenericDummyAction", "SeqOneShotEnd", "SeqExecuteDebugExecutePrintPropertyString"]) _steps[s] = new(_ => true);
    }

    // rfindIndex of '/', then findIndex of '.' from there (0x7102825e38)
    internal static string FileName(string path) { path = Cut(path, 255); string f = path[(path.LastIndexOf('/') + 1)..]; int d = f.IndexOf('.'); return Cut(d < 0 ? f : f[..d], 63); }
    // SafeStrings are cut by bytes
    internal static string Cut(string s, int max) => Encoding.UTF8.GetByteCount(s) <= max ? s : Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(s).AsSpan(0, max));
    // printf with one int. The files only have %d and %0Nd
    internal static string Format(string f, int v)
    {
        int p = f.IndexOf('%'); if (p < 0) return f; int e = p + 1; bool zero = e < f.Length && f[e] == '0'; int width = 0; while (e < f.Length && char.IsAsciiDigit(f[e])) width = width * 10 + f[e++] - '0';
        if (e >= f.Length || f[e] is not ('d' or 'i')) return f;
        string t = Math.Abs((long)v).ToString(CultureInfo.InvariantCulture), sign = v < 0 ? "-" : ""; t = zero ? sign + t.PadLeft(width - sign.Length, '0') : (sign + t).PadLeft(width); return f[..p] + t + f[(e + 1)..];
    }

    // ---- the map and what its GameBancParam says

    private void MapNodes()
    {
        _steps["SeqOneShotLoadBancParam"] = new(n =>
        {
            string path = n.Text("BancParam"); if (path.Length == 0) path = Scene.StartupMap; if (path.Length == 0) return false;
            sequence.Map = sequence.System.Resources.LoadBancScene(path); sequence.MapPath = path; n.Set("BancParam", path); return true;
        });
        _steps["SeqOneShotUnloadBancParam"] = new(_ => { if (Component(6) is not { } c) return false; if (c is BancLoadComponent m) m.Loader?.UnloadScene(); else sequence.System.StandIns.Report("sequence: BancLoadMgr::unloadBancParam"); return true; });
        // it looks until there is one, and keeps that. When it is entered again it looks again, but what it has stays if there is none
        void Take(SequenceNode n) { if (sequence.Map is { } m) { n.State = m; n.SetPointer("GameBancParam", m); } } _steps["SeqQueryGetCurrentGameBancParam"] = new(n => { Take(n); return null; }, n => { if (n.State == null) Take(n); return null; });
        Ask("SeqQueryGetBoolFromGameBancParam", n => { if (Param(n)?.Value is bool v) n.Set("Value", v); });
        Ask("SeqQueryGetS32FromGameBancParam", n => { if (Param(n)?.Value is int v) n.Set("Value", v); });
        Ask("SeqQueryGetStringFromGameBancParam", n => { if (Param(n) is { } p) n.Set("Value", p.Value as string ?? ""); });
        Ask("SeqQueryGetVector3fFromGameBancParam", n => { if (Param(n) is { IsDictionary: true } v) n.Set("Value", Vector(v)); });
        Ask("SeqQueryGetStartPosFromGameBancParam", n =>
        {
            if (n.Pointer("GameBancParam") is not BancScene m) return; if (sequence.StartPlaces.TryGet(m.MainPath, out Vector3 pos, out Vector3 rot)) { n.Set("Pos", pos); n.Set("Rot", rot); return; }
            if (Read(m, "TraverseBasePos") is { IsDictionary: true } p) pos = Vector(p); if (Read(m, "TraverseBaseRot")?.Value is float r) rot = new(0, r * DegToRad, 0);
            n.Set("Pos", pos); n.Set("Rot", rot);
        });
        Ask("SeqQueryGetTraverseBasePos", n => { if (!float.IsNaN(sequence.TraverseBasePos.X)) n.Set("TraverseBasePos", sequence.TraverseBasePos); });
        Do("SeqOneShotSetTraverseBasePos", n => sequence.TraverseBasePos = n.Vector("TraverseBasePos"));
        // when the caves were ready in six frames after one another. That they are ready at once is not the exe's: nothing is loaded here
        Ask("SeqQueryIsCaveStreamingCompleteOrStable", n =>
        {
            sequence.System.StandIns.Report("sequence: SeqQueryIsCaveStreamingCompleteOrStable, CaveModule and what loads"); var (at, k) = n.State is (Vector3 v, int i) ? (v, i) : (default, 0); Vector3 to = n.Vector("LoadingPosition");
            if (Vector3.DistanceSquared(at, to) > 1) (at, k) = (to, 0); n.State = (at, k + 1); n.Set("IsCompleteOrStable", k > 4);
        });
        _steps["SeqOneShotCreateSceneComponent"] = new(n => { string name = n.Text("ComponentName"); if (Scene.Components.All(c => c?.Info.Name != name)) sequence.System.StandIns.Report($"sequence: makes the component {name}"); return true; });
        _steps["SeqOneShotTearDownStaticCompoundBodyMgr"] = TearDown(9); _steps["SeqOneShotTearDownTeraRigidBodyMgr"] = TearDown(5);
        _steps["SeqOneShotSetSequenceInitializeEnd"] = new(n => { sequence.IsInitializeEnd = n.Bool("IsEnd"); return true; });
        Do("SeqOneShotSetValidAutoSave", n => { if (Component(10) != null) sequence.IsAutoSaveValid = n.Bool("IsValid"); });
    }
    // ---- maps and their actors. Without a placement these are done at once

    private ActorMgr? Actors => (sequence.System.Modules[ActorModule.Slot].Module as ActorModule)?.Actors;
    private BancModule? Banc => sequence.System.Modules[BancModule.Slot].Module as BancModule;
    private PlacementMgr? Around => Actors?.Around;
    private BancLoadMgr? Loader => (Component(6) as BancLoadComponent)?.Loader;
    private void Together() { if (Around is { } p) p.Flags |= PlacementFlags.Together; }

    private void PlacementNodes()
    {
        Do("SeqExecuteInitializeActorPresenceJudge", n => { if (sequence.Judge is { } j) j.ShowsAll = n.Bool("IsTurnToActorAll"); });
        Do("SeqExecuteSetupBancLoadMgr", _ => { Together(); if (sequence.Map is { } m) Loader?.Setup(m); });
        Do("SeqOneShotFinishSetupBancLoadMgr", _ => Loader?.FinishSetup());
        _steps["SeqOneShotBancLoadMgrRequestDeleteForestResources"] = new(_ => { if (Loader is not { } l) return false; l.RequestDeleteForest(); return true; });
        _steps["SeqExecuteBancLoadMgrWaitForDeleteForestResourcesFinished"] = new(null, _ => Loader is not { } l ? false : l.IsForestGone() ? true : null);
        Do("SeqOneShotLoadBancLoadMgr", n =>
        {
            if (Loader is not { } l) return; var at = n.Vector("TraverseBasePos"); sequence.Judge?.SetPosition(0, at); if (n.Bool("IsStopOnSleep")) Together();
            if (n.Bool("IsRequestLoadStatic")) { bool below = l.BeginAt(at); l.LoadFixed(!below, true, null, FixedLoad.All); }
        });
        _steps["SeqExecuteSetForbidTraverse"] = new(_ => { Around?.Forbid(true); return null; }, _ => Around?.IsFinished != false ? true : null);
        Do("SeqOneShotResetForbidTraverse", _ => Around?.Forbid(false));
        _steps["SeqExecuteTraverseAround"] = new(_ => { Around?.ResetState(); Around?.SearchAround(true); return null; }, _ => Around is not { State: not 6 } ? true : null);
        Do("SeqOneShotSetForceTraverseInterval", n => { if (Around is { } p) p.Interval = n.Float("Interval"); }); Do("SeqOneShotResetForceTraverseInterval", _ => { if (Around is { } p) p.Interval = 300; });
        Do("SeqOneShotPlacementMgrTryTurnToActorEventIfActorExists", n => { if (Around is { } p) p.Flags = n.Bool("IsTryTurnToActorEvenIfActorExists") ? p.Flags | (PlacementFlags)0x40000 : p.Flags & ~(PlacementFlags)0x40000; });
        Do("SeqOneShotEndTraversedActorIgniteSimultaneouslySection", _ => { if (Around is { } p && (p.Flags & PlacementFlags.Together) != 0) { p.Flags &= ~PlacementFlags.Together; Actors!.PreActors.EndTogether(true); } });
        // all is there in 16 frames after one another
        // the exe also waits for models that still load (PreActorRenderer) and for the graphics (0x710462e188, +0x138). Both belong to the library that draws
        _steps["SeqExecuteWaitCreateActor"] = new(n => { n.State = 0; return null; }, n =>
        {
            if (Around is not { } p || Banc?.Maps is not { } maps) return true; var q = Actors!.Processes;
            bool good = p.State == 6 && (p.Flags & PlacementFlags.IsSearching) == 0 && maps.Entities.All(e => !e.IsBusy) && maps.Entities.Any(e => e.IsBound) && (!n.Bool("IsWaitBaseProcRequestEmpty") || q.HasNoRequests) && !q.IsCreating;
            int k = good ? (int)n.State! + 1 : 0; n.State = k; return k > 15 ? true : null;
        });
        _steps["SeqExecuteDeleteAllActor"] = new(n => { if (Actors is { } b) b.IsBlocked = true; Around?.Forbid(true); n.State = false; return null; }, n =>
        {
            if (Actors is not { } a) return true; a.DeleteAll(4); if (Around is { } p && !p.IsFinished && !(bool)n.State!) return null; n.State = true;
            var q = a.Processes; return a.HasNoActors && !q.IsCreating && !q.IsDeleting && q.HasNoRequests ? true : null;
        });
        Do("SeqOneShotAfterDeleteAllActor", _ => { if (Actors is { } a) a.IsBlocked = false; Around?.Forbid(false); });
        // the exe also waits for the physics of the map here (BancModule::destroyPlacementGroups)
        _steps["SeqExecuteDeleteMap"] = new(n => { Around?.Forbid(true); n.State = 0; return null; }, n =>
        {
            if (n.State is 1) { sequence.Map = null; sequence.MapPath = ""; n.State = 2; Around?.Forbid(false); return true; }
            if (n.State is 0 && Around?.IsFinished != false) { Banc?.Maps?.DestroyAll(); n.State = 1; } return null;
        });
    }
    private const float DegToRad = MathF.PI / 180;
    private SceneComponent? Component(int slot) => slot < Scene.Components.Count ? Scene.Components[slot] : null;
    private Steps TearDown(int slot) => new(_ => { if (Component(slot) is not { } c) return false; sequence.System.StandIns.Report($"sequence: {c.Info.Name}::tearDown"); return true; });
    private static ByamlNode? Param(SequenceNode n) => n.Pointer("GameBancParam") is BancScene m ? Read(m, n.Text("ParamName")) : null;
    private static ByamlNode? Read(BancScene m, string name) => m.Param.MergedWithDefaults[name];
    private static Vector3 Vector(ByamlNode v) => new(Convert.ToSingle(v["X"]?.Value), Convert.ToSingle(v["Y"]?.Value), Convert.ToSingle(v["Z"]?.Value));

    // ---- menus

    private Screen? ScreenOf(SequenceNode n) => Screens[Hash(n, "ScreenName")];

    private void ScreenNodes()
    {
        Do("SeqOneShotLoadScreen", n => { if (ScreenOf(n) == null) Screens.Load(n.Text("ScreenName")); });
        Do("SeqOneShotOpenScreen", n => ScreenOf(n)?.Open(n.Int("Option") switch { 0 => 2, 2 => 3, _ => 1 }));
        Do("SeqOneShotCloseScreen", n => { if (ScreenOf(n) is { IsClosed: false } s) s.Close(n.Bool("IsDirect") ? -4 : -1); });
        _steps["SeqOneShotUnloadScreen"] = new(n => { if (ScreenOf(n) is not { } s) return true; if (n.Bool("IsUnloadRequest")) return Screens.RequestUnload(s.Hash); Screens.Unload(s.Hash); return true; });
        Do("SeqOneShotUnloadAllScreens", _ => Screens.UnloadAll());
        Do("SeqOneShotSetScreenVisible", n => { if (ScreenOf(n) is { } s) s.IsVisible = n.Bool("IsVisible"); });
        // both leave a call at the menu, which comes in its next update
        Do("SeqOneShotSetEnableScreenButtonHitTest", n =>
        {
            if (ScreenOf(n) is not { } s) return; var w = (ButtonSwitch)(n.State ??= new ButtonSwitch()); w.On = n.Bool("IsEnable");
            w.Call ??= new((_, _) => { w.At!.AcceptsButtons = w.On; return true; }); if (w.Call.Waits) return; w.At = s; s.Buttons.Add(w.Call);
        });
        Ask("SeqQueryIsExistScreen", n => { bool there = ScreenOf(n) != null; n.Set("IsExist", there); n.Set("IsExsitOnMemory", there); });

        _steps["SeqExecuteLoadAndOpenScreen"] = new(n => { var s = ScreenOf(n) ?? Screens.Load(n.Text("ScreenName")); if (s.IsOpen) return true; s.Open(); return null; },
            n => { if (ScreenOf(n) is not { } s) return null; if (s.IsOpen) return true; if (s.IsClosed || s.IsClosing) s.Open(); return null; });
        _steps["SeqExecuteOpenScreen"] = new(n => { if (ScreenOf(n) is not { } s) return false; s.Open(); return null; }, n => ScreenOf(n) is { } s ? s.IsOpen ? true : null : false);
        _steps["SeqExecuteCloseScreen"] = new(n => { if (ScreenOf(n) is not { } s) return true; s.Close(); return null; }, n => ScreenOf(n) is not { IsClosed: false } ? true : null);
        // these ask what the menu's own class knows
        Ask("SeqQueryIsClosablePouch", n => n.Set("IsClosable", Screens[Pouch] == null || sequence.Inputs.IsPouchClosable));
        Ask("SeqQueryIsClosablePouchByBbutton", n => { if (Screens[Pouch] != null) n.Set("IsClosable", sequence.Inputs.IsPouchClosableByB); });
        Ask("SeqQueryIsClosableLoadListScreen", n => n.Set("IsClosable", Screens[LoadList] == null || sequence.Inputs.IsLoadListClosable));
        Ask("SeqQueryIsNeedCloseShopInfo", n => n.Set("IsNeedClose", Screens[ShopInfo] is { } s && (s.IsOpen || s.IsOpening) && sequence.Inputs.ShopKind is not (0x17 or 0x32)));
        _steps["SeqExecuteCloseAndUnloadScreen"] = new(n =>
        {
            n.State = 0f; if (ScreenOf(n) is not { } s) return true;
            if (s.IsClosed) return UnloadNow(n, s); s.Close(); return null;
        }, n =>
        {
            if (ScreenOf(n) is not { } s) return true;
            if (!s.IsClosed) { s.Close(); return null; }
            float t = (float)n.State! + n.Frames; n.State = t; return t > 2 ? UnloadNow(n, s) : null;
        });
        _steps["SeqExecuteWaitScreenButtonInput"] = new(n =>
        {
            if (ScreenOf(n) is not { } s) return false; var w = (ButtonWait)(n.State ??= new ButtonWait());
            w.Call ??= new((c, b) => { if (!c.WasAsked) Button(""); if (b == null) return false; Button(Cut(b, 127)); w.At!.AcceptsButtons = false; return true; });
            if (w.Call.Waits) return null; w.At = s; s.Buttons.Pressed = name => sequence.Inputs.PressedButton(name); s.Buttons.Add(w.Call); return null;
            void Button(string b) { w.Button = b; if (w.IsPut) n.Set("InputButton", b); }        // the output points to the text that the node keeps
        }, n => { if (n.State is not ButtonWait { Call.Waits: false } w) return null; w.IsPut = true; n.Set("InputButton", w.Button); return true; },
        n => { if (n.State is ButtonWait { Call: { Waits: true } c } w) w.At!.Buttons.Remove(c); });
        _steps["SeqExecuteOpenLoadingFade"] = new(_ => { if (Screens[LoadingFade] is not { } s) return false; s.Open(); return null; }, _ => Screens[LoadingFade] is { } s ? s.IsOpen ? true : null : false);
        Do("SeqOneShotRequestCloseLoadingFade", _ => (Screens[LoadingFade] as LoadingFadeScreen)?.RequestClose(Data));
        _steps["SeqExecuteEventFadeOut"] = new(n => { if (Screens[EventFade] is not { } s) return false; if (n.Bool("IsNoPlayAnime")) { s.Open(3); return true; } s.Open(); return null; },
            _ => Screens[EventFade] is { } s ? s.IsOpen ? true : null : false);
        SequenceNode.Work state = n =>
        {
            if (ScreenOf(n) is { } s) n.Choose(s.IsOpening ? "Opening" : s.IsOpen ? "Opened" : s.IsClosing ? "Closing" : "Closed"); else n.Choose("Closed"); return true;
        };
        _steps["SeqSelectorScreenOpenCloseState"] = new(state, state);
    }
    private sealed class ButtonWait { public Screen? At; public ButtonCall? Call; public string Button = ""; public bool IsPut; }
    private sealed class ButtonSwitch { public Screen? At; public ButtonCall? Call; public bool On; }
    private bool? UnloadNow(SequenceNode n, Screen s) { if (n.Bool("IsUnloadRequest")) return Screens.RequestUnload(s.Hash) ? true : null; Screens.Unload(s.Hash); return true; }

    // ---- events

    private void EventNodes()
    {
        var e = sequence.Events;
        Do("SeqOneShotRequestEvent", n => e.Request(n.Text("EventName")));
        Do("SeqOneShotGenericReserveBootEvent", n => e.ReserveBootEvent(n.Text("BootEventName")));
        Do("SeqOneShotSetDisableEventRequest", n => e.IsRequestDisabled = n.Bool("IsDisable"));
        Do("SeqOneShotSetDisableMainEvent", n => e.IsMainEventDisabled = n.Bool("IsDisable"));
        // it asks again and again until the event is there
        _steps["SeqExecuteKeepRequestEvent"] = new(n => { e.Request(n.Text("EventName")); return null; }, n => { string name = Cut(n.Text("EventName"), 127); if (e.Current == name) return true; e.Request(name); return null; });
        _steps["SeqExecuteWaitEventStart"] = new(null, _ => e.State is EventState.None or EventState.Running ? true : null);
        Ask("SeqQueryIsPlayingMainEvent", n =>
        {
            n.Set("IsPlayingMainEvent", n.Bool("IsIncludeRequest") && e.IsRequested || e.State == EventState.Running || e.State != EventState.None && n.Bool("IsIncludePrepare")); if (e.State >= EventState.Ready) n.Set("EventType", e.CurrentType);
        });
    }

    // ---- the system

    private static readonly (string, PadButtons)[] Pads = [("A", PadButtons.A), ("B", PadButtons.B), ("X", PadButtons.X), ("Y", PadButtons.Y), ("L", PadButtons.L), ("R", PadButtons.R), ("ZL", PadButtons.ZL), ("ZR", PadButtons.ZR), ("Plus", PadButtons.Plus),
        ("Minus", PadButtons.Minus), ("Up", PadButtons.Up), ("Down", PadButtons.Down), ("Left", PadButtons.Left), ("Right", PadButtons.Right), ("LSPush", PadButtons.LeftStick), ("RSPush", PadButtons.RightStick)];

    private void SystemNodes()
    {
        SequenceNode.Work masks = n =>
        {
            if (!sequence.Inputs.HasController) return false;
            var (pressed, released, held) = sequence.Inputs.Buttons(); var again = sequence.Inputs.RepeatedButtons(); n.SetPointer("ControllerHoldMask", held); n.SetPointer("ControllerTrigMask", pressed); n.SetPointer("ControllerReleaseMask", released);
            n.SetPointer("ControllerRepeatMask", again); n.SetPointer("ControllerTrigWithRepeatMask", pressed | again); return true;
        };
        _steps["SeqQueryControllerGetMask"] = new(masks, masks);
        foreach (string s in (string[])["Trig", "Hold"])
        {
            SequenceNode.Work check = n => { var m = n.Pointer($"Controller{s}Mask") is PadButtons b ? b : 0; foreach (var (name, button) in Pads) n.Set(s + name, (m & button) != 0); return true; };
            _steps[$"SeqQueryController{s}MaskChecker"] = new(check, check);
        }
        Do("SeqOneShotRequestPause", n => sequence.System.PauseMgr.Request(n.Text("PauseType"))); Do("SeqOneShotReleasePause", n => sequence.System.PauseMgr.Release(n.Text("PauseType")));
        _steps["SeqExecuteSetSequenceCalcSystem"] = new(n => { component.WantsBackground = n.Bool("IsLowPriority"); return null; }, n => component.CalculatesInBackground == n.Bool("IsLowPriority") ? true : null);
        Do("SeqQueryIsExistSave", n => n.Set("IsExist", sequence.Inputs.HasSave));
        _steps["SeqExecuteLoadSaveData"] = new(n => { if (sequence.Inputs.LoadSaveData is { } load) load(n.Int("LoadType"), n.Int("Index")); else sequence.System.StandIns.Report("sequence: SeqExecuteLoadSaveData (nothing is loaded)"); return null; }, _ => true);
    }
}
