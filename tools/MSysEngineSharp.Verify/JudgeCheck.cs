using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using MSysROMSharp.Actor;
using MSysROMSharp.FileSystem;
using MSysROMSharp.Messages;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Game.Actors;
using MSysEngineSharp.Processes;
using MSysEngineSharp.Game;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Systems;

/// <summary>The cases of tools/ModuleTables/judgereference.py: which actors are there, by the rules of the game.</summary>
sealed class JudgeCheck : IPlacementWeather, IPlacementCulling, IPlacementSave, IActorGameData
{
    readonly Dictionary<string, string> _v; readonly ActorPresenceJudge _judge; readonly PreActor _pre; readonly GameActor _actor; readonly List<string> _said = [];
    static readonly string[] Names = ["Accessory_Battery", "SkyObj_LargeDungeonWind_A_01_Far", "SkyObj_LargeDungeonWater_A_01_Far"];
    static readonly DistanceType[] Types = [.. Enum.GetValues<DistanceType>()];

    static float F(string s) => s == "nan" ? float.NaN : float.Parse(s, CultureInfo.InvariantCulture);
    static float[] Fs(string s) => [.. s.Split(',').Select(F)];
    static Vector3 V(string s) => Fs(s) is var f ? new(f[0], f[1], f[2]) : default;
    static string B(float f) => BitConverter.SingleToUInt32Bits(f).ToString("x8");
    internal static T New<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
    internal static T Put<T>(T o, string name, object? value) where T : class
    {
        for (var t = o.GetType(); t != null; t = t.BaseType) foreach (var n in new[] { name, $"<{name}>k__BackingField" }) if (t.GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) is { } f) { f.SetValue(o, value); return o; }
        throw new MissingFieldException(o.GetType().Name, name);
    }
    int I(string n) => int.Parse(_v[n]); bool Is(string n) => _v[n] == "1"; long[] Ls(string n) => [.. _v[n].Split(',').Select(long.Parse)];

    static ActorInfo Info(uint flags, string name, PlacementRanges ranges) { var i = Put(Put(New<ActorInfo>(), "Flags", (ActorInfoFlags)flags), "Name", name); PlacementRanges.Known.Add(i, ranges); return i; }
    static PreActor Pre(ActorInfo info, uint flags, uint judge, uint more, ulong hash, uint presence) => new(info) { Flags = (PreActorFlags)flags, Judge = (PreActorJudge)judge, MoreFlags = more, Hash = hash, PresenceFlag = presence };

    JudgeCheck(string head)
    {
        _v = head.Split(' ').Skip(1).Select(x => x.Split('=', 2)).ToDictionary(x => x[0], x => x[1]); var actors = New<Mgr>(); actors.Trace = (t, _) => _said.Add(t); actors.GameData = this; Put(actors, "PreActors", New<PreActorMgr>()); actors.PreActors.PartnerMode = (uint)I("partners"); Put(actors.PreActors, "AlwaysNear", new HashSet<ActorInfo>());
        actors.Around = Put(New<PlacementMgr>(), "TraverseId", I("last")); var tags = Ls("tags"); var ranges = new PlacementRanges { HasRow = false, HasGameRow = false, IsLargeDungeonFar = tags[0] != 0, ChecksHomeToo = tags[1] != 0, NeverLeftOut = tags[2] != 0, NotLeftOutWithExtra = tags[3] != 0, ExtendsCreateRadius = tags[4] != 0 };
        if (_v["row"] != "-") { var r = Fs(_v["row"]); ranges = ranges with { HasRow = true, Scale = (ApplyScaleType)r[0], CalcRadius = r[1], CalcType = Types[(int)r[2]], CreateRadiusOffset = r[3], DeleteRadiusOffset = r[4], DisplayRadius = r[5], DisplayType = Types[(int)r[6]], LoadRadius = r[7], LoadType = Types[(int)r[8]], UnloadRadiusOffset = r[9] }; }
        if (_v["game"] != "-") { var r = Fs(_v["game"]); ranges = ranges with { HasGameRow = true, CreatePriority = (ActorCreatePriority)r[0], InvalidTemperatures = (uint)r[1], InvalidTimes = (uint)r[2], InvalidWeathers = (uint)r[3], TraverseRadius = (int)r[4], YLimitHeight = r[5], ChecksFairyCount = r[6] != 0 }; }
        var pre = Ls("pre"); var turn = Fs(_v["turn"]); Transform At(string n) => new(turn[0], turn[1], turn[2], turn[3], turn[4], turn[5], turn[6], turn[7], turn[8], V(_v[n]));
        var p = _pre = Pre(Info(uint.Parse(_v["info"]), Names[I("name")], ranges), (uint)pre[0], (uint)pre[1], (uint)pre[2], ulong.Parse(_v["hash"]), (uint)I("presence")); p.ExtraRadius = F(_v["extra"]); p.Transform = At("at"); p.Scale = V(_v["scale"]); p.TraverseKinds = (uint)I("kinds"); p.TraverseId = I("found");
        if (_v["links"] != "-") foreach (var l in _v["links"].Split(';')) { var x = l.Split('.'); var o = x[2] == "-" ? null : Pre(Info(uint.Parse(x[4]), "Other", new()), uint.Parse(x[2]), uint.Parse(x[3]), 0, ulong.Parse(x[5]), uint.Parse(x[6])); if (o != null && ((uint)o.Info.Flags >> 27 & 1) != 0) actors.PreActors.AlwaysNear.Add(o.Info); if (x[1] == "1") p.Link(o, x[0]); else o?.Link(p, x[0]); }
        if (_v["group"] != "-") { var g = Ls("group"); p.Simultaneous = Put(Put(Put(New<SimultaneousGroup>(), "Waits", g[0] != 0), "CreatePriority", (ActorCreatePriority)g[1]), "HasAIGroup", g[2] != 0); }
        if (_v["ai"] != "-") p.AIGroup = new Shared { Hash = ulong.Parse(_v["ai"]) };
        var a = _actor = New<GameActor>(); var bits = Ls("actor"); a.PreActor = p; a.Transform = At("actorAt"); a.Home = At("home"); a.GameFlags = (GameActorFlags)bits[0]; Put(a, "PlacementFlag", unchecked((int)bits[1])); a.KeepersLeftOut = (uint)I("leftOut"); Put(a, "_slots", bits[2] == 0 ? [] : new Dictionary<int, Component> { [(int)bits[2]] = New<StandInComponent>() });
        var keepers = new PreActor?[8]; Put(a, "Keepers", keepers); var frame = Put(New<BaseProcMgr>(), "Frame", 0u); int k = 0;
        foreach (var x in _v["keepers"] == "-" ? [] : _v["keepers"].Split(';')) { var y = x.Split(':'); var q = keepers[k++] = Pre(p.Info, uint.Parse(y[0]), 0, 0, 0, 0); if (y[1] != "-") { int s = int.Parse(y[1]); q.ActorMark = s >> 4; q.Actor = Put(Put(Put(New<GameActor>(), "State", (ProcessState)(s & 15)), "ActorFlags", (ActorFlags)uint.Parse(y[2])), "Manager", frame); } }
        _judge = new(actors) { Weather = this, Culling = this, Save = this, Search = I("search") }; var rules = Ls("rules"); _judge.ShowsAll = rules[0] != 0; _judge.Rules = new(rules[1] != 0, rules[2] != 0, rules[3] != 0); int n = 0; foreach (var q in _v["places"].Split(';')) _judge.SetPosition(n++, q == "-" ? null : V(q));
        if (_v["maps"] == "-") return; var m = _v["maps"].Split(',');
        _judge.Maps = new() { Flags = (MapFlags)uint.Parse(m[0]), DeepHoles = int.Parse(m[1]), Caves = int.Parse(m[2]), Columns = int.Parse(m[3]), Rows = int.Parse(m[4]), VisibleHoles = ulong.Parse(m[5]), Layer = byte.Parse(m[6]), DepthsHeight = F(m[7]), Skies = _v["skies"] == "-" ? [] : [.. _v["skies"].Split(',').Select(s => new PlacementMaps.Sky { HasPartners = s[0] == '1', IsLoaded = s[1] == '1', OnlyLarge = s[2] == '1' })] };
        if (_v["hole"] != "-") { var h = Fs(_v["hole"]); _judge.Maps.CurrentHole = (new(h[0], h[1], h[2]), new(h[3], h[4], h[5])); }
    }
    sealed class Shared() : ActorAIGroup(0, 0); sealed class Mgr : ActorMgr { public Mgr() : base(null!, null!, null!) { } }

    float IPlacementWeather.TimeOfDay => F(_v["time"]); bool IPlacementWeather.IgnoresTime(Vector3 at) => Is("ignores"); float IPlacementWeather.Rate27 => F(_v["rate"]);
    PlaceWeather IPlacementWeather.GetWeather(Vector3 at, Vector3 up) { _said.Add($"weather:{B(at.X)}{B(at.Y)}{B(at.Z)}{B(up.X)}{B(up.Y)}{B(up.Z)}"); var w = _v["weather"].Split(','); return new(w[0] == "1", w[1] == "-" ? null : w[1] == "1", int.Parse(w[2]), F(w[3])); }
    CullingRules IPlacementCulling.Begin(IReadOnlyList<Vector3?> positions) => default; bool IPlacementCulling.IsCulled(Vector3 at, ulong hash) => Is("culled"); int? IPlacementCulling.GetPreCalculated(PreActor p) => _v["known"] == "-" ? null : p.Hash == 0 && ((p.Info.Flags & ActorInfoFlags.IsFarActor) == 0 || p.GetReference(false) == null) ? 0 : I("known");
    bool IPlacementCulling.HidesActor(PreActor p) => Is("hides"); bool IPlacementCulling.IsAreaCulled(Vector3 at) => Is("area");
    int? IPlacementSave.GetInt(uint name) => _v["fairies"] == "-" ? null : I("fairies"); bool? IPlacementSave.IsGone(ulong hash) => _v["gone"] == "-" ? null : Is("gone"); bool? IActorGameData.GetBool(uint name, bool exp) => name == 0x29e0a2f2 ? Is("far") : _v["bool"] == "-" ? null : Is("bool");

    string Format() { _judge.Format(_pre); return "0"; }
    string Ask(string ask)
    {
        var a = ask.Split(' '); _said.Clear(); static string T(bool b) => b ? "1" : "0"; IGameActorPlacement game = _judge;
        string r = a[0] switch
        {
            "create" => T(_judge.IsWanted(_pre)), "calc" => T(_judge.IsPresent(_actor)), "delete" => T(_judge.IsFar(_pre, _actor)), "load" => T(_judge.IsLoad(_pre)), "unload" => T(_judge.IsUnload(_pre)), "state0" => ((int)_judge.GetTraverseState(_pre, 0)).ToString(), "state1" => ((int)_judge.GetTraverseState(_pre, (TraverseKind)1)).ToString(),
            "format" => Format(), "radius" => B(_judge.GetLoadRadius(_pre)), "distance" => B(_judge.GetMinDistance(_pre)), "shows" => T(_judge.ShowsModel(_pre)), "near" => T(_judge.IsModelNear(_pre)), "priority" => _judge.GetPriority(_pre).ToString(), "back" => T(_judge.ComesBack(_pre)), "range" => T(_judge.IsWithinRange(_pre, _pre.Transform.Position, F(a[1]), a[2] == "1")),
            "view" => T(_judge.IsInView(_actor, F(a[1]))), "flag" => game.GetPlacementFlag(_pre).ToString("x"), _ => throw new InvalidDataException(ask),
        };
        return string.Join(' ', [a[0], r, .. _said, $"{_pre.MoreFlags:x} {(uint)_pre.Flags:x} {(uint)_pre.Judge:x}"]);
    }

    /// <summary>What both tables say about every actor, against the rows that the exe keeps (rangesreference.py).</summary>
    static int Ranges(string romfs)
    {
        var s = new ModuleSystem(new ZeldaGameSystem(), ResourceSystem.OpenRomfs(romfs), SystemRegion.America, SystemLanguage.English); s.Prepare(); var infos = s.Resources.ActorInfos; int all = 0, bad = 0; static string U(float f) => BitConverter.SingleToUInt32Bits(f).ToString("x"); static string T(DistanceType t) => Array.IndexOf(Types, t).ToString("x");
        using var r = new StreamReader(new GZipStream(File.OpenRead(Path.Combine(Folder(), "Ranges-1.2.1.txt.gz")), CompressionMode.Decompress));
        while (r.ReadLine() is { } line)
        {
            all++; string name = line.Split('|')[0]; var p = PlacementRanges.Of(infos.Find(name)!, infos);
            string row = !p.HasRow ? "-" : string.Join(' ', ((int)p.Scale).ToString("x"), U(p.CalcRadius), T(p.CalcType), U(p.CreateRadiusOffset), U(p.DeleteRadiusOffset), U(p.DisplayRadius), T(p.DisplayType), U(p.LoadRadius), T(p.LoadType), U(p.UnloadRadiusOffset));
            string game = !p.HasGameRow ? "-" : string.Join(' ', ((int)p.CreatePriority).ToString("x"), p.InvalidTemperatures.ToString("x"), p.InvalidTimes.ToString("x"), p.InvalidWeathers.ToString("x"), p.TraverseRadius.ToString("x"), U(p.YLimitHeight), p.ChecksFairyCount ? "1" : "0");
            string got = $"{name}|{row}|{game}|{(p.IsLargeDungeonFar ? 1 : 0)}{(p.ChecksHomeToo ? 1 : 0)}{(p.NotLeftOutWithExtra ? 1 : 0)}"; if (got != line && bad++ < 3) Console.WriteLine($"  exe  {line}\n  here {got}");
        }
        Console.WriteLine($"{all} actors with their distances, {bad} different"); return bad;
    }
    internal static string Folder([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
    public static int Run(string[] args)
    {
        int table = Directory.Exists(args[1]) ? Ranges(args[1]) : 0;
        string path = args.Length > 2 ? args[2] : Path.Combine(Folder(), "Presence-1.2.1.txt.gz"); int cases = 0, asks = 0, bad = 0, wrong = 0; var by = new SortedDictionary<string, int>(); JudgeCheck? c = null; string head = ""; bool first = true;
        using var r = new StreamReader(new GZipStream(File.OpenRead(path), CompressionMode.Decompress));
        while (r.ReadLine() is { } line)
        {
            if (line.StartsWith("case ")) { cases++; c = new(head = line); first = true; continue; }
            var x = line[2..].Split('\t'); string got; try { got = c!.Ask(x[0]); } catch (Exception e) when (e is not InvalidDataException) { got = e.GetType().Name + " " + e.StackTrace?.Split('\n')[0].Trim(); } asks++; if (got == x[1] || !first) { continue; }
            bad++; by[x[0].Split(' ')[0]] = by.GetValueOrDefault(x[0].Split(' ')[0]) + 1; if (first) { first = false; if (wrong++ < 3) Console.WriteLine($"case {cases}: {x[0]}\n  exe  {x[1]}\n  here {got}\n  {head}"); }
        }
        Console.WriteLine($"{cases} cases of which actors are there, {asks} answers, {bad} different{(by.Count == 0 ? "" : ": " + string.Join(", ", by.Select(b => $"{b.Key} {b.Value}")))}"); return bad + table == 0 ? 0 : 1;
    }
}
