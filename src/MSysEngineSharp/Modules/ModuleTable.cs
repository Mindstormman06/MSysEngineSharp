using System.Globalization;
using System.Reflection;

namespace MSysEngineSharp.Modules;

/// <summary>A module of the exe. Order is its place in the order in which modules are made; Methods are those that do something.</summary>
public sealed record ModuleInfo(int Slot, int Order, string ClassName, ulong MethodTable, IReadOnlySet<string> Methods);

/// <summary>Which modules a ModuleMgr of the exe makes (tools/ModuleTables gets the lists out of it).</summary>
public static class ModuleTable
{
    /// <summary>engine::module::ModuleMgr::createModules (0x71011d1b14): slots 0-40.</summary>
    public static IReadOnlyList<ModuleInfo> Engine { get; } = Load(typeof(ModuleTable).Assembly, "Modules-1.2.1.txt");

    /// <summary>Reads a list out of an assembly, for a game with modules of its own.</summary>
    public static IReadOnlyList<ModuleInfo> Load(Assembly assembly, string name) =>
        [.. Lines(assembly, name).Select(c => new ModuleInfo(int.Parse(c[0], CultureInfo.InvariantCulture), int.Parse(c[1], CultureInfo.InvariantCulture), c[2], ulong.Parse(c[3], NumberStyles.HexNumber, CultureInfo.InvariantCulture), c[4].Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet()))];

    /// <summary>The rows of a table: columns are split by tabs, and "#" starts a comment.</summary>
    public static IEnumerable<string[]> Lines(Assembly assembly, string name)
    {
        using var r = new StreamReader(assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name));
        while (r.ReadLine() is { } line) if (line.Length != 0 && line[0] != '#') yield return line.Split('\t');
    }
}
