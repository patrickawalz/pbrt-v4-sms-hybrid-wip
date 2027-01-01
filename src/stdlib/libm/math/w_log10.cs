// stdlib/libm/math/w_log10.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double log10(double x)
    {
        return Math.Log10(x);
    }
}
