// (not in pbrt-v4) gregorypatch.cs
//
// Gregory quads (20 control points) and Gregory triangles (18 control points) with the bases of OpenSubdiv, ray traced directly with
// Bezier clipping (Tejima et al. 2015). The patches are rational: their Bezier patches (the averaged inner control points) bound the
// surface for the intersection and the exact basis is evaluated at the hit. A triangle is split into three quads (vertex, edge midpoint,
// centroid, edge midpoint) with a bilinear map of the barycentric coordinates (TriangleQuadMap, patchfit.cs).

using System;
using System.Collections.Generic;
using OpenSubdiv.Far;
using OpenSubdiv.Far.Internal;

namespace pbrt
{
    // A Gregory quad: 20 control points, 5 per corner (P, Ep, Em, Fp, Fm), evaluated with the Gregory basis of OpenSubdiv
    public sealed class GregoryQuadSurface : PatchSurface
    {
        public GregoryQuadSurface(Vector3<double>[] control, PatchTextureMap texture, int faceIndex)
        {
            this.control = control;
            this.texture = texture;
            this.faceIndex = faceIndex;
        }

        public override void Evaluate(double u, double v, out Vector3<double> p, out Vector3<double> dpdu, out Vector3<double> dpdv, out Point2f uv, out Vector3<double> shadingNormal)
        {
            double[] wp = new double[20];
            double[] wu = new double[20];
            double[] wv = new double[20];
            PatchParam param = default;
            PatchBasis.EvaluatePatchBasisNormalized((int)PatchDescriptor.Type.GREGORY_BASIS, param, u, v, wp, wu, wv);
            p = new Vector3<double>(0, 0, 0);
            Vector3<double> du = new Vector3<double>(0, 0, 0);
            Vector3<double> dv = new Vector3<double>(0, 0, 0);
            for (int i = 0; i < 20; ++i)
            {
                p += wp[i] * control[i];
                du += wu[i] * control[i];
                dv += wv[i] * control[i];
            }
            texture.Convert(u, v, du, dv, out uv, out dpdu, out dpdv);
            shadingNormal = new Vector3<double>(0, 0, 0);
        }

        public override int FaceIndex()
        {
            return faceIndex;
        }

        private readonly Vector3<double>[] control;
        private readonly PatchTextureMap texture;
        private readonly int faceIndex;
    }

    // One of the three quads of a Gregory triangle (18 control points)
    public sealed class GregoryTriangleSurface : PatchSurface
    {
        public GregoryTriangleSurface(Vector3<double>[] control, TriangleQuadMap map, PatchTextureMap texture, int faceIndex)
        {
            this.control = control;
            this.map = map;
            this.texture = texture;
            this.faceIndex = faceIndex;
        }

        // The Bezier triangle (15 control points) with the averaged inner points that bounds a Gregory triangle
        public static Vector3<double>[] ToBezierTriangle(Vector3<double>[] g)
        {
            Vector3<double>[] b = new Vector3<double>[15];
            b[0] = g[0];
            b[1] = g[1];
            b[5] = g[2];
            b[6] = (g[3] + g[4]) * 0.5;
            b[4] = g[5];
            b[8] = g[6];
            b[3] = g[7];
            b[7] = (g[8] + g[9]) * 0.5;
            b[14] = g[10];
            b[12] = g[11];
            b[13] = g[12];
            b[10] = (g[13] + g[14]) * 0.5;
            b[2] = g[15];
            b[11] = g[16];
            b[9] = g[17];
            return b;
        }

        public static Vector3<double> BezierTrianglePosition(Vector3<double>[] bezier, double s, double t)
        {
            double[] w = new double[15];
            PatchBasis.evalBezierTriDerivWeights(s, t, 0, 0, w);
            Vector3<double> p = new Vector3<double>(0, 0, 0);
            for (int i = 0; i < 15; ++i)
            {
                p += w[i] * bezier[i];
            }
            return p;
        }

        public override void Evaluate(double u, double v, out Vector3<double> p, out Vector3<double> dpdu, out Vector3<double> dpdv, out Point2f uv, out Vector3<double> shadingNormal)
        {
            map.Evaluate(u, v, out double s, out double t);
            map.Derivatives(u, v, out double dsdu, out double dsdv, out double dtdu, out double dtdv);
            double[] wp = new double[18];
            double[] ws = new double[18];
            double[] wt = new double[18];
            PatchBasis.EvalBasisGregoryTri(s, t, wp, ws, wt);
            p = new Vector3<double>(0, 0, 0);
            Vector3<double> ps = new Vector3<double>(0, 0, 0);
            Vector3<double> pt = new Vector3<double>(0, 0, 0);
            for (int i = 0; i < 18; ++i)
            {
                p += wp[i] * control[i];
                ps += ws[i] * control[i];
                pt += wt[i] * control[i];
            }
            Vector3<double> du = dsdu * ps + dtdu * pt;
            Vector3<double> dv = dsdv * ps + dtdv * pt;
            texture.Convert(u, v, du, dv, out uv, out dpdu, out dpdv);
            shadingNormal = new Vector3<double>(0, 0, 0);
        }

        public override int FaceIndex()
        {
            return faceIndex;
        }

        private readonly Vector3<double>[] control;
        private readonly TriangleQuadMap map;
        private readonly PatchTextureMap texture;
        private readonly int faceIndex;
    }

