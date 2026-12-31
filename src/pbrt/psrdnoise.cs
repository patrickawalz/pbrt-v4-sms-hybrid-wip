// psrdnoise: tiling simplex noise and simplex flow noise in two and three dimensions, with exact first and second order derivatives
//
// A port of psrdnoise (psrddnoise2.glsl, psrddnoise3.glsl and mpsrdnoise2.glsl) by Stefan Gustavson and Ian McEwan,
// "Tiling simplex noise and flow noise in two and three dimensions", JCGT 2022, https://github.com/stegu/psrdnoise/
// Copyright (c) 2021 Stefan Gustavson and Ian McEwan, published under the MIT license:
//
// Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the
// "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish,
// distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to
// the following conditions: The above copyright notice and this permission notice shall be included in all copies or substantial portions
// of the Software. THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND.
//
// The arithmetic follows the GLSL line by line (mod() is x - y * floor(x / y), step() is x < edge ? 0 : 1, 32 bit floats).

using System;

namespace pbrt
{
    // PsrdNoise Definition
    public static class PsrdNoise
    {
        // PsrdNoise Public Methods

        // 2-D tiling simplex noise with rotating gradients and first and second order derivatives (psrddnoise of psrddnoise2.glsl). The grid is
        // axis-aligned and a little stretched in y: the noise tiles over any integer period in x and any even integer period in y (a period of
        // 0 or less is no wrap along that axis). The alpha is the rotation of the gradients in radians. The half option is the hash of
        // mpsrdnoise2.glsl, which keeps the integers within what a 16 bit half float holds (the numbers here are 32 bit floats all the same).
        public static float Evaluate2(float x, float y, float periodX, float periodY, float alpha, bool half, out SimplexPoint gradient,
                                      out SimplexHessian hessian)
        {
            Span<float> px = stackalloc float[3];
            Span<float> py = stackalloc float[3];
            Span<float> iu = stackalloc float[3];
            Span<float> iv = stackalloc float[3];
            Lattice2(x, y, periodX, periodY, px, py, iu, iv);

            // The pseudo-random angle of each corner, with the desired rotation added
            Span<float> gx = stackalloc float[3];
            Span<float> gy = stackalloc float[3];
            for (int corner = 0; corner < 3; ++corner)
            {
                float hash;
                float scale;
                if (half)
                {
                    // The hash of mpsrdnoise2, tuned to stay within the integers that a half float holds exactly
                    float um = Mod(iu[corner], 49f);
                    float vm = Mod(iv[corner], 49f);
                    float temp = Mod(14f * um + 2f, 49f);
                    temp = Mod(temp * um + vm, 49f);
                    hash = Mod(14f * temp + 4f, 49f);
                    hash = Mod(hash * temp, 49f);
                    scale = 0.1282283f;
                }
                else
                {
                    hash = Mod(iu[corner], 289f);
                    hash = Mod((hash * 51f + 2f) * hash + iv[corner], 289f);
                    hash = Mod((hash * 34f + 10f) * hash, 289f);
                    scale = 0.07482f;
                }
                float psi = hash * scale + alpha;
                gx[corner] = MathF.Cos(psi);
                gy[corner] = MathF.Sin(psi);
            }

            float n = 0f;
            float dnx = 0f;
            float dny = 0f;
            float dgx = 0f;
            float dgy = 0f;
            float dgxy = 0f;
            for (int corner = 0; corner < 3; ++corner)
            {
                float cx = px[corner];
                float cy = py[corner];
                // Radial decay with distance from the corner
                float w = 0.8f - (cx * cx + cy * cy);
                w = MathF.Max(w, 0f);
                float w2 = w * w;
                float w4 = w2 * w2;
                float w3 = w2 * w;
                // The linear ramp from the corner
                float gdotx = gx[corner] * cx + gy[corner] * cy;
                n += w4 * gdotx;
                // First order partial derivatives
                float dw = -8f * w3 * gdotx;
                dnx += w4 * gx[corner] + dw * cx;
                dny += w4 * gy[corner] + dw * cy;
                // Second order partial derivatives
                float dw2 = 48f * w2 * gdotx;
                dgx += dw2 * cx * cx - 8f * w3 * (2f * gx[corner] * cx + gdotx);
                dgy += dw2 * cy * cy - 8f * w3 * (2f * gy[corner] * cy + gdotx);
                dgxy += dw2 * cx * cy - 8f * w3 * (gx[corner] * cy + gy[corner] * cx);
            }

            gradient = new SimplexPoint(10.9f * dnx, 10.9f * dny, 0f, 0f);
            hessian = default;
            hessian.xx = 10.9f * dgx;
            hessian.yy = 10.9f * dgy;
            hessian.xy = 10.9f * dgxy;

            // Scale the return value to fit nicely into the range [-1,1]
            return 10.9f * n;
        }

