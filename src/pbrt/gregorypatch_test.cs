// (not in pbrt-v4) gregorypatch_test.cs
//
// Tests of the Gregory patches (gregorypatch.cs), of what the patch shapes share (patchfit.cs) and of the displacement of a patch
// (displacedpatch.cs) on Gregory quads.

using System;
using System.Collections.Generic;
using testing;

namespace pbrt
{
    public static unsafe class GregoryPatchTests
    {
        private static BezierSurfaceSettings Settings()
        {
            BezierSurfaceSettings settings = new BezierSurfaceSettings();
            settings.renderFromObject = new Transform();
            settings.objectFromRender = new Transform();
            settings.epsilon = 1e-6;
            return settings;
        }

        private static double Closest(pstd.vector<Shape> shapes, Vector3<double> origin, Vector3<double> direction)
        {
            Ray ray = new Ray(new Point3f((Float)origin.x, (Float)origin.y, (Float)origin.z),
                              new Vector3f((Float)direction.x, (Float)direction.y, (Float)direction.z));
            double best = double.MaxValue;
            for (int s = 0; s < (int)shapes.size(); ++s)
            {
                pstd.optional<ShapeIntersection> hit = shapes[s].Intersect(ray);
                if (hit && hit.value().tHit < best)
                {
                    best = hit.value().tHit;
                }
            }
            return best;
        }

        [TEST("Curved", "BezierFitReproducesBicubics")]
        public static void BezierFitReproducesBicubics()
        {
            BezierPatch4 patch = BezierFit.FromFunction((double u, double v) =>
                new Vector3<double>(u * u * u - 2 * u * v, v * v * v + u * u * v * v, 3 * u * v * v - u + 0.5));
            double worst = 0;
            for (int i = 0; i <= 10; ++i)
            {
                for (int j = 0; j <= 10; ++j)
                {
                    double u = i / 10.0, v = j / 10.0;
                    Vector3<double> expected = new Vector3<double>(u * u * u - 2 * u * v, v * v * v + u * u * v * v, 3 * u * v * v - u + 0.5);
                    worst = std.max(worst, Length(patch.Evaluate(u, v) - expected));
                }
            }
            CHECK_LT(worst, 1e-12);
        }

        // The 20 control points of the Gregory quad that is the unit square of the plane z = 0 with u along x and v along y, the
        // inner points lifted by `lift` (0: the flat square): five a corner (the corner, the two edge points, the two face points),
        // the corners in the order (0, 0), (1, 0), (1, 1), (0, 1)
        private static Vector3<double>[] SquareGregoryQuad(double lift)
        {
            double third = 1.0 / 3;
            double[] cx = { 0, 1, 1, 0 }, cy = { 0, 0, 1, 1 };
            Vector3<double>[] control = new Vector3<double>[20];
            for (int corner = 0; corner < 4; ++corner)
            {
                int next = (corner + 1) % 4, previous = (corner + 3) % 4;
                Vector3<double> p = new Vector3<double>(cx[corner], cy[corner], 0);
                Vector3<double> toNext = new Vector3<double>(cx[next], cy[next], 0) - p, toPrevious = new Vector3<double>(cx[previous], cy[previous], 0) - p;
                Vector3<double> face = p + third * toNext + third * toPrevious + new Vector3<double>(0, 0, lift);
                control[5 * corner] = p;
                control[5 * corner + 1] = p + third * toNext;
                control[5 * corner + 2] = p + third * toPrevious;
                control[5 * corner + 3] = face;
                control[5 * corner + 4] = face;
            }
            return control;
        }

        [TEST("Curved", "GregoryTriangleInterpolatesItsCorners")]
        public static void GregoryTriangleInterpolatesItsCorners()
        {
            Vector3<double>[] control = new Vector3<double>[18];
            Random random = new Random(2);
            for (int i = 0; i < 18; ++i)
            {
                control[i] = new Vector3<double>(random.NextDouble(), random.NextDouble(), random.NextDouble());
            }
            pstd.vector<Shape> shapes = new pstd.vector<Shape>();
            GregoryPatches.AddGregoryTriangle(shapes, Settings(), control, null, 0);
            CHECK_EQ((int)shapes.size(), 3);
            GregoryTriangleSurface surface = new GregoryTriangleSurface(control, new TriangleQuadMap(0), PatchTextureMap.Default(), 0);
            surface.Evaluate(0, 0, out Vector3<double> p0, out Vector3<double> du, out Vector3<double> dv, out Point2f uv, out Vector3<double> ns);
            // vertex 0 of the triangle is the first control point, vertex 1 is control point 5, vertex 2 is control point 10
            CHECK_LT(Length(p0 - control[0]), 1e-12);
            surface = new GregoryTriangleSurface(control, new TriangleQuadMap(1), PatchTextureMap.Default(), 0);
            surface.Evaluate(0, 0, out Vector3<double> p1, out du, out dv, out uv, out ns);
            surface = new GregoryTriangleSurface(control, new TriangleQuadMap(2), PatchTextureMap.Default(), 0);
            surface.Evaluate(0, 0, out Vector3<double> p2, out du, out dv, out uv, out ns);
            Console.WriteLine("gregory triangle corners: " + Length(p1 - control[5]) + " " + Length(p2 - control[10]));
            CHECK_LT(Length(p1 - control[5]), 1e-9);
            CHECK_LT(Length(p2 - control[10]), 1e-9);
        }

