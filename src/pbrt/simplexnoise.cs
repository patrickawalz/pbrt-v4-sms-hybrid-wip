// (not in pbrt-v4) simplexnoise.cs
//
// The noise of Simon Geilfus's Simplex.h (Cinder, BSD licence; after Stefan Gustavson's public domain simplex noise, simplex flow noise and
// their analytic derivatives, with the Worley noises of Inigo Quilez and the noise sums of Inigo Quilez): the noise in 1 to 4 dimensions,
// the same with the derivative that the library returns (dnoise), the noise with rotating gradients (flow noise, 2 and 3 dimensions), and
// the cellular noises (Worley, 2 and 3 dimensions, hard and smooth).
//
// The library has three families of gradients, and they are kept as they are, because the values differ:
//
//     Perlin     noise(), ridgedNoise(): the gradient of a corner is picked by the bits of the hash as Perlin's grad() does
//     Table      dnoise(): the gradient of a corner is an entry of the table of the edges of the cube (3D) or the tesseract (4D)
//     Rotated    flowNoise(), dFlowNoise(): the table, with the gradients turned by an angle
//
// Each is the sum over the corners of the simplex of  t^4 (g . x)  with  t = r - |x|^2  (r is 1/2 in 2D, 3/5 in 3D and 4D and 1 in 1D),
// x the offset from the corner and g its gradient, times a scale that brings the values to about -1 to 1:
//
//     dimensions     1      2     3     4
//     Perlin         0.25   40    32    27
//     Table          0.25   40    28    27
//     Rotated               40    28
//
// The derivatives are written out for the sum itself, each corner adding
//
//     d/dx_k          -8 t^3 x_k s + t^4 g_k                                                      (s = g . x)
//     d2/dx_k dx_l    48 t^2 x_k x_l s - 8 t^3 delta_kl s - 8 t^3 (x_k g_l + x_l g_k)
//
// (the skewing only picks the cell, so x moves with the point one for one). They are the derivatives of the value that the same call
// returns, for the three families. What the library itself returns as the derivative of dnoise() is not quite that in 4D: its value has the
// scale 27 and its derivative 28 (the Gustavson original has no 4D derivative); DerivativeScale() is the scale that dnoise() applies,
// and the one of the 4D is 28 / 27 of what the value has.
//
//     SimplexPoint, SimplexHessian    a point of up to four coordinates and a symmetric 4 x 4 matrix
//     SimplexGradients                the family of the gradients
//     SimplexNoiseLibrary             the permutation table (the default one, or the one that seed() makes) and the functions

using System;

namespace pbrt
{
    // SimplexPoint Definition
    public struct SimplexPoint
    {
        // SimplexPoint Public Methods
        public SimplexPoint(float x, float y, float z, float w)
        {
            this.x = x;
            this.y = y;
            this.z = z;
            this.w = w;
        }

        public float this[int axis]
        {
            get
            {
                switch (axis)
                {
                    case 0:
                        return x;
                    case 1:
                        return y;
                    case 2:
                        return z;
                    default:
                        return w;
                }
            }
            set
            {
                switch (axis)
                {
                    case 0:
                        x = value;
                        break;
                    case 1:
                        y = value;
                        break;
                    case 2:
                        z = value;
                        break;
                    default:
                        w = value;
                        break;
                }
            }
        }

        public static SimplexPoint operator +(SimplexPoint a, SimplexPoint b)
        {
            return new SimplexPoint(a.x + b.x, a.y + b.y, a.z + b.z, a.w + b.w);
        }

        public static SimplexPoint operator -(SimplexPoint a, SimplexPoint b)
        {
            return new SimplexPoint(a.x - b.x, a.y - b.y, a.z - b.z, a.w - b.w);
        }

        public static SimplexPoint operator *(SimplexPoint a, float scale)
        {
            return new SimplexPoint(a.x * scale, a.y * scale, a.z * scale, a.w * scale);
        }

        public float Dot(SimplexPoint other)
        {
            return x * other.x + y * other.y + z * other.z + w * other.w;
        }

        // SimplexPoint Public Members
        public float x, y, z, w;
    }

    // SimplexHessian Definition
    // The second derivatives (the matrix is symmetric, so the ten of one triangle)
    public struct SimplexHessian
    {
        // SimplexHessian Public Methods
        public float this[int row, int column]
        {
            get
            {
                if (row > column)
                {
                    int swap = row;
                    row = column;
                    column = swap;
                }
                switch (row * 4 + column)
                {
                    case 0:
                        return xx;
                    case 1:
                        return xy;
                    case 2:
                        return xz;
                    case 3:
                        return xw;
                    case 5:
                        return yy;
                    case 6:
                        return yz;
                    case 7:
                        return yw;
                    case 10:
                        return zz;
                    case 11:
                        return zw;
                    default:
                        return ww;
                }
            }
            set
            {
                if (row > column)
                {
                    int swap = row;
                    row = column;
                    column = swap;
                }
                switch (row * 4 + column)
                {
                    case 0:
                        xx = value;
                        break;
                    case 1:
                        xy = value;
                        break;
                    case 2:
                        xz = value;
                        break;
                    case 3:
                        xw = value;
                        break;
                    case 5:
                        yy = value;
                        break;
                    case 6:
                        yz = value;
                        break;
                    case 7:
                        yw = value;
                        break;
                    case 10:
                        zz = value;
                        break;
                    case 11:
                        zw = value;
                        break;
                    default:
                        ww = value;
                        break;
                }
            }
        }

