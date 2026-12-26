namespace MSysEngineSharp.Actors;

/// <summary>
/// Remembers for this frame and the one before whether something is so far away that it can go (engine::actor::FarDeleteNode, 16 bytes).
/// Actors that belong together get the same root for a frame. The root is far only if all of them are.
/// </summary>
public sealed class FarDeleteNode
{
    // the exe's bits: 0-15 frame, 16-31 frame of the parent, 32 far before, 33 far now
    internal const ulong Before = 1UL << 32, Now = 1UL << 33;
    public ulong Status { get; private set; }
    public FarDeleteNode? Parent { get; private set; }

    internal bool IsFar(uint frame) => (Status & (((frame ^ Status) & 0xffff) == 0 ? Now : Before)) != 0;

    /// <summary>updateStatus (0x710085ab34).</summary>
    public void Update(uint frame, bool far)
        => Status = ((frame ^ Status) & 0xffff) == 0 ? far ? Status : Status & ~Now : Status & 0xffff0000 | (far ? Now : 0) | frame & 0xffff | Status >> 1 & Before;

    /// <summary>syncParentToID (0x71007bd03c): the root in this frame, or null if it has no parent in it.</summary>
    public FarDeleteNode? Root(uint frame)
    {
        if (((Status >> 16 ^ frame) & 0xffff) != 0) { Parent = null; return null; }
        return Parent == null ? null : Parent = Parent.Root(frame) ?? Parent;
    }

    /// <summary>addChild (0x71007bcef4): from here on the two belong together in this frame.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="child">The other one.</param>
    /// <param name="update">The root also takes over whether the other one is far.</param>
    public void Add(uint frame, FarDeleteNode child, bool update)
    {
        var root = Root(frame) ?? this; var other = child.Root(frame);
        if (other == null) Take(root, child); else if (other != root) Take(root, other);
        void Take(FarDeleteNode r, FarDeleteNode c)
        {
            if (r == c) return; if (update) r.Update(frame, c.IsFar(frame));
            c.Parent = r; c.Status = c.Status & ~0xffff0000UL | (ulong)(frame & 0xffff) << 16;
        }
    }

    /// <summary>isDeleteRequested (0x7102452fc4): whether it, or the root in this frame, was far.</summary>
    internal bool IsDeleteRequested(uint frame) => (((Status >> 16 ^ frame) & 0xffff) == 0 && Parent is { } p ? p.Root(frame) ?? p : this).IsFar(frame);

    public void Clear() { Status = 0; Parent = null; }
}
