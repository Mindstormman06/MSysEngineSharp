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
    public void Set(int offset, object value) => _values[offset] = value;
}

/// <summary>Kind is "function", "class" or "object". Address is the one in the exe, or 0 for an object that the exe makes.</summary>
public sealed record SettingsReference(string Kind, ulong Address);
