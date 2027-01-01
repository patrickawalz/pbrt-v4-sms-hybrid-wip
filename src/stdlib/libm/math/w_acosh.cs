// stdlib/libm/math/w_acosh.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double acosh(double x)
    {
        return Math.Acosh(x);
    }
}
