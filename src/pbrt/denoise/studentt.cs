// (not in pbrt-v4) denoise/studentt.cs
//
// The quantiles of Student's t distribution that the statistical denoisers (statdenoiser.cs) test with. The authors' code looks them up in tables of
// 1024 values, one for each number of degrees of freedom (the table of alpha = 0.005 is the one that the papers use). The table here is calculated
// from the regularised incomplete beta function, to the same values.

using System;

namespace pbrt
{
    public static class StudentT
    {
        public const int TableSize = 1024;
        public const int MaximumIndex = 1023;

        // The upper tail probability alpha: the quantile is the one of 1 - alpha / 2 (two sided). The default is the one of the papers.
        public const double DefaultAlpha = 0.005;

        private static readonly object tableLock = new object();
        private static double cachedAlpha = -1.0;
        private static float[] cachedTable;

        // The quantile 1 - alpha / 2 of the distribution with degrees (Student's t) degrees of freedom
        public static double Quantile(double degrees, double alpha)
        {
            // The probability that |T| > t is the regularised incomplete beta function of x = degrees / (degrees + t^2) with (degrees / 2, 1 / 2).
            // It grows with x, so x is found by bisection
            double low = 0.0;
            double high = 1.0;
            for (int iteration = 0; iteration < 200; ++iteration)
            {
                double middle = 0.5 * (low + high);
                if (RegularisedIncompleteBeta(0.5 * degrees, 0.5, middle) < alpha)
                {
                    low = middle;
                }
                else
                {
                    high = middle;
                }
            }
            double x = 0.5 * (low + high);
            return Math.Sqrt(degrees * (1.0 - x) / x);
        }

        // The table of the quantiles: entry k is the quantile for k + 1 degrees of freedom (the index of the authors' code is the number of
        // degrees of freedom minus one)
        public static float[] Table(double alpha)
        {
            lock (tableLock)
            {
                if (cachedTable != null && cachedAlpha == alpha)
                {
                    return cachedTable;
                }
                float[] table = new float[TableSize];
                System.Threading.Tasks.Parallel.For(0, TableSize, delegate (int k)
                {
                    table[k] = (float)Quantile(k + 1, alpha);
                });
                cachedTable = table;
                cachedAlpha = alpha;
                return table;
            }
        }

        // The normal quantile 1 - alpha / 2 (2.80703 for alpha = 0.005, the z of the Bonett test)
        public static double NormalQuantile(double alpha)
        {
            double low = 0.0;
            double high = 40.0;
            for (int iteration = 0; iteration < 200; ++iteration)
            {
                double middle = 0.5 * (low + high);
                // The probability that |Z| > middle
                if (Erfc(middle / Math.Sqrt(2.0)) > alpha)
                {
                    low = middle;
                }
                else
                {
                    high = middle;
                }
            }
            return 0.5 * (low + high);
        }

        private static double Erfc(double x)
        {
            // (Numerical Recipes: erfc by a Chebyshev fit with a relative error below 1.2e-7 is too coarse for the quantile, so the continued fraction of the
            // incomplete gamma function is used: erfc(x) = Q(1/2, x^2))
            return 1.0 - RegularisedLowerGamma(0.5, x * x);
        }

        private static double RegularisedLowerGamma(double a, double x)
        {
            if (x <= 0.0)
            {
                return 0.0;
            }
            double logGamma = LogGamma(a);
            if (x < a + 1.0)
            {
                double sum = 1.0 / a;
                double term = sum;
                double denominator = a;
                for (int i = 0; i < 1000; ++i)
                {
                    denominator += 1.0;
                    term *= x / denominator;
                    sum += term;
                    if (Math.Abs(term) < Math.Abs(sum) * 1e-16)
                    {
                        break;
                    }
                }
                return sum * Math.Exp(-x + a * Math.Log(x) - logGamma);
            }
            double tiny = 1e-300;
            double b = x + 1.0 - a;
            double c = 1.0 / tiny;
            double d = 1.0 / b;
            double h = d;
            for (int i = 1; i < 1000; ++i)
            {
                double an = -i * (i - a);
                b += 2.0;
                d = an * d + b;
                if (Math.Abs(d) < tiny)
                {
                    d = tiny;
                }
                c = b + an / c;
                if (Math.Abs(c) < tiny)
                {
                    c = tiny;
                }
                d = 1.0 / d;
                double delta = d * c;
                h *= delta;
                if (Math.Abs(delta - 1.0) < 1e-16)
                {
                    break;
                }
            }
            return 1.0 - Math.Exp(-x + a * Math.Log(x) - logGamma) * h;
        }

        private static double LogGamma(double x)
        {
            // Lanczos approximation (g = 7, n = 9)
            double[] coefficients =
            {
                0.99999999999980993, 676.5203681218851, -1259.1392167224028, 771.32342877765313, -176.61502916214059,
                12.507343278686905, -0.13857109526572012, 9.9843695780195716e-6, 1.5056327351493116e-7
            };
            if (x < 0.5)
            {
                return Math.Log(Math.PI / Math.Abs(Math.Sin(Math.PI * x))) - LogGamma(1.0 - x);
            }
            x -= 1.0;
            double sum = coefficients[0];
            double t = x + 7.5;
            for (int i = 1; i < 9; ++i)
            {
                sum += coefficients[i] / (x + i);
            }
            return 0.5 * Math.Log(2.0 * Math.PI) + (x + 0.5) * Math.Log(t) - t + Math.Log(sum);
        }

        private static double RegularisedIncompleteBeta(double a, double b, double x)
        {
            if (x <= 0.0)
            {
                return 0.0;
            }
            if (x >= 1.0)
            {
                return 1.0;
            }
            double front = Math.Exp(LogGamma(a + b) - LogGamma(a) - LogGamma(b) + a * Math.Log(x) + b * Math.Log(1.0 - x));
            if (x < (a + 1.0) / (a + b + 2.0))
            {
                return front * BetaContinuedFraction(a, b, x) / a;
            }
            return 1.0 - front * BetaContinuedFraction(b, a, 1.0 - x) / b;
        }

        private static double BetaContinuedFraction(double a, double b, double x)
        {
            double tiny = 1e-300;
            double qab = a + b;
            double qap = a + 1.0;
            double qam = a - 1.0;
            double c = 1.0;
            double d = 1.0 - qab * x / qap;
            if (Math.Abs(d) < tiny)
            {
                d = tiny;
            }
            d = 1.0 / d;
            double h = d;
            for (int m = 1; m <= 1000; ++m)
            {
                int m2 = 2 * m;
                double aa = m * (b - m) * x / ((qam + m2) * (a + m2));
                d = 1.0 + aa * d;
                if (Math.Abs(d) < tiny)
                {
                    d = tiny;
                }
                c = 1.0 + aa / c;
                if (Math.Abs(c) < tiny)
                {
                    c = tiny;
                }
                d = 1.0 / d;
                h *= d * c;
                aa = -(a + m) * (qab + m) * x / ((a + m2) * (qap + m2));
                d = 1.0 + aa * d;
                if (Math.Abs(d) < tiny)
                {
                    d = tiny;
                }
                c = 1.0 + aa / c;
                if (Math.Abs(c) < tiny)
                {
                    c = tiny;
                }
                d = 1.0 / d;
                double delta = d * c;
                h *= delta;
                if (Math.Abs(delta - 1.0) < 1e-15)
                {
                    break;
                }
            }
            return h;
        }
    }
}
