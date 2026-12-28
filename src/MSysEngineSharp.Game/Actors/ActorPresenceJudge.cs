using System.Numerics;
using MSysROMSharp.Actor;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Frame;

namespace MSysEngineSharp.Game.Actors;

/// <summary>
/// The rules of TotK for which actors are there (game::actor::ActorPresenceJudge, method table 0x71042ecaf0): from the distances in its tables, the map that the actor is from, the time, the weather and what the player has done.
/// What it asks of others are <see cref="Maps"/>, <see cref="Weather"/>, <see cref="Culling"/> and <see cref="Save"/>. Without one of them, the exe leaves that rule out.
/// </summary>
public sealed class ActorPresenceJudge(ActorMgr actors) : ITraverseJudge, IActorPlacement, IGameActorPlacement
{
    /// <summary>The places around which actors are: the player, 1: only for actors that miasma changes, and four more.</summary>
    public const int Stages = 6;
    private const int MiasmaStage = 1; private const float OtherStageMargin = 40, Fixed = 268435456;
    private const float DepthsTop = -1050, HoleX = 238.91f, HoleZ = 1023.82f;
    private const ActorInfoFlags KeepsFar = ActorInfoFlags.PrefabMergeException | ActorInfoFlags.IsHugeMazeWallFar;
    // +0x8, a TraversePositionCallback (0x7104385b18). The exe keeps two of each and switches between them, so that other threads can read.
    private readonly Vector3?[] _positions = new Vector3?[Stages];
    private int _search = -1; private CullingRules _rules;

    public ActorMgr Actors { get; } = actors;
    /// <summary>+0xa8.</summary>
    public PlacementMaps? Maps { get; set; }
    public IPlacementWeather? Weather { get; set; }
    public IPlacementCulling? Culling { get; set; }
    public IPlacementSave? Save { get; set; }
    /// <summary>What a camera says of an actor is not known here (<see cref="IGameActorPlacement.IsWatched"/>, <see cref="IGameActorPlacement.HasStandInModel"/>).</summary>
    public Func<Vector3, float, bool>? Watches { get; set; } public Func<PreActor, bool>? StandInModel { get; set; }
    /// <summary>+0xd0: everything is there, no matter how far away (SeqExecuteInitializeActorPresenceJudge).</summary>
    public bool ShowsAll { get; set; }
    /// <summary>+0xb8, +0xbc.</summary>
    public float StayTime { get; set; } public Vector3? StayPlace { get; set; }
    /// <summary>+0xd1 to +0xd3, from the start of the last search. +0xcc: its number.</summary>
    public CullingRules Rules { get => _rules; internal set => _rules = value; } public int Search { get => _search; internal set => _search = value; }

    /// <summary>isWeaponDropFlagSet (0x71015cc000): the save knows that the weapon of this actor was dropped. It is the entry next to that of the actor.</summary>
    public bool IsWeaponDropped(PreActor? p) => p != null && Save?.IsGone(p.Hash ^ 1) == true;

    /// <summary>setTraversePos (0x71027f25b0), invalidateTraversePos (0x71027f262c).</summary>
    public void SetPosition(int stage, Vector3? at) { if ((uint)stage < Stages) _positions[stage] = at is { } p && float.IsNaN(p.X) ? null : at; }
    /// <summary>setAdditionalTraversePos (0x71027f2754) and those that take it away: 0 to 3.</summary>
    public void SetAdditionalPosition(int index, Vector3? at) => SetPosition(index + 2, at);
    public int PositionCount => Stages; public Vector3? GetPosition(int index) => (uint)index < Stages ? _positions[index] : null;

    private PlacementRanges Ranges(PreActor p) => PlacementRanges.Of(p.Info, Actors.Infos);
    private static bool Is(PreActor p, ActorInfoFlags f) => (p.Info.Flags & f) != 0;
    private static float Max(Vector3 v) => MathF.Max(MathF.Max(v.X, v.Y), v.Z);
    private static float Length(Vector3 v) => Fz.F(MathF.Sqrt(Fz.Add(Fz.Add(Fz.Mul(v.X, v.X), Fz.Mul(v.Y, v.Y)), Fz.Mul(v.Z, v.Z))));

    // ---- distances ----