        // The matrix times a vector
        public SimplexPoint Multiply(SimplexPoint v)
        {
            return new SimplexPoint(xx * v.x + xy * v.y + xz * v.z + xw * v.w,
                                    xy * v.x + yy * v.y + yz * v.z + yw * v.w,
                                    xz * v.x + yz * v.y + zz * v.z + zw * v.w,
                                    xw * v.x + yw * v.y + zw * v.z + ww * v.w);
        }

        public static SimplexHessian operator +(SimplexHessian a, SimplexHessian b)
        {
            SimplexHessian sum = default;
            sum.xx = a.xx + b.xx;
            sum.xy = a.xy + b.xy;
            sum.xz = a.xz + b.xz;
            sum.xw = a.xw + b.xw;
            sum.yy = a.yy + b.yy;
            sum.yz = a.yz + b.yz;
            sum.yw = a.yw + b.yw;
            sum.zz = a.zz + b.zz;
            sum.zw = a.zw + b.zw;
            sum.ww = a.ww + b.ww;
            return sum;
        }

        public static SimplexHessian operator *(SimplexHessian a, float scale)
        {
            SimplexHessian scaled = default;
            scaled.xx = a.xx * scale;
            scaled.xy = a.xy * scale;
            scaled.xz = a.xz * scale;
            scaled.xw = a.xw * scale;
            scaled.yy = a.yy * scale;
            scaled.yz = a.yz * scale;
            scaled.yw = a.yw * scale;
            scaled.zz = a.zz * scale;
            scaled.zw = a.zw * scale;
            scaled.ww = a.ww * scale;
            return scaled;
        }

        // SimplexHessian Public Members
        public float xx, xy, xz, xw, yy, yz, yw, zz, zw, ww;
    }

    // SimplexGradients Definition
    public enum SimplexGradients
    {
        Perlin,
        Table,
        Rotated
    }

    // SimplexNoiseLibrary Definition
    public sealed class SimplexNoiseLibrary
    {
        // SimplexNoiseLibrary Public Methods

        // The permutation table that the library has by default
        public SimplexNoiseLibrary()
        {
            permutation = new int[512];
            for (int i = 0; i < 512; ++i)
            {
                permutation[i] = DefaultPermutation[i & 255];
            }
        }

        // The table that Simplex::seed( s ) makes: 256 numbers of 1 to 255 drawn with the Mersenne twister mt19937 that is seeded with s through
        // std::uniform_int_distribution<int>( 1, 255 ) (the way libstdc++ draws them from a 32 bit generator), twice in a row
        public SimplexNoiseLibrary(uint seed)
        {
            permutation = new int[512];
            uint[] state = new uint[624];
            state[0] = seed;
            for (int i = 1; i < 624; ++i)
            {
                state[i] = 1812433253u * (state[i - 1] ^ (state[i - 1] >> 30)) + (uint)i;
            }
            int index = 624;
            Func<uint> next = () =>
            {
                if (index >= 624)
                {
                    for (int k = 0; k < 624; ++k)
                    {
                        uint y = (state[k] & 0x80000000u) | (state[(k + 1) % 624] & 0x7fffffffu);
                        state[k] = state[(k + 397) % 624] ^ (y >> 1) ^ ((y & 1u) != 0 ? 0x9908b0dfu : 0u);
                    }
                    index = 0;
                }
                uint e = state[index++];
                e ^= e >> 11;
                e ^= (e << 7) & 0x9d2c5680u;
                e ^= (e << 15) & 0xefc60000u;
                e ^= e >> 18;
                return e;
            };
            const uint range = 255u;
            for (int i = 0; i < 256; ++i)
            {
                // (Lemire's method, which libstdc++ uses for a 32 bit generator)
                ulong product = (ulong)next() * range;
                uint low = (uint)product;
                if (low < range)
                {
                    uint threshold = unchecked(0u - range) % range;
                    while (low < threshold)
                    {
                        product = (ulong)next() * range;
                        low = (uint)product;
                    }
                }
                int number = 1 + (int)(product >> 32);
                permutation[i] = number;
                permutation[i + 256] = number;
            }
        }

        // 2-D and 3-D, each for the families Perlin, Table and Rotated
        public static readonly float[] TileableScales = { 5.29f, 9.23f, 8.74f, 76.8f, 76.8f, 76.6f };

        public int Permutation(int index)
        {
            return permutation[index];
        }

        // The factor that brings the sum over the corners to the value of the family
        public static float ValueScale(int dimensions, SimplexGradients gradients)
        {
            switch (dimensions)
            {
                case 1:
                    return 0.25f;
                case 2:
                    return 40f;
                case 3:
                    return gradients == SimplexGradients.Perlin ? 32f : 28f;
                default:
                    return 27f;
            }
        }

        // The factor that dnoise() and dFlowNoise() apply to the sum for the derivative
        public static float DerivativeScale(int dimensions)
        {
            switch (dimensions)
            {
                case 1:
                    return 0.25f;
                case 2:
                    return 40f;
                default:
                    return 28f;
            }
        }

