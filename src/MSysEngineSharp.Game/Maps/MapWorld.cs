using System.Numerics;
using MSysROMSharp.Banc;
using MSysROMSharp;
using MSysROMSharp.FileSystem;
using MSysROMSharp.Param;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Game.Actors;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Processes;

namespace MSysEngineSharp.Game.Maps;

/// <summary>
/// What the loading of the maps asks of the rest of the game. What is not in this library has an answer that lets the loading go on, and is noted as a stand-in.
/// </summary>
public class MapWorld(ActorMgr actors)
{
    protected ActorMgr Actors { get; } = actors; internal ModuleSystem System => Actors.System; private ActorPresenceJudge? Judge => Actors.Placement as ActorPresenceJudge;
    private T Missing<T>(string what, T answer) { System.StandIns.Report("maps: " + what); return answer; }

    /// <summary>The first position of the presence judge: the player. Null: there is none.</summary>
    public virtual Vector3? Position => Judge?.GetPosition(0);
    /// <summary>The pause 0xc67e547e: which chasms can be seen does not count.</summary>
    public virtual bool IsPaused => System.Pause.IsPaused(0xc67e547e);
    /// <summary>A bool of the game data, or an "_Exp" one. False: there is none.</summary>
    public virtual bool GetBool(uint nameHash) => FindBool(nameHash) == true;
    /// <summary>The same. Null: there is none.</summary>
    public virtual bool? FindBool(uint nameHash) => Actors.GameData is { } d ? d.GetBool(nameHash, false) ?? d.GetBool(nameHash, true) : null;
    /// <summary>isPausedGSys (0x7100995af8): nothing is given to the graphics.</summary>
    public virtual bool IsDrawingPaused => System.Pause.IsPaused(0x278b1c12) || System.Pause.IsPaused(0xefcd53e4) || System.Pause.IsPaused(0xe57eb13e);
    /// <summary>GameDataMgr::setBool. One that there is none of is left alone.</summary>
    public virtual void SetBool(uint nameHash, bool value) => Actors.GameData?.SetBool(nameHash, value);
    /// <summary>0x71008d433c: the renderer of the PreActors has its model, with all that belongs to it.</summary>
    public virtual bool IsModelReady(PreActor p) => Missing("the models that stand in for actors", false);
    /// <summary>0x710245ac6c: whether that model is shown at the moment. Null: there is none.</summary>
    public virtual bool? IsModelShown(PreActor p) => Missing("the models that stand in for actors", (bool?)null);
    /// <summary>0x7100b2164c: the player is so near that the model should be there.</summary>
    public virtual bool IsModelWanted(PreActor p) => Judge?.IsModelNear(p) ?? true;
    public virtual int GetInt(uint nameHash) => Judge?.Save?.GetInt(nameHash) ?? 0;
    /// <summary>How many 30ths of a second the frame took.</summary>
    public virtual float FrameTime => System.Time.DeltaFrame;
    /// <summary>SystemCullingMgr: the place that the player is in hides the sky (+0x4c of its state, bit 4, or +0x19, bit 1). Null: there is no such manager.</summary>
    public virtual bool? HidesSkies => null;

    /// <summary>isFinishLoadingTerrain (0x7101956b40).</summary>
    public virtual bool IsTerrainLoaded(Vector3 at, bool main) => Missing("terrain that loads", true);
    /// <summary>IsTerrainSystemStable (0x7101956e08).</summary>
    public virtual bool IsTerrainStable(Vector3 at) => Missing("terrain that loads", true);
    /// <summary>In isFinishedLoadingActors (0x7101956cc4), going up: no model of a PreActor still loads or waits to be put together (PreActorRenderer, 0x7100922e20).</summary>
    public virtual bool AreModelsReady => Missing("models that load", true);
    /// <summary>The same place: the forest is loaded (0x7101959a50). It is only asked if there is one that does not go.</summary>
    /// <param name="forest">As with <see cref="LoadForest"/>.</param>
    public virtual bool IsForestLoaded(int forest) => Missing("the forest of the other field", true);
    /// <summary>The same place: the graphics (0x710462e188, +0x138) have done all that they were given (0x7101957f00), or there is none of that.</summary>
    public virtual bool AreGraphicsReady => Missing("graphics that load", true);
    /// <summary>unloadBanc (0x7101956a3c): the forest that <see cref="ReleaseForest"/> gave up is gone.</summary>
    /// <param name="forest">As with <see cref="LoadForest"/>.</param>
    public virtual bool IsForestGone(int forest) => Missing("the forest of the other field", true);
    /// <summary>CaveModule::setLoadCenter: the ground around a sky island is there. After 90 frames the exe goes on without.</summary>
    public virtual bool IsSkyReady(Vector3 center) => Missing("caves that load", true);

