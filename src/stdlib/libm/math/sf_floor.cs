// stdlib/libm/math/sf_floor.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static float floorf(float x)
    {
        return MathF.Floor(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float floor(float x)
    {
        return MathF.Floor(x);
    }
}
