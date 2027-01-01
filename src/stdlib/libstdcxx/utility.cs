// stdlib/libstdcxx/utility.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{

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

    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void swap(ref float a, ref float b)
    {
        float t = a;
        a = b;
        b = t;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void swap(ref double a, ref double b)
    {
        double t = a;
        a = b;
        b = t;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void swap(ref int a, ref int b)
    {
        int t = a;
        a = b;
        b = t;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void swap(ref uint a, ref uint b)
    {
        uint t = a;
        a = b;
        b = t;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void swap<T>(ref T a, ref T b)
    {
        T t = a;
        a = b;
        b = t;
    }
}
