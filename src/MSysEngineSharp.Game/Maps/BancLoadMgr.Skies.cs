using System.Numerics;
using MSysROMSharp.Banc;
using MSysROMSharp.Hashing;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Game.Actors;
using MSysEngineSharp.Processes;

namespace MSysEngineSharp.Game.Maps;

public sealed partial class BancLoadMgr
{
    private sealed record LargeSky(float X, float Z, float MinY, float Half, bool OnlyAbove);
    private readonly Dictionary<int, LargeSky> _large = []; private SkyMap[] _skies = [];
    /// <summary>What there is for each of the skies: the model that stands for it from far away.</summary>
    public IReadOnlyList<SkyMap> Skies => _skies;

    /// <summary>+0xc7e0 of the exe's, 0x58 bytes for each sky.</summary>
    public sealed class SkyMap
    {
        internal SkyMap(BancPlacemark p, bool onlyLarge) { Placemark = p; State = new() { HasPartners = (p.Flags & BancPlacemarkFlags.Castle) != 0, OnlyLarge = onlyLarge }; }
        public BancPlacemark Placemark { get; } public PlacementMaps.Sky State { get; }
        /// <summary>+0x54 of the placemark: from how far away that actor is drawn, squared.</summary>
        public float DrawDistance { get; internal init; }
        /// <summary>+0xc830: it is far away, and one actor stands for it. State.IsLoaded says that this one is there, or that it is not needed.</summary>
        public bool IsFar { get; internal set; } = true;
        /// <summary>+0xc832: the actor could not be made.</summary>
        public bool Failed { get; internal set; }
        /// <summary>+0xc808: the PreActors that are part of what that actor stands for. There is room for 128.</summary>
        public List<PreActor> Merged { get; } = [];
        internal ProcessHandle? Unit; internal BaseProc? Actor; internal bool HasModel; internal Vector3? FadesAt; internal float Waited;
        internal void Forget() { HasModel = false; Merged.Clear(); FadesAt = null; Waited = 0; IsFar = true; State.IsLoaded = false; Failed = false; }
    }

    // initializeOutputPlacemarks (0x7100ed39c0): the islands that count as places where only the sky is of interest
    private bool IsLarge(BancPlacemark p, int index)
    {
        float x = p.Max.X - p.Min.X, z = p.Max.Z - p.Min.Z, d = MathF.Sqrt(x * x + z * z); uint name = Murmur3.Hash(p.BaseName);
        if ((p.Flags & BancPlacemarkFlags.Small) != 0 || d <= 400 || p.Min.Y <= 500 || name == 0x34940aa || index > 0xff) return false;
        bool above = name is 0x4d4cd644 or 0x89fe3dee or 0x8290535d; _large[index] = new((p.Min.X + p.Max.X) * 0.5f, (p.Min.Z + p.Max.Z) * 0.5f, name == 0x8290535d ? p.Min.Y + 25 : p.Min.Y, d * 0.5f, above); return true;
    }

