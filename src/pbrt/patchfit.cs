// (not in pbrt-v4) patchfit.cs
//
// What the patch shapes share (gregorypatch.cs, shapes_patches.cs, displacedpatch.cs): the bicubic Bezier patch through a function on a
// 4 x 4 grid, which is exact for a surface of bidegree (3, 3) or less; the bilinear map that turns a triangle into three quads (vertex,
// edge midpoint, centroid, edge midpoint), under which a polynomial of degree d of the barycentric coordinates is a patch of bidegree
// (d, d); the texture coordinates and the shading normals of a patch; and the surface of a bicubic Bezier patch.

using System;
using System.Collections.Generic;

namespace pbrt
{
    // The interpolation of a function on the 4 x 4 grid at u, v = 0, 1/3, 2/3, 1 by a bicubic Bezier patch
    public static class BezierFit
    {
        public static BezierPatch4 FromFunction(Func<double, double, Vector3<double>> function)
        {
            Vector3<double>[,] samples = new Vector3<double>[4, 4];
            for (int i = 0; i < 4; ++i)
            {
                for (int j = 0; j < 4; ++j)
                {
                    samples[i, j] = function(i / 3.0, j / 3.0);
                }
            }
            Vector3<double>[,] rows = new Vector3<double>[4, 4];
            for (int i = 0; i < 4; ++i)
            {
                for (int j = 0; j < 4; ++j)
                {
                    Vector3<double> sum = new Vector3<double>(0, 0, 0);
                    for (int k = 0; k < 4; ++k)
                    {
                        sum += inverse[j, k] * samples[i, k];
                    }
                    rows[i, j] = sum;
                }
            }
            BezierPatch4 patch = default;
            for (int i = 0; i < 4; ++i)
            {
                for (int j = 0; j < 4; ++j)
                {
                    Vector3<double> sum = new Vector3<double>(0, 0, 0);
                    for (int k = 0; k < 4; ++k)
                    {
                        sum += inverse[i, k] * rows[k, j];
                    }
                    patch.Set(i, j, sum);
                }
            }
            return patch;
        }

        private static double[,] BuildInverse()
        {
            double[,] matrix = new double[4, 8];
            for (int r = 0; r < 4; ++r)
            {
                double t = r / 3.0;
                double s = 1 - t;
                matrix[r, 0] = s * s * s;
                matrix[r, 1] = 3 * s * s * t;
                matrix[r, 2] = 3 * s * t * t;
                matrix[r, 3] = t * t * t;
                matrix[r, 4 + r] = 1;
            }
            for (int c = 0; c < 4; ++c)
            {
                int pivot = c;
                for (int r = c + 1; r < 4; ++r)
                {
                    if (std.abs(matrix[r, c]) > std.abs(matrix[pivot, c]))
                    {
                        pivot = r;
                    }
                }
                for (int k = 0; k < 8; ++k)
                {
                    double swap = matrix[c, k];
                    matrix[c, k] = matrix[pivot, k];
                    matrix[pivot, k] = swap;
                }
                double scale = 1 / matrix[c, c];
                for (int k = 0; k < 8; ++k)
                {
                    matrix[c, k] *= scale;
                }
                for (int r = 0; r < 4; ++r)
                {
                    if (r == c)
                    {
                        continue;
                    }
                    double factor = matrix[r, c];
                    for (int k = 0; k < 8; ++k)
                    {
                        matrix[r, k] -= factor * matrix[c, k];
                    }
                }
            }
            double[,] result = new double[4, 4];
            for (int r = 0; r < 4; ++r)
            {
                for (int c = 0; c < 4; ++c)
                {
                    result[r, c] = matrix[r, 4 + c];
                }
            }
            return result;
        }

        private static readonly double[,] inverse = BuildInverse();
    }

    // The bilinear map from the (u, v) of one of the three quads of a triangle to the barycentric coordinates of the triangle
    public sealed class TriangleQuadMap
    {
        // quad: 0, 1 or 2, the vertex of the triangle at (u, v) = (0, 0)
        public TriangleQuadMap(int quad)
        {
            int next = (quad + 1) % 3;
            int previous = (quad + 2) % 3;
            corner[0, quad] = 1;
            corner[1, quad] = 0.5;
            corner[1, next] = 0.5;
            corner[2, quad] = 0.5;
            corner[2, previous] = 0.5;
            for (int k = 0; k < 3; ++k)
            {
                corner[3, k] = 1.0 / 3.0;
            }
        }

        // s and t are the barycentric coordinates of the second and the third vertex
        public void Evaluate(double u, double v, out double s, out double t)
        {
            s = Mix(1, u, v);
            t = Mix(2, u, v);
        }

        public void Derivatives(double u, double v, out double dsdu, out double dsdv, out double dtdu, out double dtdv)
        {
            dsdu = (1 - v) * (corner[1, 1] - corner[0, 1]) + v * (corner[3, 1] - corner[2, 1]);
            dsdv = (1 - u) * (corner[2, 1] - corner[0, 1]) + u * (corner[3, 1] - corner[1, 1]);
            dtdu = (1 - v) * (corner[1, 2] - corner[0, 2]) + v * (corner[3, 2] - corner[2, 2]);
            dtdv = (1 - u) * (corner[2, 2] - corner[0, 2]) + u * (corner[3, 2] - corner[1, 2]);
        }

