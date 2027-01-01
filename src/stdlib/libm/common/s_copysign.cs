// stdlib/libm/common/s_copysign.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double copysign(double x, double y)
    {
        return Math.CopySign(x, y);
    }
}
