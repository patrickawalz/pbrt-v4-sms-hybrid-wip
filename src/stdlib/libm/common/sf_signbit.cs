// stdlib/libm/common/sf_signbit.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool signbit(float x)
    {
        return float.IsNegative(x);
    }
}
