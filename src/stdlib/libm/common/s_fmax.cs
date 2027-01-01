// stdlib/libm/common/s_fmax.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double fmax(double a, double b)
    {
        return double.IsNaN(a) ? b : double.IsNaN(b) ? a : (a < b ? b : a);
    }
}
