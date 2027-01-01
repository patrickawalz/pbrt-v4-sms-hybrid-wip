// stdlib/libm/math/wf_log10.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float log10(float x)
    {
        return MathF.Log10(x);
    }
}
