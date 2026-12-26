using MSysROMSharp;
using MSysROMSharp.Byml;
using MSysROMSharp.FileSystem;
using MSysROMSharp.Hashing;
using MSysROMSharp.Param;

namespace MSysEngineSharp.Frame;

/// <summary>
/// A table with named rows and columns (pp::CombinationDataTableData). The exe gets the names out of the cells, in the order of the hash of a cell's key "row___column".
/// </summary>
public sealed class CombinationTable
{
    private readonly ByamlDictionary? _cells;

    public CombinationTable(GeneralFormatDocument document)
    {
        _cells = Cells(document);
        // isValid (0x7100df5acc): the names come from the furthest parent that has cells
        var named = document.Chain().LastOrDefault(d => d.Own["CellList"] is { IsDictionary: true } l && l.AsDictionary.Count > 0);
        if (named == null) return;
        var cells = Cells(named)!; var sorted = named.Own["CellList"]!.AsDictionary.Keys.OrderBy(Murmur64.Hash).Select(k => cells[k]).Select(c => (Row: Text(c, "RowKey"), Column: Text(c, "ColumnKey"))).ToArray();
        Rows = [.. sorted.Where(c => c.Column == sorted[0].Column).Select(c => c.Row)]; Columns = [.. sorted.Where(c => c.Row == sorted[0].Row).Select(c => c.Column)];
    }

    /// <summary>The rows of the first cell's column.</summary>
    public IReadOnlyList<string> Rows { get; } = [];
    /// <summary>The columns of the first cell's row.</summary>
    public IReadOnlyList<string> Columns { get; } = [];

    /// <summary>A value of a cell. Throws if there is no such cell: the game crashes on that.</summary>
    public object Get(string row, string column, string member) =>
        _cells is { } c && c.TryGetValue($"{row}___{column}", out var cell) && cell[member]?.Value is { } v ? v : throw new InvalidDataException($"The table has no cell \"{row}___{column}\" with {member}. The game crashes here.");

    /// <summary>Loads "System/CombinationDataTableData/….pp__CombinationDataTableData.bgyml", or gives null if there is none.</summary>
    public static CombinationTable? Load(ResourceSystem resources, string name)
    {
        string path = $"System/CombinationDataTableData/{name}.pp__CombinationDataTableData.bgyml";
        try { return new(resources.LoadGeneralFormat(path)); } catch (ResourceNotFoundException e) when (e.ResourcePath == path) { return null; }
    }

    private static ByamlDictionary? Cells(GeneralFormatDocument d) => d.MergedWithDefaults["CellList"]?.Value as ByamlDictionary;
    private static string Text(ByamlNode cell, string member) => cell[member]?.Value as string ?? "";
}
