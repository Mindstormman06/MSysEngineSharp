using System.Numerics;
using MSysROMSharp.Actor;
using MSysROMSharp.Banc;
using MSysROMSharp.Byml;
using MSysROMSharp.FileSystem;
using MSysROMSharp.Hashing;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Game.Actors;
using MSysEngineSharp.Processes;

namespace MSysEngineSharp.Game.Maps;

/// <summary>One entry of "Banc/…/StaticGameDataArea/….staticgamedataarea.byml": a bool of the game data that says whether the player is in there.</summary>
public sealed class StaticArea
{
    private readonly int _shape = -1; private readonly Vector3 _at, _scale = Vector3.One; private readonly float _sinX, _sinY, _sinZ, _cosX, _cosY, _cosZ;

    // getSRT (0x7100b20f4c): without a place there is nothing, the turn and the size may be missing
    internal StaticArea(ByamlIter e, string flag)
    {
        FlagName = flag; Hash = Murmur3.Hash(flag); if (!Read(e, "Trans", out _at)) return; if (!Read(e, "Rot", out var r)) r = default; if (Read(e, "Scale", out var s)) _scale = s;
        if (e.TryGetDataByKey("Shape", out var d) && d.Type == 0xd1) _shape = (int)d.Value;
        _sinX = SdkMath.Sin(r.X); _sinY = SdkMath.Sin(r.Y); _sinZ = SdkMath.Sin(r.Z); _cosX = SdkMath.Cos(r.X); _cosY = SdkMath.Cos(r.Y); _cosZ = SdkMath.Cos(r.Z);
    }
    private static bool Read(ByamlIter e, string key, out Vector3 v)
    {
        v = default; if (!e.TryGetIterByKey(key, out var a) || !Is(0, out float x) || !Is(1, out float y) || !Is(2, out float z)) return false; v = new(x, y, z); return true;
        bool Is(int i, out float f) { f = 0; if (!a.TryGetDataByIndex(i, out var d) || d.Type != 0xd2) return false; f = BitConverter.UInt32BitsToSingle(d.Value); return true; }
    }
    public string FlagName { get; }
    public uint Hash { get; }

    // the threads of the game take numbers under 2^-126 as 0
    private static float In(float a) => MathF.Abs(a) < 1.1754943508222875E-38f ? MathF.CopySign(0, a) : a;
    private static float M(float a, float b) { double r = (double)In(a) * In(b); return Math.Abs(r) < 1.1754943508222875E-38 ? (float)Math.CopySign(0, r) : (float)r; }
    private static float A(float a, float b) => In(In(a) + In(b));

    /// <summary>checkValidPos (0x7100b20b58). 0: a box around its middle. 1: a ball. 2: a pillar that stands on its place, twice as high as it says.</summary>
    public bool Contains(Vector3 p)
    {
        if (_shape is < 0 or > 2) return false;
        float sxsy = M(_sinX, _sinY), cxcz = M(_cosX, _cosZ), szcx = M(_sinZ, _cosX), ty = -_at.Y;
        float xx = M(_cosY, _cosZ), xy = M(_sinZ, _cosY), yx = A(M(sxsy, _cosZ), -szcx), yy = A(M(sxsy, _sinZ), cxcz), yz = M(_sinX, _cosY), zx = A(M(_sinX, _sinZ), M(_sinY, cxcz)), zy = A(M(_sinY, szcx), -M(_sinX, _cosZ)), zz = M(_cosX, _cosY);
        float x = A(A(A(M(xy, ty), -M(_at.X, xx)), M(_sinY, _at.Z)), A(A(M(xx, p.X), M(xy, p.Y)), -M(_sinY, p.Z)));
        float y = A(A(A(M(yy, ty), -M(_at.X, yx)), -M(yz, _at.Z)), A(A(M(yx, p.X), M(yy, p.Y)), M(yz, p.Z)));
        float z = A(A(A(M(zy, ty), -M(_at.X, zx)), -M(zz, _at.Z)), A(A(M(zx, p.X), M(zy, p.Y)), M(zz, p.Z)));
        switch (_shape)
        {
            case 0: return MathF.Abs(x) <= M(_scale.X, 0.5f) && MathF.Abs(y) <= M(_scale.Y, 0.5f) && MathF.Abs(z) <= M(_scale.Z, 0.5f);
            case 1: return A(M(z, z), A(M(x, x), M(y, y))) <= M(_scale.X, _scale.X);
            default: return A(M(x, x), M(z, z)) <= M(_scale.X, _scale.X) && y >= 0 && y <= A(_scale.Y, _scale.Y);
        }
    }

    // game::banc::BancBasedResourceMgr::initialize (0x7100e0b2d4) loads these files of five fields at the start. Only those of the first two are looked at (0x7100b1fa00)
    internal static IReadOnlyList<StaticArea> ReadAll(ResourceSystem files)
    {
        var all = new List<StaticArea>();
        foreach (var field in (string[])["MainField", "MinusField"])
        {
            string path = $"Banc/{field}/StaticGameDataArea/{field}.staticgamedataarea.byml"; if (files.Exists(path)) Read(files.LoadByml(path).Root, all);
        }
        return all;
    }
    internal static void Read(ByamlIter root, List<StaticArea> to) { for (int i = 0; i < root.Size; i++) if (root.TryGetIterByIndex(i, out var e) && e.IsDictionary && e.TryGetDataByKey("FlagName", out var d) && d.Type == 0xa0 && e.TryGetString(d, out var name)) to.Add(new(e, name)); }
}