        // 3-D tiling simplex noise with rotating gradients and first and second order derivatives (psrddnoise of psrddnoise3.glsl). The grid is
        // axis-aligned: the noise tiles over any integer periods up to 289 (a period of 0 or less is no wrap along that axis). The perlinGrid
        // option is Perlin's rotated grid (the periods are then multiples of 3 up to 288), and fastRotation is the faster rotation of the
        // gradients (a rotation by alpha around a pseudo-random axis; with it alpha = 0 is no shortcut and not the gradient of the hash alone).
        // The diagonal of the second order derivatives has the factor 35.0 in psrddnoise3.glsl where the value, the gradient and the other
        // derivatives have 39.5, which is a slip (differences of the gradient give the diagonal 39.5 / 35.0 = 1.129 times larger): glslDiagonal
        // gives the file's own number (for the test against the GLSL), and the Hessian is otherwise the true one.
        public static float Evaluate3(float x, float y, float z, float periodX, float periodY, float periodZ, float alpha, bool fastRotation,
                                      bool perlinGrid, bool glslDiagonal, out SimplexPoint gradient, out SimplexHessian hessian)
        {
            Span<float> ix = stackalloc float[4];
            Span<float> iy = stackalloc float[4];
            Span<float> iz = stackalloc float[4];
            Span<float> px = stackalloc float[4];
            Span<float> py = stackalloc float[4];
            Span<float> pz = stackalloc float[4];
            Lattice3(x, y, z, periodX, periodY, periodZ, perlinGrid, px, py, pz, ix, iy, iz);

            // The generating gradient of each corner from a Fibonacci spiral on the unit sphere, rotated by alpha
            Span<float> gx = stackalloc float[4];
            Span<float> gy = stackalloc float[4];
            Span<float> gz = stackalloc float[4];
            for (int corner = 0; corner < 4; ++corner)
            {
                // One pseudo-random hash value for each corner
                float hash = Permute(Permute(Permute(iz[corner]) + iy[corner]) + ix[corner]);
                float theta = hash * 3.883222077f;
                float sz = hash * -0.006920415f + 0.996539792f;
                float psi = hash * 0.108705628f;
                float ct = MathF.Cos(theta);
                float st = MathF.Sin(theta);
                float szPrime = MathF.Sqrt(1f - sz * sz);
                if (fastRotation)
                {
                    float qx = st;
                    float qy = -ct;
                    float qz = 0f;
                    float rx = sz * qy;
                    float ry = -sz * qx;
                    float rz = szPrime;
                    psi += alpha;
                    float sa = MathF.Sin(psi);
                    float ca = MathF.Cos(psi);
                    gx[corner] = ca * rx + sa * qx;
                    gy[corner] = ca * ry + sa * qy;
                    gz[corner] = ca * rz + sa * qz;
                }
                else if (alpha != 0f)
                {
                    float sp = MathF.Sin(psi);
                    float cp = MathF.Cos(psi);
                    float rx = ct * szPrime;
                    float ry = st * szPrime;
                    float rz = sz;
                    float ctp = st * sp - ct * cp;
                    float qx = ctp * st * (1f - sz) + sp * sz;
                    float qy = -ctp * ct * (1f - sz) + cp * sz;
                    float qz = -(ry * cp + rx * sp);
                    float sa = MathF.Sin(alpha);
                    float ca = MathF.Cos(alpha);
                    gx[corner] = ca * rx + sa * qx;
                    gy[corner] = ca * ry + sa * qy;
                    gz[corner] = ca * rz + sa * qz;
                }
                else
                {
                    gx[corner] = ct * szPrime;
                    gy[corner] = st * szPrime;
                    gz[corner] = sz;
                }
            }

            float n = 0f;
            float dnx = 0f;
            float dny = 0f;
            float dnz = 0f;
            float dgx = 0f;
            float dgy = 0f;
            float dgz = 0f;
            float dgxy = 0f;
            float dgyz = 0f;
            float dgxz = 0f;
            for (int corner = 0; corner < 4; ++corner)
            {
                float cx = px[corner];
                float cy = py[corner];
                float cz = pz[corner];
                float ax = gx[corner];
                float ay = gy[corner];
                float az = gz[corner];
                // Radial decay with distance from the corner
                float wc = 0.5f - (cx * cx + cy * cy + cz * cz);
                wc = MathF.Max(wc, 0f);
                float w2 = wc * wc;
                float w3 = w2 * wc;
                // The linear ramp from the corner
                float gdotx = ax * cx + ay * cy + az * cz;
                n += w3 * gdotx;
                // First order partial derivatives
                float dw = -6f * w2 * gdotx;
                dnx += w3 * ax + dw * cx;
                dny += w3 * ay + dw * cy;
                dnz += w3 * az + dw * cz;
                // Second order partial derivatives: (d2n/dx2, d2n/dy2, d2n/dz2) and (d2n/dxy, d2n/dyz, d2n/dxz)
                float dw2 = 24f * wc * gdotx;
                dgx += dw2 * cx * cx - 6f * w2 * (gdotx + 2f * ax * cx);
                dgy += dw2 * cy * cy - 6f * w2 * (gdotx + 2f * ay * cy);
                dgz += dw2 * cz * cz - 6f * w2 * (gdotx + 2f * az * cz);
                dgxy += dw2 * cx * cy - 6f * w2 * (ax * cy + ay * cx);
                dgyz += dw2 * cy * cz - 6f * w2 * (ay * cz + az * cy);
                dgxz += dw2 * cz * cx - 6f * w2 * (az * cx + ax * cz);
            }

            gradient = new SimplexPoint(39.5f * dnx, 39.5f * dny, 39.5f * dnz, 0f);
            hessian = default;
            float diagonalScale = glslDiagonal ? 35f : 39.5f;
            hessian.xx = diagonalScale * dgx;
            hessian.yy = diagonalScale * dgy;
            hessian.zz = diagonalScale * dgz;
            hessian.xy = 39.5f * dgxy;
            hessian.yz = 39.5f * dgyz;
            hessian.xz = 39.5f * dgxz;

            // Scale the return value to fit nicely into the range [-1,1]
            return 39.5f * n;
        }