    /// <summary>ApplyScale: large actors are there from further away. For areas, bits 1 to 3 of +0x9c say how.</summary>
    internal static float ApplyScale(float radius, PreActor p, PlacementRanges r, bool areas = true)
    {
        var s = p.Scale; var kind = r.HasRow ? r.Scale : ApplyScaleType.ScaleMax;
        if (areas && Is(p, ActorInfoFlags.UseAreaShapeType) && (p.MoreFlags >> 1 & 7) is 0 or 1) kind = (p.MoreFlags >> 1 & 7) == 1 ? ApplyScaleType.AddLength : ApplyScaleType.AddMax;
        return kind switch
        {
            ApplyScaleType.ScaleMaxLimit100 => Fz.Mul(radius, MathF.Min(Max(s), 100)), ApplyScaleType.ScaleMaxLimit10 => Fz.Mul(radius, MathF.Min(Max(s), 10)), ApplyScaleType.ScaleMaxLimit2 => Fz.Mul(radius, MathF.Min(Max(s), 2)),
            ApplyScaleType.ScaleLength => Fz.Mul(radius, Length(s)), ApplyScaleType.AddMax => Fz.Add(radius, Max(s)), ApplyScaleType.AddLength => Fz.Add(radius, Length(s)), ApplyScaleType.AddXY => Fz.Add(Fz.Add(radius, s.X), s.Y),
            ApplyScaleType.Ignore => radius, _ => Fz.Mul(radius, Max(s)),
        };
    }
    /// <summary>What is different for a few actors of the map, by their number.</summary>
    private float GetOffset(PreActor p, bool more = true)
    {
        if ((p.MoreFlags & 0x10) != 0 && _rules.ShortRanges) return -250;
        if (((uint)p.Judge >> 18 & 1) != 0 && Maps is { } m && (m.Flags & MapFlags.HoldsBack) != 0) return -1500;
        switch (p.Hash)
        {
            case 0x91d23958400ff1b9 or 0xb3b35910830a7a39: return -2000;
            case 0xbdc498f0b697e4fd or 0xd96d392bfe06391f or 0xe13465e8025641b1 or 0xeed3f3ccb08202ab or 0x297d1f5578fa3632 or 0x38948616355060a4 or 0x6e921180739f3878 or 0x6df24fd8024a31a9: return 120;
            case 0x084605cd93612695 or 0x39d722343a4a5761: return 220;
            case 0x3d26c2653580ccd7: return 100;
        }
        return more && (p.MoreFlags & 0x8000) != 0 ? p.Hash == 0x37ecab662853c6c8 ? 70 : 50 : 0;
    }
    /// <summary>Tag LargeDungeonFar: two of them are there from very far away.</summary>
    private float GetBonus(PreActor p, PlacementRanges r, bool always = false)
    {
        if (!r.IsLargeDungeonFar) return 0; float far = p.NameHash switch { 0xd62d2cbf => 2100, 0x86729b6f => 1100, _ => 0 };
        return far == 0 || always || Actors.GameData?.GetBool(0x29e0a2f2, false) == true ? far : 0;
    }
    private static float Extra(PreActor p, float other = 0) => float.IsNaN(p.ExtraRadius) ? other : p.ExtraRadius;
    private static float Sum(float a, float b, float c) => Fz.Add(Fz.Add(a, b), c);

    /// <summary>YLimitHeight, and the tags YLimitHeightLower and YLimitHeightUpper.</summary>
    private static (float Upper, float Lower) GetHeights(PreActor p, PlacementRanges r)
    {
        if (!r.HasGameRow) return (0, 0); float y = Fz.F(r.YLimitHeight), less = Fz.Mul(y, Fz.Bits(0x3f2aaaab)), more = Fz.Mul(y, Fz.Bits(0x3faaaaab));
        return Is(p, ActorInfoFlags.YLimitHeightLower) ? (less, more) : Is(p, ActorInfoFlags.YLimitHeightUpper) ? (more, less) : (y, y);
    }
    private static bool IsLevel(Vector3 player, float y, (float Upper, float Lower) h) => (h.Upper <= 0 || Fz.F(player.Y) <= Fz.Add(h.Upper, y)) && (h.Lower <= 0 || Fz.Add(y, -h.Lower) <= Fz.F(player.Y));

    /// <summary>How far away it is made. One with a model of its own is drawn before that, so its actor only has to be there when it calculates.</summary>
    private static (float, DistanceType) GetCreateRadius(PreActor p, PlacementRanges r)
    {
        var (radius, type) = r.Display; if ((p.MoreFlags >> 9 & 1) != 0) return (radius, type);
        var create = r.Create; if (Is(p, ActorInfoFlags.UsePreActorRenderer)) return create;
        return (Fz.Add(radius, MathF.Max(Fz.Add(create.Radius, -r.Calc.Radius), 0)), type);
    }
    private static (float, DistanceType) GetCalcRadius(PreActor p, PlacementRanges r) => Is(p, ActorInfoFlags.UsePreActorRenderer) && (p.MoreFlags >> 9 & 1) == 0 ? r.Calc : r.Display;

    /// <summary>Whether one of the places is near enough. Those of others have to be nearer by 40 m less.</summary>
    private bool IsNear(PreActor p, float radius, DistanceType type, Vector3 at, (float, float)? heights)
    {
        for (int i = 0; i < Stages; i++)
            if (_positions[i] is { } q && (i != MiasmaStage || Is(p, ActorInfoFlags.HasMiasmaConversion)) && type.IsWithin(Fz.Add(radius, i == 0 ? 0 : OtherStageMargin), q, at) && (heights is not { } h || IsLevel(q, at.Y, h))) return true;
        return false;
    }
    /// <summary>isWithinCalcRange (0x7100a17ba4).</summary>
    public bool IsWithinRange(PreActor p, Vector3 at, float margin = 0, bool culls = false)
    {
        if (culls && IsCulled(p, at)) return false; var r = Ranges(p); var (radius, type) = GetCreateRadius(p, r); if (radius < 0) return true;
        return IsNear(p, MathF.Max(Fz.Add(Sum(Extra(p), ApplyScale(radius, p, r), margin), GetOffset(p)), 0), type, at, GetHeights(p, r));
    }
    private bool IsCulled(PreActor p, Vector3 at) => !p.Has(PreActorFlags.IsDynamic) && !Is(p, ActorInfoFlags.IgnoreSystemCullingMgr) && (p.MoreFlags >> 6 & 1) == 0 && Culling?.IsCulled(at, p.Hash) == true;

