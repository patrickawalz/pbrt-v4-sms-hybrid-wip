// stdlib/libm/math/w_log.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double log(double x)
    {
        return Math.Log(x);
    }
}
