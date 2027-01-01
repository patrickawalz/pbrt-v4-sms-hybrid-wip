// stdlib/libm/math/s_ceil.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double ceil(double x)
    {
        return Math.Ceiling(x);
    }
}
