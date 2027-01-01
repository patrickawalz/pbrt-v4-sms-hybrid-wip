// stdlib/libm/math/w_remainder.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double remainder(double x, double y)
    {
        return Math.IEEERemainder(x, y);
    }
}
