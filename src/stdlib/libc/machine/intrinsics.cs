// stdlib/libc/machine/intrinsics.cs
//
// <xmmintrin.h>, <emmintrin.h>, <immintrin.h>: the vector types (__m128, __m256, __m256i) and the intrinsics, under the names that C and
// C++ code writes, so that a port of SIMD code reads as its original. The approach is that of Wibic.RawIntrinsics and SimpleIntrinsics
// (a type per C type with conversions to the .NET vector types, a static method per intrinsic); only what the ports call is here.
// An intrinsic whose result any CPU can give exactly goes through the portable Vector128 / Vector256 methods when the x86 instruction
// set is absent; _mm256_rcp_ps and _mm256_rsqrt_ps (approximations that only the instruction defines) then give the exact quotient.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

static partial class std
{
    public struct __m128
    {
        private Vector128<float> v;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static implicit operator __m128(Vector128<float> v)
        {
            __m128 r;
            r.v = v;
            return r;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static implicit operator Vector128<float>(__m128 a)
        {
            return a.v;
        }
    }

    public struct __m256
    {
        private Vector256<float> v;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static implicit operator __m256(Vector256<float> v)
        {
            __m256 r;
            r.v = v;
            return r;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static implicit operator Vector256<float>(__m256 a)
        {
            return a.v;
        }
    }

    public struct __m256i
    {
        private Vector256<int> v;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static implicit operator __m256i(Vector256<int> v)
        {
            __m256i r;
            r.v = v;
            return r;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static implicit operator Vector256<int>(__m256i a)
        {
            return a.v;
        }
    }

