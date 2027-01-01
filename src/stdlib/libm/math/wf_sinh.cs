// stdlib/libm/math/wf_sinh.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float sinh(float x)
    {
        return MathF.Sinh(x);
    }
}
