using System.Numerics;
using MSysROMSharp.Banc;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Game.Actors;
using MSysEngineSharp.Maps;

namespace MSysEngineSharp.Game.Maps;

public sealed partial class BancLoadMgr
{
    // ---- chasms ----

    private const ulong LowTops = 0x20000002000, NeverSeen = 0x60800000;        // 13 and 41; 23, 29 and 30
    // 0x710195c0d0, 0x710195c150, 0x7101956330, 0x71019563c0: how steep and how wide the view into each is, how wide it is itself, and from where on the sky does not matter any more
    private static float Slope(int i) => i switch { 1 or 14 or 22 => 1, 9 or 10 or 37 => 6, 11 => 8, 13 or 41 => 0.55f, 35 => 0.7f, _ => 3 };
    private static float View(int i) => i switch { 3 => 200, 13 => 250, 15 or 31 or 33 or 41 => 150, 35 => 120, _ => 100 };
    private static float Width(int i) => i switch { 3 => 120, 11 or 28 or 31 or 36 or 38 => 60, 13 => 200, 20 => 20, 25 => 50, 32 or 34 => 35, 35 => 40, 41 => 150, _ => 30 };
    private static float Floor(int i, float bottom) => i switch
    {
        1 or 5 or 38 => -150, 2 => -400, 3 => -80, 6 => -70, 7 => -170, 11 or 14 or 17 or 33 => -200, 13 or 41 => -100, 15 or 24 => -180, 16 => -300, 21 => -350, 26 => -250, 27 or 35 => -120, 34 => -355, _ => bottom + 30
    };
    private static bool InCone(float d2, float h, float r2, float s2) { if (!(d2 <= r2)) return false; float t = r2 - d2; return h * h < (h <= 0 ? t : s2 * t); }
    // for one that can be seen already: 10 m more
    private static bool StaysSeen(int i, float d2, float up, float down, float width) => InCone(d2, up, (View(i) + 10) * (View(i) + 10), Slope(i) * Slope(i)) || d2 < (width + 10) * (width + 10) && up < 10 && down > -10;

