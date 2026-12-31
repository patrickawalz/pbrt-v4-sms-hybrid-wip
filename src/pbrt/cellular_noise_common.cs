// Copyright 2018 OLM Digital Inc.
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
//     http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

// (not in pbrt-v4) cellular_noise_common.cs: the parts of cellular_noise.cpp (Jonchier, Derouet-Jourdan, Salvati, "Implementation of Fast and Adaptive Procedural
// Cellular Noise", JCGT 8(1), 2019) that are the same in every dimension: the program parameters, the utilitary structs, the random functions and the functions that
// give the ID of the square part in which the query point lies. The code is that of the paper, in C#, for 2D (the paper's) and for 3D and 4D (the generalization of it that
// the paper describes): cellular_noise_2d.cs, cellular_noise_3d.cs, cellular_noise_4d.cs, and cellular_noise_Nd_derivative.cs for the same with the derivatives.

using System;

namespace pbrt
{
    public static unsafe partial class CellularNoise
    {
        // Program parameters
        public const float SPLIT_PROBABILITY = 0.5f;
        public const int MAX_DEPTH = 3;

        //////////////////////////////////////////////////
        //////////////// UTILITARY STRUCT ////////////////
        //////////////////////////////////////////////////

    public struct Vec2f
    {
        public float x, y;
        public Vec2f(float _x, float _y)
        {
            x = _x;
            y = _y;
        }
    }

    public struct Vec3f
    {
        public float x, y, z;
        public Vec3f(float _x, float _y, float _z)
        {
            x = _x;
            y = _y;
            z = _z;
        }
    }

    public struct Vec4f
    {
        public float x, y, z, w;
        public Vec4f(float _x, float _y, float _z, float _w)
        {
            x = _x;
            y = _y;
            z = _z;
            w = _w;
        }
    }

    public struct Vec2i
    {
        public int x, y;
        public Vec2i(int _x, int _y)
        {
            x = _x;
            y = _y;
        }
        public Vec2i(Vec2f p)
        {
            x = (int)MathF.Floor(p.x);
            y = (int)MathF.Floor(p.y);
        }
    }

    public struct Vec3i
    {
        public int x, y, z;
        public Vec3i(int _x, int _y, int _z)
        {
            x = _x;
            y = _y;
            z = _z;
        }
        public Vec3i(Vec3f p)
        {
            x = (int)MathF.Floor(p.x);
            y = (int)MathF.Floor(p.y);
            z = (int)MathF.Floor(p.z);
        }
    }

    public struct Vec4i
    {
        public int x, y, z, w;
        public Vec4i(int _x, int _y, int _z, int _w)
        {
            x = _x;
            y = _y;
            z = _z;
            w = _w;
        }
        public Vec4i(Vec4f p)
        {
            x = (int)MathF.Floor(p.x);
            y = (int)MathF.Floor(p.y);
            z = (int)MathF.Floor(p.z);
            w = (int)MathF.Floor(p.w);
        }
    }

    public struct Vec5i
    {
        public int x, y, z, w, t;
        public Vec5i(int _x, int _y, int _z, int _w, int _t)
        {
            x = _x;
            y = _y;
            z = _z;
            w = _w;
            t = _t;
        }
    }

        //////////////////////////////////////////////////
        //////////////// RANDOM FUNCTIONS ////////////////
        //////////////////////////////////////////////////

        public const int PRIME_1 = 73856093;
        public const int PRIME_2 = 67867979;
        public const int PRIME_3 = 73900681;
        // (the paper's code has three primes: the 3D noise with its levels takes four seeds, and the 4D one five)
        public const int PRIME_4 = 19349663;
        public const int PRIME_5 = 83492791;

        public const int MCG_MULTIPLIER = 48271;
        public const int MCG_MODULUS = 2147483647;

        public static uint genSeed(int s1, int s2)
        {
            return unchecked((uint)(s1 * PRIME_1) ^ (uint)(s2 * PRIME_2));
        }

        public static uint genSeed(int s1, int s2, int s3)
        {
            return unchecked((uint)(s1 * PRIME_1) ^ (uint)(s2 * PRIME_2) ^ (uint)(s3 * PRIME_3));
        }

        public static uint genSeed(int s1, int s2, int s3, int s4)
        {
            return unchecked((uint)(s1 * PRIME_1) ^ (uint)(s2 * PRIME_2) ^ (uint)(s3 * PRIME_3) ^ (uint)(s4 * PRIME_4));
        }

