namespace MSysEngineSharp.Systems;

/// <summary>sead::Random. The game has one for everything (sead::GlobalRandom), and starts it from the clock.</summary>
public sealed class SeadRandom
{
    private uint _x, _y, _z, _w;
    public SeadRandom(uint seed) => Init(seed);

    public void Init(uint seed)
    {
        _x = Next(seed, 1); _y = Next(_x, 2); _z = Next(_y, 3); _w = Next(_z, 4);
        static uint Next(uint v, uint k) => (v ^ v >> 30) * 0x6c078965 + k;
    }

    public uint GetU32() { uint t = _x ^ _x << 11; _x = _y; _y = _z; _z = _w; return _w = _w ^ _w >> 19 ^ t ^ t >> 8; }
    /// <summary>From 0 to one less than <paramref name="max"/>.</summary>
    public uint GetU32(uint max) => (uint)((ulong)GetU32() * max >> 32);
    /// <summary>From 0 up to but not 1.</summary>
    public float GetF32() => BitConverter.UInt32BitsToSingle(GetU32() >> 9 | 0x3f800000) - 1;
}
