// stdlib/libm/math/wf_asin.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static float asinf(float x)
    {
        return MathF.Asin(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float asin(float x)
    {
        return MathF.Asin(x);
    }
}