        public static uint genSeed(int s1, int s2, int s3, int s4, int s5)
        {
            return unchecked((uint)(s1 * PRIME_1) ^ (uint)(s2 * PRIME_2) ^ (uint)(s3 * PRIME_3) ^ (uint)(s4 * PRIME_4) ^ (uint)(s5 * PRIME_5));
        }

        public static float generateFloat(ref uint seed)
        {
            // (unsigned int arithmetic, as in the C++: the product wraps at 2^32 before the modulus)
            seed = unchecked(seed * (uint)MCG_MULTIPLIER) % (uint)MCG_MODULUS;
            return ((float)seed / (float)MCG_MODULUS);
        }

        public static Vec2f generateVec2f(uint seed)
        {
            Vec2f result;
            float gx, gy;
            gx = generateFloat(ref seed);
            gy = generateFloat(ref seed);
            return new Vec2f(gx, gy);
        }

        public static Vec3f generateVec3f(uint seed)
        {
            Vec3f result;
            float gx, gy, gz;
            gx = generateFloat(ref seed);
            gy = generateFloat(ref seed);
            gz = generateFloat(ref seed);
            return new Vec3f(gx, gy, gz);
        }

        public static Vec4f generateVec4f(uint seed)
        {
            Vec4f result;
            float gx, gy, gz, gw;
            gx = generateFloat(ref seed);
            gy = generateFloat(ref seed);
            gz = generateFloat(ref seed);
            gw = generateFloat(ref seed);
            return new Vec4f(gx, gy, gz, gw);
        }

        // Given the quad-tree level, returns the size of the square in unit. Level 0: unit square size
        public static float square_size_at_depth(int depth)
        {
            return 1f / (float)(1 << depth);
        }

        //////////////////////////////////////////////////
        /////////////// CELLULAR ALGORITHM ///////////////
        //////////////////////////////////////////////////

        // The following functions are used to obtain the ID of the square part
        // in which the query point lie
        public static int arg_min2(float* a)
        {
            if (a[0] < a[1])
            {
                return 0;
            }
            else
            {
                return 1;
            }
        }

        public static int arg_min4(float* a)
        {
            int am0 = arg_min2(&a[0]);
            int am1 = 2 + arg_min2(&a[2]);
            if (a[am0] < a[am1])
            {
                return am0;
            }
            else
            {
                return am1;
            }
        }

        public static int arg_min6(float* a)
        {
            int am0 = arg_min2(&a[0]);
            int am1 = 2 + arg_min4(&a[2]);
            if (a[am0] < a[am1])
            {
                return am0;
            }
            else
            {
                return am1;
            }
        }

        public static int arg_min8(float* a)
        {
            int am0 = arg_min2(&a[0]);
            int am1 = 2 + arg_min6(&a[2]);
            if (a[am0] < a[am1])
            {
                return am0;
            }
            else
            {
                return am1;
            }
        }

        public static int traversal_id_2(float u, float v)
        {
            float* a = stackalloc float[4];
            a[0] = u;
            a[1] = 1 - u;
            a[2] = v;
            a[3] = 1 - v;
            int first = arg_min4(a);
            int second;
            if (first < 2)
            {
                second = (v < 1 - v) ? 0 : 1;
            }
            else
            {
                second = (u < 1 - u) ? 0 : 1;
            }
            return first * 2 + second;
        }

        public static int traversal_id_3(float u, float v, float w)
        {
            float* a = stackalloc float[6];
            a[0] = u;
            a[1] = 1 - u;
            a[2] = v;
            a[3] = 1 - v;
            a[4] = w;
            a[5] = 1 - w;
            int first = arg_min6(a);
            int second;
            if (first < 2)
            {
                second = traversal_id_2(v, w);
            }
            else if (first < 4)
            {
                second = traversal_id_2(u, w);
            }
            else
            {
                second = traversal_id_2(u, v);
            }
            return first * 8 + second;
        }

        public static int traversal_id_4(float u, float v, float w, float t)
        {
            float* a = stackalloc float[8];
            a[0] = u;
            a[1] = 1 - u;
            a[2] = v;
            a[3] = 1 - v;
            a[4] = w;
            a[5] = 1 - w;
            a[6] = t;
            a[7] = 1 - t;
            int first = arg_min8(a);
            int second;
            if (first < 2)
            {
                second = traversal_id_3(v, w, t);
            }
            else if (first < 4)
            {
                second = traversal_id_3(u, w, t);
            }
            else if (first < 6)
            {
                second = traversal_id_3(u, v, t);
            }
            else
            {
                second = traversal_id_3(u, v, w);
            }
            return first * 48 + second;
        }
    }
}
