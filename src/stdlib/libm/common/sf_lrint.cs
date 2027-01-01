// stdlib/libm/common/sf_lrint.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long lrint(float x)
    {
        return (long)MathF.Round(x, MidpointRounding.ToEven);
    }
}
