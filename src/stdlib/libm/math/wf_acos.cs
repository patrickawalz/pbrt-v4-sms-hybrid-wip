// stdlib/libm/math/wf_acos.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static float acosf(float x)
    {
        return MathF.Acos(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float acos(float x)
    {
        return MathF.Acos(x);
    }
}
