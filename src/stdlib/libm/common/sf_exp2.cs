// stdlib/libm/common/sf_exp2.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float exp2(float x)
    {
        return MathF.Pow(2f, x);
    }
}