    // The shapes of the Gregory patches
    public static class GregoryPatches
    {
        public static void AddGregoryQuad(pstd.vector<Shape> shapes, BezierSurfaceSettings settings, Vector3<double>[] control, double[] cornerUv, int faceIndex)
        {
            BezierPatch4 patch = SubdivisionSurface.GregoryToBezier(control);
            PatchTextureMap texture = cornerUv != null ? new PatchTextureMap(cornerUv) : PatchTextureMap.Default();
            shapes.push_back(new BezierClipPatchShape(settings, patch, new GregoryQuadSurface(control, texture, faceIndex), false));
        }

        public static void AddGregoryTriangle(pstd.vector<Shape> shapes, BezierSurfaceSettings settings, Vector3<double>[] control, double[] vertexUv,
                                              int faceIndex)
        {
            Vector3<double>[] bezier = GregoryTriangleSurface.ToBezierTriangle(control);
            double[] uv = vertexUv != null ? vertexUv : new double[] { 0, 0, 1, 0, 1, 1 };
            for (int quad = 0; quad < 3; ++quad)
            {
                TriangleQuadMap map = new TriangleQuadMap(quad);
                BezierPatch4 patch = BezierFit.FromFunction((double u, double v) =>
                {
                    map.Evaluate(u, v, out double s, out double t);
                    return GregoryTriangleSurface.BezierTrianglePosition(bezier, s, t);
                });
                PatchSurface surface = new GregoryTriangleSurface(control, map, PatchTextureMap.FromTriangle(map, uv), faceIndex);
                shapes.push_back(new BezierClipPatchShape(settings, patch, surface, false));
            }
        }

        // The shapes of a "gregorypatches" shape:
        //   "P": 18 points per triangle, 20 per quad; "faceVertexCounts" (3 or 4, default all quads); "uv" (three per triangle)
        public static pstd.vector<Shape> Create(Transform renderFromObject, Transform objectFromRender, bool reverseOrientation,
                                                ParameterDictionary parameters, FileLoc loc)
        {
            List<Point3f> pointList = parameters.GetPoint3fArray("P");
            List<int> countList = parameters.GetIntArray("faceVertexCounts");
            List<Point2f> uvList = parameters.GetPoint2fArray("uv");

            Vector3<double>[] points = new Vector3<double>[pointList.Count];
            Vector3<double> minimum = new Vector3<double>(double.MaxValue, double.MaxValue, double.MaxValue);
            Vector3<double> maximum = new Vector3<double>(-double.MaxValue, -double.MaxValue, -double.MaxValue);
            for (int i = 0; i < points.Length; ++i)
            {
                points[i] = new Vector3<double>(pointList[i].x, pointList[i].y, pointList[i].z);
                minimum = new Vector3<double>(std.min(minimum.x, points[i].x), std.min(minimum.y, points[i].y), std.min(minimum.z, points[i].z));
                maximum = new Vector3<double>(std.max(maximum.x, points[i].x), std.max(maximum.y, points[i].y), std.max(maximum.z, points[i].z));
            }
            double diagonal = points.Length != 0 ? Length(maximum - minimum) : 1;

            BezierSurfaceSettings settings = new BezierSurfaceSettings();
            settings.renderFromObject = renderFromObject;
            settings.objectFromRender = objectFromRender;
            settings.reverseOrientation = reverseOrientation;
            settings.transformSwapsHandedness = renderFromObject.SwapsHandedness();
            settings.epsilon = parameters.GetOneFloat("epsilon", 1e-5f) * diagonal;
            settings.pixelSpread = parameters.GetOneFloat("pixelspread", 0);
            settings.clip.maxLevel = parameters.GetOneInt("maxlevel", 10);
            settings.autoMaxLevel = parameters.GetOneInt("maxlevel", -1) < 0;
            settings.clip.uvMargin = parameters.GetOneFloat("uvmargin", 1);
            settings.clip.useBezierClip = parameters.GetOneBool("bezierclip", true);
            settings.clip.conservative = parameters.GetOneBool("conservative", false);

            pstd.vector<Shape> shapes = new pstd.vector<Shape>();
            PatchDisplacement displacement = PatchDisplacement.Create(parameters, loc);
            int offset = 0;
            int face = 0;
            int faceCount = countList.Count != 0 ? countList.Count : points.Length / 20;
            for (; face < faceCount; ++face)
            {
                int count = countList.Count != 0 ? countList[face] : 4;
                int size = count == 3 ? 18 : 20;
                if (count != 3 && count != 4 || offset + size > points.Length)
                {
                    ErrorExit(loc, "gregorypatches: the patches need 18 (triangle) or 20 (quad) points each");
                }
                Vector3<double>[] control = new Vector3<double>[size];
                Array.Copy(points, offset, control, 0, size);
                offset += size;
                double[] uv = null;
                if (uvList.Count >= 3 * (face + 1) && count == 3)
                {
                    uv = new double[6];
                    for (int k = 0; k < 3; ++k)
                    {
                        uv[2 * k] = uvList[3 * face + k].x;
                        uv[2 * k + 1] = uvList[3 * face + k].y;
                    }
                }
                if (count == 3)
                {
                    AddGregoryTriangle(shapes, settings, control, uv, face);
                }
                else
                {
                    AddGregoryQuad(shapes, settings, control, null, face);
                }
            }
            return displacement != null ? displacement.Apply(shapes, settings) : shapes;
        }

        private static void ErrorExit(FileLoc loc, string message, params object[] arguments)
        {
            pbrt.ErrorExit(loc, string.Format(message, arguments));
        }
    }
}
