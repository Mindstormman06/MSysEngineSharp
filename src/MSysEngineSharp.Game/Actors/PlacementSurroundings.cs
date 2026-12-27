using System.Numerics;
using MSysEngineSharp.Actors;

namespace MSysEngineSharp.Game.Actors;

/// <summary>What the weather is at a place (+0x2f0 of the environment at 0x710462e148).</summary>
/// <param name="IsKnown">Without this, the exe takes neither the weather nor the temperature from it.</param>
/// <param name="IsSheltered">Bit 7 of its +0x20: null while the exe does not know.</param>
public readonly record struct PlaceWeather(bool IsKnown, bool? IsSheltered, int Weather, float Temperature) { /// <summary>The number for a weather that is not known.</summary>
    public const int Unknown = 11; }

/// <summary>What the rules ask about the time and the weather.</summary>
public interface IPlacementWeather
{
    /// <summary>+0x38: the time of the day in seconds.</summary>
    float TimeOfDay { get; }
    /// <summary>+0x290, over 0.5. Some actors are there at a time that is not theirs, if this is so.</summary>
    bool IgnoresTime(Vector3 at);
    /// <summary>+0x2f0. up: its own Y axis, as the actor stands.</summary>
    PlaceWeather GetWeather(Vector3 at, Vector3 up);
    /// <summary>+0x1f0 with 27 and 0: from 1 on, an actor that some weather keeps away is not there in fine weather either, unless it is sheltered.</summary>
    float Rate27 { get; }
}

/// <summary>What the rules ask of what hides actors: SystemCullingMgr, CullingModule and AreaCullingMgr.</summary>
public interface IPlacementCulling
{
    /// <summary>onStartTraverse: the search begins, with the player and up to four more places. The result is what the SystemCullingMgr says for where the player is.</summary>
    CullingRules Begin(IReadOnlyList<Vector3?> positions);
    /// <summary>onEndTraverse.</summary>
    void End() { }
    /// <summary>SystemCullingMgr::isCulled (0x71013f21fc).</summary>
    bool IsCulled(Vector3 at, ulong hash);
    /// <summary>What was worked out before for where the player is (CullingModule). Bit 0: it cannot be seen. Bit 1: its model without an actor cannot be seen. Null: nothing was.</summary>
    int? GetPreCalculated(PreActor actor);
    /// <summary>CullingModule::calcPreCalculatedCulling, bit 1: for actors that have been made.</summary>
    bool HidesActor(PreActor actor);
    /// <summary>AreaCullingMgr::getCullingStatus is 2. The exe does not ask this during events.</summary>
    bool IsAreaCulled(Vector3 at);
}

/// <summary>+0xd1 to +0xd3 of the ActorPresenceJudge.</summary>
/// <param name="ShortRanges">Bit 11 of the culling settings of the place: actors with IsShortCreateRadiusInHeavy are made 250 m nearer.</param>
/// <param name="HidesPartners">Bit 12: in the sky, no actor is shown that another one stands for from far away.</param>
/// <param name="Other">Bit 7 of the SystemCullingMgr.</param>
public readonly record struct CullingRules(bool ShortRanges, bool HidesPartners, bool Other);

/// <summary>What the rules ask of what the player has done.</summary>
public interface IPlacementSave
{
    /// <summary>GameDataMgr::getInt.</summary>
    int? GetInt(uint nameHash);
    /// <summary>The list at +0xc58 of the GameDataMgr, by the number of the map: true, it is not to come back for now. Null: it is not in the list.</summary>
    bool? IsGone(ulong hash);
}

/// <summary>Which map a PreActor is from (BancLoadMgr::getPlacementFlag, 0x7100827314).</summary>
/// <param name="Value">Bits 0 to 7: the kind. Bit 8: its dynamic half. Bit 9: a map of the depths. Bit 10: actors of this sky map have one that stands for them. Bits 16 to 31: its number.</param>
public readonly record struct PlacementFlag(uint Value)
{
    public const int DeepHole = 1, Resident = 2, Section = 3, Sky = 4, Cave = 5, LargeDungeon = 6, Prefab = 7, Other = 8;
    public static PlacementFlag None => new(0xffff0000);
    public int Kind => (int)(Value & 0xff); public int Index => (int)(Value >> 16); public bool HasPartners => (Value >> 10 & 1) != 0;
    /// <summary>The kinds that stay when the game only wants what is in the sky and in dungeons.</summary>
    internal bool IsSkyOrDungeon => (Kind & 0xfd) == 4;
}

