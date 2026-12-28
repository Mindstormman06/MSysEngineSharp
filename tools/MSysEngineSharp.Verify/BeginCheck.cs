using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Reflection;
using MSysROMSharp.Actor;
using MSysROMSharp.Byml;
using MSysROMSharp.Param;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Game;
using MSysEngineSharp.Game.Actors;

/// <summary>The cases of tools/ModuleTables/beginreference.py: what an actor of the game finds out about itself once it is made, and its box.</summary>
sealed class BeginCheck : IGameActorPlacement
{
    readonly int _flag; BeginCheck(int flag) => _flag = flag;
    bool IGameActorPlacement.IsInvalid(PreActor actor, in MSysEngineSharp.Actors.Transform at) => false; bool IGameActorPlacement.IsPlaceKnown(PreActor actor, in MSysEngineSharp.Actors.Transform at) => true; bool IGameActorPlacement.IsWithinCalcRange(PreActor actor) => true;
    bool IGameActorPlacement.HasStandInModel(PreActor actor) => false; bool IGameActorPlacement.IsInView(ActorBase actor, float extra) => true;
    int IGameActorPlacement.GetPlacementFlag(PreActor actor) => _flag;

    sealed class Mgr : ActorMgr { public Mgr() : base(null!, null!, null!) { } }
    sealed class Part(ActorBase a, ulong attention, bool leftOut) : GameComponent(a, null) { protected internal override ulong AttentionKinds => attention; protected internal override bool IsWeaponLeftOut => leftOut; }
    sealed class Board(ActorBase a, bool value) : BlackboardComponent(a, null) { protected internal override bool GetBool(string name) => value && name == "IsDisableOutOfCollisionPhysicalPause"; }
    sealed class Shape(ActorBase a) : ModelComponent(a, null) { protected internal override bool HasModel => true; protected internal override (Vector3 Min, Vector3 Max) GetBox() => (new(1, 2, 3), new(4, 5, 6)); }