    private bool StepSkies(BancScene s, Vector3 at)
    {
        if (s.Skies.Count == 0) return true;
        if (World.HidesSkies is { } h) Set(MapFlags.HidesSkies, h); bool hides = Is(MapFlags.HidesSkies), more = Is(MapFlags.ExtendsSky), above = false; var here = new List<int>(); var small = new List<(float D, int I)>(); var bodies = new ulong[2]; float best = float.MaxValue, now = float.MaxValue; int nearest = -1;
        for (int i = 0; i < s.Skies.Count; i++)
        {
            var p = s.Skies[i]; if (p.Radius == 0) continue; bool isSmall = (p.Flags & BancPlacemarkFlags.Small) != 0, had = i == CurrentSky || i == SmallSkies.First || i == SmallSkies.Second; float d = float.MaxValue;
            if (p.LoadMin.Y - (had ? more ? 1000 : 500 : more ? 950 : 450) <= at.Y)
            {
                float cx = (p.LoadMin.X + p.LoadMax.X) * 0.5f - at.X, cz = (p.LoadMin.Z + p.LoadMax.Z) * 0.5f - at.Z, wx = p.LoadMax.X - p.LoadMin.X, wz = p.LoadMax.Z - p.LoadMin.Z, round = MathF.Sqrt(cx * cx + cz * cz) + MathF.Sqrt(wx * wx + wz * wz) * -0.5f;
                if (round <= 0) round = 0; d = round; if ((p.Flags & BancPlacemarkFlags.Special20) == 0) { float x = at.X - Between(at.X, p.LoadMin.X, p.LoadMax.X), z = at.Z - Between(at.Z, p.LoadMin.Z, p.LoadMax.Z); d = MathF.Sqrt(x * x + z * z); }
                if (round <= 0 && p.LoadMin.Y <= at.Y) above = true;
                if (!isSmall) { if (d <= 0 && here.Count < 16) here.Add(i); } else if (d < 500) Insert(small, (had ? -50 : 0) + d, i, 16);
            }
            if (!isSmall)
            {
                float limit = (i == 0x1d ? Math.Clamp((at.Y - 1200) / 200 * 700 + 300, 300, 1000) : (p.Flags & BancPlacemarkFlags.Castle) != 0 ? 250 : 1000) + (i == CurrentSky ? 100 : 0);
                if (d < limit && d < best) { best = d; nearest = i; } if (i == CurrentSky) now = d;
            }
            if ((p.Flags & BancPlacemarkFlags.Special40) == 0 && i < 0x80 && d < 250) bodies[i >> 6] |= 1UL << (i & 63);
        }
        SetAbove(above); int chosen = ChooseSky(s, at, here, hides, nearest, best, now); if (Is(MapFlags.HoldsBack) && chosen >= 0 && (s.Skies[chosen].Flags & BancPlacemarkFlags.Urgent) != 0) chosen = -1;
        int one = Small(0), two = Small(1); bool all = true;
        for (int i = 0; i < s.Skies.Count; i++)
        {
            var f = s.DynamicFile(s.Skies[i]);
            if (i != chosen && i != one && i != two) { if (i == CurrentSky || i == SmallSkies.First || i == SmallSkies.Second || IsPending(f.Entity)) Drop(f.Entity); continue; }
            if (i < 0x80) bodies[i >> 6] |= 1UL << (i & 63); var e = _banc[f.Entity]; var flags = s.Skies[i].Flags; if (e.IsBusy) { all = false; continue; } if (e.IsLoaded) continue;
            _banc.Request(f.Entity, f.Path, (flags & BancPlacemarkFlags.Urgent) != 0 ? 2 : (flags & BancPlacemarkFlags.Small) != 0 ? 4 : 3); all = false;
        }
        SetPrevious(s, at, chosen); CurrentSky = chosen; SmallSkies = (one, two);
        for (int i = 0; i < Math.Min(s.Skies.Count, 0x80); i++) { ulong bit = 1UL << (i & 63); if (((bodies[i >> 6] ^ SkyBodies[i >> 6]) & bit) != 0) World.SetCollision(SkyKind(s.Skies[i]), s.Skies[i].BaseName, (bodies[i >> 6] & bit) != 0); }
        bodies.CopyTo(SkyBodies, 0); JudgeLarge(at); for (int i = 0; i < _skies.Length; i++) StepFar(s, i, at); return all;

        int Small(int n) => small.Count > n && (!hides || small[n].D <= 0) ? small[n].I : -1;
        void SetAbove(bool on) { if (Is(MapFlags.SkyFirst) == on) return; Set(MapFlags.SkyFirst, on); _actors.Processes.Requests.Update(); }
        static float Between(float v, float min, float max) => min <= v ? v <= max ? v : max : min;
    }
    // by distance, then by number. The last one goes if there is no room
    private static void Insert(List<(float D, int I)> to, float d, int i, int room) { int n = to.FindIndex(e => e.D > d || e.D == d && e.I >= i); if (n < 0) n = to.Count; if (n >= room) return; if (to.Count >= room) to.RemoveAt(to.Count - 1); to.Insert(n, (d, i)); }

