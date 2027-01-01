// stdlib/libm/common/sf_log2.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float log2(float x)
    {
        return MathF.Log2(x);
    }
}
