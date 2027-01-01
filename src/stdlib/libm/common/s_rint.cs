// stdlib/libm/common/s_rint.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double rint(double x)
    {
        return Math.Round(x, MidpointRounding.ToEven);
    }
}
