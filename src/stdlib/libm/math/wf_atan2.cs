// stdlib/libm/math/wf_atan2.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static float atan2f(float y, float x)
    {
        return MathF.Atan2(y, x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float atan2(float y, float x)
    {
        return MathF.Atan2(y, x);
    }
}
