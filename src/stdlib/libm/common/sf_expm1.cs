// stdlib/libm/common/sf_expm1.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float expm1(float x)
    {
        return (MathF.Abs(x) < 1e-4f) ? x + 0.5f * x * x + x * x * x * (1f / 6f) : MathF.Exp(x) - 1f;
    }
}
