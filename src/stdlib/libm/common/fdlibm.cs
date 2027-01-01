// stdlib/libm/common/fdlibm.cs

using System;
using System.Runtime.InteropServices;

static partial class std
{
    public static bool FLT_UWORD_IS_NAN(__uint32_t x)
    {
        return x > 0x7f800000L;
    }

    public static bool FLT_UWORD_IS_FINITE(__int32_t x)
    {
        return x < 0x7f800000L;
    }

    public static bool FLT_UWORD_IS_FINITE(__uint32_t x)
    {
        return x < 0x7f800000L;
    }

    public const __int32_t FLT_UWORD_MAX = 0x7f7fffff;

    public const __uint32_t FLT_UWORD_EXP_MAX = 0x43000000;

    public const __uint32_t FLT_UWORD_LOG_MAX = 0x42b17217;

    public const __int32_t FLT_LARGEST_EXP = (FLT_UWORD_MAX >> 23);

    public const __uint32_t FLT_UWORD_MIN = 0x00000001;

    public const __uint32_t FLT_UWORD_EXP_MIN = 0x43160000;

    public const __uint32_t FLT_UWORD_LOG_MIN = 0x42cff1b5;

    public const __int32_t FLT_SMALLEST_EXP = -22;

    public static bool FLT_UWORD_IS_INFINITE(__uint32_t x)
    {
        return x == 0x7f800000L;
    }

    public static bool FLT_UWORD_IS_ZERO(__int32_t x)
    {
        return x == 0;
    }

    public static bool FLT_UWORD_IS_ZERO(__uint32_t x)
    {
        return x == 0;
    }

    public static bool FLT_UWORD_IS_SUBNORMAL(__int32_t x)
    {
        return x < 0x00800000L;
    }

    public static bool FLT_UWORD_IS_SUBNORMAL(__uint32_t x)
    {
        return x < 0x00800000L;
    }

    #if BIGENDIAN
    [StructLayout(LayoutKind.Explicit)]
    public struct ieee_double_shape_type
    {
        [FieldOffset(0)]
        public double value;
        public struct ieee_double_shape_type_parts
        {
            public __uint32_t msw;
            public __uint32_t lsw;
        }
        [FieldOffset(0)]
        public ieee_double_shape_type_parts parts;
        [FieldOffset(0)]
        public __uint64_t word;
    }
#else
    [StructLayout(LayoutKind.Explicit)]
    public struct ieee_double_shape_type
    {
        [FieldOffset(0)]
        public double value;
        public struct ieee_double_shape_type_parts
        {
            public __uint32_t lsw;
            public __uint32_t msw;
        }
        [FieldOffset(0)]
        public ieee_double_shape_type_parts parts;
        [FieldOffset(0)]
        public __uint64_t word;
    }

    #endif

    public static void EXTRACT_WORDS(out __int32_t ix0, out __int32_t ix1, double d)
    {
        ieee_double_shape_type ew_u = default;
        ew_u.value = (d);
        ix0 = (__int32_t)ew_u.parts.msw;
        ix1 = (__int32_t)ew_u.parts.lsw;
    }

    public static void EXTRACT_WORDS(out __uint32_t ix0, out __uint32_t ix1, double d)
    {
        ieee_double_shape_type ew_u = default;
        ew_u.value = (d);
        ix0 = ew_u.parts.msw;
        ix1 = ew_u.parts.lsw;
    }

    public static void EXTRACT_WORDS(out __int32_t ix0, out __uint32_t ix1, double d)
    {
        ieee_double_shape_type ew_u = default;
        ew_u.value = (d);
        ix0 = (__int32_t)ew_u.parts.msw;
        ix1 = ew_u.parts.lsw;
    }

    public static void GET_HIGH_WORD(out __int32_t i, double d)
    {
        ieee_double_shape_type gh_u = default;
        gh_u.value = d;
        i = (__int32_t)gh_u.parts.msw;
    }

    public static void GET_HIGH_WORD(out __uint32_t i, double d)
    {
        ieee_double_shape_type gh_u = default;
        gh_u.value = d;
        i = gh_u.parts.msw;
    }

    public static void GET_LOW_WORD(out __int32_t i, double d)
    {
        ieee_double_shape_type gh_u = default;
        gh_u.value = d;
        i = (__int32_t)gh_u.parts.lsw;
    }

    public static void GET_LOW_WORD(out __uint32_t i, double d)
    {
        ieee_double_shape_type gh_u = default;
        gh_u.value = d;
        i = gh_u.parts.lsw;
    }

    public static void INSERT_WORDS(out double d, __int32_t ix0, __uint32_t ix1)
    {
        ieee_double_shape_type iw_u = default;
        iw_u.parts.msw = (__uint32_t)ix0;
        iw_u.parts.lsw = ix1;
        d = iw_u.value;
    }

    public static void SET_HIGH_WORD(ref double d, __int32_t v)
    {
        ieee_double_shape_type sl_u = default;
        sl_u.value = d;
        sl_u.parts.msw = (__uint32_t)v;
        d = sl_u.value;
    }

    public static void SET_LOW_WORD(ref double d, __int32_t v)
    {
        ieee_double_shape_type sl_u = default;
        sl_u.value = d;
        sl_u.parts.lsw = (__uint32_t)v;
        d = sl_u.value;
    }

    [StructLayout(LayoutKind.Explicit)]
    public struct ieee_float_shape_type
    {
        [FieldOffset(0)]
        public float value;
        [FieldOffset(0)]
        public __uint32_t word;
    }

    public static void GET_FLOAT_WORD(out __int32_t i, float d)
    {
        ieee_float_shape_type gf_u = default;
        gf_u.value = d;
        i = (__int32_t)gf_u.word;
    }

    public static void GET_FLOAT_WORD(out __uint32_t i, float d)
    {
        ieee_float_shape_type gf_u = default;
        gf_u.value = d;
        i = gf_u.word;
    }

    public static void SET_FLOAT_WORD(out float d, __int32_t i)
    {
        ieee_float_shape_type sf_u = default;
        sf_u.word = (__uint32_t)i;
        d = sf_u.value;
    }
}