public sealed partial class BancLoadMgr
{
    private static readonly uint[] InDungeon = [0x1709c0a4, 0x924997c1, 0x7d1650c2, 0xd3ae6bfb];
    private static readonly uint[] HidesFar = [.. ((string[])["HideLargeDungeonFireFar", "HideLargeDungeonThunderFar", "HideLargeDungeonWaterFar", "HideLargeDungeonWindFar"]).Select(n => Murmur3.Hash(n))];
    private static readonly uint[] FarNames = [0x933b621d, 0xa749e8df, 0x86729b6f, 0xd62d2cbf]; private const int FrameRoom = 32;
    private IReadOnlyList<StaticArea>? _areas; private readonly PreActor?[] _farDungeons = new PreActor?[4]; private readonly List<PreActor> _frames = [];
    /// <summary>The places that a bool of the game data stands for, from the files of all fields.</summary>
    public IReadOnlyList<StaticArea> Areas { get => _areas ??= StaticArea.ReadAll(World.System.Resources); internal set => _areas = value; }
    /// <summary>+0xebc0: what is seen of the four large dungeons from afar. +0xebe0: the frame of the one that the player is in.</summary>
    public IReadOnlyList<PreActor?> FarDungeons => _farDungeons; public IReadOnlyList<PreActor> DungeonFrames => _frames;

    // what InitPreActorMapData brings here
    internal void AddFarDungeon(PreActor p) { int i = Array.IndexOf(FarNames, p.NameHash); if (i >= 0) _farDungeons[i] = p; }
    internal void AddDungeonFrame(PreActor p) { if (_frames.Count < FrameRoom) _frames.Add(p); }
    private void ForgetDungeons() { _frames.Clear(); Array.Clear(_farDungeons); }

    /// <summary>updateStaticGameData (0x7100b1fa00): what the game data says about where the player is. Large dungeons are only loaded because of it.</summary>
    /// <param name="player">Null: nowhere.</param>
    internal void UpdateAreas(Vector3? player)
    {
        bool extends = false, hides = false;
        foreach (var a in Areas)
        {
            bool inside = player is { } at && a.Contains(at);
            if (a.Hash == ExtendSkyLoadMargin) extends |= inside; else if (Array.IndexOf(InDungeon, a.Hash) is >= 0 and var i) StepDungeon(a.Hash, i, inside, ref hides); else World.SetBool(a.Hash, inside);
        }
        World.SetBool(ExtendSkyLoadMargin, extends); Set(MapFlags.HidesFarDungeon, hides);
    }
    private enum FarState { None, NotYet, NotWanted, Ready, Awaited }
    private FarState GetFarState(int i)
    {
        if (_farDungeons[i] is not { } p) return FarState.None; if (!Is(MapFlags.StaticsLoaded)) return FarState.NotYet; if (World.IsModelReady(p)) return FarState.Ready;
        if ((p.Info.Flags & ActorInfoFlags.IsFarActor) != 0 && p.GetReference(false) is { } near && World.IsModelReady(near)) return FarState.Ready;
        return World.IsModelWanted(p) ? FarState.Awaited : FarState.NotWanted;
    }
    // What is seen from afar gives way to the dungeon itself, but only once all of that can be seen
    private void StepDungeon(uint flag, int i, bool inside, ref bool hides)
    {
        var state = GetFarState(i); static bool IsModel(PreActor p) => (p.Info.Flags & ActorInfoFlags.UsePreActorRenderer) != 0; static bool IsOn(PreActor p) => (p.Flags & PreActorFlags.OffReasons) == 0;
        if (!inside)
        {
            if (state != FarState.Awaited) World.SetBool(flag, false); if (state == FarState.Ready) Show(false, true); World.SetBool(HidesFar[i], false); return;
        }
        World.SetBool(flag, true); if (!Is(MapFlags.HoldsBack) || !Is(MapFlags.DungeonLoaded)) { World.SetBool(HidesFar[i], false); Show(state != FarState.Ready, false); return; }
        bool shown = false, hidden = false, waits = _frames.Count == 0;
        foreach (var p in _frames)
        {
            if (!IsOn(p)) continue; if (!IsModel(p)) { waits |= (p.ActorMark & 1) != 0 || p.Actor is not { State: ProcessState.Calc }; continue; }
            if (World.IsModelShown(p) is not { } v) waits = true; else if (p.Has(PreActorFlags.IsNotTurnToActor)) { shown |= v; hidden |= !v; }
        }
        hides = !waits; World.SetBool(HidesFar[i], hides); if (state == FarState.Ready || waits) { if (shown) Show(false, false); } else if (hidden) Show(true, false);

        void Show(bool on, bool all) { foreach (var p in _frames) if ((all || IsOn(p)) && IsModel(p) && p.Has(PreActorFlags.IsNotTurnToActor)) { p.Flags = on ? p.Flags | PreActorFlags.ShowsModel : p.Flags & ~PreActorFlags.ShowsModel; _actors.UpdateVisibility(p); } }
    }
}
