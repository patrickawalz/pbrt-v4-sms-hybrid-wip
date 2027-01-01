// stdlib/libm/math/w_acos.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double acos(double x)
    {
        return Math.Acos(x);
    }
}
