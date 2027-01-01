// stdlib/libm/common/s_sincos.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static (double Sin, double Cos) sincos(double x)
    {
        return Math.SinCos(x);
    }
}
