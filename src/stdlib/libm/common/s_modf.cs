// stdlib/libm/common/s_modf.cs

using System;

static partial class std
{
    public static unsafe double modf(double x, double* ip)
    {
        *ip = Math.Truncate(x);
        return double.IsInfinity(x) ? Math.CopySign(0.0, x) : x - *ip;
    }
}
