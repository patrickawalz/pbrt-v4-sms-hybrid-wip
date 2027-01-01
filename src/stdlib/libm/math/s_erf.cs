// stdlib/libm/math/s_erf.cs

using System;

static partial class std
{
    // erf / erfc / gamma-free special functions
        // erf via Taylor series for |x| < 3 and a continued fraction for erfc beyond.
    public static double erf(double x)
    {
        if (double.IsNaN(x)) return x;
        double ax = Math.Abs(x);
        if (ax > 6.0) return x > 0 ? 1.0 : -1.0;
        if (ax < 3.0)
        {
            double sum = ax, term = ax, x2 = ax * ax;
            for (int n = 1; n < 100; ++n)
            {
                term *= -x2 / n;
                double add = term / (2 * n + 1);
                sum += add;
                if (Math.Abs(add) < 1e-17 * Math.Abs(sum)) break;
            }
            double r = 1.1283791670955126 * sum;
            return x < 0 ? -r : r;
        }
        double e = erfc_cf(ax);
        return x > 0 ? 1.0 - e : e - 1.0;
    }

    public static float erf(float x)
    {
        return (float)erf((double)x);
    }

    public static double erfc(double x)
    {
        return x >= 3.0 ? erfc_cf(x) : 1.0 - erf(x);
    }

    public static float erfc(float x)
    {
        return (float)erfc((double)x);
    }

    private static double erfc_cf(double x)
    {
        // erfc(x) = exp(-x^2)/sqrt(pi) / (x + (1/2)/(x + (2/2)/(x + (3/2)/(x + ...)))), x >= 3
        double t = x;
        for (int n = 240; n >= 1; --n)
            t = x + (n * 0.5) / t;
        return Math.Exp(-x * x) / (Math.Sqrt(Math.PI) * t);
    }
}
