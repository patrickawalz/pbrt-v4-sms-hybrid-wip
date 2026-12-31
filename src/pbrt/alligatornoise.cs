// (not in pbrt-v4) alligatornoise.cs: Alligator noise, the Voronoi-like cellular noise of Houdini (the alligator example of the HDK, Side Effects Software Inc.,
// CC BY-SA 4.0, http://www.sidefx.com/docs/hdk15.0/alligator_2alligator_8_c-example.html), in the OSL of Ivan Mavrov, Chaos Group 2016 (alligatornoise.osl):
// alligatorNoise3D and fractalAlligatorNoise3D, with the cellnoise() of OSL (the lookup3 hash of oslnoise.cs) for the cell points and their weights, and with the
// gradient and Hessian of the noise in closed form.
//
// The noise of a point is the difference of the two largest "reverse smooth distances" of the points of the 27 cells around it: a cell has one point at a hashed
// offset, a weight (a second hash), and the reverse smooth distance of the point is the weight times smoothstep(0, 1, 1 - distance) where the distance is below 1.

using System;
using OSL.pvt;

namespace pbrt
{
    // AlligatorNoise Definition
    public static unsafe class AlligatorNoise
    {
        // AlligatorNoise Public Methods

        // The 3-D alligator noise at a point, in [0, 1], with its gradient and Hessian (where asked for)
        public static float Evaluate(float x, float y, float z, bool wantGradient, bool wantHessian, out SimplexPoint gradient, out SimplexHessian hessian)
        {
            gradient = default;
            hessian = default;
            float ix = MathF.Floor(x);
            float iy = MathF.Floor(y);
            float iz = MathF.Floor(z);

            float first = 0f;
            float second = 0f;
            // The gradient (3) and the Hessian (6: xx, xy, xz, yy, yz, zz) of the first and of the second
            float* firstDerivatives = stackalloc float[9];
            float* secondDerivatives = stackalloc float[9];
            float* current = stackalloc float[9];
            float* offsets = stackalloc float[3];
            for (int i = 0; i < 9; ++i)
            {
                firstDerivatives[i] = 0f;
                secondDerivatives[i] = 0f;
            }

            for (int cellIndex = 0; cellIndex < 27; ++cellIndex)
            {
                float ox = ix + CellOffsets[cellIndex * 3];
                float oy = iy + CellOffsets[cellIndex * 3 + 1];
                float oz = iz + CellOffsets[cellIndex * 3 + 2];
                // cellnoise(cellOrigin, 0.0): a vector
                OslNoise.int_hash_noisev(false, offsets, ox, oy, oz, 0f);
                float px = ox + offsets[0];
                float py = oy + offsets[1];
                float pz = oz + offsets[2];

                float dx = x - px;
                float dy = y - py;
                float dz = z - pz;
                float distance = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
                if (distance < 1f)
                {
                    float t = 1f - distance;
                    float reverse = t * t * (3f - 2f * t);
                    // cellnoise(cellOrigin, 1.0): a float
                    float multiplier = OslNoise.int_hash_noise(false, ox, oy, oz, 1f);
                    reverse *= multiplier;

                    bool isFirst = first < reverse;
                    bool isSecond = !isFirst && second < reverse;
                    if (!isFirst && !isSecond)
                    {
                        continue;
                    }
                    if (wantGradient || wantHessian)
                    {
                        Derivatives(dx, dy, dz, distance, t, multiplier, wantHessian, current);
                    }
                    if (isFirst)
                    {
                        second = first;
                        for (int i = 0; i < 9; ++i)
                        {
                            secondDerivatives[i] = firstDerivatives[i];
                            firstDerivatives[i] = current[i];
                        }
                        first = reverse;
                    }
                    else
                    {
                        second = reverse;
                        for (int i = 0; i < 9; ++i)
                        {
                            secondDerivatives[i] = current[i];
                        }
                    }
                }
            }

            if (wantGradient)
            {
                gradient = new SimplexPoint(firstDerivatives[0] - secondDerivatives[0], firstDerivatives[1] - secondDerivatives[1],
                                            firstDerivatives[2] - secondDerivatives[2], 0f);
            }
            if (wantHessian)
            {
                hessian.xx = firstDerivatives[3] - secondDerivatives[3];
                hessian.xy = firstDerivatives[4] - secondDerivatives[4];
                hessian.xz = firstDerivatives[5] - secondDerivatives[5];
                hessian.yy = firstDerivatives[6] - secondDerivatives[6];
                hessian.yz = firstDerivatives[7] - secondDerivatives[7];
                hessian.zz = firstDerivatives[8] - secondDerivatives[8];
            }
            return first - second;
        }

