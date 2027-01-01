// stdlib/libc/stdlib/abs.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int abs(int x)
    {
        return Math.Abs(x);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long abs(long x)
    {
        return Math.Abs(x);
    }
}