    private void StepHoles(BancScene s, Vector3 at, Vector3 by, bool paused)
    {
        var holes = s.DeepHoles; ulong seen = Maps.VisibleHoles; byte layer = Maps.Layer;
        for (int i = 0; i < holes.Count; i++)
        {
            var p = holes[i]; float x = at.X - p.Position.X, z = at.Z - p.Position.Z, d2 = x * x + z * z; ulong bit = 1UL << (i & 63);
            if (i < 0x29) { bool has = (HoleBodies & bit) != 0; if (!has && d2 < 250000) { HoleBodies |= bit; World.SetCollision("DeepHole", p.BaseName, true); } else if (has && d2 >= 302500) { HoleBodies &= ~bit; World.SetCollision("DeepHole", p.BaseName, false); } }
            if (i < 0x2a && (NeverSeen & bit) != 0) continue; bool see = false;
            if (layer <= 7 && !paused)
            {
                float up = by.Y - (i < 0x2a && (LowTops & bit) != 0 ? p.LoadMax.Y + -200 : p.LoadMax.Y), down = by.Y - p.LoadMin.Y, w = Width(i);
                see = (seen & bit) != 0 ? StaysSeen(i, d2, up, down, w) : InCone(d2, up, View(i) * View(i), i == 35 ? 0.49f : Slope(i) * Slope(i)) || d2 < w * w && up < 0 && down > 0;
                if (see && i < 0x29 && layer is >= 3 and <= 7) Set(MapFlags.SeesDepths, by.Y > MathF.Min(Floor(i, p.LoadMin.Y), s.MinusLoadHeight));
            }
            if (see) seen |= bit; else seen &= ~bit;
        }
        if (holes.Count >= 14)
        {
            var p = holes[13]; float x = at.X - p.Position.X, z = at.Z - p.Position.Z, d2 = x * x + z * z, up = by.Y - (p.LoadMax.Y + -200), down = by.Y - p.LoadMin.Y; const ulong bit = 1UL << 41;
            bool see = layer < 8 && !paused && ((seen & bit) != 0 ? StaysSeen(41, d2, up, down, 150) : InCone(d2, up, 22500, 0.3025f) || d2 < 22500 && up < 0 && down > 0); if (see) seen |= bit; else seen &= ~bit;
        }
        Maps.VisibleHoles = seen; StepBundles(holes.Count, at, paused);

        int now = CurrentHole; if (now < 0 || !Inside(holes[now < holes.Count ? now : 0]))
        {
            int next = -1; for (int i = 0; i < holes.Count && next < 0; i++) if (i != now && i is not (0x17 or 0x1e) && (HoleBodies >> (i & 63) & 1) != 0 && Inside(holes[i])) next = i;
            CurrentHole = now = next; Maps.CurrentHole = now < 0 ? null : (holes[now].Min, holes[now].Max);
        }
        if (layer == 8 && now >= 0) { if (Is(MapFlags.FreeInDepths) && now != 0x1d) Set(MapFlags.HoldsLayer); Set(MapFlags.FreeInDepths, false); }
        else { if (now < 0) Set(MapFlags.HoldsLayer, false); Set(MapFlags.FreeInDepths, layer == 8); }
        if (layer is < 1 or > 7) Set(MapFlags.SeesDepths, false);
        if (layer == 8) { if (now < 0 || now == 0x1d) { if (Is(MapFlags.HasMist)) EndMist(); } else if (!Is(MapFlags.HasMist) && ShowMist(s, now)) { _mist = 20; FadeMist(1); Set(MapFlags.HasMist); } }
        // +0xf03c: it comes and goes within 20 frames
        if (Is(MapFlags.HasMist)) { float a = _mist < 20 ? _mist / 20f : 1; _mist = Math.Min(20, _mist + 1); FadeMist(a); World.SetChasmAlpha(a); }
        else if (_hasMistEffect && World.IsMistAlive)
        {
            if (_mist == 0) EndMist(); else { float a = _mist / 20f; FadeMist(a); World.SetChasmAlpha(a); _mist--; }
        }
        // the chasm below the castle has no such effect: it depends on how deep the player is
        if (now == 0x1d && by.Y > -200 && by.Y < 165 && (layer != 0 || (1304 - by.X) * (1304 - by.X) + (2380 - by.Z) * (2380 - by.Z) < 900)) World.SetChasmAlpha(MathF.Min((165 - by.Y) / 10, 1));
        bool Inside(BancPlacemark p) => p.Min.X <= by.X && by.X <= p.Max.X && p.Min.Y <= by.Y && by.Y <= p.Max.Y && p.Min.Z <= by.Z && by.Z <= p.Max.Z;
    }

    private bool ShowMist(BancScene s, int hole) { var p = s.DeepHoles[hole]; bool shows = World.ShowMist(p.Position with { Y = MistHeight(hole, p.LoadMax.Y) }); _hasMistEffect |= shows; return shows; }
    // setHideUnloadEffectAlpha (0x7101955dec): from above the camera would see that it is flat
    private void FadeMist(float alpha)
    {
        if (CurrentHole >= 0 && World.CameraHeight is { } y && _scene!.DeepHoles is { Count: > 0 } holes && y > MistHeight(CurrentHole, MSysEngineSharp.Frame.Fz.Add(holes[CurrentHole < holes.Count ? CurrentHole : 0].LoadMax.Y, -3))) alpha = 0;
        World.SetMistAlpha(alpha);
    }
    /// <summary>onHideUnloadForChasmEffectEnd (0x71019563fc).</summary>
    private void EndMist() { World.EndMist(); _hasMistEffect = false; _mist = 0; Set(MapFlags.HasMist | MapFlags.SeesInside, false); }
    private bool _hasMistEffect;
    // GetHideUnloadEffectHeight (0x7101956480)
    private static float MistHeight(int i, float top) => i switch
    {
        1 or 14 => top + -10 + -30, 22 => top + -10 + -25, 35 => top + -10 + -10, 3 or 5 => 170, 11 => 270, 13 or 41 => 120, 25 => 140, 26 => 250, 28 => 260, 32 => 280, 36 => 290, 37 => 145, 38 => 100, _ => top + -10
    };

