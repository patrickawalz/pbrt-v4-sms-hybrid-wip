// stdlib/libc/include/stdint.cs

global using int8_t = System.SByte;
global using int16_t = System.Int16;
global using int32_t = System.Int32;
global using int64_t = System.Int64;
global using uint8_t = System.Byte;
global using uint16_t = System.UInt16;
global using uint32_t = System.UInt32;
global using uint64_t = System.UInt64;

using System;

static partial class std
{
    public const int8_t INT8_MIN = (-128);

    public const int16_t INT16_MIN = (-32767 - 1);

    public const int32_t INT32_MIN = (-2147483647 - 1);

    public const int64_t INT64_MIN = (-9223372036854775807L - 1);

    public const int8_t INT8_MAX = (127);

    public const int16_t INT16_MAX = (32767);

    public const int32_t INT32_MAX = (2147483647);

    public const int64_t INT64_MAX = (9223372036854775807L);

    public const uint8_t UINT8_MAX = (255);

    public const uint16_t UINT16_MAX = (65535);

    public const uint32_t UINT32_MAX = (4294967295U);

    public const uint64_t UINT64_MAX = (18446744073709551615UL);
}
