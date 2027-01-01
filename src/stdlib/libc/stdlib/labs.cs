// stdlib/libc/stdlib/labs.cs

using System;

static partial class std
{
    public static long labs(long x)
    {
        return Math.Abs(x);
    }
}