    // Which of the large ones it is. here: those that the player is over, under or in
    private int ChooseSky(BancScene s, Vector3 at, List<int> here, bool hides, int nearest, float best, float now)
    {
        if (here.Count == 0) return hides ? -1 : now + -20 <= best ? best == float.MaxValue ? -1 : CurrentSky : nearest; if (here.Count == 1) return here[0];
        ulong off = 0; float least = float.MaxValue; int chosen = -1;
        for (int n = 0; n < here.Count; n++)
        {
            var p = s.Skies[here[n]]; float v; if (at.Y < p.LoadMin.Y) { v = p.LoadMin.Y - at.Y; off |= 1UL << n; } else { float up = at.Y - p.LoadMax.Y, down = p.LoadMin.Y - at.Y; if (p.LoadMax.Y < at.Y) { v = up; off |= 1UL << n; } else v = down <= up ? up : down; }
            if (here[n] == CurrentSky) v += -20; if (v < least) { least = v; chosen = here[n]; }
        }
        if (here.Count - BitOperations.PopCount(off) <= 1) return chosen;
        // one that has another one inside does not count, unless both have a priority
        for (int n = 0; n < here.Count; n++) { var p = s.Skies[here[n]]; if (here.Any(o => o != here[n] && !(p.Priority != 0 && s.Skies[o].Priority != 0) && Relate(p, s.Skies[o]) == 2)) off |= 1UL << n; }
        int priority = -1; if (here.Count - BitOperations.PopCount(off) >= 2) for (int n = 0; n < here.Count; n++) if ((off >> n & 1) == 0) priority = Math.Max(priority, s.Skies[here[n]].Priority);
        chosen = CurrentSky; least = float.MaxValue;
        for (int n = 0; n < here.Count; n++)
        {
            var p = s.Skies[here[n]]; if ((off >> n & 1) != 0 || priority >= 0 && p.Priority < priority) continue; if (here[n] == CurrentSky) return CurrentSky;
            float x = at.X - p.Position.X, y = at.Y - p.Position.Y, z = at.Z - p.Position.Z, d = MathF.Sqrt(x * x + y * y + z * z); if (d < least) { least = d; chosen = here[n]; }
        }
        return chosen;
    }
    // 0x7101957010. 0: apart. 1: they overlap. 2: b is in a. 3: a is in b
    private static int Relate(BancPlacemark a, BancPlacemark b)
    {
        Vector3 a0 = a.LoadMin, a1 = a.LoadMax, b0 = b.LoadMin, b1 = b.LoadMax; if (!(b0.Y <= a1.Y && a0.Y <= b1.Y && a0.X <= b1.X && b0.X <= a1.X && a0.Z <= b1.Z && b0.Z <= a1.Z)) return 0;
        return Inside(b0, b1, a0, a1) ? 2 : Inside(a0, a1, b0, b1) ? 3 : 1; static bool Inside(Vector3 i0, Vector3 i1, Vector3 o0, Vector3 o1) => o0.X < i0.X && i1.X < o1.X && o0.Z < i0.Z && i1.Z < o1.Z && o0.Y < i0.Y && i1.Y < o1.Y;
    }

    private void SetPrevious(BancScene s, Vector3 at, int chosen)
    {
        int old = CurrentSky;
        if (old == chosen) { if (chosen == -1 && PreviousSky >= 0 && !(_large.ContainsKey(PreviousSky) && IsStillThere(s.Skies[PreviousSky], PreviousSky, at))) PreviousSky = -1; return; }
        if (chosen == -1 && old >= 0) { PreviousSky = _large.ContainsKey(old) ? old : -1; Set(MapFlags.PrefersPrevious, false); return; }
        PreviousSky = old; bool prefers = false;
        if (chosen >= 0 && old >= 0) { var a = s.Skies[chosen]; var b = s.Skies[old]; prefers = Relate(a, b) switch { 1 => a.Priority < b.Priority, 2 => a.Priority == 0 || b.Priority == 0 || a.Priority < b.Priority, _ => false }; }
        Set(MapFlags.PrefersPrevious, prefers);
    }
    // OutputPlacemark::isWithin (0x7100c11f58)
    private static bool IsStillThere(BancPlacemark p, int index, Vector3 at)
    {
        float w = p.Max.X - p.Min.X, l = p.Max.Z - p.Min.Z, d = MathF.Sqrt(w * w + l * l); if (at.Y <= p.Min.Y + -200 - Margin(index, at.X, at.Z)) return false;
        float r = d * 0.5f + 100 + 100, x = at.X - (p.Min.X + p.Max.X) * 0.5f, z = at.Z - (p.Min.Z + p.Max.Z) * 0.5f; return x * x + z * z < r * r;
    }
    // 0x7101958470: how far below an island it still counts
    private static float Margin(int index, float x, float z)
    {
        return index switch
        {
            1 or 2 or 0xb or 0xf or 0x27 or 0x2b or 0x3f or 0x40 => 250, 6 or 0x18 or 0x3d => 600, 0x1d => 500, 0x1e => Near(600, 3500, 360000) ? 200 : 100, 0x32 => 350, 0x36 => Near(3760, -1700, 122500) ? 500 : 220,
            0x31 => Near(1850, 2890, 160000) || Near(3350, 2500, 4900) ? 30 : Near(2950, 2300, 90000) || Near(2855, 3425, 48400) ? 200 : 90, 0x38 => Near(3315, -495, 62500) ? 500 : Near(3000, -1150, 360000) ? 430 : 250, _ => 100,
        };
        bool Near(float cx, float cz, float r2) => (x + -cx) * (x + -cx) + (z + -cz) * (z + -cz) < r2;
    }

