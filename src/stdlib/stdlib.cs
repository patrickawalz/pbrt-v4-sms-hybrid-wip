// stdlib/stdlib.cs

// The functions of the library can be called bare, as C calls them (sqrtf(x), pow(x, y)), in every project that
// imports stdlib: std::sqrt(x) of C++ is still std.sqrt(x).
global using static std;

using System;

static partial class std
{
    public static uint64_t _byteswap_uint64(uint64_t val)
    {
        return
            (val >> 56) |
            (val & 0x00ff000000000000) >> 40 |
            (val & 0x0000ff0000000000) >> 24 |
            (val & 0x000000ff00000000) >> 8 |
            (val & 0x00000000ff000000) << 8 |
            (val & 0x0000000000ff0000) << 24 |
            (val & 0x000000000000ff00) << 40 |
            (val << 56);
    }

    public static uint32_t _byteswap_ulong(uint32_t val)
    {
        return
            (val >> 24) |
            (val & 0x00ff0000) >> 8 |
            (val & 0x0000ff00) << 8 |
            (val << 24);
    }
}
