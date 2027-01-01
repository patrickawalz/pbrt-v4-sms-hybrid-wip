// stdlib/libm/common/sf_nextafter.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float nextafter(float x, float y)
    {
        if (float.IsNaN(x) || float.IsNaN(y)) return float.NaN;
        if (x == y) return y;
        return (y > x) ? MathF.BitIncrement(x) : MathF.BitDecrement(x);
    }
}
