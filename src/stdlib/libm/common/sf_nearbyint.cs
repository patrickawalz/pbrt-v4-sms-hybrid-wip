// stdlib/libm/common/sf_nearbyint.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float nearbyint(float x)
    {
        return MathF.Round(x, MidpointRounding.ToEven);
    }
}
