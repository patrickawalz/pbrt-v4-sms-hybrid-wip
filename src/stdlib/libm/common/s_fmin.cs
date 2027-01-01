// stdlib/libm/common/s_fmin.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double fmin(double a, double b)
    {
        return double.IsNaN(a) ? b : double.IsNaN(b) ? a : (b < a ? b : a);
    }
}
