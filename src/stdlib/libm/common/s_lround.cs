// stdlib/libm/common/s_lround.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long lround(double x)
    {
        return (long)Math.Round(x, MidpointRounding.AwayFromZero);
    }
}
