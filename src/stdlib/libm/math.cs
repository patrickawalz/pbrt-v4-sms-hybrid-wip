// stdlib/libm/math.cs

using System;

static partial class std
{
    public const __int32_t _DENORM = (-2);

    public const __int32_t _FINITE = (-1);

    public const __int32_t _INFCODE = 1;

    public const __int32_t _NANCODE = 2;

    public const __int32_t FP_NAN = _NANCODE;

    public const __int32_t FP_INFINITE = _INFCODE;

    public const __int32_t FP_ZERO = 0;

    public const __int32_t FP_SUBNORMAL = _DENORM;

    public const __int32_t FP_NORMAL = _FINITE;

    public static int fpclassify(float x)
    {
        return __fpclassifyf(x);
    }

    public static int fpclassify(double x)
    {
        return __fpclassifyd(x);
    }

    public static bool isnormal(float x)
    {
        return fpclassify(x) == FP_NORMAL;
    }

    public static bool isnormal(double x)
    {
        return fpclassify(x) == FP_NORMAL;
    }

    public const double M_PI = 3.14159265358979323846;

    public const double M_PI_2 = 1.57079632679489661923;

    public const double M_PI_4 = 0.78539816339744830962;

    public const double M_1_PI = 0.31830988618379067154;

    public const double M_E  = 2.7182818284590452354;
}
