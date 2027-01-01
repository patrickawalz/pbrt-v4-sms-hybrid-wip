// stdlib/libm/common/s_nextafter.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static double nextafter(double x, double y)
    {
        if (double.IsNaN(x) || double.IsNaN(y)) return double.NaN;
        if (x == y) return y;
        return (y > x) ? Math.BitIncrement(x) : Math.BitDecrement(x);
    }
}
