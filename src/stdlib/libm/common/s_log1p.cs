// stdlib/libm/common/s_log1p.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double log1p(double x)
    {
        return (Math.Abs(x) < 1e-5) ? x - 0.5 * x * x + x * x * x * (1.0 / 3.0) : Math.Log(1.0 + x);
    }
}
