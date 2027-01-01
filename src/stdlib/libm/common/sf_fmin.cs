// stdlib/libm/common/sf_fmin.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static float fminf(float x, float y)
    {
        return Math.Min(x, y);
    }

    // fmin/fmax: NaN-ignoring
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float fmin(float a, float b)
    {
        return float.IsNaN(a) ? b : float.IsNaN(b) ? a : (b < a ? b : a);
    }
}
