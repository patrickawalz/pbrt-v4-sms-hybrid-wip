// stdlib/libm/math/wf_exp.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float exp(float x)
    {
        return MathF.Exp(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float expf(float x)
    {
        return MathF.Exp(x);
    }
}
