// stdlib/libm/common/s_trunc.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double trunc(double x)
    {
        return Math.Truncate(x);
    }
}