        // A flat patch displaced by a height function: the leaves are the cells of the grid, so the triangles of the same grid are the reference
        private static void FlatPatchAgainstGrid(PatchDisplacementMode mode, string x, string y, string z, int* total, int* missed, int* extra,
                                                 double* worst, int* skipped)
        {
            PatchDisplacement displacement = new PatchDisplacement();
            displacement.mode = mode;
            displacement.tangentSpace = true;
            displacement.smoothNormals = true;
            int depth = 5;
            if (mode == PatchDisplacementMode.Scalar)
            {
                displacement.field = new ShellVectorProcedural(ShellExpression.Parse("0"), ShellExpression.Parse("0"), ShellExpression.Parse(z), depth, 1);
            }
            else
            {
                displacement.field = new ShellVectorProcedural(ShellExpression.Parse(x), ShellExpression.Parse(y), ShellExpression.Parse(z), depth, 1);
            }
            BezierSurfaceSettings settings = Settings();
            pstd.vector<Shape> base1 = new pstd.vector<Shape>();
            GregoryPatches.AddGregoryQuad(base1, settings, SquareGregoryQuad(0), null, 0);
            pstd.vector<Shape> shapes = displacement.Apply(base1, settings);

            int n = 1 << depth;
            double[,] gx = new double[n + 1, n + 1];
            Vector3<double>[,] grid = new Vector3<double>[n + 1, n + 1];
            for (int j = 0; j <= n; ++j)
            {
                for (int i = 0; i <= n; ++i)
                {
                    displacement.field.Sample(i, j, out double vx, out double vy, out double vz);
                    // the tangent frame of the flat patch: t = +x, b = +y (cross(n, t)), n = +z
                    grid[i, j] = new Vector3<double>((double)i / n + vx, (double)j / n + vy, vz);
                }
            }
            Random random = new Random(9);
            *total = 0;
            *missed = 0;
            *extra = 0;
            *skipped = 0;
            *worst = 0;
            for (int k = 0; k < 1500; ++k)
            {
                Vector3<double> dir = SafeNormalize(new Vector3<double>(random.NextDouble() - 0.5, random.NextDouble() - 0.5, -0.3 - random.NextDouble()));
                Vector3<double> target = new Vector3<double>(random.NextDouble(), random.NextDouble(), 0);
                Vector3<double> origin = target - dir * 3;
                double expected = double.MaxValue;
                for (int j = 0; j < n; ++j)
                {
                    for (int i = 0; i < n; ++i)
                    {
                        double t;
                        SubdivisionSurfaceTests.MoellerHit(origin, dir, new Vector3<double>[] { grid[i, j], grid[i + 1, j], grid[i, j + 1] }, &t);
                        if (t > 0 && t < expected)
                        {
                            expected = t;
                        }
                        SubdivisionSurfaceTests.MoellerHit(origin, dir, new Vector3<double>[] { grid[i + 1, j], grid[i + 1, j + 1], grid[i, j + 1] }, &t);
                        if (t > 0 && t < expected)
                        {
                            expected = t;
                        }
                    }
                }
                double actual = Closest(shapes, origin, dir);
                if (expected < double.MaxValue)
                {
                    ++*total;
                    if (actual == double.MaxValue)
                    {
                        ++*missed;
                    }
                    else
                    {
                        *worst = std.max(*worst, std.abs(actual - expected));
                    }
                }
                else if (actual < double.MaxValue)
                {
                    ++*extra;
                }
            }
        }

