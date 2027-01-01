// stdlib/libm/math/s_floor.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double floor(double x)
    {
        return Math.Floor(x);
    }
}
