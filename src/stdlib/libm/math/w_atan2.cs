// stdlib/libm/math/w_atan2.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double atan2(double y, double x)
    {
        return Math.Atan2(y, x);
    }
}
