// stdlib/libm/math/wf_pow.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float pow(float x, float y)
    {
        return MathF.Pow(x, y);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float powf(float x, float y)
    {
        return MathF.Pow(x, y);
    }
}