        [TEST("Curved", "DisplacedScalarPatchMatchesTheGrid")]
        public static void DisplacedScalarPatchMatchesTheGrid()
        {
            int skipped;
            double worst;
            int extra;
            int missed;
            int total;
            FlatPatchAgainstGrid(PatchDisplacementMode.Scalar, "0", "0", "0.08 * sin(9 * u) * cos(7 * v) + 0.05", &total, &missed, &extra,
                                 &worst, &skipped);
            Console.WriteLine("scalar: hits " + total + " missed " + missed + " extra " + extra + " worst t " + worst);
            CHECK_GT(total, 800);
            CHECK_LT(missed, 4);
            CHECK_LT(extra, 4);
            CHECK_LT(worst, 1e-4);
        }

        [TEST("Curved", "DisplacedVectorPatchMatchesTheGrid")]
        public static void DisplacedVectorPatchMatchesTheGrid()
        {
            int skipped;
            double worst;
            int extra;
            int missed;
            int total;
            FlatPatchAgainstGrid(PatchDisplacementMode.Vector, "0.05 * sin(6 * v)", "0.05 * cos(5 * u)", "0.08 * sin(9 * u) * cos(7 * v)", &total,
                                 &missed, &extra, &worst, &skipped);
            Console.WriteLine("vector: hits " + total + " missed " + missed + " extra " + extra + " worst t " + worst);
            CHECK_GT(total, 600);
            CHECK_LT(missed, 6);
            CHECK_LT(extra, 6);
            CHECK_LT(worst, 1e-4);
        }

        [TEST("Curved", "DisplacedShellPatchMatchesTheGrid")]
        public static void DisplacedShellPatchMatchesTheGrid()
        {
            int skipped;
            double worst;
            int extra;
            int missed;
            int total;
            FlatPatchAgainstGrid(PatchDisplacementMode.Shell, "0.05 * sin(6 * v)", "0.05 * cos(5 * u)", "0.08 * sin(9 * u) * cos(7 * v)", &total,
                                 &missed, &extra, &worst, &skipped);
            Console.WriteLine("shell: hits " + total + " missed " + missed + " extra " + extra + " worst t " + worst);
            CHECK_GT(total, 600);
            CHECK_LT(missed, 6);
            CHECK_LT(extra, 6);
            CHECK_LT(worst, 1e-4);
        }

        [TEST("Curved", "DisplacedPatchAreaSamplingIsUnbiased")]
        public static void DisplacedPatchAreaSamplingIsUnbiased()
        {
            PatchDisplacement displacement = new PatchDisplacement();
            displacement.mode = PatchDisplacementMode.Scalar;
            displacement.tangentSpace = true;
            displacement.smoothNormals = true;
            int depth = 6;
            displacement.field = new ShellVectorProcedural(ShellExpression.Parse("0"), ShellExpression.Parse("0"), ShellExpression.Parse("0.12*sin(9*u)*cos(7*v)+0.05"), depth, 1);
            BezierSurfaceSettings settings = Settings();
            pstd.vector<Shape> baseShapes = new pstd.vector<Shape>();
            GregoryPatches.AddGregoryQuad(baseShapes, settings, SquareGregoryQuad(0), null, 0);
            pstd.vector<Shape> shapes = displacement.Apply(baseShapes, settings);

            // The area of the surface through the grid points
            int n = 1 << depth;
            Vector3<double>[,] grid = new Vector3<double>[n + 1, n + 1];
            for (int j = 0; j <= n; ++j)
            {
                for (int i = 0; i <= n; ++i)
                {
                    displacement.field.Sample(i, j, out double vx, out double vy, out double vz);
                    grid[i, j] = new Vector3<double>((double)i / n + vx, (double)j / n + vy, vz);
                }
            }
            double reference = 0;
            for (int j = 0; j < n; ++j)
            {
                for (int i = 0; i < n; ++i)
                {
                    reference += 0.5 * Length(Cross(grid[i + 1, j] - grid[i, j], grid[i, j + 1] - grid[i, j]));
                    reference += 0.5 * Length(Cross(grid[i + 1, j] - grid[i + 1, j + 1], grid[i, j + 1] - grid[i + 1, j + 1]));
                }
            }
            double area = 0, mean = 0;
            Random random = new Random(4);
            int count = 20000, upward = 0, drawn = 0;
            double worstWeight = 0;
            for (int k = 0; k < (int)shapes.size(); ++k)
            {
                double shapeArea = shapes[k].Area();
                area += shapeArea;
                double sum = 0;
                for (int i = 0; i < count; ++i)
                {
                    pstd.optional<ShapeSample> ss = shapes[k].Sample(new Point2f((Float)random.NextDouble(), (Float)random.NextDouble()));
                    if (ss)
                    {
                        sum += 1.0 / ss.value().pdf;
                        worstWeight = std.max(worstWeight, 1.0 / ss.value().pdf);
                        ++drawn;
                        if (ss.value().intr.n.z > 0)
                        {
                            ++upward;
                        }
                    }
                }
                mean += sum / count;
            }
            Console.WriteLine("displaced area " + area + " grid surface " + reference + " E[1/pdf] " + mean + " upward normals " + upward + " / " + drawn + " largest 1/pdf " + worstWeight);
            CHECK_LT(std.abs(area - reference) / reference, 0.02);
            CHECK_LT(std.abs(mean - area) / area, 0.03);
            CHECK_EQ(upward, drawn);
        }

