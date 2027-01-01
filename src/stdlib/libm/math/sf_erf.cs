// stdlib/libm/math/sf_erf.cs

using System;
using static constants;

file static class constants
{
    public const float tiny = (float)1e-30;
    public const float half = (float)5.0000000000e-01; /* 0x3F000000 */
    public const float one = (float)1.0000000000e+00; /* 0x3F800000 */
    public const float two = (float)2.0000000000e+00; /* 0x40000000 */

    public const float erx = (float)8.4506291151e-01; /* 0x3f58560b */
    /*
     * Coefficients for approximation to  erf on [0;0.84375]
     */
    public const float efx = (float)1.2837916613e-01; /* 0x3e0375d4 */
    public const float efx8 = (float)1.0270333290e+00; /* 0x3f8375d4 */
    public const float pp0 = (float)1.2837916613e-01; /* 0x3e0375d4 */
    public const float pp1 = (float)-3.2504209876e-01; /* 0xbea66beb */
    public const float pp2 = (float)-2.8481749818e-02; /* 0xbce9528f */
    public const float pp3 = (float)-5.7702702470e-03; /* 0xbbbd1489 */
    public const float pp4 = (float)-2.3763017452e-05; /* 0xb7c756b1 */
    public const float qq1 = (float)3.9791721106e-01; /* 0x3ecbbbce */
    public const float qq2 = (float)6.5022252500e-02; /* 0x3d852a63 */
    public const float qq3 = (float)5.0813062117e-03; /* 0x3ba68116 */
    public const float qq4 = (float)1.3249473704e-04; /* 0x390aee49 */
    public const float qq5 = (float)-3.9602282413e-06; /* 0xb684e21a */
    /*
     * Coefficients for approximation to  erf  in [0.84375;1.25] 
     */
    public const float pa0 = (float)-2.3621185683e-03; /* 0xbb1acdc6 */
    public const float pa1 = (float)4.1485610604e-01; /* 0x3ed46805 */
    public const float pa2 = (float)-3.7220788002e-01; /* 0xbebe9208 */
    public const float pa3 = (float)3.1834661961e-01; /* 0x3ea2fe54 */
    public const float pa4 = (float)-1.1089469492e-01; /* 0xbde31cc2 */
    public const float pa5 = (float)3.5478305072e-02; /* 0x3d1151b3 */
    public const float pa6 = (float)-2.1663755178e-03; /* 0xbb0df9c0 */
    public const float qa1 = (float)1.0642088205e-01; /* 0x3dd9f331 */
    public const float qa2 = (float)5.4039794207e-01; /* 0x3f0a5785 */
    public const float qa3 = (float)7.1828655899e-02; /* 0x3d931ae7 */
    public const float qa4 = (float)1.2617121637e-01; /* 0x3e013307 */
    public const float qa5 = (float)1.3637083583e-02; /* 0x3c5f6e13 */
    public const float qa6 = (float)1.1984500103e-02; /* 0x3c445aa3 */
    /*
     * Coefficients for approximation to  erfc in [1.25;1/0.35]
     */
    public const float ra0 = (float)-9.8649440333e-03; /* 0xbc21a093 */
    public const float ra1 = (float)-6.9385856390e-01; /* 0xbf31a0b7 */
    public const float ra2 = (float)-1.0558626175e+01; /* 0xc128f022 */
    public const float ra3 = (float)-6.2375331879e+01; /* 0xc2798057 */
    public const float ra4 = (float)-1.6239666748e+02; /* 0xc322658c */
    public const float ra5 = (float)-1.8460508728e+02; /* 0xc3389ae7 */
    public const float ra6 = (float)-8.1287437439e+01; /* 0xc2a2932b */
    public const float ra7 = (float)-9.8143291473e+00; /* 0xc11d077e */
    public const float sa1 = (float)1.9651271820e+01; /* 0x419d35ce */
    public const float sa2 = (float)1.3765776062e+02; /* 0x4309a863 */
    public const float sa3 = (float)4.3456588745e+02; /* 0x43d9486f */
    public const float sa4 = (float)6.4538726807e+02; /* 0x442158c9 */
    public const float sa5 = (float)4.2900814819e+02; /* 0x43d6810b */
    public const float sa6 = (float)1.0863500214e+02; /* 0x42d9451f */
    public const float sa7 = (float)6.5702495575e+00; /* 0x40d23f7c */
    public const float sa8 = (float)-6.0424413532e-02; /* 0xbd777f97 */
    /*
     * Coefficients for approximation to  erfc in [1/.35;28]
     */
    public const float rb0 = (float)-9.8649431020e-03; /* 0xbc21a092 */
    public const float rb1 = (float)-7.9928326607e-01; /* 0xbf4c9dd4 */
    public const float rb2 = (float)-1.7757955551e+01; /* 0xc18e104b */
    public const float rb3 = (float)-1.6063638306e+02; /* 0xc320a2ea */
    public const float rb4 = (float)-6.3756646729e+02; /* 0xc41f6441 */
    public const float rb5 = (float)-1.0250950928e+03; /* 0xc480230b */
    public const float rb6 = (float)-4.8351919556e+02; /* 0xc3f1c275 */
    public const float sb1 = (float)3.0338060379e+01; /* 0x41f2b459 */
    public const float sb2 = (float)3.2579251099e+02; /* 0x43a2e571 */
    public const float sb3 = (float)1.5367296143e+03; /* 0x44c01759 */
    public const float sb4 = (float)3.1998581543e+03; /* 0x4547fdbb */
    public const float sb5 = (float)2.5530502930e+03; /* 0x451f90ce */
    public const float sb6 = (float)4.7452853394e+02; /* 0x43ed43a7 */
    public const float sb7 = (float)-2.2440952301e+01; /* 0xc1b38712 */
}

