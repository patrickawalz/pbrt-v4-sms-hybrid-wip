// Port of Intel Open Path Guiding Library (Open PGL), openpgl/openpgl_common.h and the parts of embree's common/math (vec2.h, vec3.h, bbox.h) that it uses.
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0
//
// The port follows the default build of the library (the experimental features OPENPGL_EF_RADIANCE_CACHES, OPENPGL_EF_VSP_GUIDING,
// OPENPGL_EF_IMAGE_SPACE_GUIDING_BUFFER and the direction and radiance compression are off, as they are by default in its CMakeLists.txt), with the
// vector width of the device PGL_DEVICE_TYPE_CPU_8 (embree::vfloat<8>, System.Runtime.Intrinsics.Vector256<float> here).

using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;

namespace openpgl
{
    public struct Vector2
    {
        public float x, y;

        public Vector2(float a)
        {
            x = a;
            y = a;
        }

        public Vector2(float x, float y)
        {
            this.x = x;
            this.y = y;
        }

        public float this[int axis]
        {
            get
            {
                return axis == 0 ? x : y;
            }
            set
            {
                if (axis == 0)
                {
                    x = value;
                }
                else
                {
                    y = value;
                }
            }
        }

        public static Vector2 operator +(Vector2 a, Vector2 b)
        {
            return new Vector2(a.x + b.x, a.y + b.y);
        }

        public static Vector2 operator -(Vector2 a, Vector2 b)
        {
            return new Vector2(a.x - b.x, a.y - b.y);
        }

        public static Vector2 operator *(Vector2 a, Vector2 b)
        {
            return new Vector2(a.x * b.x, a.y * b.y);
        }

        public static Vector2 operator *(Vector2 a, float b)
        {
            return new Vector2(a.x * b, a.y * b);
        }

        public static Vector2 operator *(float a, Vector2 b)
        {
            return new Vector2(a * b.x, a * b.y);
        }

        public static Vector2 operator /(Vector2 a, float b)
        {
            return new Vector2(a.x / b, a.y / b);
        }
    }

    public struct Vector3
    {
        public float x, y, z;

        public Vector3(float a)
        {
            x = a;
            y = a;
            z = a;
        }

        public Vector3(float x, float y, float z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        public float this[int axis]
        {
            get
            {
                return axis == 0 ? x : (axis == 1 ? y : z);
            }
            set
            {
                if (axis == 0)
                {
                    x = value;
                }
                else if (axis == 1)
                {
                    y = value;
                }
                else
                {
                    z = value;
                }
            }
        }

        public static Vector3 operator +(Vector3 a, Vector3 b)
        {
            return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        }

        public static Vector3 operator -(Vector3 a, Vector3 b)
        {
            return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        }

        public static Vector3 operator -(Vector3 a)
        {
            return new Vector3(-a.x, -a.y, -a.z);
        }

        public static Vector3 operator *(Vector3 a, Vector3 b)
        {
            return new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);
        }

        public static Vector3 operator *(Vector3 a, float b)
        {
            return new Vector3(a.x * b, a.y * b, a.z * b);
        }

        public static Vector3 operator *(float a, Vector3 b)
        {
            return new Vector3(a * b.x, a * b.y, a * b.z);
        }

        public static Vector3 operator /(Vector3 a, float b)
        {
            return new Vector3(a.x / b, a.y / b, a.z / b);
        }

        public static Vector3 operator /(Vector3 a, Vector3 b)
        {
            return new Vector3(a.x / b.x, a.y / b.y, a.z / b.z);
        }
    }

    // embree::Vec3<int64_t>
    public struct Vector3i
    {
        public long x, y, z;

        public Vector3i(long a)
        {
            x = a;
            y = a;
            z = a;
        }

        public Vector3i(long x, long y, long z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        public static Vector3i operator +(Vector3i a, Vector3i b)
        {
            return new Vector3i(a.x + b.x, a.y + b.y, a.z + b.z);
        }
    }

    // embree::BBox<Vector3>
    public struct BBox
    {
        public Vector3 lower, upper;

        public BBox(Vector3 lower, Vector3 upper)
        {
            this.lower = lower;
            this.upper = upper;
        }

        public void extend(Vector3 other)
        {
            lower = Common.min(lower, other);
            upper = Common.max(upper, other);
        }

        public void extend(BBox other)
        {
            lower = Common.min(lower, other.lower);
            upper = Common.max(upper, other.upper);
        }

        public Vector3 center()
        {
            return 0.5f * (lower + upper);
        }

        public Vector3 size()
        {
            return upper - lower;
        }

        // enlarge box by some scaling factor (it returns the enlarged box)
        public BBox enlarge_by(float a)
        {
            return new BBox(lower - a * new Vector3(MathF.Abs(lower.x), MathF.Abs(lower.y), MathF.Abs(lower.z)),
                            upper + a * new Vector3(MathF.Abs(upper.x), MathF.Abs(upper.y), MathF.Abs(upper.z)));
        }

        // embree::empty
        public static BBox empty()
        {
            return new BBox(new Vector3(float.PositiveInfinity), new Vector3(float.NegativeInfinity));
        }

        // embree::inside(b, p)
        public static bool inside(BBox b, Vector3 p)
        {
            return p.x >= b.lower.x && p.y >= b.lower.y && p.z >= b.lower.z && p.x <= b.upper.x && p.y <= b.upper.y && p.z <= b.upper.z;
        }
    }

    // embree::BBox<Vector3i>
    public struct BBoxi
    {
        public Vector3i lower, upper;

        public BBoxi(Vector3i lower, Vector3i upper)
        {
            this.lower = lower;
            this.upper = upper;
        }

