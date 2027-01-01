// stdlib/libm/common/sf_scalbn.cs

using System;
using System.Runtime.CompilerServices;
using static constants;

file static class constants
{
    public const int OVERFLOW_INT = 50000;

    public const float two25 = (float)3.355443200e+07;	/* 0x4c000000 */
    public const float twom25 = (float)2.9802322388e-08;	/* 0x33000000 */
    public const float huge = (float)1.0e+30;
    public const float tiny = (float)1.0e-30;
}

static partial class std
{
    public static float scalbnf(float x, int n)
    {
        __int32_t k, ix;
        __uint32_t hx;

        GET_FLOAT_WORD(out ix, x);
        hx = (__uint32_t)(ix & 0x7fffffff);
        k = (__int32_t)(hx >> 23);       /* extract exponent */
        if (FLT_UWORD_IS_ZERO(hx))
            return x;
        if (!FLT_UWORD_IS_FINITE(hx))
            return x + x;       /* NaN or Inf */
        if (FLT_UWORD_IS_SUBNORMAL(hx)) {
            x *= two25;
            GET_FLOAT_WORD(out ix, x);
            k = ((ix & 0x7f800000) >> 23) - 25;
            if (n < -50000) return tiny * x;    /*underflow*/
        }
        if (n > OVERFLOW_INT)   /* in case integer overflow in n+k */
            return huge * copysignf(huge, x);   /*overflow*/
        k = k + n;
        if (k > FLT_LARGEST_EXP) return huge * copysignf(huge, x); /* overflow  */
        if (k > 0)              /* normal result */
        { SET_FLOAT_WORD(out x, (__int32_t)((ix & 0x807fffff) | (k << 23))); return x; }
        if (k < FLT_SMALLEST_EXP)
            return tiny * copysignf(tiny, x);   /*underflow*/
        k += 25;                /* subnormal result */
        SET_FLOAT_WORD(out x, (__int32_t)((ix & 0x807fffff) | (k << 23)));
        return x * twom25;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float scalbn(float x, int e)
    {
        return MathF.ScaleB(x, e);
    }
}
