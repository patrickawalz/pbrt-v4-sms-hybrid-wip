// stdlib/libm/math/w_asin.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double asin(double x)
    {
        return Math.Asin(x);
    }
}