    // Bits 15 and 16
    private void JudgeLarge(Vector3 at)
    {
        bool only = Is(MapFlags.OnlySky), all = Is(MapFlags.AllSkies);
        if (!_large.TryGetValue(CurrentSky, out var l)) { if (only) SearchAgain(); Set(MapFlags.OnlySky, false); return; }
        float x = at.X - l.X, z = at.Z - l.Z, d = x * x + z * z, r = (only ? 100 : 0) + l.Half;
        if (!l.OnlyAbove) { Set(MapFlags.OnlySky, !(at.Y < l.MinY - (only ? 200 : 0)) && !(r * r < d)); Set(MapFlags.AllSkies, false); }
        else { bool within = d <= r * r; Set(MapFlags.OnlySky, within && l.MinY <= at.Y); Set(MapFlags.AllSkies, within && !(l.MinY <= at.Y) && l.MinY + -200 <= at.Y); }
        if (only != Is(MapFlags.OnlySky) || all != Is(MapFlags.AllSkies)) SearchAgain();
    }

    // ---- what stands for an island from far away ----

    private void StepFar(BancScene s, int i, Vector3 at)
    {
        var k = _skies[i]; var p = k.Placemark; bool special = CurrentSky >= 0 && (s.Skies[CurrentSky].Flags & BancPlacemarkFlags.Special10) != 0, hides = Is(MapFlags.HidesSkies), was = k.IsFar;
        float margin = (p.Flags & BancPlacemarkFlags.Special10) != 0 ? was ? 0 : 100 : (p.Flags & BancPlacemarkFlags.Castle) != 0 ? was ? 250 : 350 : special ? was ? 550 : 650 : was ? 1000 : 1100, below = Is(MapFlags.ExtendsSky) ? was ? 950 : 1000 : was ? 450 : 500;
        bool isOne = p.Radius <= 0 || i == CurrentSky || i == SmallSkies.First || i == SmallSkies.Second;
        k.IsFar = !(isOne || !hides && Within(at.X, p.Min.X - margin, margin + p.Max.X) && Within(at.Z, p.Min.Z - margin, margin + p.Max.Z) && p.Min.Y - below <= at.Y);
        if (!k.IsFar) { ComeNear(k, at); return; }
        k.FadesAt = null;
        if (hides) { if (Alive(k.Actor) is { } gone) { k.Actor = null; World.FadeOut(gone); } Release(k); Hold(k, true); k.State.IsLoaded = false; return; }
        if (Alive(k.Actor) == null)
        {
            if (k.Unit is not { Unit.Status: UnitStatus.Success } unit)
            {
                if ((k.Unit?.Unit is null or { Status: UnitStatus.Free }) && !k.Failed && p.FarActorPath.Length > 0)
                {
                    if (k.Unit?.Unit == null) k.Unit = new(_actors.Processes); var r = World.RequestFarActor(p, k.Unit);
                    if ((int)r > 1 && r != ActorCreateResult.NoMemory) k.Failed = true;
                }
                Hold(k, false); k.State.IsLoaded = true; return;
            }
            if (unit.Acquire(false) is { } got) k.Actor = got; k.Unit = null; if (Alive(k.Actor) is { } made) k.HasModel = World.HasModel(made);
        }
        Hold(k, true); k.State.IsLoaded = false;
        static bool Within(float v, float a, float b) { if (b <= a) (a, b) = (b, a); return a <= v && v <= b; }
    }
    /// <summary>ExecuteSetSkyVisible (0x7101dc8ed4), for an event: these islands (Murmur3 of their names, +0xed38 and +0xed3c) are not drawn from far away. 0: none. Without a name it is <see cref="MapFlags.HidesFarSkies"/>.</summary>
    public (uint First, uint Second) HiddenSkies { get; set; }
    /// <summary>The same without a name: no island is drawn from far away.</summary>
    public bool HidesFarSkies { get => Is(MapFlags.HidesFarSkies); set => Set(MapFlags.HidesFarSkies, value); }
    private readonly List<ActorBase> _drawn = [];
    /// <summary>The far models that <see cref="Update"/> has given to the graphics in this frame.</summary>
    public IReadOnlyList<ActorBase> DrawnFarSkies => _drawn;
    // the end of update (0x7100b122a4)
    private void DrawFarSkies(BancScene s)
    {
        _drawn.Clear(); if (World.IsDrawingPaused || Is(MapFlags.HidesSkies | MapFlags.HidesFarSkies)) return; var at = World.Position; bool shown = World.FindBool(0xf08c3ce0) != false;
        foreach (var k in _skies)
        {
            if (Alive(k.Actor) is not { } a || !k.HasModel) continue; var p = k.Placemark; uint name = Murmur3.Hash(p.BaseName);
            if ((HiddenSkies.First != 0 || !shown) && (name == HiddenSkies.First || name == HiddenSkies.Second || !shown && name == 0x34940aa)) continue;
            if ((p.Flags & BancPlacemarkFlags.Castle) == 0 && at is { } v) { float x = p.Position.X - v.X, z = p.Position.Z - v.Z; if (x * x + z * z > k.DrawDistance) continue; }
            if (World.DrawFarSky(a)) _drawn.Add(a);
        }
    }
    private static ActorBase? Alive(BaseProc? p) => p is ActorBase { State: < ProcessState.Delete } a ? a : null;
    private void FadeOut(ActorBase? a) { if (Alive(a) is { } there) World.FadeOut(there); }
    // What is part of it is not there by itself
    private void Hold(SkyMap k, bool fades)
    {
        foreach (var p in k.Merged)
        {
            if (fades && (p.ActorMark & 1) == 0) FadeOut(p.Actor); var old = p.Flags; p.Flags |= PreActorFlags.HeldBack; if ((old & PreActorFlags.OffReasons) == 0) _actors.Disable(p);
        }
    }
    private static void Release(SkyMap k) { k.Unit?.Clear(true); k.Unit = null; k.Failed = false; k.HasModel = false; }

