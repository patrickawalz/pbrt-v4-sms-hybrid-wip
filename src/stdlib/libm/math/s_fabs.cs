// stdlib/libm/math/s_fabs.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static double fabs(double x)
    {
        return Math.Abs(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double abs(double x)
    {
        return Math.Abs(x);
    }
}
