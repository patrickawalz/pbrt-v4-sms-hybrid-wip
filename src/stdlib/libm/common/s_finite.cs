// stdlib/libm/common/s_finite.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static unsafe bool finite(double x)
    {
        long bits = *((long*)&x);
        return (bits & 0x7FFFFFFFFFFFFFFF) < 0x7FF0000000000000;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool isfinite(double x)
    {
        return double.IsFinite(x);
    }
}
