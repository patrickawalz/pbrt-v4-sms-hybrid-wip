// stdlib/libc/include/limits.cs

using System;

static partial class std
{
    public const int INT_MIN = (-2147483647 - 1);

    public const int INT_MAX = 2147483647;

    public const long LLONG_MAX = 9223372036854775807L;

    public const long LLONG_MIN = (-9223372036854775807L - 1);
}
