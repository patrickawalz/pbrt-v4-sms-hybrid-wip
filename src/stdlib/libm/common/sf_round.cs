// stdlib/libm/common/sf_round.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    // C++ round(): half away from zero
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float round(float x)
    {
        return MathF.Round(x, MidpointRounding.AwayFromZero);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float roundf(float x)
    {
        return round(x);
    }
}
