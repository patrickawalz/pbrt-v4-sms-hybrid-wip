// stdlib/libm/common/s_cbrt.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double cbrt(double x)
    {
        return Math.Cbrt(x);
    }
}
