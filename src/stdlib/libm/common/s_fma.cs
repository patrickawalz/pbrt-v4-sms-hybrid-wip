// stdlib/libm/common/s_fma.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double fma(double a, double b, double c)
    {
        return Math.FusedMultiplyAdd(a, b, c);
    }
}
