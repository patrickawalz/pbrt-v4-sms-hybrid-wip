// stdlib/libm/math/w_pow.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double pow(double x, double y)
    {
        return Math.Pow(x, y);
    }
}
