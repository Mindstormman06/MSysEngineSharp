using System.Numerics;
using MSysROMSharp.Byml;
using MSysROMSharp.FileSystem;

namespace MSysEngineSharp.Game.Maps;

/// <summary>
/// The places where the player can begin on a map of its own (shrines, large dungeons, the opening): "Banc/…/StartPos/….startpos.byml", which game::banc::BancBasedResourceMgr::initialize (0x7100e0b2d4) loads for each of five fields.
/// The files have a name, under it the maps that it is on, and for each of these a place and a rotation.
/// </summary>
public sealed class StartPlaces
{
    // 0x7104631ae0. There is no file for the last one, and the one of NormalStage is never loaded
    private static readonly string[] Fields = ["MainField", "MinusField", "SmallDungeon", "LargeDungeon", "TestScene"];
    private readonly ByamlIter[] _roots;

    public StartPlaces(ResourceSystem files) => _roots = [.. Fields.Select(f => $"Banc/{f}/StartPos/{f}.startpos.byml").Select(p => files.Exists(p) ? files.LoadByml(p).Root : default)];

    /// <summary>For a map as a GameBancParam names it (0x710120c8a0). It is the first place in the file that is on this map, whatever its name. False: the folder is not that of a field, or the file does not know the map.</summary>
    /// <param name="map">Like "Work/Banc/SmallDungeon/Dungeon001.bcett.byml".</param>
    public bool TryGet(string map, out Vector3 position, out Vector3 rotation)
    {
        position = rotation = default; int at = Math.Max(map.LastIndexOf('/'), map.LastIndexOf('\\')); if (at <= 0) return false; string folder = map[..at], name = map[(at + 1)..]; if (folder.Length > 255) folder = folder[..255]; if (name.Length > 255) name = name[..255];
        int field = folder.LastIndexOf('/'), dot = name.IndexOf('.'); if (field < 0 || dot < 0 || Array.IndexOf(Fields, folder[(field + 1)..]) < 0) return false;
        var root = _roots[Array.IndexOf(Fields, folder[(field + 1)..])]; name = name[..dot];
        for (int i = 0; i < root.Size; i++) if (root.TryGetIterByIndex(i, out var place) && place.TryGetIterByKey(name, out var e)) { Read(e, ref position, ref rotation); return true; }
        return false;
    }

    // getTransAndRot (0x710141af5c): both, or nothing
    private static void Read(ByamlIter e, ref Vector3 position, ref Vector3 rotation)
    {
        if (!e.TryGetIterByKey("Trans", out var t) || !e.TryGetIterByKey("Rot", out var r)) return; position = V(t); rotation = V(r);
        static Vector3 V(ByamlIter v) => new(F(v, 0), F(v, 1), F(v, 2)); static float F(ByamlIter v, int i) => v.TryGetFloatByIndex(i, out float f) ? f : 0;
    }
}
