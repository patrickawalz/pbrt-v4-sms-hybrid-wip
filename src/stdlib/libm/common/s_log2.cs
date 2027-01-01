// stdlib/libm/common/s_log2.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double log2(double x)
    {
        return Math.Log2(x);
    }
}
