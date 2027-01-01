// stdlib/libm/math/w_lgamma.cs

using System;

static partial class std
{
    // lgamma: Lanczos approximation (g = 607/128, 15 terms; ~1e-15 relative accuracy)
        private static readonly double[] lgammaCoef = {
        0.99999999999999709182, 57.156235665862923517, -59.597960355475491248,
        14.136097974741747174, -0.49191381609762019978, .33994649984811888699e-4,
        .46523628927048575665e-4, -.98374475304879564677e-4, .15808870322491248884e-3,
        -.21026444172410488319e-3, .21743961811521264320e-3, -.16431810653676389022e-3,
        .84418223983852743293e-4, -.26190838401581408670e-4, .36899182659531622704e-5 };

    public static double lgamma(double x)
    {
        if (double.IsNaN(x)) return x;
        if (x <= 0 && Math.Floor(x) == x) return double.PositiveInfinity;
        if (x < 0.5)  // reflection: Gamma(x) Gamma(1-x) = pi / sin(pi x)
            return Math.Log(Math.PI / Math.Abs(Math.Sin(Math.PI * x))) - lgamma(1.0 - x);
        double y = x, tmp = x + 5.24218750000000000;
        tmp = (x + 0.5) * Math.Log(tmp) - tmp;
        double ser = 0.999999999999997092;
        for (int j = 1; j < 15; ++j) ser += lgammaCoef[j] / ++y;
        return tmp + Math.Log(2.5066282746310005 * ser / x);
    }

    public static float lgamma(float x)
    {
        return (float)lgamma((double)x);
    }
}
