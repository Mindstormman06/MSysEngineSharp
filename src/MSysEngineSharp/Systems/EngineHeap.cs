namespace MSysEngineSharp.Systems;

/// <summary>
/// A heap by name and size. C# objects have other sizes than the exe's, so nothing is taken from it by itself: what a module wants to count, it adds to <see cref="Used"/>.
/// The exe deletes the heap of a module that used none of it, and otherwise makes it as small as its contents. So does this library.
/// </summary>
public sealed class EngineHeap(string name, long size)
{
    public string Name { get; } = name;
    /// <summary>In bytes. 0: all that is left in the heap it was made in.</summary>
    public long Size { get; } = size;
    public long Used { get; set; }
    public bool IsEmpty => Used == 0;
    public bool IsAdjusted { get; private set; }
    public bool IsDestroyed { get; private set; }

    /// <summary>Gives back what is not used.</summary>
    public void Adjust() => IsAdjusted = true;
    public void Destroy() => IsDestroyed = true;
}
