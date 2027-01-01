// stdlib/libm/math/w_exp.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double exp(double x)
    {
        return Math.Exp(x);
    }
}