        // The factor that brings the sum over the corners of the tileable noise (the grid of psrdnoise, the hash, the gradients and the radial
        // decay (r - |x|^2)^4 of the family; r^2 is 0.8 in 2-D and 0.5 in 3-D, where the kernel of a corner ends within its simplex and the noise is continuous: the 0.6 of the classic 3-D noise leaves small jumps at the faces) to the range [-1, 1]
        public static float TileableScale(int dimensions, SimplexGradients gradients)
        {
            int family = gradients == SimplexGradients.Perlin ? 0 : (gradients == SimplexGradients.Table ? 1 : 2);
            return TileableScales[(dimensions - 2) * 3 + family];
        }

        // The radius (squared) of the decay of a corner of the tileable noise
        public static float TileableRadius(int dimensions)
        {
            return dimensions == 2 ? 0.8f : 0.5f;
        }

        // The classic simplex noise of the family (the permutation table, the gradients and the decay of this library) on the axis-aligned grid of
        // psrdnoise, which tiles over any integer period in x and any even integer period in y (2-D), or any integer periods in x, y, z (3-D). A
        // period of 0 or less is no wrap along that axis. The hash is of the wrapped corner, so the pattern repeats after 256 cells.
        public float EvaluateTileable(int dimensions, SimplexGradients gradients, float angle, float periodX, float periodY, float periodZ,
                                      SimplexPoint point, bool wantGradient, bool wantHessian, out SimplexPoint gradient, out SimplexHessian hessian)
        {
            gradient = default;
            hessian = default;
            int corners = dimensions + 1;
            Span<float> px = stackalloc float[4];
            Span<float> py = stackalloc float[4];
            Span<float> pz = stackalloc float[4];
            Span<float> ix = stackalloc float[4];
            Span<float> iy = stackalloc float[4];
            Span<float> iz = stackalloc float[4];
            if (dimensions == 2)
            {
                PsrdNoise.Lattice2(point.x, point.y, periodX, periodY, px, py, ix, iy);
            }
            else
            {
                PsrdNoise.Lattice3(point.x, point.y, point.z, periodX, periodY, periodZ, false, px, py, pz, ix, iy, iz);
            }
            float sine = 0f;
            float cosine = 1f;
            if (gradients == SimplexGradients.Rotated)
            {
                sine = MathF.Sin(angle);
                cosine = MathF.Cos(angle);
            }
            float radius = TileableRadius(dimensions);
            float scale = TileableScale(dimensions, gradients);
            float result = 0f;
            Span<float> corner = stackalloc float[3];
            for (int c = 0; c < corners; ++c)
            {
                corner[0] = px[c];
                corner[1] = py[c];
                corner[2] = dimensions == 3 ? pz[c] : 0f;
                float norm = corner[0] * corner[0] + corner[1] * corner[1] + corner[2] * corner[2];
                float tc = radius - norm;
                if (tc < 0f)
                {
                    continue;
                }
                int hash;
                if (dimensions == 2)
                {
                    hash = permutation[(((int)ix[c]) & 0xff) + permutation[((int)iy[c]) & 0xff]];
                }
                else
                {
                    hash = permutation[(((int)ix[c]) & 0xff) + permutation[(((int)iy[c]) & 0xff) + permutation[((int)iz[c]) & 0xff]]];
                }
                float gx, gy, gz, gw;
                GradientVector(dimensions, gradients, hash, sine, cosine, out gx, out gy, out gz, out gw);
                float g0 = gx;
                float g1 = gy;
                float g2 = gz;
                float dotProduct = g0 * corner[0] + g1 * corner[1] + (dimensions == 3 ? g2 * corner[2] : 0f);
                float t2 = tc * tc;
                float t3 = t2 * tc;
                float t4 = t2 * t2;
                result += t4 * dotProduct;
                if (wantGradient || wantHessian)
                {
                    for (int axis = 0; axis < dimensions; ++axis)
                    {
                        float ga = axis == 0 ? g0 : (axis == 1 ? g1 : g2);
                        gradient[axis] += t4 * ga - 8f * t3 * dotProduct * corner[axis];
                    }
                }
                if (wantHessian)
                {
                    for (int row = 0; row < dimensions; ++row)
                    {
                        float gr = row == 0 ? g0 : (row == 1 ? g1 : g2);
                        for (int column = row; column < dimensions; ++column)
                        {
                            float gc = column == 0 ? g0 : (column == 1 ? g1 : g2);
                            float entry = 48f * t2 * dotProduct * corner[row] * corner[column] - 8f * t3 * (gr * corner[column] + gc * corner[row]);
                            if (row == column)
                            {
                                entry -= 8f * t3 * dotProduct;
                            }
                            hessian[row, column] += entry;
                        }
                    }
                }
            }
            gradient = gradient * scale;
            hessian = hessian * scale;
            return scale * result;
        }

