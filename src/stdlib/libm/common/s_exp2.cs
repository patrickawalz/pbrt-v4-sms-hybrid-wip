// stdlib/libm/common/s_exp2.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double exp2(double x)
    {
        return Math.Pow(2.0, x);
    }
}