    /// <summary>StaticCompoundBodyMgr (component 9): the collision of chasms, skies and caves, for which there is a file of its own.</summary>
    /// <param name="kind">"DeepHole", "Sky", "Castle" or "Cave".</param><param name="name">Of the map.</param><param name="load">Or it is let go.</param>
    public virtual void SetCollision(string kind, string name, bool load) => Missing("the collision of chasms, skies and caves", 0);
    /// <summary>The same manager, for the questions about it. Null: there is none.</summary>
    public virtual IMapBodies? Bodies => Missing("the collision of chasms, skies and caves", (IMapBodies?)null);
    /// <summary>The three preloaders at +0x130, +0x1428 and +0x27b8: a list of things to load ahead of time is wanted now, or not any more. The exe reads the list, loads what is in it bit by bit on two threads, and keeps it.</summary>
    public virtual void Preload(Bundle bundle, bool load) => Missing("files that are loaded ahead of time", 0);
    /// <summary>TryEmitHideUnloadXLink (0x7101956560): the mist that hides that the other field is being loaded. False: there is none, and nothing waits for it.</summary>
    /// <param name="at">The middle of the chasm, at the height that the exe has a table for.</param>
    public virtual bool ShowMist(Vector3 at) => Missing("the mist in a chasm", false);
    /// <summary>How much of it is to be seen, and how much of what hides the change of the field in the graphics of a chasm (wm::Module::setChasmUnloadAlphaScale, 0x7101956668). 0 to 1.</summary>
    public virtual void SetMistAlpha(float alpha) => Missing("the mist in a chasm", 0); /// <inheritdoc cref="SetMistAlpha"/>
    public virtual void SetChasmAlpha(float alpha) => Missing("the mist in a chasm", 0);
    /// <summary>The effect that <see cref="ShowMist"/> began still runs, and: it ends now.</summary>
    public virtual bool IsMistAlive => Missing("the mist in a chasm", true); /// <inheritdoc cref="IsMistAlive"/>
    public virtual void EndMist() => Missing("the mist in a chasm", 0);
    /// <summary>How high the camera is. Null: there is none.</summary>
    public virtual float? CameraHeight => Missing("the camera", (float?)null);
    /// <summary>isInsideOfChasmVisible (0x7101955d38): the camera still sees what is below the mist.</summary>
    public virtual bool SeesBelowMist => Missing("the mist in a chasm", false);
    /// <summary>ForestModule::loadScene (0x71007b6734).</summary>
    /// <param name="forest">0: of the main field. 1: of the depths. 2: "Ancient".</param>
    public virtual void LoadForest(int forest) => Missing("the forest of the other field", 0);
    /// <summary>onStartBancEntityLoad: the forest of the old field goes.</summary>
    public virtual void ReleaseForest() => Missing("the forest of the other field", 0);
    /// <summary>Bits 4 and 5 of +0xa8 of the EventMgr: the field changes now, or does not any more.</summary>
    public virtual void SetChanging(bool on) => Missing("events that wait while the field changes", 0);
    /// <summary>Bit 3 of +0x68 of what looks after the collision of PreActors: set from the time when the main field is gone until the depths are there.</summary>
    public virtual bool HasNoCollision { get; set; }

