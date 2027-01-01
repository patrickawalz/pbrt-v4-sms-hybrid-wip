// stdlib/libm/common/s_scalbln.cs

using System;
using static constants;

file static class constants
{
    public const double two54 = 1.80143985094819840000e+16; /* 0x43500000, 0x00000000 */
    public const double twom54 = 5.55111512312578270212e-17; /* 0x3C900000, 0x00000000 */
    public const double huge = 1.0e+300;
    public const double tiny = 1.0e-300;
}

static partial class std
{
    public static double scalbln(double x, long n)
    {
        __int32_t k, hx, lx;
        EXTRACT_WORDS(out hx, out lx, x);
        k = (hx & 0x7ff00000) >> 20;        /* extract exponent */
        if (k == 0) {               /* 0 or subnormal x */
            if ((lx | (hx & 0x7fffffff)) == 0) return x; /* +-0 */
            x *= two54;
            GET_HIGH_WORD(out hx, x);
            k = ((hx & 0x7ff00000) >> 20) - 54;
        }
        if (k == 0x7ff) return x + x;       /* NaN or Inf */
        k = (__int32_t)(k + n);
        if (n > 50000 || k > 0x7fe)
            return huge * copysign(huge, x); /* overflow  */
        if (n < -50000) return tiny * copysign(tiny, x); /*underflow*/
        if (k > 0)              /* normal result */
        { SET_HIGH_WORD(ref x, (__int32_t)((hx & 0x800fffff) | (k << 20))); return x; }
        if (k <= -54)
            return tiny * copysign(tiny, x);    /*underflow*/
        k += 54;                /* subnormal result */
        SET_HIGH_WORD(ref x, (__int32_t)((hx & 0x800fffff) | (k << 20)));
        return x * twom54;
    }
}
