namespace Waves.Diff.Checksums;

/// <summary>
/// 标准 RFC 1950 / zlib Adler-32 校验（hpatchz.exe sub_14000FC00）。
/// RFC 3284 / xdelta3 VCDIFF 使用初始值 1；Google open-vcdiff（'S'）使用初始值 0。
/// </summary>
internal static class Adler32
{
    private const uint Base = 65521u;
    private const int NMax = 5552;

    public static uint Compute(ReadOnlySpan<byte> data, uint initial = 1u)
    {
        uint s1 = initial & 0xFFFFu;
        uint s2 = initial >> 16;
        int i = 0;
        while (i < data.Length)
        {
            int blockEnd = Math.Min(i + NMax, data.Length);
            for (; i < blockEnd; i++)
            {
                s1 += data[i];
                s2 += s1;
            }
            s1 %= Base;
            s2 %= Base;
        }
        return (s2 << 16) | s1;
    }
}
