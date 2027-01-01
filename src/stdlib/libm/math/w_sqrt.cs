// stdlib/libm/math/w_sqrt.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double sqrt(double x)
    {
        return Math.Sqrt(x);
    }
}
