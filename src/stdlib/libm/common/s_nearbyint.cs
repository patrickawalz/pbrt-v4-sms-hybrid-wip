// stdlib/libm/common/s_nearbyint.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double nearbyint(double x)
    {
        return Math.Round(x, MidpointRounding.ToEven);
    }
}
