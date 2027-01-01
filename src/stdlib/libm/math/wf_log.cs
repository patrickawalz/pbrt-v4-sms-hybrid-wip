// stdlib/libm/math/wf_log.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static float logf(float x)
    {
        return MathF.Log(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float log(float x)
    {
        return MathF.Log(x);
    }
}
