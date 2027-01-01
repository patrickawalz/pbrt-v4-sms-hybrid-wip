// stdlib/libm/math/wf_acosh.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static float acoshf(float x)
    {
        return MathF.Acosh(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float acosh(float x)
    {
        return MathF.Acosh(x);
    }
}