    private void ComeNear(SkyMap k, Vector3 at)
    {
        k.State.IsLoaded = true; bool ready = true, model = false;
        foreach (var p in k.Merged)
        {
            _actors.PreActors.SetAllowed(p); bool marked = (p.ActorMark & 1) != 0;
            if (marked || Alive(p.Actor) is not { } a) { if (p.Actor != null) ready = false; else if (!p.Has(PreActorFlags.ActorFailed) && World.IsPresent(p)) { _actors.PreActors.Remake(p, 0); ready = false; } continue; }
            if (((uint)p.Flags & 0x800783) == 0 && a.State != ProcessState.Calc) { ready = false; continue; } if (!model && World.HasModel(a)) model = true;
        }
        if (k.Merged.Count != 0)
        {
            if (!ready) { k.FadesAt = null; return; }
            if (model && k.HasModel)
            {
                if (k.FadesAt == null) { k.Waited = 0; k.FadesAt = at; } if (!World.IsSkyReady(k.FadesAt.Value) && !((k.Waited += World.FrameTime) > 90)) return;
            }
        }
        if (Alive(k.Actor) is { State: >= ProcessState.Initialized } far) { k.Actor = null; World.FadeOut(far); } Release(k); k.FadesAt = null;
    }

    // ---- caves ----

    private bool StepCaves(BancScene s, Vector3 at, Vector3 by)
    {
        if (s.Caves.Count == 0) return true; var near = new List<(float D, int I)>(); CaveDepth = 0;
        if (!Is(MapFlags.HoldsBack)) for (int i = 0; i < s.Caves.Count; i++)
        {
            var c = s.Caves[i]; if ((c.Flags & BancPlacemarkFlags.Special10) != 0 && !(c.Min.X <= by.X && by.X <= c.Max.X && c.Min.Y <= by.Y && by.Y <= c.Max.Y && c.Min.Z <= by.Z && by.Z <= c.Max.Z)) continue;
            float x = by.X - c.Position.X, y = by.Y - c.Position.Y, z = by.Z - c.Position.Z, v = MathF.Sqrt(x * x + y * y + z * z) - c.Radius - (Has(i) ? 50 : 0); if (v < 500) Insert(near, v, i, 6);
        }
        foreach (var (d, i) in near) { float v = -(d + (Has(i) ? 50 : 0)); if (CaveDepth < v) CaveDepth = v; }
        bool all = true;
        for (int i = 0; i < s.Caves.Count; i++)
        {
            var f = s.DynamicFile(s.Caves[i]);
            if (!near.Any(n => n.I == i)) { if (Has(i)) { CaveBits[i >> 5] &= ~(1u << (i & 31)); Drop(f.Entity); World.SetCollision("Cave", s.Caves[i].BaseName, false); } else if (IsPending(f.Entity)) Drop(f.Entity); continue; }
            bool had = Has(i); if (i < 0x100) CaveBits[i >> 5] |= 1u << (i & 31); var e = _banc[f.Entity]; if (e.IsBusy) all = false; else if (!e.IsLoaded) { _banc.Request(f.Entity, f.Path, 5); all = false; } if (!had) World.SetCollision("Cave", s.Caves[i].BaseName, true);
        }
        return all; bool Has(int i) => i < 0x100 && (CaveBits[i >> 5] >> (i & 31) & 1) != 0;
    }
}
