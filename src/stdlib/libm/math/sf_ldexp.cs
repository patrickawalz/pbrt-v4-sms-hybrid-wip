// stdlib/libm/math/sf_ldexp.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static float ldexpf(float value, int exp)
    {
        if (!finitef(value) || value == (float)0.0) return value;
        value = scalbnf(value, exp);
        return value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ldexp(float x, int e)
    {
        return MathF.ScaleB(x, e);
    }
}