    // ---- the map ----

    /// <summary>What is in the sky is only there once its map is.</summary>
    private bool IsSkyMissing(PreActor p, PlacementFlag f) => f.Kind == PlacementFlag.Sky && !Is(p, KeepsFar) && !Maps!.IsLoaded(f);
    /// <summary>Bit 11 of +0x9c: it is so small that it is left out while the game has the ground and the sky at once.</summary>
    private bool IsLeftOut(PreActor p, PlacementFlag f)
    {
        if ((p.MoreFlags >> 11 & 1) == 0 || f.Kind == 0) return false; if ((Maps!.Flags & MapFlags.OnlySky) != 0) return !f.IsSkyOrDungeon;
        return (Maps.Flags & MapFlags.AllSkies) == 0 && f.Kind == PlacementFlag.Sky && Maps.IsOnlyLarge(f);
    }
    private bool HidesPartner(PreActor p, PlacementFlag f) => f.Kind == PlacementFlag.Sky && _rules.HidesPartners && f.HasPartners && p.GetReference(true) != null;
    private static float FromHole(Vector3 at) { float x = Fz.Add(at.X, HoleX), z = Fz.Add(at.Z, HoleZ); return Fz.Add(Fz.Mul(x, x), Fz.Mul(z, z)); }

    /// <summary>What the function settings of TotK's ActorModule do to each PreActor of a map (0x7101411a20): bits 11 and 15 of +0x9c.</summary>
    public void Format(PreActor p)
    {
        var r = Ranges(p); bool leftOut = false;
        if (!r.NeverLeftOut && !(r.NotLeftOutWithExtra && Extra(p) > 0) && p.Hash is not (0x857647e98c4027bb or 0x903d11eea863ae92 or 0xd6e50a904b1498d6 or 0xfc783ba7bb02c688 or 0x1b44d9a943d70c69 or 0x4203e9b9491e6037 or 0x43d812b60deb2394 or 0x7ebe5af32bfb9e28 or 0x78d79dafe1f7d51e))
        {
            float radius = r.Display.Radius; if (!Is(p, ActorInfoFlags.UsePreActorRenderer)) radius = Fz.Add(radius, MathF.Max(Fz.Add(r.Create.Radius, -r.Calc.Radius), 0)); leftOut = ApplyScale(radius, p, r, false) < 500;
        }
        p.MoreFlags = p.MoreFlags & ~0x800u | (leftOut ? 0x800u : 0) | (r.ExtendsCreateRadius ? 0x8000u : 0);
    }

    // ---- time, weather and what the player has done ----

