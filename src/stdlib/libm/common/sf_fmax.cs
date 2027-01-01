// stdlib/libm/common/sf_fmax.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static float fmaxf(float x, float y)
    {
        return Math.Max(x, y);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float fmax(float a, float b)
    {
        return float.IsNaN(a) ? b : float.IsNaN(b) ? a : (a < b ? b : a);
    }
}
