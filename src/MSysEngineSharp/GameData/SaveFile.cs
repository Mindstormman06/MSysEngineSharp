using System.Buffers.Binary;
using System.Text;

namespace MSysEngineSharp.GameData;

/// <summary>One of the save files of the list ("MetaData"), and what is being done with it (0x80 bytes each at +0xcc8 of the GameDataMgr).</summary>
public sealed class SaveFile
{
    /// <summary>The first number of every save file.</summary>
    public const uint Magic = 0x01020304;
    /// <summary>The type of the part with the 64-bit keys, which is the last one.</summary>
    public const int Keys = 0x20;
    /// <summary>In place of the hash of a file: its keys are those of all files.</summary>
    public const uint AllFiles = 0x179ec2d;

    /// <summary>"SaveDirectory": such as "slot_". Up to 63 bytes.</summary>
    public string Name { get; internal set; } = "";
    /// <summary>"SaveDataSize": how large the file is on the disk.</summary>
    public int Size { get; internal set; }
    /// <summary>"SaveDataOffsetPos": where the values start that do not fit into an entry.</summary>
    public int DataStart { get; internal set; }
    /// <summary>+0x58: how many bytes the last writing used.</summary>
    public int WrittenSize { get; internal set; }
    /// <summary>+0x7a: the last loading found a file that is one.</summary>
    public bool IsLoadGood { get; internal set; }
    /// <summary>Bit 0 of +0x78: from <see cref="GameDataMgr.RequestSave"/> on, until calc has seen that the thread is done.</summary>
    public bool IsSaving { get; internal set; }
    /// <summary>Bit 1: from <see cref="GameDataMgr.RequestLoad"/> on, until the next calc.</summary>
    public bool IsLoading { get; internal set; }
    /// <summary>Bit 2: the thread knows about it.</summary>
    internal bool IsSent { get; set; }
    /// <summary>+0x79: the thread has written it.</summary>
    internal bool IsWritten { get; set; }
    internal byte[]? Target { get; set; }
    internal byte[]? Source { get; set; }
}

/// <summary>A save file has two parts that grow side by side: entries of 4 bytes, and the values that are larger.</summary>
internal sealed class SaveFileWriter(byte[] file, int start)
{
    private int _entry = 0x20;
    public int Data { get; private set; } = start;
    public void Entry(uint v) { BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(_entry), v); _entry += 4; }
    public void Back(uint v) { BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(Data), v); Data += 4; }
    public void Back(ReadOnlySpan<byte> v) { v.CopyTo(file.AsSpan(Data)); Data += v.Length; }
}

/// <summary>The bytes of a save file. The game does not look where the file ends.</summary>
public sealed class SaveFileReader(byte[] file)
{
    public ReadOnlySpan<byte> At(int at, int length) => (uint)at <= (uint)file.Length && length >= 0 && length <= file.Length - at ? file.AsSpan(at, length) : throw new InvalidDataException($"The save file ends at {file.Length:x}, and has something at {at:x}. The game reads what is behind the file in its memory.");
    public uint U32(int at) => BinaryPrimitives.ReadUInt32LittleEndian(At(at, 4));
    public ulong U64(int at) => BinaryPrimitives.ReadUInt64LittleEndian(At(at, 8));
    /// <summary>Up to the 0, or as much as the flag has room for.</summary>
    internal string Text(int at, int size, bool wide)
    {
        int unit = wide ? 2 : 1, n = 0; while (n < size - 1 && (wide ? At(at + 2 * n, 2) is not [0, 0] : At(at + n, 1)[0] != 0)) n++;
        return GameDataText.Decode(At(at, n * unit), wide);
    }
}

/// <summary>
/// Texts of flags. The narrow ones are UTF-8, and are cut to their room between any two bytes, even inside of a character. The bytes that are left of one are kept as the characters U+DC80 to U+DCFF
/// (a byte b as 0xDC00 + b), so that nothing is lost: they show as broken characters and are the same bytes again in a save file.
/// </summary>
public static class GameDataText
{
    public static byte[] Encode(string v, bool wide)
    {
        if (wide) return Encoding.Unicode.GetBytes(v);
        bool plain = true; foreach (char c in v) if (c is >= '\udc80' and <= '\udcff') plain = false;
        if (plain) return Encoding.UTF8.GetBytes(v);
        var o = new List<byte>(); Span<byte> b = stackalloc byte[4];
        for (int k = 0; k < v.Length;)
        {
            if (Rune.DecodeFromUtf16(v.AsSpan(k), out var r, out int n) != System.Buffers.OperationStatus.Done && v[k] is >= '\udc80' and <= '\udcff') { o.Add((byte)v[k++]); continue; }
            k += n; o.AddRange(b[..r.EncodeToUtf8(b)]);
        }
        return [.. o];
    }
    public static string Decode(ReadOnlySpan<byte> v, bool wide)
    {
        if (wide) return new(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, char>(v));
        var o = new StringBuilder(v.Length);
        while (v.Length > 0)
        {
            bool good = Rune.DecodeFromUtf8(v, out var r, out int n) == System.Buffers.OperationStatus.Done;
            if (good) o.Append(r.ToString()); else for (int k = 0; k < n; k++) o.Append((char)(0xdc00 + v[k]));
            v = v[n..];
        }
        return o.ToString();
    }
    internal static string Cut(string v, int max, bool wide)
    {
        if (wide) return v.Length <= max ? v : v[..max];
        var b = Encode(v, false); return b.Length <= max ? v : Decode(b.AsSpan(0, max), false);
    }
}
