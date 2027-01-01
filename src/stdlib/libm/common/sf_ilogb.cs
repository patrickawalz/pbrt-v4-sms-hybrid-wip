// stdlib/libm/common/sf_ilogb.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ilogb(float x)
    {
        return MathF.ILogB(x);
    }
}