/// <summary>+0xed30 of the BancLoadMgr. The names are by what the exe does with each.</summary>
[Flags]
public enum MapFlags : uint
{
    IsActive = 1, IsSetUp = 1 << 1, HasDepths = 1 << 11, IsInDepths = 1 << 12,
    /// <summary>All maps that belong to the place are there. The next one: those that stay.</summary>
    AllLoaded = 1 << 2, StaticsLoaded = 1 << 3, DungeonLoaded = 1 << 4,
    /// <summary>The large dungeon that the player is in can be seen, so what is seen of it from afar is not. And: the scene says where the player is in the game data (IsEnableStaticGameDataArea).</summary>
    HidesFarDungeon = 1 << 5, HasAreas = 1 << 22,
    /// <summary>Once everything is there, what is around the player is looked for.</summary>
    WantsSearch = 1 << 6,
    /// <summary>Of the change from one field to the other. Actors are not made. The maps are being given back. New ones are on the way. It is not done yet.</summary>
    IsUnloading = 1 << 7, IsFreeing = 1 << 8, IsLoadingFixed = 1 << 9, IsChanging = 1 << 10,
    /// <summary>The game data asks for the depths, no matter where the player is.</summary>
    WantsDepths = 1 << 13,
    /// <summary>The bool ExtendSkyLoadMargin: islands load from 500 m further below.</summary>
    ExtendsSky = 1 << 14,
    /// <summary>The place that the player is in hides the sky.</summary>
    HidesSkies = 1 << 18,
    /// <summary>An event hides the sky islands that are far away.</summary>
    HidesFarSkies = 1 << 19,
    /// <summary>The player is still so high in a chasm that the sky is to be seen.</summary>
    SeesDepths = 1 << 23,
    /// <summary>There is mist in the chasm, and the way below it can be seen.</summary>
    HasMist = 1 << 24, SeesInside = 1 << 25,
    /// <summary>The sky island before the current one counts more.</summary>
    PrefersPrevious = 1 << 26,
    /// <summary>In the depths, and not in a chasm. And: in a chasm on the way up; the field does not change back before the player is out of it.</summary>
    FreeInDepths = 1 << 27, HoldsLayer = 1 << 28,
    /// <summary>Actors with a small distance are only there in the sky and in dungeons, or: no matter where.</summary>
    OnlySky = 1 << 15, AllSkies = 1 << 16,
    /// <summary>Which of the two is made first: what is in the sky and in dungeons, or the rest.</summary>
    SkyFirst = 1 << 17,
    /// <summary>Those with bit 18 of the judge are made 1500 m nearer, and what was deleted comes back at once.</summary>
    HoldsBack = 1 << 20,
}

/// <summary>What the rules ask of the maps that are loaded (BancLoadMgr).</summary>
public class PlacementMaps
{
    /// <summary>+0xed30.</summary>
    public MapFlags Flags { get; set; }
    /// <summary>+0x3da8, +0x3d98: how many deep holes and caves there are. +0xed10, +0xed14: the squares of the field.</summary>
    public int DeepHoles { get; set; } public int Caves { get; set; } public int Columns { get; set; } public int Rows { get; set; }
    /// <summary>+0x3d88: the maps in the sky. HasPartners is bit 3 of +0x59 of each, IsLoaded the byte at +0xc831 of the state of each.</summary>
    public IReadOnlyList<Sky> Skies { get; set; } = [];
    public sealed class Sky { public bool HasPartners { get; init; } public bool IsLoaded { get; set; } /// <summary>The bits at +0xc524: only its large actors are there.</summary>
        public bool OnlyLarge { get; set; } }
    /// <summary>+0xc2f0: which ways into the depths can be seen. Bit 13: the one that has its own rules.</summary>
    public ulong VisibleHoles { get; set; }
    /// <summary>+0xed2c: 0, the player is on the ground or above. 8: in the depths.</summary>
    public byte Layer { get; set; }
    /// <summary>+0xc520: below this the depths begin.</summary>
    public float DepthsHeight { get; set; }
    /// <summary>+0xf03d, and the box at +0x10 of that one: the deep hole that the player is in. Null: in none.</summary>
    public (Vector3 Min, Vector3 Max)? CurrentHole { get; set; }

    /// <summary>getPlacementFlag (0x7100827314): from the number of a map file.</summary>
    public PlacementFlag GetFlag(int entity)
    {
        static uint Of(int kind, int at, int half) => (uint)(at % Math.Max(half, 1) << 16 | (at >= half ? 0x100 : 0) | kind);
        if (entity < DeepHoles * 2) return new(Of(PlacementFlag.DeepHole, entity, DeepHoles)); entity -= DeepHoles * 2;
        if (entity < 2) return new(entity == 0 ? 0x202u : 2); entity -= 2; int n = Columns * Rows;
        if (entity < n * 4) { int part = entity / n; return new((uint)(entity % n << 16 | (part & 1) << 8 | (part < 2 ? 0 : 0x200) | PlacementFlag.Section)); } entity -= n * 4;
        if (entity < Skies.Count * 2) return new(Of(PlacementFlag.Sky, entity, Skies.Count) | (Skies[entity % Skies.Count].HasPartners ? 0x400u : 0)); entity -= Skies.Count * 2;
        if (entity < Caves * 2) return new(Of(PlacementFlag.Cave, entity, Caves)); entity -= Caves * 2;
        if (entity < 10) return new(Of(PlacementFlag.LargeDungeon, entity, 5)); entity -= 10;
        return new(entity < 6 ? Of(PlacementFlag.Prefab, entity, 3) : (uint)(entity << 16 | 0x100 | PlacementFlag.Other));
    }
    /// <summary>getPreActorPlacementFlag (0x71009bb2c0).</summary>
    public PlacementFlag GetFlag(PreActor actor) => (uint)actor.Judge >> 22 is not 0x3ff and var n ? GetFlag((int)n) : PlacementFlag.None;
    internal bool IsLoaded(PlacementFlag f) => Skies.ElementAtOrDefault(f.Index > 0x44 ? 0 : f.Index)?.IsLoaded == true;
    internal bool IsOnlyLarge(PlacementFlag f) => Skies.ElementAtOrDefault(f.Index)?.OnlyLarge == true;
}