        // The barycentric coordinates at the corner c (0: (0, 0), 1: (1, 0), 2: (0, 1), 3: (1, 1))
        public double Corner(int c, int k)
        {
            return corner[c, k];
        }

        private double Mix(int k, double u, double v)
        {
            return (1 - u) * (1 - v) * corner[0, k] + u * (1 - v) * corner[1, k] + (1 - u) * v * corner[2, k] + u * v * corner[3, k];
        }

        private readonly double[,] corner = new double[4, 3];
    }

    // The texture coordinates of a patch: bilinear in (u, v) with the values at the corners (0, 0), (1, 0), (0, 1), (1, 1)
    public sealed class PatchTextureMap
    {
        public PatchTextureMap(double[] cornerUv)
        {
            this.cornerUv = cornerUv;
        }

        public static PatchTextureMap Default()
        {
            return new PatchTextureMap(new double[] { 0, 0, 1, 0, 0, 1, 1, 1 });
        }

        // The texture coordinates of a triangle quad from the coordinates of the three vertices
        public static PatchTextureMap FromTriangle(TriangleQuadMap map, double[] vertexUv)
        {
            double[] cornerUv = new double[8];
            for (int c = 0; c < 4; ++c)
            {
                for (int k = 0; k < 3; ++k)
                {
                    cornerUv[2 * c] += map.Corner(c, k) * vertexUv[2 * k];
                    cornerUv[2 * c + 1] += map.Corner(c, k) * vertexUv[2 * k + 1];
                }
            }
            return new PatchTextureMap(cornerUv);
        }

        public void Evaluate(double u, double v, out double textureU, out double textureV)
        {
            textureU = Mix(0, u, v);
            textureV = Mix(1, u, v);
        }

        // The texture coordinates and the derivatives of the position with respect to them, from the derivatives with respect to (u, v)
        public void Convert(double u, double v, Vector3<double> dpdu, Vector3<double> dpdv, out Point2f uv, out Vector3<double> dpdTextureU, out Vector3<double> dpdTextureV)
        {
            double tu = Mix(0, u, v);
            double tv = Mix(1, u, v);
            uv = new Point2f((Float)tu, (Float)tv);
            double a = (1 - v) * (cornerUv[2] - cornerUv[0]) + v * (cornerUv[6] - cornerUv[4]);
            double c = (1 - v) * (cornerUv[3] - cornerUv[1]) + v * (cornerUv[7] - cornerUv[5]);
            double b = (1 - u) * (cornerUv[4] - cornerUv[0]) + u * (cornerUv[6] - cornerUv[2]);
            double d = (1 - u) * (cornerUv[5] - cornerUv[1]) + u * (cornerUv[7] - cornerUv[3]);
            double determinant = a * d - b * c;
            if (std.abs(determinant) < 1e-12)
            {
                dpdTextureU = dpdu;
                dpdTextureV = dpdv;
                return;
            }
            dpdTextureU = (d * dpdu - c * dpdv) / determinant;
            dpdTextureV = (a * dpdv - b * dpdu) / determinant;
        }

        private double Mix(int k, double u, double v)
        {
            return (1 - u) * (1 - v) * cornerUv[k] + u * (1 - v) * cornerUv[2 + k] + (1 - u) * v * cornerUv[4 + k] + u * v * cornerUv[6 + k];
        }

        private readonly double[] cornerUv;
    }

    // The shading normal of a patch
    public abstract class PatchNormalField
    {
        public abstract Vector3<double> Evaluate(double u, double v);
    }

    // The normalized bilinear interpolation of the normals at the corners (0, 0), (1, 0), (0, 1), (1, 1)
    public sealed class BilinearNormalField : PatchNormalField
    {
        public BilinearNormalField(Vector3<double> n00, Vector3<double> n10, Vector3<double> n01, Vector3<double> n11)
        {
            this.n00 = n00;
            this.n10 = n10;
            this.n01 = n01;
            this.n11 = n11;
        }

        public override Vector3<double> Evaluate(double u, double v)
        {
            Vector3<double> n = (1 - u) * (1 - v) * n00 + u * (1 - v) * n10 + (1 - u) * v * n01 + u * v * n11;
            return LengthSquared(n) > 0 ? SafeNormalize(n) : n;
        }

        private readonly Vector3<double> n00, n10, n01, n11;
    }

    // The patch surface of a bicubic Bezier patch with exact derivatives
    public sealed class FittedPatchSurface : PatchSurface
    {
        public FittedPatchSurface(BezierPatch4 patch, PatchTextureMap texture, PatchNormalField normals, int faceIndex)
        {
            this.patch = patch;
            this.texture = texture;
            this.normals = normals;
            this.faceIndex = faceIndex;
        }

        public override void Evaluate(double u, double v, out Vector3<double> p, out Vector3<double> dpdu, out Vector3<double> dpdv, out Point2f uv, out Vector3<double> shadingNormal)
        {
            p = patch.Evaluate(u, v);
            Vector3<double> du = patch.EvaluateDu(u, v);
            Vector3<double> dv = patch.EvaluateDv(u, v);
            texture.Convert(u, v, du, dv, out uv, out dpdu, out dpdv);
            shadingNormal = normals != null ? normals.Evaluate(u, v) : new Vector3<double>(0, 0, 0);
        }

        public override int FaceIndex()
        {
            return faceIndex;
        }

        private readonly BezierPatch4 patch;
        private readonly PatchTextureMap texture;
        private readonly PatchNormalField normals;
        private readonly int faceIndex;
    }
}
