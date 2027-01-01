// stdlib/libm/common/s_expm1.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double expm1(double x)
    {
        return (Math.Abs(x) < 1e-5) ? x + 0.5 * x * x + x * x * x * (1.0 / 6.0) : Math.Exp(x) - 1.0;
    }
}
