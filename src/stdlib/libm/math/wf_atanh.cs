// stdlib/libm/math/wf_atanh.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static float atanhf(float x)
    {
        return MathF.Atanh(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float atanh(float x)
    {
        return MathF.Atanh(x);
    }
}