    // ---- from one field to the other ----

    // Gives whether everything that belongs to the field is loaded
    private bool StepLayer(BancScene s, Vector3 at, bool below, bool wants, bool holds)
    {
        switch (Layer)
        {
            case MapLayer.Main:
                if (wants && !holds)
                {
                    Set(MapFlags.HoldsLayer, false);
                    if (!Is(MapFlags.HasMist) && CurrentHole >= 0 && CurrentHole != 0x1d && ShowMist(s, CurrentHole)) { FadeMist(0); Set(MapFlags.HasMist); return false; }
                    if (Is(MapFlags.SeesInside) && !below) return false;
                    Leave(); LoadFixed(false, false, at, FixedLoad.NearFirst); LoadAround(at, false); Layer = MapLayer.LeavesMain; Change(true); return false;
                }
                if (!Is(MapFlags.StaticsLoaded) && IsFixedLoaded(true)) { Set(MapFlags.StaticsLoaded); World.LoadRoads(); }
                if (!wants) Set(MapFlags.HoldsLayer, false); Set(MapFlags.HasMist, false); return true;
            case MapLayer.LeavesMain: if (UnloadActors(true)) Layer = MapLayer.UnloadsMain; return false;
            case MapLayer.UnloadsMain: if (UnloadMaps(true)) { Set(MapFlags.StaticsLoaded, false); Layer = MapLayer.WaitsForMain; } return false;
            case MapLayer.WaitsForMain: if (_banc.IsUnloadDone) { Set(MapFlags.IsFreeing, false); Layer = MapLayer.FreesMain; } return false;
            case MapLayer.LoadsDepths: if (!wants) { Leave(); ResetSkies(); Layer = MapLayer.LeavesDepths; return false; } if (BeginSearch(at, false)) { Set(MapFlags.IsLoadingFixed, false); Layer = MapLayer.SearchesDepths; World.IsTerrainLoaded(at, false); } return false;
            case MapLayer.SearchesDepths: if (Around?.State == 6) { Layer = MapLayer.FillsDepths; _good = 0; } return false;
            case MapLayer.FillsDepths:
                if (!wants) { Leave(); ResetSkies(); Layer = MapLayer.LeavesDepths; return false; }
                if (!AreActorsLoaded(false) | !World.IsTerrainLoaded(at, false)) _good = 0; else if (++_good > 4) { ResetSkies(); LoadFixed(false, false, null, FixedLoad.Rest); World.HasNoCollision = false; Layer = MapLayer.Depths; _good = 0; Change(false); } return false;
            case MapLayer.Depths: if (!wants || holds) { Leave(); Layer = MapLayer.LeavesDepths; Change(true); return false; } return LoadAround(at, false);
            case MapLayer.LeavesDepths: if (UnloadActors(false)) Layer = MapLayer.UnloadsDepths; return false;
            case MapLayer.UnloadsDepths: if (UnloadMaps(false)) { Set(MapFlags.StaticsLoaded, false); Layer = MapLayer.WaitsForDepths; } return false;
            case MapLayer.WaitsForDepths: if (_banc.IsUnloadDone) { Set(MapFlags.IsFreeing, false); Layer = MapLayer.FreesDepths; } return false;
            case MapLayer.LoadsMain: if (BeginSearch(at, true)) { Layer = MapLayer.SearchesMain; World.IsTerrainLoaded(at, true); World.IsTerrainStable(ByOr(at)); } return false;
            case MapLayer.SearchesMain: if (Around?.State == 6) { Layer = MapLayer.FillsMain; _good = 0; } World.IsTerrainLoaded(at, true); World.IsTerrainStable(ByOr(at)); return false;
            case MapLayer.FillsMain:
                if (!AreActorsLoaded(true) | !World.IsTerrainStable(ByOr(at)) | !World.IsTerrainLoaded(at, true)) _good = 0; else if (++_good > 4) { Layer = MapLayer.Main; _good = 0; Set(MapFlags.HasMist, false); Change(false); } return false;
            default: return false;
        }
    }
    private Vector3 ByOr(Vector3 at) => float.IsNaN(BasePosition.X) ? at : BasePosition;
    private void Change(bool on) { World.SetChanging(on); Set(MapFlags.IsChanging, on); }

