// stdlib/libm/common/sf_modf.cs

using System;

static partial class std
{
    public static unsafe float modff(float x, float* iptr)
    {
        __int32_t i0, j0;
        __uint32_t i;
        GET_FLOAT_WORD(out i0, x);
        j0 = ((i0 >> 23) & 0xff) - 0x7f;    /* exponent of x */
        if (j0 < 23) {           /* integer part in x */
            if (j0 < 0) {           /* |x|<1 */
                SET_FLOAT_WORD(out *iptr, (__int32_t)(i0 & 0x80000000)); /* *iptr = +-0 */
                return x;
            } else {
                i = (__uint32_t)((0x007fffff) >> j0);
                if ((i0 & i) == 0) {           /* x is integral */
                    *iptr = x;
                    SET_FLOAT_WORD(out x, (__int32_t)(i0 & 0x80000000)); /* return +-0 */
                    return x;
                } else {
                    SET_FLOAT_WORD(out *iptr, (__int32_t)(i0 & (~i)));
                    return x - *iptr;
                }
            }
        } else {           /* no fraction part */
            *iptr = x;
            if (__fpclassifyf(x) == FP_NAN) return *iptr = x + x; /* x is NaN, return NaN */
            SET_FLOAT_WORD(out x, (__int32_t)(i0 & 0x80000000)); /* return +-0 */
            return x;
        }
    }

    public static unsafe float modf(float x, float* ip)
    {
        *ip = MathF.Truncate(x);
        return float.IsInfinity(x) ? MathF.CopySign(0f, x) : x - *ip;
    }
}
