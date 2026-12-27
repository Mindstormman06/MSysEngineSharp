using System.Numerics;

namespace MSysEngineSharp.Game.Maps;

/// <summary>What of a place is loaded before the player gets there.</summary>
public enum BundleKind
{
    /// <summary>"Preload/Resources_…": files (game::banc::ResourceCachePreloader).</summary>
    Resources,
    /// <summary>"Preload/PreActors_…": what the named actors need (PreActorCachePreloader).</summary>
    PreActors,
    /// <summary>"Preload/EsetbResources_…": effects (EsetbResourcesCachePreloader).</summary>
    Effects
}

/// <summary>One list of things to load ahead of time.</summary>
/// <param name="Kind">Files, actors or effects.</param><param name="Place">"DeepHole", "CeilingClipper" or "HotSpot".</param><param name="Index">Which of them. The second chasm 13 is 41, with the files of 13.</param>
public readonly record struct Bundle(BundleKind Kind, string Place, int Index)
{
    /// <summary>For ResourceSystem.LoadPreloadList of MSysROMSharp.</summary>
    public string Path => $"Preload/{Kind switch { BundleKind.Resources => "Resources", BundleKind.PreActors => "PreActors", _ => "EsetbResources" }}_{Place}_{(Place == "DeepHole" && Index == 41 ? 13 : Index)}.bstar";
}

public sealed partial class BancLoadMgr
{
    // 0x71038234e8 and 0x71038235b4, which initialize (0x7100ed948c) copies to +0xc300 and +0xc3d0: holes in the ceiling of the depths, and busy places with their width and height
    private static readonly Vector3[] Ceilings =
    [
        new(-4448.88916f, -560, -3805.41992f), new(-1304.33301f, -771, -3241.29004f), new(-2423.87988f, -610, -1839.90002f), new(702.643005f, -616, -2964.61792f), new(421, -440, -2169), new(436.761993f, -481, -2094.88403f),
        new(4514.54297f, -506, -3159.979f), new(-1160.42004f, -450, -782.380005f), new(-2772.57397f, -553, 224.625f), new(2021.18799f, -611, -1028.31702f), new(4195.61377f, -643, -37.7220001f), new(-3474.32495f, -682, 1884.70801f),
        new(-4774.88379f, -355, 3894.84692f), new(-127.264f, -373, 2300.75f), new(1240.84595f, -739, 1932.11597f), new(3512.24609f, -553, 3320.18604f), new(4720.21387f, -451, 3786.85791f)
    ];
    private static readonly (Vector3 At, float Radius, float Height)[] HotSpots =
    [
        (new(1800, 400, 1050), 150, 600), (new(-254, 0, -110), 300, 4000), (new(1760, 0, 1925), 250, 750), (new(-1800, 0, -2240), 300, 1000), (new(3000, 500, -1150), 350, 1000),
        (new(3315, 400, -500), 300, 900), (new(3760, 0, -1700), 400, 1080), (new(-1449.5f, 100, 1269), 300, 800), (new(2613, 200, -1143.5f), 300, 800), (new(-300, 130, 340), 250, 570)
    ];
    private uint _ceilings, _spots; private readonly HashSet<Bundle> _ahead = [];
    /// <summary>What is loaded ahead of time at the moment.</summary>
    public IReadOnlyCollection<Bundle> Bundles => _ahead;

    // the second half of what calcImpl does with the places: which lists are wanted
    private void StepBundles(int holes, Vector3 at, bool paused)
    {
        for (int i = 0; i < holes; i++)
        {
            if (i < 0x2a && (NeverSeen >> i & 1) != 0) continue; bool see = (Maps.VisibleHoles >> (i & 63) & 1) != 0; Want(BundleKind.Resources, "DeepHole", i, see);
            if (i < 0x29) { Want(BundleKind.PreActors, "DeepHole", i, see); Want(BundleKind.Effects, "DeepHole", i, see); }
        }
        if (holes >= 14) Want(BundleKind.Resources, "DeepHole", 41, (Maps.VisibleHoles >> 41 & 1) != 0);
        for (int i = 0; i < Ceilings.Length; i++)
        {
            var d = at - Ceilings[i]; float flat = d.X * d.X + d.Z * d.Z, all = flat + d.Y * d.Y; bool depths = Maps.Layer > 7, near = !paused && ((_ceilings >> i & 1) != 0 ? all <= 44100 || flat < 3600 && depths : all <= 40000 || flat < 2500 && depths);
            _ceilings = near ? _ceilings | 1u << i : _ceilings & ~(1u << i); foreach (var k in Enum.GetValues<BundleKind>()) Want(k, "CeilingClipper", i, near);
        }
        float x = at.X + 250, z = at.Z + -300, town = x * x + z * z;        // the last place has a hole in its middle
        for (int i = 0; i < HotSpots.Length; i++)
        {
            var (p, r, height) = HotSpots[i]; var d = at - p; float flat = d.X * d.X + d.Z * d.Z, more = i == 9 ? 0 : MathF.Min(d.Y * 0.75f, MathF.Max(r, 300)); bool was = (_spots >> i & 1) != 0; float w = r + more + (was ? 10 : 0);
            bool near = !paused && !(i == 9 && town < 900) && flat < w * w && d.Y - height < (was ? 10 : 0) && d.Y > (was ? -10 : 0); _spots = near ? _spots | 1u << i : _spots & ~(1u << i); Want(BundleKind.Resources, "HotSpot", i, near);
        }
    }
    private void Want(BundleKind kind, string place, int i, bool on) { var b = new Bundle(kind, place, i); if (on ? _ahead.Add(b) : _ahead.Remove(b)) World.Preload(b, on); }
}
