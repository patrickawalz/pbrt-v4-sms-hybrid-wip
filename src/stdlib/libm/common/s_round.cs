// stdlib/libm/common/s_round.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double round(double x)
    {
        return Math.Round(x, MidpointRounding.AwayFromZero);
    }
}