    private struct Place { public PlaceWeather? Now; public int Weather, Temperature; public bool Rains; }
    /// <summary>0x7100cbe3f0.</summary>
    private Place Look(Vector3 at, Vector3 up)
    {
        var o = new Place { Weather = PlaceWeather.Unknown, Temperature = 5 }; if (Weather == null) return o; var w = Weather.GetWeather(at, up); o.Now = w; if (!w.IsKnown) return o;
        o.Weather = w.Weather; if (w.IsSheltered != true) { if (w.Weather == PlaceWeather.Unknown) o.Weather = -1; else if ((uint)w.Weather < 2 && Weather.Rate27 >= 1) o.Rains = true; }
        o.Temperature = w.Temperature <= -10 ? 0 : w.Temperature <= 0 ? 1 : w.Temperature < 40 ? 2 : w.Temperature < 50 ? 3 : 4; return o;
    }
    /// <summary>isInvalid (0x7100cbdd40): nothing of the kind is there at this time, in this weather, or while the player has three fairies.</summary>
    public bool IsInvalid(PreActor p, in Transform place)
    {
        var r = Ranges(p); if (!r.HasGameRow) return false; Vector3 at = place.Position, up = new(place.R01, place.R11, place.R21);
        if (Weather != null)
        {
            // What it asks for is kept, but only what was known: the exe asks again for the rest.
            var seen = new Place { Weather = PlaceWeather.Unknown, Temperature = 5 }; bool can = !float.IsNaN(at.X) && !float.IsNaN(up.X); Place Seen(bool known) => known || !can ? seen : seen = Look(at, up);
            if (r.InvalidWeathers != 0 && Seen(false) is { Weather: not PlaceWeather.Unknown } w && (w.Rains || (r.InvalidWeathers >> (w.Weather & 31) & 1) != 0)) return true;
            if (((r.InvalidTimes >> 10 & 1) == 0 || Seen(seen.Now?.IsSheltered != null).Now?.IsSheltered != true) && ((r.InvalidTimes >> 11 & 1) == 0 || !Weather.IgnoresTime(at)) && IsTime(r.InvalidTimes, Weather.TimeOfDay)) return true;
            if (r.InvalidTemperatures != 0 && Seen(seen.Temperature != 5) is { Temperature: not 5 } t && (r.InvalidTemperatures >> t.Temperature & 1) != 0) return true;
        }
        return r.ChecksFairyCount && !p.Has(PreActorFlags.IsDynamic) && Save?.GetInt(0xc4d2e6db) > 2;
    }
    private static readonly (int From, int To)[] Hours = [(4, 4), (5, 6), (7, 9), (10, 12), (13, 16), (17, 18), (19, 20), (21, 23), (0, 3)];
    /// <summary>Bits 0 to 8 are parts of the day. Bit 9: each goes on for five more minutes.</summary>
    internal static bool IsTime(uint times, float seconds)
    {
        static int Floor(float v) => (int)v - (v <= 0 && v != (int)v ? 1 : 0); static float Rest(float v, float by) => Fz.F(v - Fz.Mul(Floor(Fz.Div(v, by)), by));
        int hour = Floor(Fz.Div(Rest(seconds, 86400), 3600)), minute = Floor(Fz.Div(Rest(seconds, 3600), 60));
        for (int i = 0; i < Hours.Length; i++)
        {
            if ((times >> i & 1) == 0) continue; var (a, b) = Hours[i]; if (i == 7 ? hour > 20 : i == 8 ? hour < 4 : hour >= a && hour <= b) return true;
            if ((times >> 9 & 1) != 0 && hour == (b + 1) % 24 && minute < 5) return true;
        }
        return false;
    }
    /// <summary>What the first look at <see cref="IsInvalid"/> needs.</summary>
    public bool IsPlaceKnown(PreActor p, in Transform at) => Weather != null;

    private bool IsAbsent(PreActor p)
    {
        if (((uint)p.Judge >> 2 & 1) == 0) return false; if (p.PresenceFlag != 0) p.JudgePresence(Actors); return p.Has(PreActorFlags.Absent);
    }

    // ---- what the engine asks ----

