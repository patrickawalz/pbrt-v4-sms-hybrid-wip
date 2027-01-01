// stdlib/libm/common/s_lrint.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long lrint(double x)
    {
        return (long)Math.Round(x, MidpointRounding.ToEven);
    }
}
