// stdlib/utility.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static uint8_t max(uint8_t a, uint8_t b)
    {
        return (a >= b) ? a : b;
    }

    public static int8_t max(int8_t a, int8_t b)
    {
        return (a >= b) ? a : b;
    }

    public static int16_t max(int16_t a, int16_t b)
    {
        return (a >= b) ? a : b;
    }

    public static uint16_t max(uint16_t a, uint16_t b)
    {
        return (a >= b) ? a : b;
    }

    public static uint8_t min(uint8_t a, uint8_t b)
    {
        return (a <= b) ? a : b;
    }

    public static int8_t min(int8_t a, int8_t b)
    {
        return (a <= b) ? a : b;
    }

    public static int16_t min(int16_t a, int16_t b)
    {
        return (a <= b) ? a : b;
    }

    public static uint16_t min(uint16_t a, uint16_t b)
    {
        return (a <= b) ? a : b;
    }

    public struct pair<T1, T2>
    {
        public pair(T1 first, T2 second)
        {
            this.first = first;
            this.second = second;
        }

        public T1 first;
        public T2 second;
    }

    public static pair<T1, T2> make_pair<T1, T2>(T1 first, T2 second)
    {
        return new pair<T1, T2>(first, second);
    }

    // C++ std::min/max return the first argument when equal/unordered: min(a,b) = (b < a) ? b : a
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float min(float a, float b)
    {
        return (b < a) ? b : a;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double min(double a, double b)
    {
        return (b < a) ? b : a;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int min(int a, int b)
    {
        return (b < a) ? b : a;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint min(uint a, uint b)
    {
        return (b < a) ? b : a;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long min(long a, long b)
    {
        return (b < a) ? b : a;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong min(ulong a, ulong b)
    {
        return (b < a) ? b : a;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T min<T>(T a, T b) where T : IComparable<T>
    {
        return (b.CompareTo(a) < 0) ? b : a;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float max(float a, float b)
    {
        return (a < b) ? b : a;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double max(double a, double b)
    {
        return (a < b) ? b : a;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int max(int a, int b)
    {
        return (a < b) ? b : a;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint max(uint a, uint b)
    {
        return (a < b) ? b : a;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long max(long a, long b)
    {
        return (a < b) ? b : a;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong max(ulong a, ulong b)
    {
        return (a < b) ? b : a;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T max<T>(T a, T b) where T : IComparable<T>
    {
        return (a.CompareTo(b) < 0) ? b : a;
    }
}
