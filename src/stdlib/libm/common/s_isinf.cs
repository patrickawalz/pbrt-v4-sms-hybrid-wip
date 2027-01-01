// stdlib/libm/common/s_isinf.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool isinf(double x)
    {
        return double.IsInfinity(x);
    }
}
