// stdlib/libstdcxx/cmath.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double floor(int x)
    {
        return x;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double cbrt(int x)
    {
        return Math.Cbrt(x);
    }

    // <cmath> takes an integer argument as a double (and a float with an integer as doubles), which C#'s overload resolution would
    // not: of sqrt(float) and sqrt(double) it prefers the float for an int.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double sqrt(int x)
    {
        return Math.Sqrt(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double sqrt(long x)
    {
        return Math.Sqrt(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double cos(int x)
    {
        return Math.Cos(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double exp(int x)
    {
        return Math.Exp(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double atan(int x)
    {
        return Math.Atan(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double pow(int x, int y)
    {
        return Math.Pow(x, y);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double pow(float x, int y)
    {
        return Math.Pow(x, y);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double pow(int x, float y)
    {
        return Math.Pow(x, y);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double tan(int x)
    {
        return Math.Tan(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double log(int x)
    {
        return Math.Log(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double log(long x)
    {
        return Math.Log(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double log2(int x)
    {
        return Math.Log2(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double log2(long x)
    {
        return Math.Log2(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double log10(int x)
    {
        return Math.Log10(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double sin(int x)
    {
        return Math.Sin(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double atan2(int y, int x)
    {
        return Math.Atan2(y, x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double ceil(int x)
    {
        return x;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int sign(float x)
    {
        return MathF.Sign(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int sign(double x)
    {
        return Math.Sign(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int sign(int x)
    {
        return Math.Sign(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int sign(long x)
    {
        return Math.Sign(x);
    }
}
