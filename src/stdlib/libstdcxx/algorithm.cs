// stdlib/libstdcxx/algorithm.cs: <algorithm>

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

    public static int partition<T>(Span<T> arr, Func<T, bool> pred)
        {
            int first = 0, last = arr.Length;
            while (true)
            {
                while (true)
                {
                    if (first == last) return first;
                    else if (pred(arr[first])) ++first;
                    else break;
                }
                --last;
                while (true)
                {
                    if (first == last) return first;
                    else if (!pred(arr[last])) --last;
                    else break;
                }
                swap(ref arr[first], ref arr[last]);
                ++first;
            }
        }

    public static int partition<T>(T[] arr, int first, int last, Func<T, bool> pred)
        {
            return first + partition(new Span<T>(arr, first, last - first), pred);
        }

    // std::nth_element, following libstdc++'s introselect on an array range [first, last).
        // (If the depth limit is exhausted, the range is fully sorted instead of heap-selected.)
        public static void nth_element<T>(Span<T> a, int nth, Func<T, T, bool> comp)
        {
            int first = 0, last = a.Length;
            if (first == last || nth == last)
                return;
            int depthLimit = (31 - System.Numerics.BitOperations.LeadingZeroCount((uint)(last - first))) * 2;
            while (last - first > 3)
            {
                if (depthLimit == 0)
                {
                    a.Slice(first, last - first).Sort((x, y) => comp(x, y) ? -1 : (comp(y, x) ? 1 : 0));
                    return;
                }
                --depthLimit;
                // __unguarded_partition_pivot
                int mid = first + (last - first) / 2;
                // __move_median_to_first(first, first + 1, mid, last - 1)
                int A = first + 1, B = mid, C = last - 1;
                if (comp(a[A], a[B]))
                {
                    if (comp(a[B], a[C])) swap(ref a[first], ref a[B]);
                    else if (comp(a[A], a[C])) swap(ref a[first], ref a[C]);
                    else swap(ref a[first], ref a[A]);
                }
                else if (comp(a[A], a[C])) swap(ref a[first], ref a[A]);
                else if (comp(a[B], a[C])) swap(ref a[first], ref a[C]);
                else swap(ref a[first], ref a[B]);
                // __unguarded_partition(first + 1, last, first)
                int lo = first + 1, hi = last;
                int cut;
                while (true)
                {
                    while (comp(a[lo], a[first])) ++lo;
                    --hi;
                    while (comp(a[first], a[hi])) --hi;
                    if (!(lo < hi)) { cut = lo; break; }
                    swap(ref a[lo], ref a[hi]);
                    ++lo;
                }
                if (cut <= nth) first = cut; else last = cut;
            }
            // __insertion_sort
            for (int i = first + 1; i < last; ++i)
            {
                T val = a[i];
                int j = i;
                while (j > first && comp(val, a[j - 1]))
                {
                    a[j] = a[j - 1];
                    --j;
                }
                a[j] = val;
            }
        }

    public static void nth_element<T>(T[] a, int first, int nth, int last, Func<T, T, bool> comp)
        {
            nth_element(new Span<T>(a, first, last - first), nth - first, comp);
        }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float clamp(float v, float lo, float hi)
    {
        return (v < lo) ? lo : (hi < v) ? hi : v;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double clamp(double v, double lo, double hi)
    {
        return (v < lo) ? lo : (hi < v) ? hi : v;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int clamp(int v, int lo, int hi)
    {
        return (v < lo) ? lo : (hi < v) ? hi : v;
    }
}
