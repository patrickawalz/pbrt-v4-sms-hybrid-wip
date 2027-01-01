// stdlib/libm/common/s_signbit.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static bool __signbitf(float x)
    {
        __uint32_t w;

        GET_FLOAT_WORD(out w, x);

        return (w & 0x80000000) != 0;
    }

    public static bool __signbitd(double x)
    {
        __uint32_t msw;

        GET_HIGH_WORD(out msw, x);

        return (msw & 0x80000000) != 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool signbit(double x)
    {
        return double.IsNegative(x);
    }
}