    /// <summary>isCreate (0x710140dc98).</summary>
    public bool IsWanted(PreActor p)
    {
        if (IsInvalid(p, p.Transform) || IsAbsent(p)) return false;
        if (((uint)p.Judge >> 3 & 1) != 0 && p.Hash != 0 && Save?.IsGone(p.Hash) == true) { p.Set(PreActorFlags.HeldBack, Actors); return false; }
        if (ShowsAll) return !Is(p, ActorInfoFlags.IsFarActor) && (p.Info.Flags & (ActorInfoFlags.IsNotTurnToActor | ActorInfoFlags.UsePreActorRenderer)) != ActorInfoFlags.IsNotTurnToActor;
        if (Maps != null && Maps.GetFlag(p) is var f && (IsSkyMissing(p, f) || IsLeftOut(p, f))) return false;
        return ((uint)p.Flags & 0x800004) != 0 || IsWithinRange(p, p.Transform.Position);
    }
    /// <summary>isLoad (0x71009ba870).</summary>
    public bool IsLoad(PreActor p)
    {
        if (IsAbsent(p)) return false; var at = p.Transform.Position;
        if (Maps is { } m)
        {
            var f = m.GetFlag(p); if (IsSkyMissing(p, f) || HidesPartner(p, f) || IsLeftOut(p, f)) return false;
            if ((m.VisibleHoles >> 13 & 1) == 0) { if (m.VisibleHoles != 0 && (at.Y < DepthsTop || at.Y < -50 && !IsAnyWithin(at, 1000000))) return false; }
            else if (at.Y < DepthsTop || at.Y < -600 && FromHole(at) > 40000) return false;
        }
        var r = Ranges(p); if (r.Load.Radius < 0) return true; return IsAround(p, r, r.Load);
    }
    // 0x710140da88
    private bool IsAnyWithin(Vector3 at, float square) { for (int i = 0; i < Stages; i++) if (i != MiasmaStage && _positions[i] is { } q && Fz.F(q.X - at.X) is var x && Fz.F(q.Z - at.Z) is var z && Fz.Add(Fz.Mul(x, x), Fz.Mul(z, z)) < square) return true; return false; }
    private bool IsAround(PreActor p, PlacementRanges r, (float Radius, DistanceType Type) v)
    {
        float radius = Fz.Add(ApplyScale(v.Radius, p, r), Extra(p, GetBonus(p, r))); for (int i = 0; i < Stages; i++) if (i != MiasmaStage && _positions[i] is { } q && v.Type.IsWithin(radius, q, p.Transform.Position)) return true; return false;
    }
    /// <summary>isUnload (0x71014103c4).</summary>
    public bool IsUnload(PreActor p)
    {
        if (IsAbsent(p)) return true; var pre = Actors.PreActors; bool partner = (pre.PartnerMode & 3) != 0 && Is(p, ActorInfoFlags.IsFarActor) && p.GetReference(false) is { } near && pre.UsesPartner(near);
        if (!partner && Actors.Around?.TraverseId != p.TraverseId || Maps != null && IsLeftOut(p, Maps.GetFlag(p))) return true;
        var r = Ranges(p); return !IsAround(p, r, r.Unload);
    }
    /// <summary>getLoadRadius (0x7100da8678): how far from the search it is found.</summary>
    public float GetLoadRadius(PreActor p)
    {
        if (ShowsAll) return 10000; var r = Ranges(p); float extra = Extra(p, GetBonus(p, r, true));
        float more = p.Hash switch
        {
            0x820ebd3a4220e1a1 or 0x8604b52f4b35cf71 or 0xbb794ca8aefdf634 or 0xc7544dc7db03b651 or 0xd062ae92a2b77ee9 or 0xe54c71b6571927ca or 0x1e44f53fc86752db or 0x677e6e1f91a31b21 => 2500,
            0x0a32f292b2ebde00 => 2000, 0x2a2f549d51c60e14 or 0x66467aa1050d2e78 => 7500, _ => 0,
        };
        if (r.HasGameRow && r.TraverseRadius > 0) return Fz.Add(Fz.Add(extra, more), ApplyScale(r.TraverseRadius, p, r));
        return Fz.Mul(Fz.Add(Fz.Add(extra, more), ApplyScale(r.Load.Radius, p, r)), .5f);
    }
    /// <summary>calcMinTraverseDistance (0x710098c8c8).</summary>
    public float GetMinDistance(PreActor p)
    {
        if ((p.MoreFlags & 1) != 0) return 0; float best = float.MaxValue; var at = p.Transform.Position; for (int i = 0; i < Stages; i++) if (i != MiasmaStage && _positions[i] is { } q) best = MathF.Min(best, DistanceType.ManhattanXZ.Between(q, at)); return best;
    }
    /// <summary>isStaticCompoundActive (0x7101410c28).</summary>
    public bool ComesBack(PreActor p)
    {
        if (ShowsAll) return false; if (Maps is { } m && m.GetFlag(p) is var f && (IsLeftOut(p, f) || f.Kind != PlacementFlag.LargeDungeon && (m.Flags & MapFlags.HoldsBack) != 0)) return true;
        var r = Ranges(p); var (radius, type) = r.Display; if (radius < 0) return false; radius = Fz.Add(Extra(p), ApplyScale(radius, p, r));
        foreach (var q in _positions) if (q is { } at && type.IsWithin(radius, at, p.Transform.Position)) return false; return true;
    }

