using MSysEngineSharp.Modules;
using MSysROMSharp.Byml;

namespace MSysEngineSharp.GameData;

/// <summary>
/// engine::gamedata::GameDataModule: loads the list of all flags and steps their manager in each frame. The manager makes save files and reads them (<see cref="GameDataMgr.RequestSave"/>,
/// <see cref="GameDataMgr.RequestLoad"/>), as bytes in memory. What brings them to the disk and back (gmd::SaveDataMgr, a thread around the console's file functions) is left to the program.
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
        Manager = new(_list, t => arg.Settings?.TryGetNumber(0x48 + 4 * t, 4, out uint n) == true ? (int)n : -1,
            t => arg.Settings is { } s ? ChangeRoom(t, k => s.TryGetNumber(0xcc + 4 * k, 4, out uint n) ? (int)n : -1, k => IsNoted(s, k)) : int.MaxValue);
        _list = null; System.BetweenFrames += Manager.RunThread; System.StandIns.Report("game data: the disk that save files are on");
    }

    /// <summary>So in the exe: the 2D vectors look at the switch of the 3D ones.</summary>
    internal static int ChangeRoom(int type, Func<int, int> room, Func<int, bool> isNoted) => isNoted(type == (int)GameDataType.Vector2 ? (int)GameDataType.Vector3 : type) ? room(type) : 0;
    /// <summary>Whether the changes of a type are noted: a byte for each type from +0x150 on.</summary>
    private static bool IsNoted(ModuleSettings s, int type) => s.TryGetNumber(0x150 + (type & ~3), 4, out uint four) && (four >> 8 * (type & 3) & 0xff) != 0;

    /// <summary>calc_ (0x7100ee96cc).</summary>
    public override void Calc(ModuleCalcArg arg) => Manager?.Calc();
}