    static ByamlNode Dict(params (string, ByamlNode)[] v) { var d = ByamlNode.Dictionary(); foreach (var (k, n) in v) d.AsDictionary[k] = n; return d; }
    static ByamlNode I(int v) => new(ByamlNodeType.Int, v); static ByamlNode B(bool v) => new(ByamlNodeType.Bool, v); static ByamlNode S(string v) => new(ByamlNodeType.String, v); static ByamlNode F(float v) => new(ByamlNodeType.Float, v);
    static ActorGameParameter Param(uint hash, params (string, ByamlNode)[] v) => new() { Key = "", Reference = "", FilePath = "", Hash = hash, Document = JudgeCheck.Put(JudgeCheck.New<GeneralFormatDocument>(), "_full", Dict(v)) };
    internal static ActorInfoTable Table(string actor, string[] tags)
    {
        var all = tags.Order(StringComparer.Ordinal).ToArray(); var bits = new byte[(all.Length + 7) / 8 + 1]; for (int i = 0; i < all.Length; i++) bits[i >> 3] |= (byte)(1 << (i & 7));
        var t = JudgeCheck.New<ActorInfoTable>(); JudgeCheck.Put(t, "_tags", all); JudgeCheck.Put(t, "_paths", new[] { $"Work/Actor/{actor}.engine__actor__ActorParam.gyml" }); return JudgeCheck.Put(t, "_bits", new ReadOnlyMemory<byte>(bits));
    }
    static GameActor Actor(string name, out Dictionary<int, Component> slots) { var a = JudgeCheck.New<GameActor>(); slots = []; JudgeCheck.Put(a, "_slots", slots); JudgeCheck.Put(a, "_link", new MSysEngineSharp.Processes.BaseProcLink()); JudgeCheck.Put(a, "<Name>k__BackingField", name); return JudgeCheck.Put(a, "Keepers", new PreActor?[8]); }
    static object? Call(object o, string method, params object?[] args) { for (var t = o.GetType(); t != null; t = t.BaseType) if (t.GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) is { } m) return m.Invoke(o, args); throw new MissingMethodException(method); }

    static string Begin(string head, string links)
    {
        var h = head.Split(' '); string name = h[2]; var v = h.Skip(3).Select(x => x.Split('=', 2)).ToDictionary(x => x[0], x => x[1]); string[] L(string n) => v[n] == "-" ? [] : v[n].Split(','); int[] Pair(string n) => [.. L(n).Select(int.Parse)];
        var a = Actor(name, out var slots); ulong attention = ulong.Parse(v["attention"], NumberStyles.HexNumber); foreach (var s in L("slots").Select(int.Parse)) slots[s] = new Part(a, s == 38 ? attention : ~0ul, s != 161 || v["leftout"] == "1"); if (v["bb"] != "-") slots[ComponentSlots.Blackboard] = new Board(a, v["bb"] == "1");
        var parameters = new List<ActorGameParameter>(); if (Pair("cure") is { Length: 2 } c) parameters.Add(Param(0x50f3ee36, ("HitPointRecover", I(c[0])), ("IsUsable", B(c[1] != 0)))); if (Pair("enemy") is { Length: 2 } e) parameters.Add(Param(0x078a587d, ("AbleTakeOrders", B(e[0] != 0)), ("AbleGiveOrders", B(e[1] != 0))));
        if (v["rate"] != "-") parameters.Add(Param(0x82938bed, ("SpStepRateTarget", S(((TimeRateTarget)int.Parse(v["rate"])).ToString()))));
        var part = JudgeCheck.Put(JudgeCheck.New<ActorComponent>(), "GameParameters", parameters); var data = JudgeCheck.New<Actor>(); JudgeCheck.Put(data, "_components", new List<ActorComponent> { part }); JudgeCheck.Put(a, "Data", data);
        var mgr = JudgeCheck.New<Mgr>(); mgr.Infos = Table(name, L("tags")); JudgeCheck.Put(a, "Actors", mgr); JudgeCheck.Put(a, "_place", new BeginCheck(int.Parse(v["flag"]))); a.GameFlags = (GameActorFlags)uint.Parse(v["pouch"]);
        JudgeCheck.Put(a, "Maker", v["maker"] switch { "1" => ActorMaker.PreloadEvent, "2" => ActorMaker.Event, "3" => ActorMaker.MapLoader, _ => ActorMaker.Other });
        SimultaneousGroup?[] groups = [null, JudgeCheck.New<SimultaneousGroup>(), JudgeCheck.New<SimultaneousGroup>()]; var l = links.Split(' ');
        PreActor Pre(string layer, int group) { var i = JudgeCheck.New<ActorInfo>(); JudgeCheck.Put(i, "Name", name); JudgeCheck.Put(i, "Flags", (ActorInfoFlags)uint.Parse(v["info"], NumberStyles.HexNumber)); if (layer != "-") JudgeCheck.Put(i, "_gameNode", Dict(("MainRigidBodyLayer", S(layer == "+" ? "" : layer)))); return new(i) { Simultaneous = groups[group], Judge = 0 }; }
        var p = Pre("-", int.Parse(l[1])); a.PreActor = p; var others = new List<PreActor>(); var list = new List<PreActorLink>(); foreach (var x in l.Skip(2).Where(x => x != "-")) { var y = x.Split(':'); var o = Pre(y[1], int.Parse(y[2])); others.Add(o); list.Add(new(p, o, y[0])); } JudgeCheck.Put(p, "_links", list);
        Call(a, "ReadInfo", p); uint mark = a.KeepersLeftOut | (a.CanDisableLODOnImpulse ? 1u << 20 : 0) | (a.LiftsIfBuried ? 1u << 24 : 0) | (a.LiftsIfBuriedFlimsy ? 1u << 25 : 0);
        return $"= flags {(uint)a.GameFlags:x} more {(a.IsCaveCullingDisabled ? 1 : 0)} mark {mark:x} judge {(uint)p.Judge:x} rate {a.TimeRateTarget:x} flag {a.PlacementFlag:x} kinds {(uint)a.Kinds:x} keepers {string.Join(',', a.Keepers.Select(k => k == null ? "-" : others.IndexOf(k).ToString()))}";
    }

    static string Box(string head)
    {
        var a = Actor("A", out var slots); slots[ComponentSlots.Model] = new Shape(a); var info = JudgeCheck.New<ActorInfo>(); var x = head.Split(' ').Skip(1).ToArray(); ByamlNode V(int at) => Dict([.. "XYZ".Select((c, i) => (c.ToString(), F(BitConverter.UInt32BitsToSingle(uint.Parse(x[at + i], NumberStyles.HexNumber)))))]);
        if (x.Length > 1) JudgeCheck.Put(info, "_node", Dict(("ModelAabbMin", V(0)), ("ModelAabbMax", V(3)))); a.PreActor = new(info); Call(a, "UpdateBox"); var (m, n) = a.Box;
        return "= " + string.Join(' ', new[] { m.X, m.Y, m.Z, n.X, n.Y, n.Z }.Select(f => BitConverter.SingleToUInt32Bits(f).ToString("x8")));
    }

    sealed class Schedule(ActorBase a, (Vector3?, float, float)? place) : GameComponent(a, null) { protected internal override (Vector3? Position, float Sin, float Cos)? GetStartPlace() => place; }
    static string Place(string head)
    {
        var x = head.Split(' '); float N(string s) => BitConverter.UInt32BitsToSingle(uint.Parse(s, NumberStyles.HexNumber)); var v = x[4..9].Select(N).ToArray(); var o = x[10..].Select(N).ToArray(); int kind = int.Parse(x[2]);
        var a = Actor("A", out var slots); if (x[1] == "1") slots[128] = new Part(a, 0, false); slots[31] = new Schedule(a, kind == 0 ? null : (kind == 2 ? null : new Vector3(v[0], v[1], v[2]), v[3], v[4]));
        JudgeCheck.Put(a, "Box", (new Vector3(o[12], o[13], o[14]), new Vector3(o[15], o[16], o[17]))); JudgeCheck.Put(a, "Transform", new MSysEngineSharp.Actors.Transform(o[3], o[4], o[5], o[6], o[7], o[8], o[9], o[10], o[11], new(o[0], o[1], o[2]))); Call(a, "Begin");
        var t = a.Transform; var (m, n) = a.Box; return "= " + string.Join(' ', new[] { t.Position.X, t.Position.Y, t.Position.Z, t.R00, t.R01, t.R02, t.R10, t.R11, t.R12, t.R20, t.R21, t.R22, m.X, m.Y, m.Z, n.X, n.Y, n.Z }.Select(f => BitConverter.SingleToUInt32Bits(f).ToString("x8")));
    }

    static string Wake(string head)
    {
        var x = head.Split(' '); var actors = JudgeCheck.New<Mgr>(); var pre = JudgeCheck.New<PreActorMgr>(); JudgeCheck.Put(actors, "PreActors", pre); int woken = 0; pre.OnWake = _ => woken++; var a = Actor("A", out var _); a.State = (MSysEngineSharp.Processes.ProcessState)int.Parse(x[1]);
        var p = new PreActor(JudgeCheck.New<ActorInfo>()) { Flags = (PreActorFlags)uint.Parse(x[4], NumberStyles.HexNumber), Actor = x[3] == "1" ? a : null, ActorMark = int.Parse(x[2]) }; bool made = PreActorMgr.IsMade(p), done = pre.Ignite(p);
        return $"= {(made ? 1 : 0)} {(done ? 1 : 0)} {(uint)p.Flags:x} {woken}";
    }

    public static int Run(string[] args)
    {
        using var r = new StreamReader(new GZipStream(File.OpenRead(args.Length > 2 ? args[2] : Path.Combine(JudgeCheck.Folder(), "Begin-1.2.1.txt.gz")), CompressionMode.Decompress)); int cases = 0, boxes = 0, wakes = 0, places = 0, bad = 0;
        while (r.ReadLine() is { } head)
        {
            bool box = head.StartsWith("box "), wake = head.StartsWith("wake "), place = head.StartsWith("place "); string links = box || wake || place ? "" : r.ReadLine()!, want = r.ReadLine()!, got; if (box) boxes++; else if (wake) wakes++; else if (place) places++; else cases++;
            try { got = box ? Box(head) : wake ? Wake(head) : place ? Place(head) : Begin(head, links); } catch (Exception e) { got = (e.InnerException ?? e).ToString().Split('\n') is var t ? string.Join(' ', t.Take(3)) : ""; }
            if (got != want && bad++ < 5) Console.WriteLine($"{head}\n{links}\n  exe     {want}\n  library {got}");
        }
        Console.WriteLine($"{cases} actors, {boxes} boxes, {wakes} actors of prefabs, {places} places to begin, {bad} different"); return bad == 0 && cases > 0 ? 0 : 1;
    }
}
