using System.Globalization;
using MSysROMSharp.Messages;
using MSysEngineSharp.Jobs;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Systems;

namespace MSysEngineSharp.Game;

/// <summary>The modules, jobs and settings of the game (game::module::ModuleMgr, 0x71043c7558): the 41 modules of the engine and 36 more.</summary>
public class GameModuleMgr : ModuleMgr
{
    /// <summary>createModules (0x71011ca430): slots 41-76.</summary>
    public static IReadOnlyList<ModuleInfo> GameModules { get; } = ModuleTable.Load(typeof(GameModuleMgr).Assembly, "GameModules-1.2.1.txt");

    private static readonly JobTable GameJobs = JobTable.Load(typeof(GameModuleMgr).Assembly, "GameJobs-1.2.1.txt");
    private static readonly ILookup<int, string[]> SettingsRows = ModuleTable.Lines(typeof(GameModuleMgr).Assembly, "ModuleSettings-1.2.1.txt").ToLookup(c => int.Parse(c[0], CultureInfo.InvariantCulture));

    public GameModuleMgr() { foreach (int slot in (int[])[74, 75, 76]) Factories[slot] = (s, i) => new Scenes.SceneJobsModule(s, i); }

    /// <summary>getMaxJobCount (0x71027f10ac).</summary>
    public override ushort MaxJobCount => GameJobs.MaxJobs;
    /// <summary>getMaxJobLinkCount (0x71027f10b4).</summary>
    public override ushort MaxJobLinkCount => GameJobs.MaxLinks;
    public override int SlotCount => base.SlotCount + GameModules.Count;

    public override void CreateModules(ModuleSystem system, EngineHeap heap, ModuleSlot[] slots) { base.CreateModules(system, heap, slots); Create(system, GameModules, slots); }
    /// <summary>registerSystemJobs (0x7100f86358): those of the engine first.</summary>
    public override void RegisterSystemJobs(ModuleSystem system, DependencyJobGraph graph) { base.RegisterSystemJobs(system, graph); Register(system, GameJobs, "system", graph); }
    /// <summary>registerBackgroundJobs (0x71012bc304).</summary>
    public override void RegisterBackgroundJobs(ModuleSystem system, DependencyJobGraph graph) { base.RegisterBackgroundJobs(system, graph); Register(system, GameJobs, "background", graph); }
    /// <summary>setupGSysCalcJobs (0x710113fa2c).</summary>
    public override void SetupGSysCalcJobs(ModuleSystem system, DependencyJobGraph graph) { base.SetupGSysCalcJobs(system, graph); Register(system, GameJobs, "calcSetup", graph); }

    /// <summary>formatJobArg (0x71027f0c6c).</summary>
    public override void ModifyJobArg(ref JobArg arg, int slot) { if (GameJobs.Changes.TryGetValue((byte)slot, out var c)) (arg.Priority, arg.Core) = c; }

    /// <summary>getModuleCreateArg (0x71012b79c4). Three values depend on the romfs and the console; the rest is the same each time.</summary>
    public override ModuleSettings? GetModuleCreateArg(ModuleSystem system, int slot, EngineHeap temporaryHeap)
    {
        if (!SettingsRows.Contains(slot)) return null;
        ModuleSettings s = null!;
        foreach (var c in SettingsRows[slot])
        {
            if (c[1] == "size") { s = new(slot, Hex(c[2])); continue; }
            s.Set(Hex(c[1]), c[2] switch
            {
                "u32" => uint.Parse(c[3], CultureInfo.InvariantCulture), "u8" => byte.Parse(c[3], CultureInfo.InvariantCulture), "text" => c[3], "texts" => c[3..],
                "numbers" => Array.ConvertAll(c[3..], x => uint.Parse(x, CultureInfo.InvariantCulture)),
                "object" => new SettingsReference(c[2], 0),
                "function" or "class" => new SettingsReference(c[2], ulong.Parse(c[3], NumberStyles.HexNumber, CultureInfo.InvariantCulture)),
                _ => throw new InvalidDataException(c[2]),
            });
        }
        // The third line of System/RegionLangMask.txt is the version. Without it the exe has "dev" (0x71037235a5).
        string version = system.Resources.RegionLanguages.Version; bool released = version.Length != 0;
        switch (slot)
        {
            case 2: s.Set(0x108, $"System/Resource/ResourceSizeTable.Product.{(released ? version : "dev")}.rsizetable"); break;
            case 14: s.Set(0x18, system.Resources.LookupAddress($"Pack/AI.Global.{(released ? "Product" : "All")}.pack")); break;
            case 22: s.Set(0x5c, system.Language == RegionLanguage.TWzh ? (byte)1 : (byte)0); break;
        }
        return s;
        static int Hex(string x) => int.Parse(x.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    }
}
