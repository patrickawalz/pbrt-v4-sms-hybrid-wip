// stdlib/libm/common/sf_cbrt.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float cbrt(float x)
    {
        return MathF.Cbrt(x);
    }
}