        // The grid of the 2-D noise: for the three corners of the simplex that the point is in, the vectors from the corner to the point and the
        // (wrapped) integer coordinates of the corner in simplex space (the steps 2 to 6 of psrddnoise)
        public static void Lattice2(float x, float y, float periodX, float periodY, Span<float> px, Span<float> py, Span<float> iu, Span<float> iv)
        {
            // Transform to simplex space (axis-aligned hexagonal grid)
            float u = x + y * 0.5f;
            float v = y;

            // Determine which simplex we are in, with i0 being the base
            float i0x = MathF.Floor(u);
            float i0y = MathF.Floor(v);
            float f0x = u - i0x;
            float f0y = v - i0y;
            float cmp = f0x < f0y ? 0f : 1f;
            float o1x = cmp;
            float o1y = 1f - cmp;

            // The simplex corners
            float i1x = i0x + o1x;
            float i1y = i0y + o1y;
            float i2x = i0x + 1f;
            float i2y = i0y + 1f;

            // Transform corners back to texture space
            float v0x = i0x - i0y * 0.5f;
            float v0y = i0y;
            float v1x = v0x + o1x - o1y * 0.5f;
            float v1y = v0y + o1y;
            float v2x = v0x + 0.5f;
            float v2y = v0y + 1f;

            // Vectors from the corners to the point
            px[0] = x - v0x;
            py[0] = y - v0y;
            px[1] = x - v1x;
            py[1] = y - v1y;
            px[2] = x - v2x;
            py[2] = y - v2y;

            if (periodX > 0f || periodY > 0f)
            {
                // Wrap to periods, if desired
                Span<float> xw = stackalloc float[3];
                Span<float> yw = stackalloc float[3];
                xw[0] = v0x;
                xw[1] = v1x;
                xw[2] = v2x;
                yw[0] = v0y;
                yw[1] = v1y;
                yw[2] = v2y;
                for (int corner = 0; corner < 3; ++corner)
                {
                    if (periodX > 0f)
                    {
                        xw[corner] = Mod(xw[corner], periodX);
                    }
                    if (periodY > 0f)
                    {
                        yw[corner] = Mod(yw[corner], periodY);
                    }
                    // Transform back to simplex space and fix rounding errors
                    iu[corner] = MathF.Floor(xw[corner] + 0.5f * yw[corner] + 0.5f);
                    iv[corner] = MathF.Floor(yw[corner] + 0.5f);
                }
            }
            else
            {
                iu[0] = i0x;
                iu[1] = i1x;
                iu[2] = i2x;
                iv[0] = i0y;
                iv[1] = i1y;
                iv[2] = i2y;
            }
        }