        // The family's value, its gradient and its Hessian (where asked for) at a point, the derivatives of the value that is returned. The angle
        // is the rotation of the gradients of the Rotated family (2 and 3 dimensions).
        public float Evaluate(int dimensions, SimplexGradients gradients, float angle, SimplexPoint point, bool wantGradient, bool wantHessian,
                              out SimplexPoint gradient, out SimplexHessian hessian)
        {
            gradient = default;
            hessian = default;
            float scale = ValueScale(dimensions, gradients);
            float sine = 0f, cosine = 1f;
            if (gradients == SimplexGradients.Rotated)
            {
                sine = MathF.Sin(angle);
                cosine = MathF.Cos(angle);
            }

            Span<float> offset = stackalloc float[4];       // the offset from the cell origin
            Span<int> cell = stackalloc int[4];             // the cell, wrapped to 0 to 255
            Span<int> step = stackalloc int[12];            // the integer steps of corners 1 to 3 (4 axes each)
            Span<float> corner = stackalloc float[4];       // the offset from a corner
            Span<int> stepOfCorner = stackalloc int[4];
            float radius;

            if (dimensions == 1)
            {
                radius = 1f;
                int i0 = FastFloor(point.x);
                offset[0] = point.x - i0;
                cell[0] = i0;
            }
            else
            {
                float skew = Skew(dimensions);
                float unskew = Unskew(dimensions);
                float sum = 0f;
                for (int axis = 0; axis < dimensions; ++axis)
                {
                    sum += point[axis];
                }
                float s = sum * skew;
                int total = 0;
                for (int axis = 0; axis < dimensions; ++axis)
                {
                    cell[axis] = FastFloor(point[axis] + s);
                    total += cell[axis];
                }
                float t = dimensions == 4 ? (total * unskew) : ((float)total * unskew);
                for (int axis = 0; axis < dimensions; ++axis)
                {
                    float origin = cell[axis] - t;
                    offset[axis] = point[axis] - origin;
                }
                radius = dimensions == 2 ? 0.5f : 0.6f;
                Steps(dimensions, offset, step);
            }

            float cornerGradientX, cornerGradientY, cornerGradientZ, cornerGradientW;
            float result = 0f;
            int corners = dimensions + 1;
            Span<float> gradientOfCorner = stackalloc float[4];
            for (int c = 0; c < corners; ++c)
            {
                // The offset from the corner and the hash of its cell
                float norm = 0f;
                int hash = 0;
                if (dimensions == 1)
                {
                    corner[0] = c == 0 ? offset[0] : offset[0] - 1f;
                    norm = corner[0] * corner[0];
                    hash = permutation[(cell[0] + c) & 0xff];
                }
                else
                {
                    for (int axis = 0; axis < dimensions; ++axis)
                    {
                        int stepOfAxis = c == 0 ? 0 : (c == dimensions ? 1 : step[(c - 1) * 4 + axis]);
                        stepOfCorner[axis] = stepOfAxis;
                        float value;
                        if (c == dimensions)
                        {
                            value = offset[axis] - 1f + dimensions * Unskew(dimensions);
                        }
                        else if (c == 0)
                        {
                            value = offset[axis];
                        }
                        else
                        {
                            value = offset[axis] - stepOfAxis + c * Unskew(dimensions);
                        }
                        corner[axis] = value;
                        norm += value * value;
                    }
                    int chain = 0;
                    for (int axis = dimensions - 1; axis >= 0; --axis)
                    {
                        chain = permutation[(cell[axis] & 0xff) + stepOfCorner[axis] + chain];
                    }
                    hash = chain;
                }

                float tc = radius - norm;
                if (tc < 0f)
                {
                    continue;
                }
                GradientVector(dimensions, gradients, hash, sine, cosine, out cornerGradientX, out cornerGradientY, out cornerGradientZ, out cornerGradientW);
                gradientOfCorner[0] = cornerGradientX;
                gradientOfCorner[1] = cornerGradientY;
                gradientOfCorner[2] = cornerGradientZ;
                gradientOfCorner[3] = cornerGradientW;
                float dotProduct = 0f;
                for (int axis = 0; axis < dimensions; ++axis)
                {
                    dotProduct += gradientOfCorner[axis] * corner[axis];
                }
                float t2 = tc * tc;
                float t3 = t2 * tc;
                float t4 = t2 * t2;
                result += t4 * dotProduct;
                if (wantGradient || wantHessian)
                {
                    for (int axis = 0; axis < dimensions; ++axis)
                    {
                        gradient[axis] += -8f * t3 * corner[axis] * dotProduct + t4 * gradientOfCorner[axis];
                    }
                }
                if (wantHessian)
                {
                    for (int row = 0; row < dimensions; ++row)
                    {
                        for (int column = row; column < dimensions; ++column)
                        {
                            float entry = 48f * t2 * corner[row] * corner[column] * dotProduct
                                          - 8f * t3 * (corner[row] * gradientOfCorner[column] + corner[column] * gradientOfCorner[row]);
                            if (row == column)
                            {
                                entry -= 8f * t3 * dotProduct;
                            }
                            hessian[row, column] = hessian[row, column] + entry;
                        }
                    }
                }
            }
            if (wantGradient || wantHessian)
            {
                gradient = gradient * scale;
            }
            if (wantHessian)
            {
                hessian = hessian * scale;
            }
            return result * scale;
        }

        // Noise( x ) of the library: the Perlin family, a value from -1 to 1
        public float Noise(float x)
        {
            return Evaluate(1, SimplexGradients.Perlin, 0f, new SimplexPoint(x, 0, 0, 0), false, false, out _, out _);
        }