    /// <summary>Asks for the actor that stands for a sky island from far away.</summary>
    /// <param name="sky">Which one.</param><param name="handle">Where it will be. It has no unit yet.</param>
    public virtual ActorCreateResult RequestFarActor(BancPlacemark sky, ProcessHandle handle) => Actors.RequestCreate(Path.GetFileName(sky.FarActorPath).Split('.')[0], new() { Handle = handle, Queue = ProcessQueueKind.Priority, Position = FarActorPlace(sky) });
    /// <summary>In setup: the "DisplayRadius" of that actor. -1 if ActorInfo does not know it, and 8000 if there is no such actor.</summary>
    public virtual float GetFarActorRadius(BancPlacemark sky) => sky.FarActorPath.Length == 0 ? 8000 : Actors.Infos is { } t && t.Find(Path.GetFileName(sky.FarActorPath).Split('.')[0]) is { } i ? PlacementRanges.Of(i, t).Display.Radius : -1;
    /// <summary>The model of that actor is to be drawn in this frame. False: the graphics do not take it (its model is not ready, or it was given already).</summary>
    public virtual bool DrawFarSky(ActorBase actor) => Missing("the models of actors", true);
    /// <summary>"PrefabPosition" of the placemark.</summary>
    protected Vector3 FarActorPlace(BancPlacemark sky) => sky.Index < FarActorPlaces.Count ? FarActorPlaces[sky.Index] : default;
    internal IReadOnlyList<Vector3> FarActorPlaces { get; private set; } = [];
    // the skies are those of the kinds 1 and 4 in the lists of the main field, in this order
    internal void ReadScene(BancScene scene)
    {
        // the lists are in a pack, which the game holds while it reads them
        const string pack = "Pack/OutputPlacemarkParamList.pack"; var all = new List<Vector3>(); var lists = System.Resources.Exists(pack) ? System.Resources.OpenArchive(pack) : null;
        foreach (var path in scene.Param.MergedWithDefaults["MainFieldList"] is { IsArray: true } l ? l.AsArray : [])
        {
            GeneralFormatDocument? d = null; try { if (path.Value is string { Length: > 0 } s) d = System.Resources.LoadGeneralFormat(s, lists); } catch (ResourceNotFoundException) { }
            foreach (var e in d?.MergedWithDefaults["List"] is { IsArray: true } m ? m.AsArray : []) if (e["Type"]?.Value is "Sky" or "Castle") { var n = e["PrefabPosition"]; all.Add(new(Convert.ToSingle(n?["X"]?.Value), Convert.ToSingle(n?["Y"]?.Value), Convert.ToSingle(n?["Z"]?.Value))); }
        }
        FarActorPlaces = all;
    }
    internal virtual void FadeOut(ActorBase actor) => actor.RequestFadeOutDelete(0);
    // 0x7101956c80: once the field above is given up, the actors go that only slept because the player might have come back
    internal virtual void DeleteKept()
    {
        foreach (var a in Actors.Processes.All.OfType<ActorBase>().ToArray()) if (a.State is >= ProcessState.Initialized and <= ProcessState.Sleep && (a.ActorFlags & ActorFlags.KeptAsleep) != 0) a.RequestDelete(6);
    }
    internal virtual void Delete(ActorBase actor) => actor.RequestDelete(0);
    /// <summary>It has a model. While it has none, nothing has to be faded over.</summary>
    public virtual bool HasModel(ActorBase actor) => Missing("models of actors", true);
    /// <summary>IsValidPreActorPresence: it may be there now.</summary>
    public virtual bool IsPresent(PreActor actor) => Judge is not { } j || !j.IsInvalid(actor, actor.Transform);

    /// <summary>The rails of the roads (RouteRailMgr::loadRails).</summary>
    public virtual void LoadRoads() => Missing("the rails of the roads", 0);

    /// <summary>Whether an actor has something that keeps it, when the field changes. The components and managers that say so are not in this library.</summary>
    public virtual LayerRule GetRule(ActorBase actor) => Missing("what horses, followers and held things do when the field changes", LayerRule.None);
}

/// <summary>Answers for getActorUnloadAction (0x7101958704).</summary>
[Flags]
public enum LayerRule
{
    None = 0,
    /// <summary>+0x1b8 of the actor (0x7101958968): it stays as it is.</summary>
    Stays = 1, /// <summary>It is on a construct, a Raumi golem (0x7101958988).</summary>
    IsGolemWeapon = 2, /// <summary>Component 136: who shot it is still there.</summary>
    IsShot = 4, /// <summary>Component 17 (0x710156b3cc).</summary>
    IsHeld = 8, /// <summary>Component 65: somebody has it as equipment (0x7101958ac4).</summary>
    IsEquipment = 0x10, /// <summary>OwnedHorseMgr: a horse of the player that is out, or the one that was ridden last.</summary>
    IsHorse = 0x20, /// <summary>ChallengeFollowerMgr.</summary>
    IsFollower = 0x40,
}