    // <xmmintrin.h>

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m128 _mm_set_ss(float a)
    {
        return Vector128.CreateScalar(a);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float _mm_cvtss_f32(__m128 a)
    {
        return ((Vector128<float>)a).ToScalar();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m128 _mm_add_ss(__m128 a, __m128 b)
    {
        return Sse.AddScalar(a, b);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m128 _mm_mul_ss(__m128 a, __m128 b)
    {
        return Sse.MultiplyScalar(a, b);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m128 _mm_rcp_ss(__m128 a)
    {
        return Sse.ReciprocalScalar(a);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m128 _mm_rsqrt_ss(__m128 a)
    {
        return Sse.ReciprocalSqrtScalar(a);
    }

    // <immintrin.h>: FMA

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m128 _mm_fnmadd_ss(__m128 a, __m128 b, __m128 c)
    {
        return Fma.MultiplyAddNegatedScalar(a, b, c);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_fmadd_ps(__m256 a, __m256 b, __m256 c)
    {
        if (Fma.IsSupported)
        {
            return Fma.MultiplyAdd(a, b, c);
        }
        return Vector256.FusedMultiplyAdd((Vector256<float>)a, b, c);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_fmsub_ps(__m256 a, __m256 b, __m256 c)
    {
        if (Fma.IsSupported)
        {
            return Fma.MultiplySubtract(a, b, c);
        }
        return Vector256.FusedMultiplyAdd((Vector256<float>)a, b, -(Vector256<float>)c);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_fnmadd_ps(__m256 a, __m256 b, __m256 c)
    {
        if (Fma.IsSupported)
        {
            return Fma.MultiplyAddNegated(a, b, c);
        }
        return Vector256.FusedMultiplyAdd(-(Vector256<float>)a, b, c);
    }

    // <immintrin.h>: AVX

    public const int _CMP_EQ_OQ = 0x00;
    public const int _CMP_LT_OS = 0x01;
    public const int _CMP_LE_OS = 0x02;
    public const int _CMP_NEQ_UQ = 0x04;
    public const int _CMP_NLT_US = 0x05;
    public const int _CMP_NLE_US = 0x06;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_set1_ps(float a)
    {
        return Vector256.Create(a);
    }

    // The arguments are from the highest element to the lowest
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_set_ps(float e7, float e6, float e5, float e4, float e3, float e2, float e1, float e0)
    {
        return Vector256.Create(e0, e1, e2, e3, e4, e5, e6, e7);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_setzero_ps()
    {
        return Vector256<float>.Zero;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256i _mm256_set1_epi32(int a)
    {
        return Vector256.Create(a);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_castsi256_ps(__m256i a)
    {
        return ((Vector256<int>)a).AsSingle();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_add_ps(__m256 a, __m256 b)
    {
        return (Vector256<float>)a + (Vector256<float>)b;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_sub_ps(__m256 a, __m256 b)
    {
        return (Vector256<float>)a - (Vector256<float>)b;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_mul_ps(__m256 a, __m256 b)
    {
        return (Vector256<float>)a * (Vector256<float>)b;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_div_ps(__m256 a, __m256 b)
    {
        return (Vector256<float>)a / (Vector256<float>)b;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_and_ps(__m256 a, __m256 b)
    {
        return (Vector256<float>)a & (Vector256<float>)b;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_or_ps(__m256 a, __m256 b)
    {
        return (Vector256<float>)a | (Vector256<float>)b;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_xor_ps(__m256 a, __m256 b)
    {
        return (Vector256<float>)a ^ (Vector256<float>)b;
    }

    // MINPS and MAXPS give the second operand when either is a NaN, which the comparison and the selection below give as well
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_min_ps(__m256 a, __m256 b)
    {
        if (Avx.IsSupported)
        {
            return Avx.Min(a, b);
        }
        return Vector256.ConditionalSelect(Vector256.LessThan((Vector256<float>)a, b), a, b);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_max_ps(__m256 a, __m256 b)
    {
        if (Avx.IsSupported)
        {
            return Avx.Max(a, b);
        }
        return Vector256.ConditionalSelect(Vector256.GreaterThan((Vector256<float>)a, b), a, b);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_sqrt_ps(__m256 a)
    {
        return Vector256.Sqrt((Vector256<float>)a);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_floor_ps(__m256 a)
    {
        return Vector256.Floor((Vector256<float>)a);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_rcp_ps(__m256 a)
    {
        if (Avx.IsSupported)
        {
            return Avx.Reciprocal(a);
        }
        return Vector256.Create(1.0f) / (Vector256<float>)a;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_rsqrt_ps(__m256 a)
    {
        if (Avx.IsSupported)
        {
            return Avx.ReciprocalSqrt(a);
        }
        return Vector256.Create(1.0f) / Vector256.Sqrt((Vector256<float>)a);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_cmp_ps(__m256 a, __m256 b, int imm8)
    {
        // (Avx.Compare needs its predicate as a constant, so each predicate has its call)
        switch (imm8)
        {
        case _CMP_EQ_OQ:
            return Avx.IsSupported ? Avx.CompareEqual(a, b) : Vector256.Equals((Vector256<float>)a, b);
        case _CMP_LT_OS:
            return Avx.IsSupported ? Avx.CompareLessThan(a, b) : Vector256.LessThan((Vector256<float>)a, b);
        case _CMP_LE_OS:
            return Avx.IsSupported ? Avx.CompareLessThanOrEqual(a, b) : Vector256.LessThanOrEqual((Vector256<float>)a, b);
        case _CMP_NEQ_UQ:
            return Avx.IsSupported ? Avx.CompareNotEqual(a, b) : ~Vector256.Equals((Vector256<float>)a, b);
        case _CMP_NLT_US:
            return Avx.IsSupported ? Avx.CompareNotLessThan(a, b) : ~Vector256.LessThan((Vector256<float>)a, b);
        case _CMP_NLE_US:
            return Avx.IsSupported ? Avx.CompareNotLessThanOrEqual(a, b) : ~Vector256.LessThanOrEqual((Vector256<float>)a, b);
        default:
            throw new NotSupportedException("_mm256_cmp_ps: predicate " + imm8);
        }
    }

    // An element of b where the sign bit of the mask is set, of a elsewhere
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static __m256 _mm256_blendv_ps(__m256 a, __m256 b, __m256 mask)
    {
        if (Avx.IsSupported)
        {
            return Avx.BlendVariable(a, b, mask);
        }
        return Vector256.ConditionalSelect(Vector256.ShiftRightArithmetic(((Vector256<float>)mask).AsInt32(), 31).AsSingle(), b, a);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int _mm256_movemask_ps(__m256 a)
    {
        return (int)((Vector256<float>)a).ExtractMostSignificantBits();
    }
}
