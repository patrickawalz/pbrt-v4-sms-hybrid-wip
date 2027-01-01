// stdlib/libm/common/sf_copysign.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static float copysignf(float x, float y)
    {
        return MathF.CopySign(x, y);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float copysign(float x, float y)
    {
        return MathF.CopySign(x, y);
    }
}
