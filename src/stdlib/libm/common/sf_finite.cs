// stdlib/libm/common/sf_finite.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static unsafe bool finitef(float x)
    {
        return Single.IsFinite(x);
    }

    public static bool finite(float x)
    {
        return finitef(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool isfinite(float x)
    {
        return float.IsFinite(x);
    }
}