    /// <summary>onStartTraverse (0x7101089108), onEndTraverse (0x7100fdbe88).</summary>
    public void OnStartTraverse(int id) { _search = Actors.Around?.TraverseId ?? 0; _rules = Culling?.Begin(_positions) is { } c && _positions[0] != null ? c : default; }
    public void OnEndTraverse() => Culling?.End();
    /// <summary>getTraverseState (0x71012d5020).</summary>
    public TraverseState GetTraverseState(PreActor p, TraverseKind kind)
    {
        void Hide(bool on) => p.Flags = on ? p.Flags | (PreActorFlags)8 : p.Flags & ~(PreActorFlags)8; var at = p.Transform.Position;
        if (((uint)p.Flags >> 2 & 1) != 0) { Hide(false); return TraverseState.None; }
        if (((Maps?.VisibleHoles ?? 0) >> 13 & 1) != 0 && p.Hash is not (0x8931ec285c2c165b or 0x9cf29a477eec1e9b or 0xafc5da39c0bf4105 or 0x2dcb61013cfa2441 or 0x33a1817ca1677b09 or 0x4bca95ea90165c8d or 0x6b3dec21ef58c088)
            && (at.Y < DepthsTop || at.Y < -600 && FromHole(at) > (at.Y < -900 ? 10000 : 40000))) return TraverseState.None;
        if (p.Has(PreActorFlags.AskedByPlacement)) { if (kind == 0) Hide(Is(p, ActorInfoFlags.UsePreComputedCullingOnActorOnly) && Culling?.HidesActor(p) == true); return TraverseState.Near; }
        if (IsCulled(p, at)) { Hide(false); return TraverseState.None; }
        if (kind == 0 && (p.MoreFlags >> 6 & 1) == 0 && !LookAtCulling(p, Hide)) return TraverseState.None;
        if (Maps != null && Maps.GetFlag(p) is var f && (IsSkyMissing(p, f) || HidesPartner(p, f))) return TraverseState.None;
        if (!Is(p, ActorInfoFlags.UsePreActorRenderer)) return TraverseState.Near;
        var r = Ranges(p); var (radius, type) = r.Unload; float scaled = ApplyScale(radius, p, r), band = Is(p, ActorInfoFlags.UseForestRenderer) && Maps is { } m && (m.Flags & MapFlags.IsInDepths) == 0 ? MathF.Min(scaled, 500) : 0; radius = Fz.Add(scaled, Extra(p, GetBonus(p, r)));
        for (int i = 0; i < Stages; i++) if (i != MiasmaStage && _positions[i] is { } q && type.IsWithin(radius, q, at) && (band <= 0 || Fz.F(q.Y - at.Y) is var y && -band <= y && y <= band)) return TraverseState.Near;
        return TraverseState.Far;
    }
    /// <summary>What was worked out before for where the player is. Bits 10 and 11 of the judge count the times that the same search comes to an actor whose model is to be seen: it is only looked up the first time. False: it is not there.</summary>
    private bool LookAtCulling(PreActor p, Action<bool> hide)
    {
        void Set(bool ten, bool eleven) => p.Judge = p.Judge & ~(PreActorJudge)0xc00 | (PreActorJudge)((ten ? 0x400 : 0) | (eleven ? 0x800 : 0)); bool again = p.TraverseId == _search;
        if (again) switch ((int)p.Judge >> 10 & 3) { case 1: Set(true, true); return true; case 3: Set(false, true); return true; case 2: Set(false, false); return true; }
        int hidden = ((uint)p.Info.Flags >> 28 & 3) != 0 ? 0 : Culling?.GetPreCalculated(p) ?? 0; if ((hidden & 1) != 0 && !IsThereAnyway()) return false;
        hide((hidden & 2) != 0); Set(hidden != 2, false); return true;

        // It cannot be seen. Those that share an AI are there all the same while the player is near, if they have to be made soon.
        bool IsThereAnyway()
        {
            if (again || p.AIGroup == null || p.Has(PreActorFlags.IsNotTurnToActor)) return false; if ((p.MoreFlags & 0x8000) != 0) return true;
            var r = Ranges(p); if (_positions[0] is not { } q) return false; int hurry = p.Simultaneous is { } all ? (int)all.CreatePriority : r.HasGameRow ? (int)r.CreatePriority : -1; if (hurry is not (0 or 1 or 6)) return false;
            var (radius, type) = GetCalcRadius(p, r); if (radius < 0) return false;
            radius = Fz.Add(Fz.Add(Extra(p), ApplyScale(radius, p, r)), GetOffset(p)); return radius >= 0 && Fz.Add(radius, hurry == 0 ? -20 : -50) > type.Between(q, p.Transform.Position);
        }
    }

    /// <summary>isEnablePreActorXluAlpha (0x7100c1a7f4).</summary>
    public bool ShowsModel(PreActor p)
    {
        if ((p.MoreFlags >> 9 & 1) != 0 || IsInvalid(p, p.Transform)) return false; if (p.PresenceFlag != 0) p.JudgePresence(Actors); if (((uint)p.Judge >> 2 & 1) != 0 && p.Has(PreActorFlags.Absent)) return false;
        return p.Has(PreActorFlags.AskedByPlacement) ? IsShown(p) || IsStackThere(p) : IsModelNear(p);
    }
    private static bool IsShown(PreActor p) => ((uint)p.Judge >> 8 & 1) != 0 || Is(p, ActorInfoFlags.IsFarActor | ActorInfoFlags.IsNotTurnToActor) || ((uint)p.Flags & 0x803681) == 0x3000 || p.Has(PreActorFlags.ActorReady) && !p.Has(PreActorFlags.ShowsModel) || p.Has(PreActorFlags.IsDynamic);
    /// <summary>0x7100b2164c: the last part of it, which is also asked for on its own.</summary>
    public bool IsModelNear(PreActor p)
    {
        uint f = (uint)p.Flags;
        if ((f >> 14 & 1) != 0 && Is(p, ActorInfoFlags.IsFarActor) && p.GetReference(false) is { PresenceFlag: not 0 } near) near.JudgePresence(Actors);
        if (Is(p, ActorInfoFlags.UseAreaCulling) && Culling?.IsAreaCulled(p.Transform.Position) == true) return false;
        if (!IsShown(p) && !IsStackThere(p)) return false;
        var r = Ranges(p); var (radius, type) = r.Display; if (radius < 0) return true; radius = Fz.Add(ApplyScale(radius, p, r), Extra(p, GetBonus(p, r)));
        for (int i = 0; i < Stages; i++) if (i != MiasmaStage && _positions[i] is { } q && type.IsWithin(radius, q, p.Transform.Position)) return true; return false;
    }
    /// <summary>What it stands on is there (links "StackInfo"). Bit 8 of the judge: it stands on nothing.</summary>
    private static bool IsStackThere(PreActor p)
    {
        bool there = true, none = true;
        foreach (var l in p.Links) { if (l.Name != "StackInfo") continue; none = false; if (l.To is { } t && (((uint)t.Flags & 0xa00783) != 0 || (t.Judge & PreActorJudge.IsAway) != 0)) { there = false; break; } }
        p.Judge = none ? p.Judge | (PreActorJudge)0x100 : p.Judge & ~(PreActorJudge)0x100; return there;
    }

