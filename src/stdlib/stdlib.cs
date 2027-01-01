// stdlib/stdlib.cs

// (no global `using static std`: a port whose original calls the C names bare has `using static std;` at the top of its file)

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