static partial class std
{
    public static float erff(float x)
    {
        int32_t hx, ix, i;
        float R, S, P, Q, s, y, z, r;
        GET_FLOAT_WORD(out hx, x);
        ix = hx & 0x7fffffff;
        if(!FLT_UWORD_IS_FINITE(ix)) {		/* erf(nan)=nan */
            i = (int32_t)((uint32_t)hx >> 31) << 1;
            return (float)(1 - i) + one / x;    /* erf(+-inf)=+-1 */
        }

        if (ix < 0x3f580000) {       /* |x|<0.84375 */
            if (ix < 0x31800000) {   /* |x|<2**-28 */
                if (ix < 0x04000000)
                    /*avoid underflow */
                    return (float)0.125 * ((float)8.0 * x + efx8 * x);
                return x + efx * x;
            }
            z = x * x;
            r = pp0 + z * (pp1 + z * (pp2 + z * (pp3 + z * pp4)));
            s = one + z * (qq1 + z * (qq2 + z * (qq3 + z * (qq4 + z * qq5))));
            y = r / s;
            return x + x * y;
        }
        if (ix < 0x3fa00000) {       /* 0.84375 <= |x| < 1.25 */
            s = fabsf(x) - one;
            P = pa0 + s * (pa1 + s * (pa2 + s * (pa3 + s * (pa4 + s * (pa5 + s * pa6)))));
            Q = one + s * (qa1 + s * (qa2 + s * (qa3 + s * (qa4 + s * (qa5 + s * qa6)))));
            if (hx >= 0) return erx + P / Q; else return -erx - P / Q;
        }
        if (ix >= 0x40c00000) {       /* inf>|x|>=6 */
            if (hx >= 0) return one - tiny; else return tiny - one;
        }
        x = fabsf(x);
        s = one / (x * x);
        if (ix < 0x4036DB6E) {   /* |x| < 1/0.35 */
            R = ra0 + s * (ra1 + s * (ra2 + s * (ra3 + s * (ra4 + s * (
                ra5 + s * (ra6 + s * ra7))))));
            S = one + s * (sa1 + s * (sa2 + s * (sa3 + s * (sa4 + s * (
                sa5 + s * (sa6 + s * (sa7 + s * sa8)))))));
        } else {   /* |x| >= 1/0.35 */
            R = rb0 + s * (rb1 + s * (rb2 + s * (rb3 + s * (rb4 + s * (
                rb5 + s * rb6)))));
            S = one + s * (sb1 + s * (sb2 + s * (sb3 + s * (sb4 + s * (
                sb5 + s * (sb6 + s * sb7))))));
        }
        GET_FLOAT_WORD(out ix, x);
        SET_FLOAT_WORD(out z, (int32_t)(ix & 0xfffff000));
        r = __ieee754_expf(-z * z - (float)0.5625) * __ieee754_expf((z - x) * (z + x) + R / S);
        if (hx >= 0) return one - r / x; else return r / x - one;
    }
}
