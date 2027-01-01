// stdlib/libm/math/s_tanh.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double tanh(double x)
    {
        return Math.Tanh(x);
    }
}
