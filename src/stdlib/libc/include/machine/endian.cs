// stdlib/libc/include/machine/endian.cs

using System;

static partial class std
{
    public static uint16_t __bswap16(uint16_t _x)
    {
        return ((uint16_t)((_x >> 8) | ((_x << 8) & 0xff00)));
    }

    public static uint32_t __bswap32(uint32_t _x)
    {
        return ((uint32_t)((_x >> 24) | ((_x >> 8) & 0xff00) |
                             ((_x << 8) & 0xff0000) | ((_x << 24) & 0xff000000)));
    }

    public static uint64_t __bswap64(uint64_t _x)
    {
        return ((uint64_t)((_x >> 56) | ((_x >> 40) & 0xff00) |
                             ((_x >> 24) & 0xff0000) | ((_x >> 8) & 0xff000000) |
                             ((_x << 8) & ((uint64_t)0xff << 32)) |
                             ((_x << 24) & ((uint64_t)0xff << 40)) |
                             ((_x << 40) & ((uint64_t)0xff << 48)) | ((_x << 56))));
    }
}
