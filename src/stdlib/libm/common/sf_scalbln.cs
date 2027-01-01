// stdlib/libm/common/sf_scalbln.cs

using System;
using static constants;

file static class constants
{
    public const float two25 = (float)3.355443200e+07;	/* 0x4c000000 */
    public const float twom25 = (float)2.9802322388e-08;	/* 0x33000000 */
    public const float huge = (float)1.0e+30;
    public const float tiny = (float)1.0e-30;
}

static partial class std
{
    public static float scalblnf(float x, long n)
    {
        __int32_t k, ix;
        GET_FLOAT_WORD(out ix, x);
        k = (ix & 0x7f800000) >> 23;        /* extract exponent */
        if (k == 0) {               /* 0 or subnormal x */
            if ((ix & 0x7fffffff) == 0) return x; /* +-0 */
            x *= two25;
            GET_FLOAT_WORD(out ix, x);
            k = ((ix & 0x7f800000) >> 23) - 25;
        }
        if (k == 0xff) return x + x;        /* NaN or Inf */
        k = (__int32_t)(k + n);
        if (n > 50000 || k > 0xfe)
            return huge * copysignf(huge, x); /* overflow  */
        if (n < -50000)
            return tiny * copysignf(tiny, x);   /*underflow*/
        if (k > 0)              /* normal result */
        { SET_FLOAT_WORD(out x, (__int32_t)((ix & 0x807fffff) | (k << 23))); return x; }
        if (k <= -25)
            return tiny * copysignf(tiny, x);   /*underflow*/
        k += 25;                /* subnormal result */
        SET_FLOAT_WORD(out x, (__int32_t)((ix & 0x807fffff) | (k << 23)));
        return x * twom25;
    }

    public static float scalbln(float x, long n)
    {
        return scalblnf(x, n);
    }
}
