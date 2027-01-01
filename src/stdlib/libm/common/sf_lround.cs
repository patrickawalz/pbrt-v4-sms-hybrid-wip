// stdlib/libm/common/sf_lround.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long lround(float x)
    {
        return (long)MathF.Round(x, MidpointRounding.AwayFromZero);
    }
}
