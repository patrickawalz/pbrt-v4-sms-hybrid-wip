// stdlib/libm/math/s_tan.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double tan(double x)
    {
        return Math.Tan(x);
    }
}