    // All maps that stay are there, and the four squares: what is around the player is looked for
    private bool BeginSearch(Vector3 at, bool main)
    {
        if (!Is(MapFlags.StaticsLoaded) && IsFixedLoaded(main)) Set(MapFlags.StaticsLoaded);
        if (!LoadAround(at, main) || !Is(MapFlags.StaticsLoaded)) return false; Around?.ResetState(); return Around?.SearchAround(true) == true;
    }
    // onStartBancEntityLoad (0x7101956764)
    private void Leave()
    {
        Around?.Forbid(true); _actors.PreActors.Forbid(true); World.HasNoCollision = false; _actors.Processes.Requests.CancelMap(); Set(MapFlags.IsUnloading); if (Forest is >= 0 and < 3) { World.ReleaseForest(); Forest = ~Forest; } foreach (var k in _skies) k.Forget(); ForgetDungeons();
    }
    private void ResetSkies() { foreach (var k in _skies) { k.Unit?.Clear(true); k.Unit = null; if (Alive(k.Actor) is { } a) { World.Delete(a); k.Actor = null; } k.Forget(); } World.DeleteKept(); }
    // isUnloadFinished (0x7100b12a10)
    private bool IsUnloadFinished()
    {
        if (!_banc.IsUnloadDone) return false; if (Around is { } p) p.Flags |= PlacementFlags.CollectWanted; _actors.PreActors.Forbid(false); Around?.Forbid(false); Set(MapFlags.IsUnloading, false); return true;
    }
    // what is still to be made or deleted. The checker makes it up
    internal Func<(int? Highest, int Waiting, bool Creates, bool Deletes)>? WorkForCheck;
    private (int? Highest, int Waiting, bool Creates, bool Deletes) Work { get { if (WorkForCheck != null) return WorkForCheck(); var p = _actors.Processes; return (p.Requests.HighestPriority, p.Requests.WaitingCount, p.IsCreating, p.IsDeleting); } }
    // isFinishedLoadingActors (0x7101956cc4)
    private bool AreActorsLoaded(bool main)
    {
        // on the way down through some chasms it does not wait for forest and graphics
        var r = Work; bool done = main ? r.Waiting < 1 && !r.Creates : r.Highest is { } p ? p < -1 : r.Waiting < 1; if (!main && (Maps.VisibleHoles & 0x2a00002600) != 0) return done;
        return (!main || World.AreModelsReady) & (Forest is < 0 or > 2 || World.IsForestLoaded(Forest)) & World.AreGraphicsReady & done;
    }

    // unloadBanc (0x7101956a3c), and what the thread does then (0x710195d708)
    private bool UnloadMaps(bool down)
    {
        if (Work.Deletes) return false; if (Forest < 0) { if (!World.IsForestGone(~Forest)) return false; Forest = 3; }
        DropBodies(down); Forest = down ? 1 : 0; World.LoadForest(Forest);
        if (!_banc.RequestUnload(() => { _banc.DestroyOwn(Goes); _banc.DestroyShared(0, Goes); if (!down) _banc.DestroyShared(2); })) return false; Set(MapFlags.IsFreeing); return true;
        // the squares of the field that the player goes to are there already
        bool Goes(BancEntity e) => e.State != MapState.Unloading && (Maps.GetFlag(e.Index).Value & 0x2fe) != (down ? 0x202u : 2);
    }

    // unloadCastleAndCaveStaticCompounds (0x7101957f9c)
    private void DropBodies(bool down)
    {
        if (!down || _scene is not { } s) return;
        for (int i = 0; i < s.Skies.Count; i++) if ((SkyBodies[i >> 6] >> (i & 63) & 1) != 0) World.SetCollision(SkyKind(s.Skies[i]), s.Skies[i].BaseName, false);
        for (int i = 0; i < Math.Min(s.Caves.Count, 0x100); i++) if ((CaveBits[i >> 5] >> (i & 31) & 1) != 0) World.SetCollision("Cave", s.Caves[i].BaseName, false);
        Array.Clear(SkyBodies); Array.Clear(CaveBits); Array.Clear(_pending);
    }
    private static string SkyKind(BancPlacemark p) => (p.Flags & BancPlacemarkFlags.Castle) != 0 ? "Castle" : "Sky";

