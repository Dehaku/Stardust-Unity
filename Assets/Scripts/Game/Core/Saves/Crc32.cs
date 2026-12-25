/// <summary>
/// The CRC-32 checksum (the one zip files use): saves carry it so a file that was cut short or damaged on disk is recognised when it is read.
/// Eight bytes a step, so a few MB take a few milliseconds.
/// </summary>
public static class Crc32
{
    static readonly uint[][] Tables = Make();

    static uint[][] Make()
    {
        var t = new uint[8][];
        for (int k = 0; k < 8; k++) t[k] = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            t[0][i] = c;
        }
        for (int i = 0; i < 256; i++)
            for (int k = 1; k < 8; k++) t[k][i] = (t[k - 1][i] >> 8) ^ t[0][t[k - 1][i] & 0xFF];
        return t;
    }

    public static uint Of(byte[] data) => Add(0, data, 0, data.Length);

    /// <summary>Carries a checksum on over more bytes: start with 0, and hand each result to the next call.</summary>
    public static uint Add(uint crc, byte[] data, int start, int count)
    {
        uint c = ~crc;
        int i = start, end = start + count;
        uint[] t0 = Tables[0], t1 = Tables[1], t2 = Tables[2], t3 = Tables[3], t4 = Tables[4], t5 = Tables[5], t6 = Tables[6], t7 = Tables[7];
        for (; i + 8 <= end; i += 8)
        {
            c ^= (uint)(data[i] | data[i + 1] << 8 | data[i + 2] << 16 | data[i + 3] << 24);
            c = t7[c & 0xFF] ^ t6[(c >> 8) & 0xFF] ^ t5[(c >> 16) & 0xFF] ^ t4[c >> 24] ^
                t3[data[i + 4]] ^ t2[data[i + 5]] ^ t1[data[i + 6]] ^ t0[data[i + 7]];
        }
        for (; i < end; i++) c = t0[(c ^ data[i]) & 0xFF] ^ (c >> 8);
        return ~c;
    }
}
