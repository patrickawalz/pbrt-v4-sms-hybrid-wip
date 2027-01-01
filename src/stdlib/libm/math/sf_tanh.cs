// stdlib/libm/math/sf_tanh.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float tanh(float x)
    {
        return MathF.Tanh(x);
    }
}
