// stdlib/libm/math/w_atanh.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double atanh(double x)
    {
        return Math.Atanh(x);
    }
}
