using System.Numerics;
using System.Runtime.CompilerServices;
using MSysROMSharp.Actor;
using MSysROMSharp.Byml;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Frame;

namespace MSysEngineSharp.Game.Actors;

/// <summary>What the size of an actor does to its distances (+0x88 of the ActorInfo row, "ApplyScaleType").</summary>
public enum ApplyScaleType { ScaleMaxLimit100, ScaleMaxLimit10, ScaleMaxLimit2, ScaleMax, ScaleLength, AddMax, AddLength, AddXY, Ignore }

/// <summary>What two tables of the game say about how far away an actor exists: ActorInfo and GameActorInfo.</summary>
public sealed record PlacementRanges
{
    /// <summary>Whether the tables have a row for it. Without one in ActorInfo every distance is -1: it is there always.</summary>
    public bool HasRow { get; init; } = true; public bool HasGameRow { get; init; } = true;
    public ApplyScaleType Scale { get; init; } = ApplyScaleType.ScaleMaxLimit10;
    public float CalcRadius { get; init; } = 900; public float CreateRadiusOffset { get; init; } public float DeleteRadiusOffset { get; init; } = 50; public float DisplayRadius { get; init; } = 1000;
    public float LoadRadius { get; init; } = 1100; public float UnloadRadiusOffset { get; init; } = 100;
    public DistanceType CalcType { get; init; } = DistanceType.EuclideanXZ; public DistanceType DisplayType { get; init; } = DistanceType.EuclideanXZ; public DistanceType LoadType { get; init; } = DistanceType.EuclideanXZ;

    /// <summary>GameActorInfo. 0: the map looks for it as far as half of its <see cref="LoadRadius"/>.</summary>
    public int TraverseRadius { get; init; }
    /// <summary>How much higher or lower than it the player can be. 0: that does not matter.</summary>
    public float YLimitHeight { get; init; }
    public ActorCreatePriority CreatePriority { get; init; } = ActorCreatePriority.Normal;
    /// <summary>A bit for each temperature, time of day and weather in which it is not there.</summary>
    public uint InvalidTemperatures { get; init; } public uint InvalidTimes { get; init; } public uint InvalidWeathers { get; init; }
    /// <summary>It is not there while the player has more than two fairies.</summary>
    public bool ChecksFairyCount { get; init; }
    /// <summary>Tags LargeDungeonFar and NoSetDisableUntilUntraverseOnFarDelete.</summary>
    public bool IsLargeDungeonFar { get; init; } /// <summary>Tags NoSkipCreateInSkyAndGroundBoth, the same with IfExtraRadius, and ExtendCreateRadius.</summary>
    public bool NeverLeftOut { get; init; } public bool NotLeftOutWithExtra { get; init; } public bool ExtendsCreateRadius { get; init; } public bool ChecksHomeToo { get; init; }

    /// <summary>The exe adds an offset only to a distance that there is.</summary>
    private static float With(float radius, float offset) => radius < 0 || offset < 0 ? -1 : Fz.Add(radius, offset);
    /// <summary>GetDisplayRadius, GetCalcRadius and those with an offset. The one of the calc radius is that of how far away it is made.</summary>
    internal (float Radius, DistanceType Type) Display => HasRow ? (DisplayRadius, DisplayType) : (-1, 0);
    internal (float Radius, DistanceType Type) Calc => HasRow ? (CalcRadius, CalcType) : (-1, 0);
    internal (float Radius, DistanceType Type) Create => HasRow ? (With(CalcRadius, CreateRadiusOffset), CalcType) : (-1, 0);
    internal (float Radius, DistanceType Type) Delete => HasRow ? (With(DisplayRadius, DeleteRadiusOffset), DisplayType) : (-1, 0);
    internal (float Radius, DistanceType Type) Load => HasRow ? (LoadRadius, LoadType) : (-1, 0);
    internal (float Radius, DistanceType Type) Unload => HasRow ? (With(LoadRadius, UnloadRadiusOffset), LoadType) : (-1, 0);

    internal static readonly ConditionalWeakTable<ActorInfo, PlacementRanges> Known = [];
    /// <summary>What the tables say about this one.</summary>
    public static PlacementRanges Of(ActorInfo info, ActorInfoTable? table) => Known.GetValue(info, i => Read(i, tag => table?.HasTag(i.Name, tag) == true));
    private static PlacementRanges Read(ActorInfo info, Func<string, bool> tag)
    {
        var none = new PlacementRanges(); var r = info.Row; var g = info.GameRow; string? Text(ByamlNode? n, string key) => n?[key]?.Value as string;
        float Number(ByamlNode? n, string key, float other) => n?[key]?.Value is { } v ? Convert.ToSingle(v) : other; uint Bits(string key) => g?[key]?.Value is { } v ? unchecked((uint)Convert.ToInt64(v)) : 0;
        T Name<T>(ByamlNode? n, string key, T other) where T : struct, Enum => Text(n, key) is { } s && Enum.TryParse<T>(s, out var v) ? v : other;
        return new()
        {
            HasRow = r != null, HasGameRow = g != null, Scale = Name(r, "ApplyScaleType", none.Scale), CalcRadius = Number(r, "CalcRadius", none.CalcRadius), CreateRadiusOffset = Number(r, "CreateRadiusOffset", 0), DeleteRadiusOffset = Number(r, "DeleteRadiusOffset", none.DeleteRadiusOffset),
            DisplayRadius = Number(r, "DisplayRadius", none.DisplayRadius), LoadRadius = Number(r, "LoadRadius", none.LoadRadius), UnloadRadiusOffset = Number(r, "UnloadRadiusOffset", none.UnloadRadiusOffset),
            CalcType = Name(r, "CalcRadiusDistanceType", none.CalcType), DisplayType = Name(r, "DisplayRadiusDistanceType", none.DisplayType), LoadType = Name(r, "LoadRadiusDistanceType", none.LoadType),
            TraverseRadius = (int)Bits("TraverseRadius"), YLimitHeight = Number(g, "YLimitHeight", 0), CreatePriority = info.CreatePriority ?? ActorCreatePriority.Normal, InvalidTemperatures = Bits("InvalidTemperatures"), InvalidTimes = Bits("InvalidTimes"),
            InvalidWeathers = Bits("InvalidWeathers"), ChecksFairyCount = g?["IsCheckFairyCount"]?.Value is true, IsLargeDungeonFar = tag("LargeDungeonFar"), NeverLeftOut = tag("NoSkipCreateInSkyAndGroundBoth"), NotLeftOutWithExtra = tag("NoSkipCreateInSkyAndGroundBothIfExtraRadius"), ExtendsCreateRadius = tag("ExtendCreateRadius"), ChecksHomeToo = tag("NoSetDisableUntilUntraverseOnFarDelete"),
        };
    }
}
