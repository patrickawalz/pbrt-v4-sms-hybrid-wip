// stdlib/libm/common/sf_log1p.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float log1p(float x)
    {
        return (MathF.Abs(x) < 1e-4f) ? x - 0.5f * x * x + x * x * x * (1f / 3f) : MathF.Log(1f + x);
    }
}
