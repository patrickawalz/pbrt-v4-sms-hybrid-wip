// stdlib/libm/math/sf_tan.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static float tanf(float x)
    {
        return MathF.Tan(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float tan(float x)
    {
        return MathF.Tan(x);
    }
}
