// stdlib/libm/math/wf_hypot.cs

using System;

static partial class std
{
    public static float hypot(float x, float y)
    {
        x = MathF.Abs(x); y = MathF.Abs(y);
        if (float.IsInfinity(x) || float.IsInfinity(y)) return float.PositiveInfinity;
        if (x < y) { float t = x; x = y; y = t; }
        if (x == 0) return 0;
        float r = y / x;
        return x * MathF.Sqrt(1 + r * r);
    }
}
