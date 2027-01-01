// stdlib/libm/math/ef_exp.cs

using System;
using static constants;

file static class constants
{
    public const float one = (float)1.0;

    public static readonly float[] halF = { (float)0.5, (float)-0.5 };

    public const float huge = (float)1.0e+30;
    public const float twom100 = (float)7.8886090522e-31; /* 2**-100=0x0d800000 */

    public static readonly float[] ln2HI = { (float)6.9313812256e-01, /* 0x3f317180 */
                                             (float)-6.9313812256e-01 };	/* 0xbf317180 */

    public static readonly float[] ln2LO = { (float)9.0580006145e-06, /* 0x3717f7d1 */
                                             (float)-9.0580006145e-06 };	/* 0xb717f7d1 */

    public const float invln2 = (float)1.4426950216e+00; 		/* 0x3fb8aa3b */
    public const float P1 = (float)1.6666667163e-01; /* 0x3e2aaaab */
    public const float P2 = (float)-2.7777778450e-03; /* 0xbb360b61 */
    public const float P3 = (float)6.6137559770e-05; /* 0x388ab355 */
    public const float P4 = (float)-1.6533901999e-06; /* 0xb5ddea0e */
    public const float P5 = (float)4.1381369442e-08; /* 0x3331bb4c */
}

static partial class std
{
    public static float __ieee754_expf(float x)
    {
        float y, hi = default, lo = default, c, t;
        __int32_t k = 0, xsb, sx;
        __uint32_t hx;

        GET_FLOAT_WORD(out sx, x);
        xsb = (sx >> 31) & 1;       /* sign bit of x */
        hx = (__uint32_t)(sx & 0x7fffffff);       /* high word of |x| */

        /* filter out non-finite argument */
        if (FLT_UWORD_IS_NAN(hx))
            return x + x;       /* NaN */
        if (FLT_UWORD_IS_INFINITE(hx))
            return (xsb == 0) ? x : 0.0f;        /* exp(+-inf)={inf,0} */
        if (sx > FLT_UWORD_LOG_MAX)
            return huge * huge; /* overflow */
        if (sx < 0 && hx > FLT_UWORD_LOG_MIN)
            return twom100 * twom100; /* underflow */

        /* argument reduction */
        if (hx > 0x3eb17218) {       /* if  |x| > 0.5 ln2 */
            if (hx < 0x3F851592) {   /* and |x| < 1.5 ln2 */
                hi = x - ln2HI[xsb]; lo = ln2LO[xsb]; k = 1 - xsb - xsb;
            } else {
                k = (__int32_t)(invln2 * x + halF[xsb]);
                t = k;
                hi = x - t * ln2HI[0];  /* t*ln2HI is exact here */
                lo = t * ln2LO[0];
            }
            x = hi - lo;
        }
        else if (hx < 0x34000000) {   /* when |x|<2**-23 */
            if (huge + x > one) return one + x;/* trigger inexact */
        }

        /* x is now in primary range */
        t = x * x;
        c = x - t * (P1 + t * (P2 + t * (P3 + t * (P4 + t * P5))));
        if (k == 0) return one - ((x * c) / (c - (float)2.0) - x);
        else y = one - ((lo - (x * c) / ((float)2.0 - c)) - hi);
        if (k >= -125) {
            __uint32_t hy;
            GET_FLOAT_WORD(out hy, y);
            SET_FLOAT_WORD(out y, (__int32_t)(hy + (k << 23)));  /* add k to y's exponent */
            return y;
        } else {
            __uint32_t hy;
            GET_FLOAT_WORD(out hy, y);
            SET_FLOAT_WORD(out y, (__int32_t)(hy + ((k + 100) << 23)));  /* add k to y's exponent */
            return y * twom100;
        }
    }
}
