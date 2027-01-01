// stdlib/libm/common/s_isnan.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool isnan(double x)
    {
        return double.IsNaN(x);
    }
}
