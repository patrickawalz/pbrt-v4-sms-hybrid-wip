// stdlib/libm/math/wf_cosh.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static float coshf(float x)
    {
        return MathF.Cosh(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float cosh(float x)
    {
        return MathF.Cosh(x);
    }
}
