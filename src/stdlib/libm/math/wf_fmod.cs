// stdlib/libm/math/wf_fmod.cs

using System;
using System.Runtime.CompilerServices;

static partial class std
{
    // fmod: result has the sign of x (same as C# %)
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float fmod(float x, float y)
    {
        return x % y;
    }
}