        // A curved Gregory quad displaced by a constant height along its normal is the offset surface X(u, v) + height N(u, v)
        [TEST("Curved", "DisplacedCurvedPatchIsAnOffsetSurface")]
        public static void DisplacedCurvedPatchIsAnOffsetSurface()
        {
            const double height = 0.1;
            BezierSurfaceSettings settings = Settings();
            Vector3<double>[] control = SquareGregoryQuad(0.35);
            PatchDisplacement displacement = new PatchDisplacement();
            displacement.mode = PatchDisplacementMode.Shell;
            displacement.field = new ShellVectorProcedural(ShellExpression.Parse("0"), ShellExpression.Parse("0"), ShellExpression.Parse("0.1"), 5, 1);
            pstd.vector<Shape> baseShapes = new pstd.vector<Shape>();
            GregoryPatches.AddGregoryQuad(baseShapes, settings, control, null, 0);
            pstd.vector<Shape> shapes = displacement.Apply(baseShapes, settings);
            GregoryQuadSurface surface = new GregoryQuadSurface(control, PatchTextureMap.Default(), 0);
            Func<double, double, Vector3<double>> offsetPoint = (double u, double v) =>
            {
                surface.Evaluate(u, v, out Vector3<double> p, out Vector3<double> dpdu, out Vector3<double> dpdv, out Point2f uv, out Vector3<double> shadingNormal);
                return p + height * SafeNormalize(Cross(dpdu, dpdv));
            };
            Random random = new Random(21);
            int hits = 0;
            double worst = 0;
            for (int k = 0; k < 300; ++k)
            {
                Vector3<double> dir = SafeNormalize(new Vector3<double>(random.NextDouble() - 0.5, random.NextDouble() - 0.5, -0.5 - random.NextDouble()));
                Vector3<double> target = new Vector3<double>(0.1 + 0.8 * random.NextDouble(), 0.1 + 0.8 * random.NextDouble(), 0.2);
                Vector3<double> origin = target - dir * 5;
                double t = Closest(shapes, origin, dir);
                if (t == double.MaxValue)
                {
                    continue;
                }
                ++hits;
                Vector3<double> point = origin + dir * t;
                // The nearest point of the offset surface: the best of a coarse grid, then Gauss-Newton
                double bu = 0, bv = 0, best = double.MaxValue;
                for (int j = 0; j <= 24; ++j)
                {
                    for (int i = 0; i <= 24; ++i)
                    {
                        double d = Length(offsetPoint(i / 24.0, j / 24.0) - point);
                        if (d < best)
                        {
                            best = d;
                            bu = i / 24.0;
                            bv = j / 24.0;
                        }
                    }
                }
                const double h = 1e-6;
                for (int iteration = 0; iteration < 30; ++iteration)
                {
                    Vector3<double> x = offsetPoint(bu, bv) - point;
                    Vector3<double> xu = (offsetPoint(bu + h, bv) - offsetPoint(bu - h, bv)) / (2 * h);
                    Vector3<double> xv = (offsetPoint(bu, bv + h) - offsetPoint(bu, bv - h)) / (2 * h);
                    double a = Dot(xu, xu), b = Dot(xu, xv), c = Dot(xv, xv);
                    double r0 = Dot(xu, x), r1 = Dot(xv, x);
                    double det = a * c - b * b;
                    if (std.abs(det) < 1e-18)
                    {
                        break;
                    }
                    bu = std.clamp(bu - (c * r0 - b * r1) / det, h, 1 - h);
                    bv = std.clamp(bv - (a * r1 - b * r0) / det, h, 1 - h);
                }
                worst = std.max(worst, Length(offsetPoint(bu, bv) - point));
            }
            Console.WriteLine("offset surface: hits " + hits + " worst distance from the offset surface: " + worst);
            CHECK_GT(hits, 150);
            CHECK_LT(worst, 2e-3);
        }
    }
}