    /// <summary>calcCreatePriority (0x7100df0580).</summary>
    public int GetPriority(PreActor p)
    {
        var r = Ranges(p); bool pause = (p.TraverseKinds >> 2 & 1) != 0, waits = p.Simultaneous?.Waits == true, shares = p.Simultaneous?.HasAIGroup == true; var at = p.Transform.Position;
        uint hurry = p.Simultaneous is { } all ? (uint)all.CreatePriority is < 7 and var h ? h : 2 : pause ? 0 : r.HasGameRow ? (uint)r.CreatePriority : 2;
        static int Clamp(float v) => Math.Clamp((int)v, 1, 0x10000000);
        if ((p.AIGroup != null || shares || pause) && hurry is 0 or 1 or 6)
        {
            var (radius, type) = GetCalcRadius(p, r); int n = 0; bool near = radius < 0;
            if (!near)
            {
                float more = waits || (p.MoreFlags & 0x8000) != 0 ? 1000 : hurry switch { 0 => 100, 1 or 6 => 50, _ => 0 }; radius = Fz.Add(Fz.Add(Extra(p), ApplyScale(radius, p, r)), GetOffset(p)); float limit = Fz.Add(more, radius), best = float.MaxValue;
                if (limit >= 0) for (int i = 0; i < Stages; i++) if (i != MiasmaStage && _positions[i] is { } q && type.Between(q, at) is var d && d < limit) best = MathF.Min(best, d);
                if (limit >= 0 && best <= 10000) { near = true; n = Clamp(Fz.Mul(Fz.Div(Fz.Add(Fz.Add(best, -radius), 5000), 10000), Fixed)); }
            }
            if (near)
            {
                int v = (pause ? 0x50000000 : waits ? 0x40000000 : (p.MoreFlags & 0x8000) != 0 ? 0x30000000 : 0x20000000) - n;
                return p.AIGroup is { } ai && _positions[0] is { } q && IsAhead(ai.Hash, q) ? (int)((uint)v + 0xf0000000 >> 2) : v;
            }
        }
        if (Maps is { } m && (m.GetFlag(p).Kind is PlacementFlag.Sky or PlacementFlag.LargeDungeon) == ((m.Flags & MapFlags.SkyFirst) == 0) && hurry < 3) hurry = 2;
        float far = Fz.Add(Extra(p), ApplyScale((Is(p, ActorInfoFlags.UsePreActorRenderer) ? r.Create : r.Display).Radius, p, r)), nearest = float.MaxValue; foreach (var q in _positions) if (q is { } s) nearest = MathF.Min(nearest, DistanceType.EuclideanXYZ.Between(s, at));
        return (waits ? 0 : (p.Simultaneous != null ? 0 : -0x10000000) + hurry switch { 0 => 0, 1 or 6 => -0x20000000, 2 or 4 => -0x40000000, _ => -0x60000000 }) - Clamp(Fz.Mul(Fz.Div(Fz.Add(Fz.Add(nearest, -far), 1000), 10000), Fixed));
    }
    /// <summary>0x7100df1210: groups that are not made at once while the player is over (or in one case under) a height.</summary>
    private static bool IsAhead(ulong group, Vector3 at) => group switch
    {
        0x932a7b64fafd2c39 or 0x9b6e6a3398155c5a or 0xa25336ad962842ec or 0xd64de67a29512141 or 0x01f6ef2490518b77 or 0x1a321b39676e7c02 or 0x4d5ce69c466969bb or 0x698bd067d852c1ac or 0x708fe15fab333f3f or 0x725dadc7b1896638 or 0x7aed2d1dddfcb475 => at.Y > 120,
        0x8bbd47dd19001fc3 or 0x0b1cfa455c95edd2 or 0x2c96430b3bb616f4 or 0x7229336c94199210 => at.Y > 230, 0xb4589528c9a9c626 => at.Y > 270, 0xabfc94b7c0c4208e => at.Y < 800, 0x19dd814dc286562d => at.X < 2770,
        0x8af4c5713d0351b4 or 0x8eee41e0c26a3cba or 0x99efba867886cf82 or 0xa8b5b16e86ccf2dd or 0xb5b9ea981fa81dd7 or 0xc3d672820e4e2404 or 0xd59d62ab06c53faf or 0xe3f15c150453ad77 or 0xe51e30d29c0fe63c or 0xedc3f71f1d3819ed or 0xf34d5334b9a66575 or 0xfa34b615d44df73a
            or 0x06a431e96be2c9f9 or 0x0e0ec203b53a367e or 0x3a94c206eca28474 or 0x4551096a7b51975f or 0x46162a0aefaefdd3 or 0x4eb5dbeab7e57e23 or 0x539fcf6bb1dde1c2 or 0x55a988563133e3f0 or 0x583e0aa62be6a369 or 0x62221189492c3b57 or 0x6fa5965797e47fbf => at.Y > 250,
        _ => false,
    };

