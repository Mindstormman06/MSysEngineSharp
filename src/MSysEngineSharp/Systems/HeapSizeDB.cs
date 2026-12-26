using MSysROMSharp.Byml;
using MSysROMSharp.FileSystem;

namespace MSysEngineSharp.Systems;

/// <summary>How big the heaps are, out of the romfs (engine::system::HeapSizeDB).</summary>
public sealed class HeapSizeDB(ByamlDocument file)
{
    /// <summary>The first name that initialize (0x7100e7e184) tries; the game has it.</summary>
    public const string Path = "System/HeapSize/Product.Nin_NX_NVN.HeapDef.byml";

    /// <summary>null if the romfs has no such file.</summary>
    public static HeapSizeDB? Open(ResourceSystem resources) => resources.Exists(Path) ? new(resources.LoadByml(Path)) : null;

    /// <summary>getHeapSize (0x71007f6a18): in bytes, -1 for "all that is left", or null if the heap is not in the file.</summary>
    public long? GetHeapSize(string name) => file.Root.TryGetIterByKey("Heaps", out var heaps) && heaps.TryGetIterByKey(name, out var heap) && heap.TryGetS32ByKey("Size", out int k) ? k == -1 ? -1 : (long)k << 10 : null;
}
