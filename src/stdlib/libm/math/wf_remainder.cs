// stdlib/libm/math/wf_remainder.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float remainder(float x, float y)
    {
        return MathF.IEEERemainder(x, y);
    }
}