    /// <summary>isCalc (0x710140f2e8), without what it asks of the actors that this one depends on (<see cref="GameActor.KeepersCalculate"/>).</summary>
    public bool IsPresent(ActorBase actor)
    {
        var p = actor.PreActor!; if (IsInvalid(p, actor.Transform) || actor is GameActor g && !p.Has(PreActorFlags.IsDynamic) && !g.KeepersCalculate()) return false; return ShowsAll || IsInView(actor, 0);
    }
    /// <summary>0x7101408510.</summary>
    public bool IsInView(ActorBase actor, float margin)
    {
        var p = actor.PreActor!; var r = Ranges(p); var (radius, type) = GetCalcRadius(p, r); if (radius < 0) return true;
        radius = Fz.Add(Sum(Extra(p), ApplyScale(radius, p, r), margin), GetOffset(p, false)); return radius >= 0 && IsNear(p, radius, type, actor.Transform.Position, null);
    }

    /// <summary>isDelete (0x7100b9297c).</summary>
    public bool IsFar(PreActor p, ActorBase actor)
    {
        if (ShowsAll) return false; var r = Ranges(p); var (radius, type) = r.Delete; var at = actor.Transform.Position; var g = actor as GameActor; if (g?.StaysWhenCulled != true && IsCulled(p, at)) return true;
        var (upper, lower) = GetHeights(p, r); if (upper > 0) upper = Fz.Add(upper, 5); if (lower > 0) lower = Fz.Add(lower, 5);
        if (Maps is { } m)
        {
            var f = new PlacementFlag(unchecked((uint)(g?.PlacementFlag ?? (int)0xffff0000))); if (f.Kind != PlacementFlag.DeepHole && IsInOtherMap(p, actor, at, m)) return true;
            if (f.Kind == PlacementFlag.Sky && m.Layer == 0 && IsSkyMissing(p, f) || IsLeftOut(p, f)) { if (upper is > 200 or 0) upper = 200; if (lower is > 200 or 0) lower = 200; }
        }
        bool home = g?.ReturnsHome == true || r.ChecksHomeToo; float extra = Extra(p); if (radius < 0) return false;
        radius = MathF.Max(Fz.Add(Fz.Add(home ? 0 : extra, ApplyScale(radius, p, r)), GetOffset(p)), 0); if (IsNear(p, radius, type, at, (upper, lower))) return false; if (!home) return true;
        (radius, type) = GetCreateRadius(p, r); return !IsNear(p, MathF.Max(Fz.Add(Fz.Add(ApplyScale(radius, p, r), extra), GetOffset(p)), 0), type, p.Transform.Position, (upper, lower));
    }
    /// <summary>It has left its place, and has come to the depths, or from there to the ground.</summary>
    private static bool IsInOtherMap(PreActor p, ActorBase actor, Vector3 at, PlacementMaps m)
    {
        if ((p.Judge & (PreActorJudge.StaysOnSwitch | (PreActorJudge)(1 << 18))) != 0 || (m.Flags & MapFlags.HasDepths) == 0) return false;
        var d = actor.HomeNow.Position - at; if (!(Fz.Add(Fz.Add(Fz.Mul(d.X, d.X), Fz.Mul(d.Y, d.Y)), Fz.Mul(d.Z, d.Z)) > 2)) return false;
        if (m.Layer == 0) return at.Y < Fz.Add(m.DepthsHeight, -20);
        if (m.CurrentHole is { } b && at.X >= b.Min.X && at.Y >= b.Min.Y && at.Z >= b.Min.Z && at.X <= b.Max.X && at.Y <= b.Max.Y && at.Z <= b.Max.Z) return false;
        return m.Layer == 8 && Fz.Add(m.DepthsHeight, 20) < at.Y;
    }

    bool IGameActorPlacement.IsWithinCalcRange(PreActor actor) => IsWithinRange(actor, actor.Transform.Position, 0, true);
    int IGameActorPlacement.GetPlacementFlag(PreActor actor) => (int)(Maps?.GetFlag(actor) ?? PlacementFlag.None).Value;
    /// <summary>The loader of the maps that are there now, for whether a body has ground.</summary>
    internal Maps.BancLoadMgr? Loader { get; set; }
    /// <summary>+0x28 of the BancModule: the settings of the map.</summary>
    internal Func<MSysROMSharp.Banc.BancScene?>? MapSettings { get; set; }
    bool IGameActorPlacement.RecreatesAttached => MapSettings?.Invoke()?.Param.MergedWithDefaults["IsEnableRecreateAttachedActor"]?.Value is true;
    Maps.BodyPause? IGameActorPlacement.GetBodyPause(ActorBase actor) => Loader?.GetBodyPause(actor.PreActor!, actor.Transform.Position, false);
    Vector3? IGameActorPlacement.PlayerPosition => GetPosition(0);
    bool IGameActorPlacement.KeepsActors => ShowsAll;
    bool IGameActorPlacement.IsWatched(Vector3 at, float margin) => Watches?.Invoke(at, margin) == true;
    bool IGameActorPlacement.HasStandInModel(PreActor actor) => StandInModel?.Invoke(actor) == true;
}