        public void extend(Vector3i other)
        {
            lower = new Vector3i(Math.Min(lower.x, other.x), Math.Min(lower.y, other.y), Math.Min(lower.z, other.z));
            upper = new Vector3i(Math.Max(upper.x, other.x), Math.Max(upper.y, other.y), Math.Max(upper.z, other.z));
        }

        public void extend(BBoxi other)
        {
            extend(other.lower);
            extend(other.upper);
        }
    }

    public static class Common
    {
        public const float ONE_OVER_FOUR_PI = 0.07957747154594767f;
        public const float M_PI_F = 3.14159265358979323846f;

        [Conditional("DEBUG")]
        public static void OPENPGL_ASSERT(bool cond)
        {
            Debug.Assert(cond);
        }

        // embree::isvalid
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool isvalid(float v)
        {
            return (v > -3.40282347e+38f) & (v < 3.40282347e+38f);
        }

        public static bool isvalid(Vector3 v)
        {
            return isvalid(v.x) && isvalid(v.y) && isvalid(v.z);
        }

        public static float dot(Vector2 a, Vector2 b)
        {
            return a.x * b.x + a.y * b.y;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float dot(Vector3 a, Vector3 b)
        {
            // (embree's vec3.h: madd(a.x, b.x, madd(a.y, b.y, a.z * b.z)), fused in the AVX2 build)
            return MathF.FusedMultiplyAdd(a.x, b.x, MathF.FusedMultiplyAdd(a.y, b.y, a.z * b.z));
        }

        public static Vector3 cross(Vector3 a, Vector3 b)
        {
            // (embree's vec3.h: msub(a.y, b.z, a.z * b.y), ...)
            return new Vector3(MathF.FusedMultiplyAdd(a.y, b.z, -(a.z * b.y)), MathF.FusedMultiplyAdd(a.z, b.x, -(a.x * b.z)), MathF.FusedMultiplyAdd(a.x, b.y, -(a.y * b.x)));
        }

        public static float length(Vector3 a)
        {
            return MathF.Sqrt(dot(a, a));
        }

        public static Vector3 normalize(Vector3 a)
        {
            return a * (1.0f / MathF.Sqrt(dot(a, a)));
        }

        public static Vector3 min(Vector3 a, Vector3 b)
        {
            return new Vector3(MathF.Min(a.x, b.x), MathF.Min(a.y, b.y), MathF.Min(a.z, b.z));
        }

        public static Vector3 max(Vector3 a, Vector3 b)
        {
            return new Vector3(MathF.Max(a.x, b.x), MathF.Max(a.y, b.y), MathF.Max(a.z, b.z));
        }

        // embree::maxDim
        public static int maxDim(Vector3 a)
        {
            Vector3 b = new Vector3(MathF.Abs(a.x), MathF.Abs(a.y), MathF.Abs(a.z));
            if (b.x > b.y)
            {
                if (b.x > b.z)
                {
                    return 0;
                }
                else
                {
                    return 2;
                }
            }
            else
            {
                if (b.y > b.z)
                {
                    return 1;
                }
                else
                {
                    return 2;
                }
            }
        }

        public static void sincosf(float theta, out float sin, out float cos)
        {
            (sin, cos) = MathF.SinCos(theta);
        }

        public static Vector2 toSphericalCoordinates(Vector3 v)
        {
            Vector2 result = new Vector2(MathF.Acos(v.z), MathF.Atan2(v.y, v.x));
            if (result.y < 0)
            {
                result.y += 2.0f * M_PI_F;
            }
            return result;
        }

        public static Vector3 sphericalDirection(float cosTheta, float sinTheta, float cosPhi, float sinPhi)
        {
            return new Vector3(sinTheta * cosPhi, sinTheta * sinPhi, cosTheta);
        }

        public static Vector3 sphericalDirection(float theta, float phi)
        {
            float cosTheta = MathF.Cos(theta);
            float sinTheta = MathF.Sin(theta);
            float cosPhi = MathF.Cos(phi);
            float sinPhi = MathF.Sin(phi);
            return sphericalDirection(cosTheta, sinTheta, cosPhi, sinPhi);
        }

        public static Vector3 squareToUniformSphere(Vector2 sample)
        {
            float z = 1.0f - 2.0f * sample.y;
            float r = MathF.Sqrt(MathF.Max(0.0f, (1.0f - z * z)));
            sincosf(2.0f * M_PI_F * sample.x, out float sinPhi, out float cosPhi);
            return new Vector3(r * cosPhi, r * sinPhi, z);
        }

        // (the raw writes and reads of the C++ streams)
        public static void write(BinaryWriter stream, Vector3 v)
        {
            stream.Write(v.x);
            stream.Write(v.y);
            stream.Write(v.z);
        }

        public static Vector3 readVector3(BinaryReader stream)
        {
            float x = stream.ReadSingle();
            float y = stream.ReadSingle();
            float z = stream.ReadSingle();
            return new Vector3(x, y, z);
        }

        public static void write(BinaryWriter stream, BBox b)
        {
            write(stream, b.lower);
            write(stream, b.upper);
        }

        public static BBox readBBox(BinaryReader stream)
        {
            Vector3 lower = readVector3(stream);
            Vector3 upper = readVector3(stream);
            return new BBox(lower, upper);
        }
    }

    public class Timer
    {
        public Timer()
        {
            reset();
        }

        public void reset()
        {
            start = Stopwatch.GetTimestamp();
        }

        // (microseconds)
        public double elapsed()
        {
            return (Stopwatch.GetTimestamp() - start) * 1e6 / Stopwatch.Frequency;
        }

        long start;
    }
}