        // AlligatorNoise Private Methods

        // The gradient and Hessian of multiplier * smoothstep(0, 1, t) with t = 1 - |d|, by the point: with u = d / |d|, dt/dx = -u, d2t/dx2 = -(I - u u^T) / |d|,
        // smoothstep' = 6 t (1 - t) and smoothstep'' = 6 - 12 t
        private static void Derivatives(float dx, float dy, float dz, float distance, float t, float multiplier, bool wantHessian, float* result)
        {
            for (int i = 0; i < 9; ++i)
            {
                result[i] = 0f;
            }
            if (distance <= 0f)
            {
                return;
            }
            float ux = dx / distance;
            float uy = dy / distance;
            float uz = dz / distance;
            float slope = 6f * t * (1f - t) * multiplier;
            result[0] = -slope * ux;
            result[1] = -slope * uy;
            result[2] = -slope * uz;
            if (wantHessian)
            {
                float curvature = (6f - 12f * t) * multiplier;
                float tangent = slope / distance;
                result[3] = curvature * ux * ux - tangent * (1f - ux * ux);
                result[4] = curvature * ux * uy + tangent * ux * uy;
                result[5] = curvature * ux * uz + tangent * ux * uz;
                result[6] = curvature * uy * uy - tangent * (1f - uy * uy);
                result[7] = curvature * uy * uz + tangent * uy * uz;
                result[8] = curvature * uz * uz - tangent * (1f - uz * uz);
            }
        }

        // The offsets of the 27 cells, in the order of the shader: the nine of the plane z = 0, z = -1 and z = 1, each as (0,0) (1,0) (1,1) (0,1) (-1,1) (-1,0) (-1,-1)
        // (0,-1) (1,-1)
        private static readonly int[] CellOffsets = BuildCellOffsets();

        private static int[] BuildCellOffsets()
        {
            int[] plane = { 0, 0, 1, 0, 1, 1, 0, 1, -1, 1, -1, 0, -1, -1, 0, -1, 1, -1 };
            int[] planes = { 0, -1, 1 };
            int[] offsets = new int[81];
            for (int p = 0; p < 3; ++p)
            {
                for (int i = 0; i < 9; ++i)
                {
                    offsets[(p * 9 + i) * 3] = plane[i * 2];
                    offsets[(p * 9 + i) * 3 + 1] = plane[i * 2 + 1];
                    offsets[(p * 9 + i) * 3 + 2] = planes[p];
                }
            }
            return offsets;
        }
    }

    // SimplexAlligatorField Definition
    // The alligator noise as a field of the simplex textures (3 dimensions, the value in [0, 1] as the shader has it)
    public sealed unsafe class SimplexAlligatorField : SimplexField
    {
        public override int Dimensions
        {
            get { return 3; }
        }

        public override float Value(TextureEvalContext ctx, SimplexPoint q)
        {
            return AlligatorNoise.Evaluate(q.x, q.y, q.z, false, false, out _, out _);
        }

        public override float ValueGradient(TextureEvalContext ctx, SimplexPoint q, out SimplexPoint gradient)
        {
            return AlligatorNoise.Evaluate(q.x, q.y, q.z, true, false, out gradient, out _);
        }

        public override float ValueGradientHessian(TextureEvalContext ctx, SimplexPoint q, out SimplexPoint gradient, out SimplexHessian hessian)
        {
            return AlligatorNoise.Evaluate(q.x, q.y, q.z, true, true, out gradient, out hessian);
        }

        public override void ValueBounds(out float low, out float high)
        {
            low = 0f;
            high = 1f;
        }

        // The weighted smoothstep has a slope of at most 1.5 (6 t (1 - t) at t = 1/2), and the noise is a difference of two of them
        public override float GradientBound()
        {
            return 3f;
        }
    }
}
