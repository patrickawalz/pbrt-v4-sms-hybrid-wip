// stdlib/libm/common/sf_fma.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static float fmaf(float x, float y, float z)
    {
        return MathF.FusedMultiplyAdd(x, y, z);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float fma(float a, float b, float c)
    {
        return MathF.FusedMultiplyAdd(a, b, c);
    }
}