        // The grid of the 3-D noise: for the four corners of the simplex that the point is in, the vectors from the corner to the point and the
        // (wrapped) integer coordinates of the corner in simplex space
        public static void Lattice3(float x, float y, float z, float periodX, float periodY, float periodZ, bool perlinGrid, Span<float> px, Span<float> py,
                                    Span<float> pz, Span<float> ix, Span<float> iy, Span<float> iz)
        {
            // Transform to simplex space (tetrahedral grid)
            float u;
            float v;
            float w;
            if (perlinGrid)
            {
                float third = 1f / 3f;
                float s = x * third + y * third + z * third;
                u = x + s;
                v = y + s;
                w = z + s;
            }
            else
            {
                u = y + z;
                v = x + z;
                w = x + y;
            }

            // Determine which simplex we are in, i0 is the base corner
            float i0x = MathF.Floor(u);
            float i0y = MathF.Floor(v);
            float i0z = MathF.Floor(w);
            float f0x = u - i0x;
            float f0y = v - i0y;
            float f0z = w - i0z;

            // Rank order the magnitudes of u, v, w, ties resolved in the order u, v, w
            float gUnderX = f0y < f0x ? 0f : 1f;
            float gUnderY = f0z < f0y ? 0f : 1f;
            float gUnderZ = f0z < f0x ? 0f : 1f;
            float lUnderX = 1f - gUnderX;
            float lUnderY = 1f - gUnderY;
            float lUnderZ = 1f - gUnderZ;
            float gx0 = lUnderZ;
            float gy0 = gUnderX;
            float gz0 = gUnderY;
            float lx0 = lUnderX;
            float ly0 = lUnderY;
            float lz0 = gUnderZ;

            // The corners in simplex space
            Span<float> vx = stackalloc float[4];
            Span<float> vy = stackalloc float[4];
            Span<float> vz = stackalloc float[4];
            ix[0] = i0x;
            iy[0] = i0y;
            iz[0] = i0z;
            ix[1] = i0x + MathF.Min(gx0, lx0);
            iy[1] = i0y + MathF.Min(gy0, ly0);
            iz[1] = i0z + MathF.Min(gz0, lz0);
            ix[2] = i0x + MathF.Max(gx0, lx0);
            iy[2] = i0y + MathF.Max(gy0, ly0);
            iz[2] = i0z + MathF.Max(gz0, lz0);
            ix[3] = i0x + 1f;
            iy[3] = i0y + 1f;
            iz[3] = i0z + 1f;

            // Transform the corners back to texture space
            for (int corner = 0; corner < 4; ++corner)
            {
                if (perlinGrid)
                {
                    float sixth = 1f / 6f;
                    float s = ix[corner] * sixth + iy[corner] * sixth + iz[corner] * sixth;
                    vx[corner] = ix[corner] - s;
                    vy[corner] = iy[corner] - s;
                    vz[corner] = iz[corner] - s;
                }
                else
                {
                    vx[corner] = -0.5f * ix[corner] + 0.5f * iy[corner] + 0.5f * iz[corner];
                    vy[corner] = 0.5f * ix[corner] - 0.5f * iy[corner] + 0.5f * iz[corner];
                    vz[corner] = 0.5f * ix[corner] + 0.5f * iy[corner] - 0.5f * iz[corner];
                }
            }

            // Vectors from the corners to the point
            for (int corner = 0; corner < 4; ++corner)
            {
                px[corner] = x - vx[corner];
                py[corner] = y - vy[corner];
                pz[corner] = z - vz[corner];
            }

            if (periodX > 0f || periodY > 0f || periodZ > 0f)
            {
                // Wrap to periods and transform back to simplex space
                for (int corner = 0; corner < 4; ++corner)
                {
                    if (periodX > 0f)
                    {
                        vx[corner] = Mod(vx[corner], periodX);
                    }
                    if (periodY > 0f)
                    {
                        vy[corner] = Mod(vy[corner], periodY);
                    }
                    if (periodZ > 0f)
                    {
                        vz[corner] = Mod(vz[corner], periodZ);
                    }
                    if (perlinGrid)
                    {
                        float third = 1f / 3f;
                        float s = vx[corner] * third + vy[corner] * third + vz[corner] * third;
                        ix[corner] = vx[corner] + s;
                        iy[corner] = vy[corner] + s;
                        iz[corner] = vz[corner] + s;
                    }
                    else
                    {
                        ix[corner] = vy[corner] + vz[corner];
                        iy[corner] = vx[corner] + vz[corner];
                        iz[corner] = vx[corner] + vy[corner];
                    }
                    // Fix rounding errors
                    ix[corner] = MathF.Floor(ix[corner] + 0.5f);
                    iy[corner] = MathF.Floor(iy[corner] + 0.5f);
                    iz[corner] = MathF.Floor(iz[corner] + 0.5f);
                }
            }
        }

        // PsrdNoise Private Methods
        public static float Mod(float a, float b)
        {
            return a - b * MathF.Floor(a / b);
        }

        // The permutation polynomial of the hash value
        public static float Permute(float i)
        {
            float im = Mod(i, 289f);
            return Mod((im * 34f + 10f) * im, 289f);
        }
    }
}
