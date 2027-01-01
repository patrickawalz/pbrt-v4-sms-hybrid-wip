// stdlib/libm/math/sf_fabs.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static float fabs(float x)
    {
        return Math.Abs(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float abs(float x)
    {
        return MathF.Abs(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float fabsf(float x)
    {
        return MathF.Abs(x);
    }
}
