// stdlib/libm/common/sf_rint.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float rint(float x)
    {
        return MathF.Round(x, MidpointRounding.ToEven);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float rintf(float x)
    {
        return MathF.Round(x, MidpointRounding.ToEven);
    }
}
