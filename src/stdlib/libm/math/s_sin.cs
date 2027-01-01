// stdlib/libm/math/s_sin.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double sin(double x)
    {
        return Math.Sin(x);
    }
}
