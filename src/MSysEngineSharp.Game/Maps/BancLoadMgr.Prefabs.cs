using MSysROMSharp;
using MSysROMSharp.Banc;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Maps;
using MSysEngineSharp.Processes;

namespace MSysEngineSharp.Game.Maps;

/// <summary>What <see cref="BancLoadMgr.GetPrefabState"/> says.</summary>
public enum PrefabState { /// <summary>All of its actors are made and wait for <see cref="BancLoadMgr.IgnitePrefab"/>.</summary>
    Ready = 0, /// <summary>There is none with this number, or it still waits for a place.</summary>
    None = 1, /// <summary>It was let go, or is on its way out.</summary>
    Ignited = 2, /// <summary>Its maps are gone. From now on the number is not known.</summary>
    Lost = 3, /// <summary>It is being loaded, or its actors are being made.</summary>
    Busy = 4 }

// Small maps that AI puts anywhere in the world (OneshotCreatePrefab, ExecuteIgnitePrefab): at most three at a time, each with a file of both kinds. When a fourth one comes, the oldest goes.
public sealed partial class BancLoadMgr
{
    private const int PrefabRoom = 3; private const byte Loading = 0, Made = 1, Ignited = 2, Leaves = 3, Goes = 4;
    private sealed class Prefab { internal byte State, Id; internal int Slot; }
    private readonly List<Prefab> _prefabs = []; private readonly Queue<(string Path, Matrix34 At, byte Id)> _wanted = []; private byte _nextPrefab;      // +0xf018, +0xed48, +0xf028
    internal IEnumerable<(int State, int Id, int Slot)> Prefabs => _prefabs.Select(p => ((int)p.State, (int)(sbyte)p.Id, p.Slot)); internal int WantedPrefabs => _wanted.Count;

    /// <summary>requestCreatePrefab (0x7101958c8c): puts a map there. Its actors are made as soon as it is loaded, but they do not begin.</summary>
    /// <param name="path">Of the map, without "_Static" and "_Dynamic".</param><param name="at">Where it stands.</param>
    /// <returns>Its number, for the other methods. 0: three wait already.</returns>
    public int RequestCreatePrefab(string path, Matrix34 at)
    {
        if (_nextPrefab == 0) _nextPrefab = 1; if (_wanted.Count >= PrefabRoom) return 0;
        _wanted.Enqueue((Cut(path), at, _nextPrefab)); return _nextPrefab++;
    }

    /// <summary>getPrefabState (0x7101958d7c).</summary>
    public PrefabState GetPrefabState(int id)
    {
        if (_prefabs.Find(p => p.Id == (byte)id) is not { } f) return PrefabState.None; if (f.State == Loading) return PrefabState.Busy; if (f.State != Made) return PrefabState.Ignited;
        if (Sets(f) is not { } sets) { _prefabs.Remove(f); return PrefabState.Lost; }
        return _actors.PreActors.AreMade(sets.Static) && _actors.PreActors.AreMade(sets.Dynamic) ? PrefabState.Ready : PrefabState.Busy;
    }

    /// <summary>ignitePrefab (0x71019590dc): its actors begin.</summary>
    public void IgnitePrefab(int id)
    {
        if (_prefabs.Find(p => p.Id == (byte)id) is not { State: Made } f) return; if (Sets(f) is not { } sets) { _prefabs.Remove(f); return; }
        _actors.PreActors.Ignite(sets.Static); _actors.PreActors.Ignite(sets.Dynamic); f.State = Ignited;
    }

    /// <summary>UpdatePrefabStatus (0x7101956084), as ExecuteRequestUnloadBossVehicle has it: a prefab is to go.</summary>
    /// <param name="later">Its maps are looked after until they are gone. Without this the one who asks has to ask again until the answer is true.</param>
    /// <returns>True: both of its maps are gone, and it too. Null: there is none with this number.</returns>
    public bool? UnloadPrefab(int id, bool later) => Remove((byte)id, later ? Goes : Leaves);

    private static string Cut(string path) => path.Length > 159 ? path[..159] : path;      // the room there is for it
    private (BancEntity Static, BancEntity Dynamic) MapsOf(int slot) { int first = _scene!.PrefabEntity; return (_banc[first + slot], _banc[first + PrefabRoom + slot]); }
    private (int Static, int Dynamic)? Sets(Prefab f) { var (s, d) = MapsOf(f.Slot); return !s.IsLoaded || !d.IsLoaded || s.Set == BancEntity.NoSet || d.Set == BancEntity.NoSet ? null : (s.Set, d.Set); }

    // the start of calcImpl
    private void StepPrefabs()
    {
        uint free = ~0u;
        for (int i = 0; i < _prefabs.Count;)
        {
            var f = _prefabs[i];
            if (f.State == Goes) { if (Remove(f.Id, Goes) == true) continue; }
            else if (f.State == Loading)
            {
                var (s, d) = MapsOf(f.Slot); if (Gone(s) || Gone(d)) { _prefabs.RemoveAt(i); continue; }
                if (s.IsLoaded && d.IsLoaded) { if (Sets(f) is not { } sets) { _prefabs.RemoveAt(i); continue; } _actors.PreActors.TurnSetToActor(sets.Static); _actors.PreActors.TurnSetToActor(sets.Dynamic); f.State = Made; }
            }
            free &= ~(1u << f.Slot); i++;
        }
        if (_wanted.Count == 0) return; int slot = global::System.Numerics.BitOperations.TrailingZeroCount(free);
        if (slot >= PrefabRoom) { var oldest = _prefabs[0]; slot = oldest.Slot; if (Remove(oldest.Id, Leaves) is not { } gone) _prefabs.RemoveAt(0); else if (!gone) return; }
        var w = _wanted.Dequeue(); var (a, b) = MapsOf(slot);
        _banc.Request(a.Index, Cut(BancPath.Static(w.Path)), 7, w.At); _banc.Request(b.Index, Cut(BancPath.Dynamic(w.Path)), 8, w.At); if (_prefabs.Count == PrefabRoom) _prefabs.RemoveAt(0); _prefabs.Add(new() { Id = w.Id, Slot = slot });
        static bool Gone(BancEntity e) => !e.IsLoading && !e.IsLoaded;
    }
    // UpdatePrefabStatus (0x7101956084). True: both of its maps are gone, and it too. Null: there is none
    private bool? Remove(byte id, byte state)
    {
        if (_prefabs.Find(p => p.Id == id) is not { } f) return null; var (s, d) = MapsOf(f.Slot); if (s.IsFree && d.IsFree) { _prefabs.Remove(f); return true; }
        if (!s.IsFree) _banc.Unload(s.Index, 1); if (!d.IsFree) _banc.Unload(d.Index, 1); f.State = state; return false;
    }
}
