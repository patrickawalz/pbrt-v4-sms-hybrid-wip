// stdlib/libm/math/s_atan.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double atan(double x)
    {
        return Math.Atan(x);
    }
}
