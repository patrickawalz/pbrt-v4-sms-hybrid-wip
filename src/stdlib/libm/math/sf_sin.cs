// stdlib/libm/math/sf_sin.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static float sinf(float x)
    {
        return MathF.Sin(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float sin(float x)
    {
        return MathF.Sin(x);
    }
}
