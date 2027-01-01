// stdlib/libm/common/sf_isinf.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static bool isinff(float x)
    {
        return Single.IsInfinity(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool isinf(float x)
    {
        return float.IsInfinity(x);
    }
}
