// stdlib/libm/math/w_fmod.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double fmod(double x, double y)
    {
        return x % y;
    }
}
