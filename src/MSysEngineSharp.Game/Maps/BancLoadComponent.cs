using MSysEngineSharp.Modules;
using MSysEngineSharp.Scenes;
using MSysEngineSharp.Systems;

namespace MSysEngineSharp.Game.Maps;

/// <summary>Component 6 of the scene (game::scene::component::BancLoadMgr): it lives as long as the scene, and loads the maps around the player.</summary>
public sealed class BancLoadComponent(Scene scene, SceneComponentInfo info, string path, ZeldaGameSystem game) : SceneComponent(scene, info, path)
{
    /// <summary>Null: there are no actors that a map could be loaded for.</summary>
    public BancLoadMgr? Loader { get; private set; }

    /// <summary>0x7100ed948c.</summary>
    protected internal override bool Initialize(EngineHeap heap)
    {
        var s = Scene.Module.System; if (s.Modules[BancModule.Slot].Module is not BancModule { Maps: { } maps } || s.Modules[ActorModule.Slot].Module is not ActorModule { Actors: { } actors }) return true;
        Loader = new(actors, maps, game.CreateMapWorld?.Invoke(actors) ?? new MapWorld(actors)); if (game.MapFiller is { } f) f.Maps = Loader; return true;
    }
    /// <summary>calc (+0x38): update, 0x7100b12044.</summary>
    protected internal override void Calc(ModuleCalcArg arg) => Loader?.Update();
    /// <summary>0x7101955bac.</summary>
    protected internal override bool FinalizeComponent() { Loader?.UnloadScene(); return true; }
    protected internal override void Dispose() { if (game.MapFiller is { } f && f.Maps == Loader) f.Maps = null; Loader = null; }
    protected internal override bool Draws(SceneDraw what) => what == SceneDraw.Tool2D;
}
