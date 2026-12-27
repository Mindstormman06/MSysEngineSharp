using MSysEngineSharp.Modules;
using MSysROMSharp.Byml;

namespace MSysEngineSharp.GameData;

/// <summary>
/// engine::gamedata::GameDataModule: loads the list of all flags and steps their manager in each frame. The save files (serialize, setSaveData 0x7101730eec, loading, and the
/// second set of values that a save is written from) are not in here: a new game starts with the values of the list.
/// </summary>
public sealed class GameDataModule(ModuleSystem system, ModuleInfo info) : StandInModule(system, info)
{
    public const int Slot = 30;
    /// <summary>There from <see cref="Prepare"/> on (gmd::GameDataMgr, 0x710462e3d8).</summary>
    public GameDataMgr? Manager { get; private set; }

    /// <summary>formatGameDataListPath (0x71012b11e0): the address table gives the version. A path that is not in it gets the version of the game.</summary>
    public string ListPath
    {
        get { const string plain = "GameData/GameDataList.Product.byml"; string p = System.Resources.LookupAddress(plain); return p != plain ? p : $"GameData/GameDataList.Product.{System.Resources.ProductVersion}.byml"; }
    }

    private ByamlDocument? _list;
    /// <summary>preloadPrepare_ (0x71012b100c). It also loads a ".revision.txt" that only tools use.</summary>
    public override void PreloadPrepare(PrepareArg arg) => _list = System.Resources.Exists(ListPath) ? new(System.Resources.Load(ListPath).Data) : null;

    /// <summary>prepare_ (0x71012fd678).</summary>
    public override void Prepare(PrepareArg arg)
    {
        if (_list is null) { System.StandIns.Report("game data: the list of the flags is not in this romfs"); return; }
        Manager = new(_list, t => arg.Settings?.TryGetNumber(0x48 + 4 * t, 4, out uint n) == true ? (int)n : -1); _list = null; System.StandIns.Report("game data: save files");
    }

    /// <summary>calc_ (0x7100ee96cc).</summary>
    public override void Calc(ModuleCalcArg arg) => Manager?.Calc();
}
