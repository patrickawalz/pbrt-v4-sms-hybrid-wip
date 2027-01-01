// stdlib/libm/math/w_cosh.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double cosh(double x)
    {
        return Math.Cosh(x);
    }
}
