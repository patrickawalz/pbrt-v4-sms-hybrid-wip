// The parts of embree's common/simd (vfloat8_avx.h, vboolf8_avx.h, simd.h), common/math (vec2.h, vec3.h, linearspace3.h, transcendental.h) that Open PGL
// uses, for the vector width 8 (embree::vfloat<8>, embree::vbool<8>), and the vector helpers of openpgl/openpgl_common.h.
// Copyright 2009-2021 Intel Corporation
// SPDX-License-Identifier: Apache-2.0
//
// The transcendental functions (embree::fastapprox) are, as in embree, those of "ispc" (https://github.com/ispc/ispc/), most of which come from Solomon
// Boulos's "syrah" (https://github.com/boulos/syrah/).

using System;
using static std;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace openpgl
{
    // embree::vbool<8>
    public struct vbool
    {
        public Vector256<float> v;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public vbool(Vector256<float> v)
        {
            this.v = v;
        }

        public vbool(bool a)
        {
            v = a ? Vector256<float>.AllBitsSet : Vector256<float>.Zero;
        }

        public bool this[int index]
        {
            get
            {
                return v.AsInt32().GetElement(index) != 0;
            }
            set
            {
                v = v.AsInt32().WithElement(index, value ? -1 : 0).AsSingle();
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vbool operator &(vbool a, vbool b)
        {
            return new vbool(a.v & b.v);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vbool operator |(vbool a, vbool b)
        {
            return new vbool(a.v | b.v);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vbool operator ^(vbool a, vbool b)
        {
            return new vbool(a.v ^ b.v);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vbool operator !(vbool a)
        {
            return new vbool(~a.v);
        }
    }

    // embree::vfloat<8>
    public struct vfloat
    {
        public const int size = 8;

        public Vector256<float> v;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public vfloat(Vector256<float> v)
        {
            this.v = v;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public vfloat(float a)
        {
            v = Vector256.Create(a);
        }

        public vfloat(float a, float b, float c, float d, float e, float f, float g, float h)
        {
            v = Vector256.Create(a, b, c, d, e, f, g, h);
        }

        public float this[int index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                return v.GetElement(index);
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set
            {
                v = v.WithElement(index, value);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static implicit operator vfloat(float a)
        {
            return new vfloat(a);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vfloat operator +(vfloat a, vfloat b)
        {
            return new vfloat(a.v + b.v);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vfloat operator -(vfloat a, vfloat b)
        {
            return new vfloat(a.v - b.v);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vfloat operator *(vfloat a, vfloat b)
        {
            return new vfloat(a.v * b.v);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vfloat operator /(vfloat a, vfloat b)
        {
            return new vfloat(a.v / b.v);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vfloat operator -(vfloat a)
        {
            return new vfloat(-a.v);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vbool operator <(vfloat a, vfloat b)
        {
            return new vbool(Vector256.LessThan(a.v, b.v));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vbool operator >(vfloat a, vfloat b)
        {
            return new vbool(Vector256.GreaterThan(a.v, b.v));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vbool operator <=(vfloat a, vfloat b)
        {
            return new vbool(Vector256.LessThanOrEqual(a.v, b.v));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vbool operator >=(vfloat a, vfloat b)
        {
            return new vbool(Vector256.GreaterThanOrEqual(a.v, b.v));
        }

        // (operator == and != of embree::vfloat<8>, which give a mask)
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vbool eq(vfloat a, vfloat b)
        {
            return new vbool(Vector256.Equals(a.v, b.v));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vbool ne(vfloat a, vfloat b)
        {
            return new vbool(~Vector256.Equals(a.v, b.v));
        }
    }

    // embree::Vec2<embree::vfloat<8>>
    public struct Vec2v
    {
        public vfloat x, y;

        public Vec2v(vfloat a)
        {
            x = a;
            y = a;
        }

        public Vec2v(vfloat x, vfloat y)
        {
            this.x = x;
            this.y = y;
        }

        public static Vec2v operator +(Vec2v a, Vec2v b)
        {
            return new Vec2v(a.x + b.x, a.y + b.y);
        }

        public static Vec2v operator -(Vec2v a, Vec2v b)
        {
            return new Vec2v(a.x - b.x, a.y - b.y);
        }

        public static Vec2v operator *(Vec2v a, Vec2v b)
        {
            return new Vec2v(a.x * b.x, a.y * b.y);
        }

        public static Vec2v operator *(Vec2v a, vfloat b)
        {
            return new Vec2v(a.x * b, a.y * b);
        }

        public static Vec2v operator *(vfloat a, Vec2v b)
        {
            return new Vec2v(a * b.x, a * b.y);
        }

        public static Vec2v operator /(Vec2v a, vfloat b)
        {
            return new Vec2v(a.x / b, a.y / b);
        }
    }

    // embree::Vec3<embree::vfloat<8>>
    public struct Vec3v
    {
        public vfloat x, y, z;

        public Vec3v(vfloat a)
        {
            x = a;
            y = a;
            z = a;
        }

        public Vec3v(vfloat x, vfloat y, vfloat z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        public Vec3v(Vector3 a)
        {
            x = new vfloat(a.x);
            y = new vfloat(a.y);
            z = new vfloat(a.z);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vec3v operator +(Vec3v a, Vec3v b)
        {
            return new Vec3v(a.x + b.x, a.y + b.y, a.z + b.z);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vec3v operator -(Vec3v a, Vec3v b)
        {
            return new Vec3v(a.x - b.x, a.y - b.y, a.z - b.z);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vec3v operator -(Vec3v a)
        {
            return new Vec3v(-a.x, -a.y, -a.z);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vec3v operator *(Vec3v a, Vec3v b)
        {
            return new Vec3v(a.x * b.x, a.y * b.y, a.z * b.z);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vec3v operator *(Vec3v a, vfloat b)
        {
            return new Vec3v(a.x * b, a.y * b, a.z * b);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vec3v operator *(vfloat a, Vec3v b)
        {
            return new Vec3v(a * b.x, a * b.y, a * b.z);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vec3v operator /(Vec3v a, vfloat b)
        {
            return new Vec3v(a.x / b, a.y / b, a.z / b);
        }
    }

    // (the arrays "[NumVectors]" of the mixtures: NumVectors = (maxComponents + (VecSize - 1)) / VecSize = 4)
    [InlineArray(4)]
    public struct vfloatN
    {
        vfloat e;
    }

    [InlineArray(4)]
    public struct Vec2vN
    {
        Vec2v e;
    }

    [InlineArray(4)]
    public struct Vec3vN
    {
        Vec3v e;
    }

    [InlineArray(4)]
    public struct vboolN
    {
        vbool e;
    }

    // embree::LinearSpace3<Vec3<float>>
    public struct LinearSpace3
    {
        public Vector3 vx, vy, vz;

        public LinearSpace3(Vector3 vx, Vector3 vy, Vector3 vz)
        {
            this.vx = vx;
            this.vy = vy;
            this.vz = vz;
        }
    }

    // embree::LinearSpace3<Vec3<vfloat<8>>>
    public struct LinearSpace3v
    {
        public Vec3v vx, vy, vz;

        public LinearSpace3v(Vec3v vx, Vec3v vy, Vec3v vz)
        {
            this.vx = vx;
            this.vy = vy;
            this.vz = vz;
        }
    }

    public static class embree
    {
        static readonly Vector256<float> One = Vector256.Create(1.0f);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vfloat select(vbool m, vfloat t, vfloat f)
        {
            return new vfloat(Vector256.ConditionalSelect(m.v, t.v, f.v));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vec3v select(vbool m, Vec3v t, Vec3v f)
        {
            return new Vec3v(select(m, t.x, f.x), select(m, t.y, f.y), select(m, t.z, f.z));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vec2v select(vbool m, Vec2v t, Vec2v f)
        {
            return new Vec2v(select(m, t.x, f.x), select(m, t.y, f.y));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int movemask(vbool a)
        {
            return (int)a.v.ExtractMostSignificantBits();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool any(vbool a)
        {
            return movemask(a) != 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool all(vbool a)
        {
            return movemask(a) == 0xff;
        }

        public static bool get(vbool a, int index)
        {
            return a[index];
        }

        public static void set(ref vbool a, int index)
        {
            a[index] = true;
        }

        public static void clear(ref vbool a, int index)
        {
            a[index] = false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vfloat min(vfloat a, vfloat b)
        {
            // (_mm256_min_ps: the second operand where either is NaN)
            if (Avx.IsSupported)
            {
                return new vfloat(Avx.Min(a.v, b.v));
            }
            return new vfloat(Vector256.ConditionalSelect(Vector256.LessThan(a.v, b.v), a.v, b.v));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vfloat max(vfloat a, vfloat b)
        {
            if (Avx.IsSupported)
            {
                return new vfloat(Avx.Max(a.v, b.v));
            }
            return new vfloat(Vector256.ConditionalSelect(Vector256.GreaterThan(a.v, b.v), a.v, b.v));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vfloat abs(vfloat a)
        {
            return new vfloat(Vector256.Abs(a.v));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vfloat sqrt(vfloat a)
        {
            return new vfloat(Vector256.Sqrt(a.v));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vfloat floor(vfloat a)
        {
            return new vfloat(Vector256.Floor(a.v));
        }

        // rcp of vfloat8_avx.h (the AVX2 path: _mm256_rcp_ps and one Newton-Raphson step)
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vfloat rcp(vfloat a)
        {
            if (Fma.IsSupported)
            {
                Vector256<float> r = Avx.Reciprocal(a.v);
                // First, compute 1 - a * r (which will be very close to 0)
                Vector256<float> h_n = Fma.MultiplyAddNegated(a.v, r, One);
                // Then compute r + r * h_n
                return new vfloat(Fma.MultiplyAdd(r, h_n, r));
            }
            return new vfloat(One / a.v);
        }

        // rsqrt of vfloat8_avx.h (the AVX2 path)
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vfloat rsqrt(vfloat a)
        {
            if (Fma.IsSupported)
            {
                Vector256<float> r = Avx.ReciprocalSqrt(a.v);
                return new vfloat(Fma.MultiplyAdd(Vector256.Create(1.5f), r, ((a.v * Vector256.Create(-0.5f)) * r) * (r * r)));
            }
            return new vfloat(One / Vector256.Sqrt(a.v));
        }

        // sqrt, exp, log and cos of emath.h for a float: ::sqrtf, ::expf, ::logf, ::cosf
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float sqrt(float x)
        {
            return sqrtf(x);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float exp(float x)
        {
            return expf(x);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float log(float x)
        {
            return logf(x);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float cos(float x)
        {
            return cosf(x);
        }

        // rcp of emath.h for a float (the AVX2 path: _mm_rcp_ss and one Newton-Raphson step)
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float rcp(float x)
        {
            if (Fma.IsSupported)
            {
                Vector128<float> a = Vector128.CreateScalar(x);
                Vector128<float> r = Sse.ReciprocalScalar(a);
                return Sse.MultiplyScalar(r, Fma.MultiplyAddNegatedScalar(r, a, Vector128.CreateScalar(2.0f))).ToScalar();
            }
            return 1.0f / x;
        }

        // rsqrt of emath.h for a float (the AVX2 path)
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float rsqrt(float x)
        {
            if (Fma.IsSupported)
            {
                Vector128<float> a = Vector128.CreateScalar(x);
                Vector128<float> r = Sse.ReciprocalSqrtScalar(a);
                return Fma.MultiplyAddScalar(Vector128.CreateScalar(1.5f), r,
                                             Sse.MultiplyScalar(Sse.MultiplyScalar(Sse.MultiplyScalar(a, Vector128.CreateScalar(-0.5f)), r), Sse.MultiplyScalar(r, r)))
                    .ToScalar();
            }
            return 1.0f / std.sqrt(x);
        }

        // normalize of vec3.h: a * rsqrt(dot(a, a))
        public static Vector3 normalize(Vector3 a)
        {
            return a * rsqrt(Common.dot(a, a));
        }

        // LinearSpace3::inverse of linearspace3.h: adjoint() / det()
        public static LinearSpace3 inverse(LinearSpace3 a)
        {
            Vector3 c0 = Common.cross(a.vy, a.vz);
            Vector3 c1 = Common.cross(a.vz, a.vx);
            Vector3 c2 = Common.cross(a.vx, a.vy);
            float det = Common.dot(a.vx, c0);
            // (LinearSpace3(c0, c1, c2).transposed())
            return new LinearSpace3(new Vector3(c0.x, c1.x, c2.x) / det, new Vector3(c0.y, c1.y, c2.y) / det, new Vector3(c0.z, c1.z, c2.z) / det);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vfloat madd(vfloat a, vfloat b, vfloat c)
        {
            if (Fma.IsSupported)
            {
                return new vfloat(Fma.MultiplyAdd(a.v, b.v, c.v));
            }
            return a * b + c;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vfloat msub(vfloat a, vfloat b, vfloat c)
        {
            if (Fma.IsSupported)
            {
                return new vfloat(Fma.MultiplySubtract(a.v, b.v, c.v));
            }
            return a * b - c;
        }

        public static Vec3v cross(Vec3v a, Vec3v b)
        {
            return new Vec3v(msub(a.y, b.z, a.z * b.y), msub(a.z, b.x, a.x * b.z), msub(a.x, b.y, a.y * b.x));
        }

        public static Vec3v normalize(Vec3v a)
        {
            return a * rsqrt(dot(a, a));
        }

        // embree::frame for a vector of normals
        public static LinearSpace3v frame(Vec3v N)
        {
            vfloat zero = new vfloat(0.0f);
            Vec3v dx0 = new Vec3v(zero, N.z, -N.y);
            Vec3v dx1 = new Vec3v(-N.z, zero, N.x);
            Vec3v dx = normalize(select(dot(dx0, dx0) > dot(dx1, dx1), dx0, dx1));
            Vec3v dy = normalize(cross(N, dx));
            return new LinearSpace3v(dx, dy, N);
        }

        public static LinearSpace3v inverse(LinearSpace3v a)
        {
            Vec3v c0 = cross(a.vy, a.vz);
            Vec3v c1 = cross(a.vz, a.vx);
            Vec3v c2 = cross(a.vx, a.vy);
            vfloat det = dot(a.vx, c0);
            return new LinearSpace3v(new Vec3v(c0.x, c1.x, c2.x) / det, new Vec3v(c0.y, c1.y, c2.y) / det, new Vec3v(c0.z, c1.z, c2.z) / det);
        }

        // LinearSpace3 * vector: madd(b.x, a.vx, madd(b.y, a.vy, b.z * a.vz))
        public static Vec3v mul(LinearSpace3v a, Vec3v b)
        {
            return new Vec3v(madd(b.x, a.vx.x, madd(b.y, a.vy.x, b.z * a.vz.x)), madd(b.x, a.vx.y, madd(b.y, a.vy.y, b.z * a.vz.y)),
                             madd(b.x, a.vx.z, madd(b.y, a.vy.z, b.z * a.vz.z)));
        }

        // LinearSpace3 * vector of linearspace3.h
        public static Vector3 mul(LinearSpace3 a, Vector3 b)
        {
            return new Vector3(std.fma(b.x, a.vx.x, std.fma(b.y, a.vy.x, b.z * a.vz.x)),
                               std.fma(b.x, a.vx.y, std.fma(b.y, a.vy.y, b.z * a.vz.y)),
                               std.fma(b.x, a.vx.z, std.fma(b.y, a.vy.z, b.z * a.vz.z)));
        }

        // vreduce_add: (v0 + v1) + (v2 + v3) of each half, then the halves
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float reduce_add(vfloat a)
        {
            Vector256<float> v = a.v;
            float lo = (v.GetElement(0) + v.GetElement(1)) + (v.GetElement(2) + v.GetElement(3));
            float hi = (v.GetElement(4) + v.GetElement(5)) + (v.GetElement(6) + v.GetElement(7));
            return lo + hi;
        }

        public static float reduce_max(vfloat a)
        {
            float m = a[0];
            for (int i = 1; i < 8; i++)
            {
                m = std.max(m, a[i]);
            }
            return m;
        }

        public static float reduce_min(vfloat a)
        {
            float m = a[0];
            for (int i = 1; i < 8; i++)
            {
                m = std.min(m, a[i]);
            }
            return m;
        }

        // select_min(valid, v): the index of the smallest valid element
        public static int select_min(vbool valid, vfloat v)
        {
            vfloat a = select(valid, v, new vfloat(float.PositiveInfinity));
            vbool valid_min = valid & vfloat.eq(a, new vfloat(reduce_min(a)));
            int mask = movemask(any(valid_min) ? valid_min : valid);
            return System.Numerics.BitOperations.TrailingZeroCount(mask);
        }

        // embree::isfinite<N> of simd.h
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vbool isfinite(vfloat v)
        {
            return (v >= new vfloat(-float.MaxValue)) & (v <= new vfloat(float.MaxValue));
        }

        public static bool is_finite(vfloat a)
        {
            return all((a >= new vfloat(-float.MaxValue)) & (a <= new vfloat(float.MaxValue)));
        }

        // openpgl::sum of openpgl_common.h
        public static float sum(vfloat v)
        {
            float sum = 0.0f;
            for (int i = 0; i < 8; i++)
            {
                sum += v[i];
            }
            return sum;
        }

        // openpgl::vinclusive_prefix_sum of openpgl_common.h for embree::vfloat8
        public static vfloat vinclusive_prefix_sum(vfloat v)
        {
            float x0 = v[0], x1 = v[1], x2 = v[2], x3 = v[3], x4 = v[4], x5 = v[5], x6 = v[6], x7 = v[7];
            // x += vshift_left<4>(x)
            float y0 = x0, y1 = x1 + x0, y2 = x2 + x1, y3 = x3 + x2;
            float y4 = x4, y5 = x5 + x4, y6 = x6 + x5, y7 = x7 + x6;
            // x += vshift_left<8>(x)
            float z0 = y0, z1 = y1, z2 = y2 + y0, z3 = y3 + y1;
            float z4 = y4, z5 = y5, z6 = y6 + y4, z7 = y7 + y5;
            // x += vfloat8(0, 0, 0, 0, x[3], x[3], x[3], x[3])
            return new vfloat(z0, z1, z2, z3, z4 + z3, z5 + z3, z6 + z3, z7 + z3);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static vfloat dot(Vec3v a, Vec3v b)
        {
            // (madd(a.x, b.x, madd(a.y, b.y, a.z * b.z)) of vec3.h)
            if (Fma.IsSupported)
            {
                return new vfloat(Fma.MultiplyAdd(a.x.v, b.x.v, Fma.MultiplyAdd(a.y.v, b.y.v, a.z.v * b.z.v)));
            }
            return a.x * b.x + (a.y * b.y + a.z * b.z);
        }

        public static vfloat dot(Vec2v a, Vec2v b)
        {
            if (Fma.IsSupported)
            {
                return new vfloat(Fma.MultiplyAdd(a.x.v, b.x.v, a.y.v * b.y.v));
            }
            return a.x * b.x + a.y * b.y;
        }

        public static vfloat length(Vec3v a)
        {
            return sqrt(dot(a, a));
        }

        // embree::frame of linearspace3.h: constructs a coordinate frame form a normalized normal
        public static LinearSpace3 frame(Vector3 N)
        {
            Vector3 dx0 = new Vector3(0, N.z, -N.y);
            Vector3 dx1 = new Vector3(-N.z, 0, N.x);
            Vector3 dx = normalize(Common.dot(dx0, dx0) > Common.dot(dx1, dx1) ? dx0 : dx1);
            Vector3 dy = normalize(Common.cross(N, dx));
            return new LinearSpace3(dx, dy, N);
        }

        ////////////////////////////////////////////////////////////////////////////////
        // embree::fastapprox of transcendental.h
        ////////////////////////////////////////////////////////////////////////////////

        public static vfloat fastapprox_exp(vfloat v)
        {
            const float ln2Part1 = 0.6931457519f;
            const float ln2Part2 = 1.4286067653e-6f;
            const float oneOverLn2 = 1.44269502162933349609375f;

            vfloat scaled = v * oneOverLn2;
            vfloat kReal = floor(scaled);
            Vector256<int> k = Vector256.ConvertToInt32(kReal.v);

            // Reduced range version of x
            vfloat x = v - kReal * ln2Part1;
            x = x - kReal * ln2Part2;

            // These coefficients are for e^x in [0, ln(2)]
            const float one = 1.0f;
            const float c2 = 0.4999999105930328369140625f;
            const float c3 = 0.166668415069580078125f;
            const float c4 = 4.16539050638675689697265625e-2f;
            const float c5 = 8.378830738365650177001953125e-3f;
            const float c6 = 1.304379315115511417388916015625e-3f;
            const float c7 = 2.7555381529964506626129150390625e-4f;

            vfloat result = x * c7 + c6;
            result = x * result + c5;
            result = x * result + c4;
            result = x * result + c3;
            result = x * result + c2;
            result = x * result + one;
            result = x * result + one;

            // Compute 2^k (should differ for float and double, but I'll avoid
            // it for now and just do floats)
            const int fpbias = 127;
            Vector256<int> biasedN = k + Vector256.Create(fpbias);
            vbool overflow = kReal > new vfloat((float)fpbias);
            // Minimum exponent is -126, so if k is <= -127 (k + 127 <= 0)
            // we've got underflow. -127 * ln(2) -> -88.02. So the most
            // negative float input that doesn't result in zero is like -88.
            vbool underflow = kReal <= new vfloat((float)-fpbias);
            biasedN = Vector256.ShiftLeft(biasedN, 23);
            // Reinterpret this thing as float
            vfloat twoToTheN = new vfloat(biasedN.AsSingle());
            result = result * twoToTheN;
            result = select(overflow, new vfloat(float.PositiveInfinity), result);
            result = select(underflow, new vfloat(0.0f), result);
            return result;
        }

        public static float fastapprox_exp(float v)
        {
            const float ln2Part1 = 0.6931457519f;
            const float ln2Part2 = 1.4286067653e-6f;
            const float oneOverLn2 = 1.44269502162933349609375f;

            float scaled = v * oneOverLn2;
            float kReal = std.floor(scaled);
            int k = (int)kReal;

            float x = v - kReal * ln2Part1;
            x -= kReal * ln2Part2;

            const float one = 1.0f;
            const float c2 = 0.4999999105930328369140625f;
            const float c3 = 0.166668415069580078125f;
            const float c4 = 4.16539050638675689697265625e-2f;
            const float c5 = 8.378830738365650177001953125e-3f;
            const float c6 = 1.304379315115511417388916015625e-3f;
            const float c7 = 2.7555381529964506626129150390625e-4f;

            float result = x * c7 + c6;
            result = x * result + c5;
            result = x * result + c4;
            result = x * result + c3;
            result = x * result + c2;
            result = x * result + one;
            result = x * result + one;

            const int fpbias = 127;
            int biasedN = k + fpbias;
            bool overflow = kReal > fpbias;
            bool underflow = kReal <= -fpbias;
            biasedN <<= 23;
            float twoToTheN = BitConverter.Int32BitsToSingle(biasedN);
            result *= twoToTheN;
            result = overflow ? float.PositiveInfinity : result;
            result = underflow ? 0.0f : result;
            return result;
        }

        public static float fastapprox_log(float v)
        {
            const int nanBits = 0x7fc00000;
            float nan = BitConverter.Int32BitsToSingle(nanBits);
            float negInf = float.NegativeInfinity;
            bool useNan = v < 0.0f;
            bool useInf = v == 0.0f;
            bool exceptional = useNan | useInf;
            const float one = 1.0f;

            float patched = exceptional ? one : v;
            // __rangeReduceLog
            int intVersion = BitConverter.SingleToInt32Bits(patched);
            const int nonexponentMask = unchecked((int)0x807FFFFF);
            const int exponentNeg1 = (126 << 23);
            int biasedExponent = intVersion >> 23;
            int offsetExponent = biasedExponent + 1;
            int exponent = offsetExponent - 127;
            int blended = (intVersion & nonexponentMask) | (exponentNeg1);
            float reduced = BitConverter.Int32BitsToSingle(blended);

            const float ln2 = 0.693147182464599609375f;

            float x1 = one - reduced;
            const float c1 = +0.50000095367431640625f;
            const float c2 = +0.33326041698455810546875f;
            const float c3 = +0.2519190013408660888671875f;
            const float c4 = +0.17541764676570892333984375f;
            const float c5 = +0.3424419462680816650390625f;
            const float c6 = -0.599632322788238525390625f;
            const float c7 = +1.98442304134368896484375f;
            const float c8 = -2.4899270534515380859375f;
            const float c9 = +1.7491014003753662109375f;

            float result = x1 * c9 + c8;
            result = x1 * result + c7;
            result = x1 * result + c6;
            result = x1 * result + c5;
            result = x1 * result + c4;
            result = x1 * result + c3;
            result = x1 * result + c2;
            result = x1 * result + c1;
            result = x1 * result + one;

            // Equation was for -(ln(red)/(1-red))
            result *= -x1;
            result += (float)exponent * ln2;

            return exceptional ? (useNan ? nan : negInf) : result;
        }

        public static float fastapprox_sin(float v)
        {
            const float piOverTwoVec = 1.57079637050628662109375f;
            const float twoOverPiVec = 0.636619746685028076171875f;
            float scaled = v * twoOverPiVec;
            float kReal = std.floor(scaled);
            int k = (int)kReal;

            // Reduced range version of x
            float x = v - kReal * piOverTwoVec;
            int kMod4 = k & 3;
            bool sinUseCos = (kMod4 == 1) | (kMod4 == 3);
            bool flipSign = (kMod4 > 1);

            // These coefficients are from sollya with fpminimax(sin(x)/x, [|0, 2,
            // 4, 6, 8, 10|], [|single...|], [0;Pi/2]);
            const float sinC2 = -0.16666667163372039794921875f;
            const float sinC4 = +8.333347737789154052734375e-3f;
            const float sinC6 = -1.9842604524455964565277099609375e-4f;
            const float sinC8 = +2.760012648650445044040679931640625e-6f;
            const float sinC10 = -2.50293279435709337121807038784027099609375e-8f;

            const float cosC2 = -0.5f;
            const float cosC4 = +4.166664183139801025390625e-2f;
            const float cosC6 = -1.388833043165504932403564453125e-3f;
            const float cosC8 = +2.47562347794882953166961669921875e-5f;
            const float cosC10 = -2.59630184018533327616751194000244140625e-7f;

            float outside = sinUseCos ? 1.0f : x;
            float c2 = sinUseCos ? cosC2 : sinC2;
            float c4 = sinUseCos ? cosC4 : sinC4;
            float c6 = sinUseCos ? cosC6 : sinC6;
            float c8 = sinUseCos ? cosC8 : sinC8;
            float c10 = sinUseCos ? cosC10 : sinC10;

            float x2 = x * x;
            float formula = x2 * c10 + c8;
            formula = x2 * formula + c6;
            formula = x2 * formula + c4;
            formula = x2 * formula + c2;
            formula = x2 * formula + 1.0f;
            formula *= outside;

            formula = flipSign ? -formula : formula;
            return formula;
        }

        public static float fastapprox_asin(float x0)
        {
            bool isneg = (x0 < 0.0f);
            float x = std.abs(x0);
            bool isnan = (x > 1.0f);

            // sollya
            // fpminimax(((asin(x)-pi/2)/-sqrt(1-x)), [|0,1,2,3,4,5|],[|single...|],
            //           [1e-20;.9999999999999999]);
            // avg error: 1.1105439e-06, max error 1.3187528e-06
            float v = 1.57079517841339111328125f +
                      x * (-0.21450997889041900634765625f +
                           x * (8.78556668758392333984375e-2f + x * (-4.489909112453460693359375e-2f + x * (1.928029954433441162109375e-2f + x * (-4.3095736764371395111083984375e-3f)))));

            v *= -std.sqrt(1.0f - x);
            v = v + 1.57079637050628662109375f;

            v = v < 0.0f ? 0.0f : v;
            v = isneg ? -v : v;
            v = isnan ? BitConverter.Int32BitsToSingle(0x7fc00000) : v;

            return v;
        }

        public static float fastapprox_acos(float v)
        {
            return 1.57079637050628662109375f - fastapprox_asin(v);
        }
    }
}