    // unloadActors (0x710195690c). True: nothing is being made any more
    private bool UnloadActors(bool down)
    {
        bool creates = Work.Creates;
        foreach (var a in _actors.Processes.All.OfType<ActorBase>().ToArray()) if (a.State is >= Processes.ProcessState.Initialized and <= Processes.ProcessState.Sleep && !a.Has(Processes.ProcessFlags.Delete)) Leave(a, down);
        return !creates && Around?.IsFinished != false && _actors.PreActors.IsFinishedTurnToActor;
    }
    // 0x710195d2d4
    private void Leave(ActorBase a, bool down)
    {
        var what = Judge(a, down); if (what == LayerAction.Stays) return; var p = a.PreActor!; bool dynamic = p.Has(PreActorFlags.IsDynamic);
        switch (what)
        {
            case LayerAction.TakesOver: if (dynamic || a.PushStateRequest((Processes.ProcessFlags)(1u << 31))) return; break;
            case LayerAction.GoesOn: if (dynamic || (down ? a.PushStateRequest((Processes.ProcessFlags)(1u << 29)) : PreActorMgr.CanTurnDynamic(p) && a.PushStateRequest((Processes.ProcessFlags)(1u << 30)))) return; break;
            case LayerAction.Goes: if (down && (dynamic || Has(a, 128) && a.PushStateRequest((Processes.ProcessFlags)(1u << 29)))) { a.ActorFlags |= ActorFlags.KeptAsleep; a.RequestSleep(0); return; } break;
        }
        a.RequestDelete(6);
    }
    private enum LayerAction { Goes, Stays, GoesOn, TakesOver }
    private static bool Has(ActorBase a, int slot) => a.GetComponent(slot) != null;

    // GetActorUnloadAction (0x7101958704)
    private LayerAction Judge(ActorBase a, bool down)
    {
        if (a.PreActor is not { } p || p.Has(PreActorFlags.KeepsActor) || Maps.GetFlag(p).Kind == PlacementFlag.DeepHole || ((uint)p.Judge >> 17 & 1) != 0) return LayerAction.Stays;
        var rule = World.GetRule(a); if ((rule & LayerRule.Stays) != 0) return LayerAction.Stays; if ((rule & LayerRule.IsGolemWeapon) != 0) return LayerAction.TakesOver;
        var g = a as GameActor; bool offUp = g != null && (g.GameFlags & GameActorFlags.UnloadsGoingUp) != 0, offDown = g?.UnloadsGoingDown == true; if (down ? offDown : offUp) return LayerAction.Goes;
        if ((rule & LayerRule.IsShot) != 0) return LayerAction.Stays; if ((rule & (LayerRule.IsHeld | LayerRule.IsEquipment)) != 0) return LayerAction.GoesOn;
        if (Has(a, 146) && p.Has(PreActorFlags.IsDynamic)) return LayerAction.Stays; if ((rule & LayerRule.IsHorse) != 0 || Has(a, 54) || (rule & LayerRule.IsFollower) != 0) return LayerAction.GoesOn;
        if (((uint)p.Judge >> 14 & 1) != 0) return LayerAction.Goes; if (down ? offUp : offDown) return LayerAction.Stays; if (((uint)p.Judge >> 13 & 1) != 0) return LayerAction.GoesOn;
        var at = a.Transform.Position; bool near = !float.IsNaN(BasePosition.X);
        if (near && !float.IsNaN(at.X)) { float x = at.X - BasePosition.X, y = at.Y - BasePosition.Y, z = at.Z - BasePosition.Z; if (x * x + y * y + z * z > 100) return LayerAction.Goes; }
        return Has(a, 43) || _actors.Infos?.HasTag(p.Info.Name, "TreasureBox") == true || near && a.IsAwayFromHome ? LayerAction.Goes : LayerAction.GoesOn;
    }
}
