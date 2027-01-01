// stdlib/libm/math/w_sinh.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double sinh(double x)
    {
        return Math.Sinh(x);
    }
}
