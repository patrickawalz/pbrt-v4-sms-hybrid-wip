// stdlib/libm/math/sf_ceil.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static float ceilf(float x)
    {
        return MathF.Ceiling(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ceil(float x)
    {
        return MathF.Ceiling(x);
    }
}
