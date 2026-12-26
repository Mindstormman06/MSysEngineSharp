using MSysROMSharp.FileSystem;
using MSysROMSharp.Hashing;

namespace MSysEngineSharp.Frame;

/// <summary>What is paused at the moment. A target is a module, by the name of its class, or something of its own such as "Custom_GSys".</summary>
public sealed class PauseInfo
{
    /// <summary>Room for targets. The bits of a table with more rows would lie outside; those are never paused here.</summary>
    public const int MaxTargets = 128;
    internal readonly uint[] Bits = new uint[4]; internal readonly Dictionary<uint, byte> Targets = [];

    /// <summary>engine::util::IsPaused, by the hash of a name (Murmur3).</summary>
    public bool IsPaused(uint nameHash) => IsTarget(nameHash) && Targets[nameHash] is < MaxTargets and var bit && (Bits[bit >> 5] >> (bit & 31) & 1) != 0;
    public bool IsPaused(string name) => IsPaused(Murmur3.Hash(name));
    public bool IsTarget(uint nameHash) => nameHash != 0 && Targets.ContainsKey(nameHash);

    // the targets that the exe asks for by themselves
    internal const uint GSys = 0x278b1c12, GSysAndController = 0xefcd53e4, GSysPauseMenu = 0xe57eb13e, PhysicsUpdateWorld = 0x51897502;
}

/// <summary>A kind of pause, such as "GamePause", and how many asked for it.</summary>
public sealed class Pause(string name, uint[] targets)
{
    public string Name { get; } = name;
    public uint NameHash { get; } = Murmur3.Hash(name);
    internal uint[] Targets { get; } = targets;
    public uint Requests { get; internal set; }
}

/// <summary>
/// Pauses parts of the game (engine::system::PauseMgr). A table says which kind of pause stops which target. A request counts from the next time that the frame looks at them.
/// </summary>
public sealed class PauseMgr
{
    public const string TableName = "Default_engine__system__PauseConfig", OtherTableName = "PauseConfig";
    private readonly CombinationTable _table; private readonly Pause[] _pauses = [];

    /// <summary>
    /// initialize (0x71007f7114). Without the table the game takes another file (loadPauseConfig, 0x71024b5834), which is not in the romfs. It only holds that one: nothing can be paused then.
    /// Throws without either, where the game crashes.
    /// </summary>
    public PauseMgr(ResourceSystem resources, PauseInfo info)
    {
        Info = info; var table = CombinationTable.Load(resources, TableName);
        _table = table ?? CombinationTable.Load(resources, OtherTableName) ?? throw new InvalidDataException($"\"{TableName}\" is missing. It is in \"{ResourceSystem.BootupArchivePath}\". The game crashes here.");
        if (table == null || table.Rows.Count == 0 || table.Columns.Count == 0) return;
        for (int i = 0; i < table.Rows.Count; i++) if (Murmur3.Hash(table.Rows[i]) is not 0 and var h) info.Targets.TryAdd(h, (byte)i);
        _pauses = [.. table.Columns.Select(c =>
        {
            var bits = new uint[4]; for (int i = 0; i < table.Rows.Count; i++) if (table.Get(table.Rows[i], c, "IsPause") is true && i < PauseInfo.MaxTargets) bits[i >> 5] |= 1u << (i & 31);
            return new Pause(c, bits);
        }).OrderBy(p => p.NameHash)];
    }

    public PauseInfo Info { get; }
    /// <summary>In the order of their hashes.</summary>
    public IReadOnlyList<Pause> Pauses => _pauses;
    /// <summary>The names of what can be paused.</summary>
    public IReadOnlyList<string> Targets => _table.Rows;
    /// <summary>After each request (true) and release (false), with the hash of the pause.</summary>
    public event Action<uint, bool>? Requested;

    /// <summary>requestPause (0x710102361c). Tells whether nobody had asked for it.</summary>
    public bool Request(uint pauseHash) { if (Find(pauseHash) is not { } p) return false; uint before = p.Requests++; Requested?.Invoke(pauseHash, true); return before == 0; }
    /// <summary>releasePause (0x7100f48498). Tells whether this was the last request.</summary>
    public bool Release(uint pauseHash) { if (Find(pauseHash) is not { } p) return false; uint before = p.Requests; if (before != 0) p.Requests--; Requested?.Invoke(pauseHash, false); return before == 1; }
    public bool Request(string pause) => Request(Murmur3.Hash(pause));
    public bool Release(string pause) => Release(Murmur3.Hash(pause));

    private Pause? Find(uint hash) => Array.Find(_pauses, p => p.NameHash == hash);

    private uint[] Collect() { var all = new uint[4]; foreach (var p in _pauses) if (p.Requests != 0) for (int i = 0; i < 4; i++) all[i] |= p.Targets[i]; return all; }

    /// <summary>processRequests (0x71007ee454): from now on the requests count. The frame does it once, and a scene can (0x710198e994).</summary>
    public void ProcessRequests() => Collect().CopyTo(Info.Bits, 0);

    /// <summary>changePauseStateByPrefix (0x710106553c): the same for only those targets whose names start with this.</summary>
    public void ProcessRequests(string targetPrefix)
    {
        var all = Collect();
        for (int i = 0; i < _table.Rows.Count && i < PauseInfo.MaxTargets; i++)
            if (!_table.Rows[i].StartsWith(targetPrefix, StringComparison.Ordinal)) { uint bit = 1u << (i & 31); all[i >> 5] = all[i >> 5] & ~bit | Info.Bits[i >> 5] & bit; }
        all.CopyTo(Info.Bits, 0);
    }
}
