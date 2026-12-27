using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.CompilerServices;
using MSysEngineSharp.AI;
using MSysEngineSharp.Game;
using MSysEngineSharp.Game.Sequence;
using MSysEngineSharp.GameData;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Scenes;
using MSysEngineSharp.Systems;
using MSysROMSharp.AI;
using MSysROMSharp.FileSystem;
using MSysROMSharp.Hashing;
using MSysROMSharp.Messages;

/// <summary>--steps: runs the nodes of the main sequence one at a time, as tools/ModuleTables/sequencereference.py had the exe run them, and compares line by line.</summary>
internal static class StepCheck
{
    private static string Folder([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;

    public static int Run(string[] args)
    {
        string file = args.Length > 2 ? args[2] : Path.Combine(Folder(), "SequenceSteps-1.2.1.txt.gz"); var sequence = new MainSequence(new SequenceInputs());
        var system = new ModuleSystem(new ZeldaGameSystem { MainSequence = sequence }, ResourceSystem.OpenRomfs(args[1]), SystemRegion.America, SystemLanguage.English); system.Prepare();
        while ((system.Modules[SceneModule.Slot].Module as SceneModule)?.CurrentScene?.Sequence?.Controller == null) system.RunFrame(0);
        var component = (system.Modules[SceneModule.Slot].Module as SceneModule)!.CurrentScene!.Sequence!; var context = component.Controller!.Contexts.First(c => c.File.Name == "CloseLoadingFade.module"); var nodes = new SequenceNodes(sequence, component);
        int cases = 0, wrong = 0, lines = 0; string name = ""; List<string> want = []; Dictionary<string, int> bad = []; HashSet<string> kinds = [];
        void Finish()
        {
            if (want.Count == 0) return; cases++; string node = want[0][5..]; kinds.Add(node); var got = Case(want, node); lines += got.Count; int k = 0; var exp = want.Where(l => l[0] == '=').ToList(); while (k < got.Count && k < exp.Count && got[k] == exp[k]) k++;
            if (k == got.Count && k == exp.Count) return; wrong++; bad[node] = bad.GetValueOrDefault(node) + 1;
            if (bad[node] == 1 && bad.Count < 13) { int at = 0, n = -1; while (at < want.Count && (want[at][0] != '=' || ++n < k)) at++; Console.WriteLine($"case {name} {node}\n    {string.Join("\n    ", want.Take(at))}\n  exe     {(k < exp.Count ? exp[k] : "(end)")}\n  library {(k < got.Count ? got[k] : "(end)")}"); }
        }
        using (var r = new StreamReader(new GZipStream(File.OpenRead(file), CompressionMode.Decompress)))
            while (r.ReadLine() is { } l) if (l.StartsWith("case ")) { Finish(); name = l[5..]; want = []; } else want.Add(l);
        Finish(); Console.WriteLine($"steps of the sequence: {kinds.Count} kinds of nodes, {cases} cases, {lines} lines, {wrong} different {string.Join(' ', bad.Select(b => $"{b.Key}:{b.Value}"))}"); return wrong == 0 ? 0 : 1;

        List<string> Case(List<string> script, string type)
        {
            if (type == "Menu") return MenuCase(script);
            if (type == "Selector") return SelectCase(script);
            var info = SequenceNodeInfo.All[type]; var data = sequence.Data!; List<string> got = []; bool repeats = script.Contains("repeats 1"); SequenceNode node = null!;
            string flag = info.Base == SequenceBase.OneShot ? "ExecuteEveryFrame" : "OutputOnlyOnEnter";
            var ai = new AINode
            {
                Index = 0, Type = AINodeType.UserDefined, Flags = 0, Name = type, Hash = Murmur3.Hash(type), Guid = default, Inputs = [], Transitions = [], Attachments = [], Queries = [], IsUsed = true,
                Properties = [new() { Name = flag, Type = AIType.Bool, Flags = default, Value = repeats == (info.Base == SequenceBase.OneShot) }],
                Outputs = [.. info.Parameters.Where(p => p.Kind == 'o').Select(p => new AIOutput { Name = p.Name, Type = p.Type, Flag = script.Contains("flagged 1") })], Children = [.. info.Parameters.Where(p => p.Kind == 'c').Select(p => new AIChildLink { Name = p.Name, Node = 2 })],
            };
            var cells = info.Parameters.Where(p => p.Kind is 'i' or 'p').ToDictionary(p => p.Name, p => new AICell(p.Type)); bool menus = type.Contains("Screen") || type.Contains("Fade");
            void Make() { if (node != null) return; node = (SequenceNode)nodes.CreateNode(context, ai)!; node.Parse(); foreach (var (n, c) in cells) node.Put(n, c); }
            void State()
            {
                string o = $"= {(int)node.Result} {node.Skips:x} {node.Child}"; got.Add(o);
                foreach (var p in info.Parameters.Where(p => p.Kind == 'o')) got.Add($"= {p.Name} {Show(p.Type, node.Output(p.Type, p.Name)!)}");
                if (menus) got.Add("= menus " + string.Join(", ", new[] { "Title_00", "LoadingFade_00", "EventFade_00", "SystemLoadList_00", "Nothing_00" }.Select(n => sequence.Screens[n]).OfType<Screen>().Select(s => $"{s.Name} {(int)s.State} {s.Request} {(s.IsVisible ? 1 : 0)}")));
            }
            foreach (string l in script)
            {
                var w = l.Split(' ');
                switch (w[0])
                {
                    case "menus": sequence.Screens.UnloadAll(); foreach (string m in l[6..].Split(", ", StringSplitOptions.RemoveEmptyEntries)) Menu(m, true); break;
                    case "menu": foreach (string m in l[5..].Split(", ", StringSplitOptions.RemoveEmptyEntries)) Menu(m, false); break;
                    case "i" or "p": { var c = cells[w[1]]; Read(c, l[(3 + w[1].Length)..]); break; }
                    case "enter": { Make(); float f = Bits(w[1]); system.Time.SetForCheck(f); node.Check(new AIStep(f, f), true); State(); break; }
                    case "update": { float f = Bits(w[1]); system.Time.SetForCheck(f); node.Check(new AIStep(f, f), false); State(); break; }
                    case "calc": data.Calc(); break;
                    case "pad": { var b = sequence.Inputs; b.HasController = w[1] == "1"; b.Buttons = () => ((PadButtons)Hex(w[3]), (PadButtons)Hex(w[4]), (PadButtons)Hex(w[2])); b.RepeatedButtons = () => (PadButtons)Hex(w[5]); break; }
                }
            }
            sequence.Inputs.HasController = true; sequence.Inputs.Buttons = () => default; return got;

            void Read(AICell c, string v)
            {
                switch (c.Type)
                {
                    case AIType.Int: c.Int = int.Parse(v, CultureInfo.InvariantCulture); break;
                    case AIType.Bool: c.Bool = v == "1"; break;
                    case AIType.Float: c.Float = Bits(v); break;
                    case AIType.String: c.String = v; break;
                    case AIType.Vector3: { var p = v.Split(' '); c.Vector = new(Bits(p[0]), Bits(p[1]), Bits(p[2])); break; }
                    default:
                        if (v == "-") c.Pointer = null; else if (v.StartsWith("struct")) { var p = v.Split(' '); uint h = Hex(p[1]); int k = int.Parse(p[2], CultureInfo.InvariantCulture); c.Pointer = (k < 0 ? data.TryGetStruct(h, out var s) : data.TryGetStruct(h, k, out s)) ? s : null; }
                        else c.Pointer = type.Contains("Mask") ? (PadButtons)Hex(v) : Hex(v); break;
                }
            }
        }
        List<string> MenuCase(List<string> script)
        {
            Screen s = null!; List<string> got = []; var data = sequence.Data!;
            foreach (string l in script)
            {
                var w = l.Split(' ');
                switch (w[0])
                {
                    case "sizes": s = Screens.ForCheck(w[1], [.. w.Skip(2).Select(x => int.Parse(x, CultureInfo.InvariantCulture))]); break;
                    case "pattern": data.Set(GameDataType.Enum, Murmur3.Hash("Sequence_BancChangeFadePattern"), Hex(w[1])); data.Calc(); break;
                    case "open": s.Open(int.Parse(w[1], CultureInfo.InvariantCulture)); break;
                    case "close": s.Close(int.Parse(w[1], CultureInfo.InvariantCulture)); break;
                    case "leave": ((LoadingFadeScreen)s).RequestClose(data); break;
                    case "step": s.Update(Bits(w[1]), data); got.Add($"= {(int)s.State} {s.Request}{string.Concat(s.AnimationsForCheck.Select(a => $" {Bits(a.Frame)},{Bits(a.Speed)},{(a.Enabled ? 1 : 0)}"))}"); break;
                }
            }
            return got;
        }
        // the module that chooses what comes next while the player plays
        List<string> SelectCase(List<string> script)
        {
            MainSelectorNode node = null!; List<string> got = []; var data = sequence.Data!; var inputs = sequence.Inputs; sequence.Screens.UnloadAll();
            foreach (string l in script)
            {
                var w = l.Split(' ');
                switch (w[0])
                {
                    case "children":
                        node = (MainSelectorNode)CompiledModules.Create(context, new AINode
                        {
                            Index = 0, Type = AINodeType.UserDefined, Flags = 0, Name = "_LocalModule_cf31571495c4.module", Hash = 0, Guid = default, Inputs = [], Transitions = [], Attachments = [], Queries = [], IsUsed = true, Properties = [], Outputs = [],
                            Children = [.. w.Skip(1).Select(n => new AIChildLink { Name = n, Node = 2 })],
                        }, sequence)!; node.Parse(); break;
                    case "bool": data.Set(GameDataType.Bool, Hex(w[1]), w[2] == "1"); break;
                    case "enum": data.Set(GameDataType.Enum, Hex(w[1]), Hex(w[2])); break;
                    case "float": data.Set(GameDataType.Float, Hex(w[1]), Bits(w[2])); break;
                    case "member": if (data.TryGetStruct(Hex(w[1]), out var s)) data.Set(GameDataType.Bool, s, Hex(w[2]), w[3] == "1"); break;
                    case "photo": if (data.TryGetStruct(Murmur3.Hash("AlbumData"), out var album) && data.TryGetStruct(album, Murmur3.Hash("Photograph"), int.Parse(w[1], CultureInfo.InvariantCulture), out var photo)) data.Set(GameDataType.Int, photo, Murmur3.Hash("Index"), int.Parse(w[2], CultureInfo.InvariantCulture)); break;
                    case "calc": data.Calc(); break;
                    case "select":
                        inputs.UIFlags = ulong.Parse(w[1], NumberStyles.HexNumber); inputs.CanUseAbilities = w[2] == "1"; sequence.Events.SetForCheck(w[3] == "1" ? "x" : null, w[4] == "1"); inputs.HasController = w[5] == "1"; inputs.Buttons = () => ((PadButtons)Hex(w[6]), (PadButtons)Hex(w[7]), 0);
                        foreach (var (n, k) in new[] { "CameraPointer_00", "AppMenuFrame_00", "ShortCutMainItem_00" }.Select((n, k) => (n, k))) if (w[8 + k] == "-") sequence.Screens.Unload(Murmur3.Hash(n)); else sequence.Screens.Load(n).SetForCheck((ScreenState)int.Parse(w[8 + k], CultureInfo.InvariantCulture), 0);
                        node.Check(new AIStep(1, 1)); data.Calc(); data.TryGet(GameDataType.Float, Murmur3.Hash("Sequence_SpecialPowerShortcutOpenCounter"), out float counter); data.TryGet(GameDataType.Bool, 0x62c0fa3a, out bool later);
                        got.Add($"= {node.StateForCheck} {Bits(counter)} {(later ? 1 : 0)}"); break;
                }
            }
            sequence.Events.SetForCheck(null, false); inputs.HasController = true; inputs.Buttons = () => default; sequence.Screens.UnloadAll(); return got;
        }
        void Menu(string m, bool isNew) { var w = m.Split(' '); var s = isNew ? sequence.Screens.Load(w[0]) : sequence.Screens[w[0]]!; s.SetForCheck((ScreenState)int.Parse(w[1]), sbyte.Parse(w[2], CultureInfo.InvariantCulture)); s.IsVisible = w[3] == "1"; }
    }
    private static uint Hex(string s) => uint.Parse(s, NumberStyles.HexNumber);
    private static float Bits(string s) => BitConverter.UInt32BitsToSingle(Hex(s));
    private static string Bits(float f) => float.IsNaN(f) ? "7fc00000" : BitConverter.SingleToUInt32Bits(f).ToString("x8");
    private static string Show(AIType t, AICell c) => t switch
    {
        AIType.Int => c.Int.ToString(CultureInfo.InvariantCulture), AIType.Bool => c.Bool ? "1" : "0", AIType.Float => Bits(c.Float), AIType.String => c.String, AIType.Vector3 => $"{Bits(c.Vector.X)} {Bits(c.Vector.Y)} {Bits(c.Vector.Z)}",
        _ => c.Pointer switch { null => "-", StructHandle s => $"struct {s.Struct!.Hash:x8} {s.Index} {(s.IsArray ? 1 : 0)}", PadButtons b => ((uint)b).ToString("x8"), uint u => u.ToString("x8"), var x => x!.ToString()! },
    };
}
