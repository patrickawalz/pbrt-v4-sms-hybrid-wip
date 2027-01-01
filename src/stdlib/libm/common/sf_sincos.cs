// stdlib/libm/common/sf_sincos.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static (float Sin, float Cos) sincos(float x)
    {
        return MathF.SinCos(x);
    }
}
