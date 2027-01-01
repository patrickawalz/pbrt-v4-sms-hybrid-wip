// stdlib/libm/math/sf_asinh.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float asinh(float x)
    {
        return MathF.Asinh(x);
    }
}
