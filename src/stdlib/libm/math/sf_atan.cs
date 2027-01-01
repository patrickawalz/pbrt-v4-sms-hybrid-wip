// stdlib/libm/math/sf_atan.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float atan(float x)
    {
        return MathF.Atan(x);
    }
}
