// stdlib/libm/common/sf_isnan.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    public static bool isnanf(float x)
    {
        // A NaN will never equal itself so this is an
        // easy and efficient way to check for NaN.

#pragma warning disable CS1718
        return x != x;
#pragma warning restore CS1718
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool isnan(float x)
    {
        return float.IsNaN(x);
    }
}
