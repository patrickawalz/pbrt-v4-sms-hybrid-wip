// stdlib/limits.cs

using System;

static partial class std
{
    public const int INT_MIN = (-2147483647 - 1);

    public const int INT_MAX = 2147483647;

    public const long LLONG_MAX = 9223372036854775807L;

    public const long LLONG_MIN = (-9223372036854775807L - 1);

    public static unsafe class numeric_limits_float
    {
        public const float max       = float.MaxValue;
        public const float lowest    = float.MinValue;
        public const float min       = 1.17549435e-38f;   // smallest normal
        public const float denorm_min= float.Epsilon;
        public const float epsilon   = 1.1920929e-07f;    // 2^-23
        public const float infinity  = float.PositiveInfinity;
        public const float quiet_NaN = float.NaN;
    }

    public static unsafe class numeric_limits_double
    {
        public const double max       = double.MaxValue;
        public const double lowest    = double.MinValue;
        public const double min       = 2.2250738585072014e-308;
        public const double denorm_min= double.Epsilon;
        public const double epsilon   = 2.220446049250313e-16;
        public const double infinity  = double.PositiveInfinity;
        public const double quiet_NaN = double.NaN;
    }
}