        public float Noise(float x, float y)
        {
            return Evaluate(2, SimplexGradients.Perlin, 0f, new SimplexPoint(x, y, 0, 0), false, false, out _, out _);
        }

        public float Noise(float x, float y, float z)
        {
            return Evaluate(3, SimplexGradients.Perlin, 0f, new SimplexPoint(x, y, z, 0), false, false, out _, out _);
        }

        public float Noise(float x, float y, float z, float w)
        {
            return Evaluate(4, SimplexGradients.Perlin, 0f, new SimplexPoint(x, y, z, w), false, false, out _, out _);
        }

        // 1 - |noise|
        public float RidgedNoise(float x)
        {
            return 1f - MathF.Abs(Noise(x));
        }

        public float RidgedNoise(float x, float y)
        {
            return 1f - MathF.Abs(Noise(x, y));
        }

        public float RidgedNoise(float x, float y, float z)
        {
            return 1f - MathF.Abs(Noise(x, y, z));
        }

        public float RidgedNoise(float x, float y, float z, float w)
        {
            return 1f - MathF.Abs(Noise(x, y, z, w));
        }

        // dnoise() of the library: the value of the Table family, and the derivatives that the library returns (see DerivativeScale)
        public float DNoise(int dimensions, SimplexPoint point, out SimplexPoint derivative)
        {
            float value = Evaluate(dimensions, SimplexGradients.Table, 0f, point, true, false, out SimplexPoint gradient, out _);
            derivative = gradient * (DerivativeScale(dimensions) / ValueScale(dimensions, SimplexGradients.Table));
            return value;
        }

        // flowNoise() and dFlowNoise() of the library
        public float FlowNoise(int dimensions, SimplexPoint point, float angle, out SimplexPoint derivative)
        {
            float value = Evaluate(dimensions, SimplexGradients.Rotated, angle, point, true, false, out SimplexPoint gradient, out _);
            derivative = gradient * (DerivativeScale(dimensions) / ValueScale(dimensions, SimplexGradients.Rotated));
            return value;
        }

        // worleyNoise( v ): the distance to the nearest of the points of the 3 x 3 (x 3) cells around the point, where the point of a cell is the
        // cell corner and the value of Noise() at the corner, 0 to 1, added to both (all three) of its coordinates as the library does. With the
        // gradient of the distance by the point, and its Hessian where asked for.
        public float Worley(int dimensions, SimplexPoint point, out SimplexPoint gradient)
        {
            gradient = default;
            float best = 8f;
            int bestIndex = 0;
            Span<float> relative = stackalloc float[27 * 3];
            WorleyOffsets(dimensions, point, relative, out int count, ref best, ref bestIndex);
            float result = MathF.Sqrt(best);
            // The distance of the point, whose gradient is the unit vector from the nearest point
            if (best > 0f)
            {
                for (int axis = 0; axis < dimensions; ++axis)
                {
                    gradient[axis] = -relative[bestIndex * 3 + axis] / result;
                }
            }
            return result;
        }

        public float Worley(int dimensions, SimplexPoint point)
        {
            return Worley(dimensions, point, out _);
        }

        // worleyNoise( v, falloff ): -ln( sum of exp( -falloff d ) ) / falloff, the smooth minimum of the distances
        public float WorleySmooth(int dimensions, SimplexPoint point, float falloff, out SimplexPoint gradient)
        {
            gradient = default;
            float best = 8f;
            int bestIndex = 0;
            Span<float> relative = stackalloc float[27 * 3];
            WorleyOffsets(dimensions, point, relative, out int count, ref best, ref bestIndex);
            float sum = 0f;
            for (int i = 0; i < count; ++i)
            {
                float d = MathF.Sqrt(Square(relative, i, dimensions));
                sum += MathF.Exp(-falloff * d);
            }
            for (int i = 0; i < count; ++i)
            {
                float d = MathF.Sqrt(Square(relative, i, dimensions));
                if (d > 0f)
                {
                    float weight = MathF.Exp(-falloff * d) / sum;
                    for (int axis = 0; axis < dimensions; ++axis)
                    {
                        gradient[axis] += -weight * relative[i * 3 + axis] / d;
                    }
                }
            }
            return -(1f / falloff) * MathF.Log(sum);
        }

        public float WorleySmooth(int dimensions, SimplexPoint point, float falloff)
        {
            return WorleySmooth(dimensions, point, falloff, out _);
        }

        // SimplexNoiseLibrary Private Methods
        private static float Square(Span<float> relative, int index, int dimensions)
        {
            float sum = 0f;
            for (int axis = 0; axis < dimensions; ++axis)
            {
                sum += relative[index * 3 + axis] * relative[index * 3 + axis];
            }
            return sum;
        }

