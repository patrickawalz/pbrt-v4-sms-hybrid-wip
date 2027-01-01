// stdlib/libm/math/wf_sqrt.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float sqrt(float x)
    {
        return MathF.Sqrt(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float sqrtf(float x)
    {
        return MathF.Sqrt(x);
    }
}
