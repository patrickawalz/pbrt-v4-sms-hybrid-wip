// stdlib/libm/math/sf_frexp.cs

using System;
using static constants;

file static class constants
{
    public const float two25 = 3.3554432000e+07f; /* 0x4c000000 */
}

static partial class std
{
    public static unsafe float frexpf(float x, int* eptr)
    {
        int32_t hx, ix;
        GET_FLOAT_WORD(out hx, x);
        ix = 0x7fffffff & hx;
        *eptr = 0;
        if (!FLT_UWORD_IS_FINITE(ix) || FLT_UWORD_IS_ZERO(ix)) return x;    /* 0,inf,nan */
        if (FLT_UWORD_IS_SUBNORMAL(ix)) {       /* subnormal */
            x *= two25;
            GET_FLOAT_WORD(out hx, x);
            ix = hx & 0x7fffffff;
            *eptr = -25;
        }
        *eptr += (ix >> 23) - 126;
        hx = (int32_t)((hx & 0x807fffff) | 0x3f000000);
        SET_FLOAT_WORD(out x, hx);
        return x;
    }

    public static unsafe float frexp(float x, int* eptr)
    {
        return frexpf(x, eptr);
    }
}