        // The vectors from the point to the feature points of the cells around it (r = b - f + noise), and the squared distance and index of the nearest
        private void WorleyOffsets(int dimensions, SimplexPoint point, Span<float> relative, out int count, ref float best, ref int bestIndex)
        {
            float px = MathF.Floor(point.x), py = MathF.Floor(point.y), pz = dimensions == 3 ? MathF.Floor(point.z) : 0f;
            float fx = point.x - px, fy = point.y - py, fz = dimensions == 3 ? point.z - pz : 0f;
            count = 0;
            int kEnd = dimensions == 3 ? 1 : 0;
            for (int k = dimensions == 3 ? -1 : 0; k <= kEnd; ++k)
            {
                for (int j = -1; j <= 1; ++j)
                {
                    for (int i = -1; i <= 1; ++i)
                    {
                        float feature = dimensions == 3 ? Noise(px + i, py + j, pz + k) * 0.5f + 0.5f : Noise(px + i, py + j) * 0.5f + 0.5f;
                        float rx = i - fx + feature;
                        float ry = j - fy + feature;
                        float rz = dimensions == 3 ? k - fz + feature : 0f;
                        relative[count * 3] = rx;
                        relative[count * 3 + 1] = ry;
                        relative[count * 3 + 2] = rz;
                        float d = rx * rx + ry * ry + rz * rz;
                        if (d < best)
                        {
                            best = d;
                            bestIndex = count;
                        }
                        ++count;
                    }
                }
            }
        }

        private static int FastFloor(float x)
        {
            return x > 0f ? (int)x : (int)x - 1;
        }

        private static float Skew(int dimensions)
        {
            switch (dimensions)
            {
                case 2:
                    return 0.366025403f;
                case 3:
                    return 0.333333333f;
                default:
                    return 0.309016994f;
            }
        }

        private static float Unskew(int dimensions)
        {
            switch (dimensions)
            {
                case 2:
                    return 0.211324865f;
                case 3:
                    return 0.166666667f;
                default:
                    return 0.138196601f;
            }
        }

        // The integer steps of the second, third and fourth corner of the simplex that the point is in (12 numbers, 4 axes for each corner)
        private static void Steps(int dimensions, Span<float> o, Span<int> step)
        {
            step.Clear();
            if (dimensions == 2)
            {
                if (o[0] > o[1])
                {
                    step[0] = 1;
                    step[1] = 0;
                }
                else
                {
                    step[0] = 0;
                    step[1] = 1;
                }
                return;
            }
            if (dimensions == 3)
            {
                float x0 = o[0], y0 = o[1], z0 = o[2];
                int i1, j1, k1, i2, j2, k2;
                if (x0 >= y0)
                {
                    if (y0 >= z0)
                    {
                        i1 = 1; j1 = 0; k1 = 0; i2 = 1; j2 = 1; k2 = 0;
                    }
                    else if (x0 >= z0)
                    {
                        i1 = 1; j1 = 0; k1 = 0; i2 = 1; j2 = 0; k2 = 1;
                    }
                    else
                    {
                        i1 = 0; j1 = 0; k1 = 1; i2 = 1; j2 = 0; k2 = 1;
                    }
                }
                else
                {
                    if (y0 < z0)
                    {
                        i1 = 0; j1 = 0; k1 = 1; i2 = 0; j2 = 1; k2 = 1;
                    }
                    else if (x0 < z0)
                    {
                        i1 = 0; j1 = 1; k1 = 0; i2 = 0; j2 = 1; k2 = 1;
                    }
                    else
                    {
                        i1 = 0; j1 = 1; k1 = 0; i2 = 1; j2 = 1; k2 = 0;
                    }
                }
                step[0] = i1; step[1] = j1; step[2] = k1;
                step[4] = i2; step[5] = j2; step[6] = k2;
                return;
            }
            // 4 dimensions: the order of the four offsets, from six comparisons, picks a row of the table
            int c = (o[0] > o[1] ? 32 : 0) + (o[0] > o[2] ? 16 : 0) + (o[1] > o[2] ? 8 : 0) + (o[0] > o[3] ? 4 : 0) + (o[1] > o[3] ? 2 : 0) + (o[2] > o[3] ? 1 : 0);
            for (int axis = 0; axis < 4; ++axis)
            {
                int rank = SimplexOrder[c * 4 + axis];
                step[axis] = rank >= 3 ? 1 : 0;
                step[4 + axis] = rank >= 2 ? 1 : 0;
                step[8 + axis] = rank >= 1 ? 1 : 0;
            }
        }

