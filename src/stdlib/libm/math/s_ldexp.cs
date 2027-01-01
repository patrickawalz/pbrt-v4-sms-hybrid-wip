// stdlib/libm/math/s_ldexp.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double ldexp(double x, int e)
    {
        return Math.ScaleB(x, e);
    }
}
