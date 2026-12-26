namespace MSysEngineSharp.Modules;

/// <summary>
/// The object with which a ModuleMgr sets up a module. Values are kept by their offset in the exe's object, and only those that the exe sets:
/// uint, byte, string, string[] and uint[], or a <see cref="SettingsReference"/> for what is code or an object of the exe.
/// </summary>
public sealed class ModuleSettings(int slot, int size)
{
    private readonly SortedDictionary<int, object> _values = [];

    public int Slot { get; } = slot;
    /// <summary>In the exe, in bytes.</summary>
    public int Size { get; } = size;
    public IReadOnlyDictionary<int, object> Values => _values;
    /// <summary>The exe deletes the object once the module had its last prepare method.</summary>
    public bool IsDestroyed { get; internal set; }

    public T Get<T>(int offset) => (T)_values[offset];
    public bool TryGet<T>(int offset, out T value) { if (_values.TryGetValue(offset, out var v) && v is T t) { value = t; return true; } value = default!; return false; }
    /// <summary>A number of 1, 2 or 4 bytes. The table splits some of them, and joins others that are next to each other, as the exe writes them.</summary>
    public bool TryGetNumber(int offset, int bytes, out uint value)
    {
        value = 0;
        for (int i = 0; i < bytes; i++) {
            if (_values.TryGetValue(offset + i, out var one) && one is byte b) { value |= (uint)b << 8 * i; continue; }
            int at = offset + i & ~3; if (!_values.TryGetValue(at, out var four) || four is not uint u) return false;
            value |= (u >> 8 * (offset + i - at) & 0xff) << 8 * i;
        }
        return true;
    }
    public void Set(int offset, object value) => _values[offset] = value;
}

/// <summary>Kind is "function", "class" or "object". Address is the one in the exe, or 0 for an object that the exe makes.</summary>
public sealed record SettingsReference(string Kind, ulong Address);
