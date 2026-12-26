namespace MSysEngineSharp.Frame;

/// <summary>A reason for another time rate, such as "HitStop".</summary>
public sealed class TimeRateRequest
{
    internal uint State;            // bits 20-27: frames, bit 29: held; bit 31 is never set
    internal readonly float[] Values = [.. Enumerable.Repeat(1f, FrameTime.RateCount)];

    public string Name { get; internal set; } = "";
    /// <summary>The rate for each of the 16 rates of <see cref="FrameTime"/>.</summary>
    public IReadOnlyList<float> Rates => Values;
    public int Frames => (int)(State >> 20 & 0xff);
    public bool IsHeld => (State & 0x20000000) != 0;
    public bool IsOn => State != 0;
}

/// <summary>
/// Who wants which time rate (engine::framework::SpStepRateMgr). The rates are in a table: a row for each rate, a column for each reason. Of all reasons that are on, the lowest rate counts.
/// </summary>
public sealed class TimeRateMgr
{
    public const string TableName = "Default_engine__framework__SpStepRateConfig";
    private readonly CombinationTable? _table; private readonly TimeRateRequest[] _requests = [];

    /// <summary>initialize (0x7101259c94).</summary>
    /// <param name="table">The table, or null if the file is missing. The game crashes then in the first frame.</param>
    /// <param name="rates">The names of the rates: the first is <see cref="FrameTime.Rates"/>[0]. A row with another name is left out.</param>
    /// <param name="reasons">The names of the reasons, by index. A column with another name goes to the first one.</param>
    public TimeRateMgr(CombinationTable? table, IReadOnlyList<string> rates, IReadOnlyList<string> reasons)
    {
        _table = table; if (table == null || table.Rows.Count == 0 || table.Columns.Count == 0) return;
        _requests = [.. reasons.Select(_ => new TimeRateRequest())];
        static int IndexOf(IReadOnlyList<string> l, string s) { for (int i = 0; i < l.Count; i++) if (l[i] == s) return i; return -1; }
        // there is room for 16 rows; what is over goes to the first
        var rows = new int[FrameTime.RateCount]; Array.Fill(rows, -1); for (int i = 0; i < table.Rows.Count; i++) rows[i < rows.Length ? i : 0] = IndexOf(rates, table.Rows[i]);
        foreach (string column in table.Columns)
        {
            int to = IndexOf(reasons, column); var r = _requests[to < 0 ? 0 : to]; r.Name = column;
            for (int i = 0; i < table.Rows.Count; i++) if (rows[i < rows.Length ? i : 0] is >= 0 and var rate) r.Values[rate < r.Values.Length ? rate : 0] = Convert.ToSingle(table.Get(table.Rows[i], column, "SpStepRate"));
        }
    }

    public IReadOnlyList<TimeRateRequest> Requests => _requests;

    /// <summary>setSpStepRate (0x71015a9f2c): on for some frames, at most 255. Never shortens. Tells whether no frames were left.</summary>
    public bool SetFrames(int reason, uint frames)
    {
        if (Find(reason) is not { } r) return false;
        uint before = r.State; r.State = before & 0xf00fffff | Math.Min(Math.Max(before >> 20 & 0xff, frames), 0xff) << 20; return (before & 0xff00000) == 0;
    }

    /// <summary>0x7101c8b1cc: takes the frames away. Tells whether some were left.</summary>
    public bool ClearFrames(int reason) { if (Find(reason) is not { } r) return false; uint before = r.State; r.State &= 0xf00fffff; return (before & 0xff00000) != 0; }

    /// <summary>setSpStepRate (0x7101621854): on until <see cref="Release"/>. Tells whether it was not held.</summary>
    public bool Hold(int reason) { if (Find(reason) is not { } r) return false; bool was = r.IsHeld; r.State |= 0x20000000; return !was; }
    /// <summary>0x7101dbfffc. Tells whether it was held.</summary>
    public bool Release(int reason) { if (Find(reason) is not { } r) return false; bool was = r.IsHeld; r.State &= 0xdfffffff; return was; }

    private TimeRateRequest? Find(int i) => i >= 0 && i < _requests.Length ? _requests[i] : null;

    /// <summary>getTargetSpStepRates (0x71007ee04c). Gives the number of rows of the table.</summary>
    public int GetTargets(Span<float> rates, bool countDown)
    {
        if (_table == null) throw new InvalidOperationException($"\"{TableName}\" is missing. The game crashes here.");
        rates.Fill(1); int rows = _table.Rows.Count;
        foreach (var r in _requests)
        {
            uint before = r.State; if (countDown && (before & 0xff00000) != 0) r.State -= 0x100000;
            if (before != 0 && (int)before >= 0) for (int i = 0; i < rows && i < FrameTime.RateCount; i++) if (Fz.F(r.Values[i]) <= Fz.F(rates[i])) rates[i] = r.Values[i];
        }
        return rows;
    }
}