        // The gradient of a corner for a hash
        private static void GradientVector(int dimensions, SimplexGradients gradients, int hash, float sine, float cosine,
                                           out float gx, out float gy, out float gz, out float gw)
        {
            gx = 0f;
            gy = 0f;
            gz = 0f;
            gw = 0f;
            if (dimensions == 1)
            {
                int h1 = hash & 15;
                gx = 1f + (h1 & 7);
                if ((h1 & 8) != 0)
                {
                    gx = -gx;
                }
                return;
            }
            if (gradients == SimplexGradients.Perlin)
            {
                switch (dimensions)
                {
                    case 2:
                        {
                            int h = hash & 7;
                            float a = (h & 1) != 0 ? -1f : 1f;
                            float b = (h & 2) != 0 ? -2f : 2f;
                            if (h < 4)
                            {
                                gx = a;
                                gy = b;
                            }
                            else
                            {
                                gy = a;
                                gx = b;
                            }
                            return;
                        }
                    case 3:
                        {
                            int h = hash & 15;
                            float a = (h & 1) != 0 ? -1f : 1f;
                            float b = (h & 2) != 0 ? -1f : 1f;
                            // u is x below 8 and y from 8; v is y below 4, x for 12 and 14 and z otherwise
                            if (h < 8)
                            {
                                gx = a;
                            }
                            else
                            {
                                gy = a;
                            }
                            if (h < 4)
                            {
                                gy = b;
                            }
                            else if (h == 12 || h == 14)
                            {
                                gx = b;
                            }
                            else
                            {
                                gz = b;
                            }
                            return;
                        }
                    default:
                        {
                            int h = hash & 31;
                            float a = (h & 1) != 0 ? -1f : 1f;
                            float b = (h & 2) != 0 ? -1f : 1f;
                            float c = (h & 4) != 0 ? -1f : 1f;
                            // u is x below 24 and y from 24, v is y below 16 and z from 16, w is z below 8 and t from 8
                            if (h < 24)
                            {
                                gx = a;
                            }
                            else
                            {
                                gy = a;
                            }
                            if (h < 16)
                            {
                                gy += b;
                            }
                            else
                            {
                                gz += b;
                            }
                            if (h < 8)
                            {
                                gz += c;
                            }
                            else
                            {
                                gw = c;
                            }
                            return;
                        }
                }
            }
            if (gradients == SimplexGradients.Table)
            {
                switch (dimensions)
                {
                    case 2:
                        gx = Table2[(hash & 7) * 2];
                        gy = Table2[(hash & 7) * 2 + 1];
                        return;
                    case 3:
                        gx = Table3[(hash & 15) * 3];
                        gy = Table3[(hash & 15) * 3 + 1];
                        gz = Table3[(hash & 15) * 3 + 2];
                        return;
                    default:
                        gx = Table4[(hash & 31) * 4];
                        gy = Table4[(hash & 31) * 4 + 1];
                        gz = Table4[(hash & 31) * 4 + 2];
                        gw = Table4[(hash & 31) * 4 + 3];
                        return;
                }
            }
            // Rotated
            if (dimensions == 2)
            {
                float gx0 = Table2[(hash & 7) * 2];
                float gy0 = Table2[(hash & 7) * 2 + 1];
                gx = cosine * gx0 - sine * gy0;
                gy = sine * gx0 + cosine * gy0;
                return;
            }
            int index = hash & 15;
            gx = cosine * Table3U[index * 3] + sine * Table3V[index * 3];
            gy = cosine * Table3U[index * 3 + 1] + sine * Table3V[index * 3 + 1];
            gz = cosine * Table3U[index * 3 + 2] + sine * Table3V[index * 3 + 2];
        }

        // SimplexNoiseLibrary Private Members
        private int[] permutation;

        // The default permutation table (256 numbers, which the table of 512 repeats)
        private static readonly int[] DefaultPermutation = new int[]
        {
            151, 160, 137, 91, 90, 15,
            131, 13, 201, 95, 96, 53, 194, 233, 7, 225, 140, 36, 103, 30, 69, 142, 8, 99, 37, 240, 21, 10, 23,
            190, 6, 148, 247, 120, 234, 75, 0, 26, 197, 62, 94, 252, 219, 203, 117, 35, 11, 32, 57, 177, 33,
            88, 237, 149, 56, 87, 174, 20, 125, 136, 171, 168, 68, 175, 74, 165, 71, 134, 139, 48, 27, 166,
            77, 146, 158, 231, 83, 111, 229, 122, 60, 211, 133, 230, 220, 105, 92, 41, 55, 46, 245, 40, 244,
            102, 143, 54, 65, 25, 63, 161, 1, 216, 80, 73, 209, 76, 132, 187, 208, 89, 18, 169, 200, 196,
            135, 130, 116, 188, 159, 86, 164, 100, 109, 198, 173, 186, 3, 64, 52, 217, 226, 250, 124, 123,
            5, 202, 38, 147, 118, 126, 255, 82, 85, 212, 207, 206, 59, 227, 47, 16, 58, 17, 182, 189, 28, 42,
            223, 183, 170, 213, 119, 248, 152, 2, 44, 154, 163, 70, 221, 153, 101, 155, 167, 43, 172, 9,
            129, 22, 39, 253, 19, 98, 108, 110, 79, 113, 224, 232, 178, 185, 112, 104, 218, 246, 97, 228,
            251, 34, 242, 193, 238, 210, 144, 12, 191, 179, 162, 241, 81, 51, 145, 235, 249, 14, 239, 107,
            49, 192, 214, 31, 181, 199, 106, 157, 184, 84, 204, 176, 115, 121, 50, 45, 127, 4, 150, 254,
            138, 236, 205, 93, 222, 114, 67, 29, 24, 72, 243, 141, 128, 195, 78, 66, 215, 61, 156, 180
        };

        private static readonly float[] Table2 = new float[]
        {
            -1f, -1f, 1f, 0f, -1f, 0f, 1f, 1f,
            -1f, 1f, 0f, -1f, 0f, 1f, 1f, -1f
        };

        private static readonly float[] Table3 = new float[]
        {
            1f, 0f, 1f, 0f, 1f, 1f,
            -1f, 0f, 1f, 0f, -1f, 1f,
            1f, 0f, -1f, 0f, 1f, -1f,
            -1f, 0f, -1f, 0f, -1f, -1f,
            1f, -1f, 0f, 1f, 1f, 0f,
            -1f, 1f, 0f, -1f, -1f, 0f,
            1f, 0f, 1f, -1f, 0f, 1f,
            0f, 1f, -1f, 0f, -1f, -1f
        };

