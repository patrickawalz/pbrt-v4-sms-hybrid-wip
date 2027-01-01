// stdlib/libm/math/s_cos.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double cos(double x)
    {
        return Math.Cos(x);
    }
}
