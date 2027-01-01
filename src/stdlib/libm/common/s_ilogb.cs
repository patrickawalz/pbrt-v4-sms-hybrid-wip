// stdlib/libm/common/s_ilogb.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ilogb(double x)
    {
        return Math.ILogB(x);
    }
}