        private static readonly float[] Table4 = new float[]
        {
            0f, 1f, 1f, 1f, 0f, 1f, 1f, -1f, 0f, 1f, -1f, 1f, 0f, 1f, -1f, -1f,
            0f, -1f, 1f, 1f, 0f, -1f, 1f, -1f, 0f, -1f, -1f, 1f, 0f, -1f, -1f, -1f,
            1f, 0f, 1f, 1f, 1f, 0f, 1f, -1f, 1f, 0f, -1f, 1f, 1f, 0f, -1f, -1f,
            -1f, 0f, 1f, 1f, -1f, 0f, 1f, -1f, -1f, 0f, -1f, 1f, -1f, 0f, -1f, -1f,
            1f, 1f, 0f, 1f, 1f, 1f, 0f, -1f, 1f, -1f, 0f, 1f, 1f, -1f, 0f, -1f,
            -1f, 1f, 0f, 1f, -1f, 1f, 0f, -1f, -1f, -1f, 0f, 1f, -1f, -1f, 0f, -1f,
            1f, 1f, 1f, 0f, 1f, 1f, -1f, 0f, 1f, -1f, 1f, 0f, 1f, -1f, -1f, 0f,
            -1f, 1f, 1f, 0f, -1f, 1f, -1f, 0f, -1f, -1f, 1f, 0f, -1f, -1f, -1f, 0f
        };

        // The two vectors that a gradient of the 3D flow noise turns between (a is sqrt( 2 ) / sqrt( 3 ))
        private const float RootTwoThirds = 0.81649658f;

        private static readonly float[] Table3U = new float[]
        {
            1f, 0f, 1f, 0f, 1f, 1f,
            -1f, 0f, 1f, 0f, -1f, 1f,
            1f, 0f, -1f, 0f, 1f, -1f,
            -1f, 0f, -1f, 0f, -1f, -1f,
            RootTwoThirds, RootTwoThirds, RootTwoThirds, -RootTwoThirds, RootTwoThirds, -RootTwoThirds,
            -RootTwoThirds, -RootTwoThirds, RootTwoThirds, RootTwoThirds, -RootTwoThirds, -RootTwoThirds,
            -RootTwoThirds, RootTwoThirds, RootTwoThirds, RootTwoThirds, -RootTwoThirds, RootTwoThirds,
            RootTwoThirds, -RootTwoThirds, -RootTwoThirds, -RootTwoThirds, RootTwoThirds, -RootTwoThirds
        };

        private static readonly float[] Table3V = new float[]
        {
            -RootTwoThirds, RootTwoThirds, RootTwoThirds, -RootTwoThirds, -RootTwoThirds, RootTwoThirds,
            RootTwoThirds, -RootTwoThirds, RootTwoThirds, RootTwoThirds, RootTwoThirds, RootTwoThirds,
            -RootTwoThirds, -RootTwoThirds, -RootTwoThirds, RootTwoThirds, -RootTwoThirds, -RootTwoThirds,
            RootTwoThirds, RootTwoThirds, -RootTwoThirds, -RootTwoThirds, RootTwoThirds, -RootTwoThirds,
            1f, -1f, 0f, 1f, 1f, 0f,
            -1f, 1f, 0f, -1f, -1f, 0f,
            1f, 0f, 1f, -1f, 0f, 1f,
            0f, 1f, -1f, 0f, -1f, -1f
        };

        // The order of the four offsets of 4D noise (the ranks 0 to 3), from the six comparisons
        private static readonly int[] SimplexOrder = new int[]
        {
            0,1,2,3, 0,1,3,2, 0,0,0,0, 0,2,3,1, 0,0,0,0, 0,0,0,0, 0,0,0,0, 1,2,3,0,
            0,2,1,3, 0,0,0,0, 0,3,1,2, 0,3,2,1, 0,0,0,0, 0,0,0,0, 0,0,0,0, 1,3,2,0,
            0,0,0,0, 0,0,0,0, 0,0,0,0, 0,0,0,0, 0,0,0,0, 0,0,0,0, 0,0,0,0, 0,0,0,0,
            1,2,0,3, 0,0,0,0, 1,3,0,2, 0,0,0,0, 0,0,0,0, 0,0,0,0, 2,3,0,1, 2,3,1,0,
            1,0,2,3, 1,0,3,2, 0,0,0,0, 0,0,0,0, 0,0,0,0, 2,0,3,1, 0,0,0,0, 2,1,3,0,
            0,0,0,0, 0,0,0,0, 0,0,0,0, 0,0,0,0, 0,0,0,0, 0,0,0,0, 0,0,0,0, 0,0,0,0,
            2,0,1,3, 0,0,0,0, 0,0,0,0, 0,0,0,0, 3,0,1,2, 3,0,2,1, 0,0,0,0, 3,1,2,0,
            2,1,0,3, 0,0,0,0, 0,0,0,0, 0,0,0,0, 3,1,0,2, 0,0,0,0, 3,2,0,1, 3,2,1,0
        };
    }
}
