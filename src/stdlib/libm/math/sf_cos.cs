// stdlib/libm/math/sf_cos.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static float cosf(float x)
    {
        return MathF.Cos(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float cos(float x)
    {
        return MathF.Cos(x);
    }
}
