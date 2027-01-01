// (not in pbrt-v4) ribbon_test.cs
//
// Tests of the ribbons (ribbon.cs, ribbonshape.cs).

using System;
using System.Collections.Generic;
using testing;

namespace pbrt
{
    public static unsafe class RibbonTests
    {
        private static Vector3<double>[] Spiral(int count, double radius, double rise)
        {
            Vector3<double>[] points = new Vector3<double>[count];
            for (int i = 0; i < count; ++i)
            {
                double angle = i * 0.7;
                points[i] = new Vector3<double>(radius * std.cos(angle), radius * std.sin(angle), rise * i);
            }
            return points;
        }

        private static double[] Widths(int count, double width)
        {
            double[] widths = new double[count];
            for (int i = 0; i < count; ++i)
            {
                widths[i] = width * (1 + 0.5 * std.sin(i));
            }
            return widths;
        }

        private static void AgainstTessellation(List<RibbonSegment> segments, int rayCount, int* total, int* missed, int* extra, double* worstT)
        {
            int nu = 160, nv = 24;
            List<Vector3<double>[]> triangles = new List<Vector3<double>[]>();
            foreach (RibbonSegment segment in segments)
            {
                Vector3<double>[,] grid = new Vector3<double>[nu + 1, nv + 1];
                for (int i = 0; i <= nu; ++i)
                {
                    for (int j = 0; j <= nv; ++j)
                    {
                        grid[i, j] = segment.Position((double)i / nu, 2.0 * j / nv - 1);
                    }
                }
                for (int i = 0; i < nu; ++i)
                {
                    for (int j = 0; j < nv; ++j)
                    {
                        triangles.Add(new Vector3<double>[] { grid[i, j], grid[i + 1, j], grid[i, j + 1] });
                        triangles.Add(new Vector3<double>[] { grid[i + 1, j], grid[i + 1, j + 1], grid[i, j + 1] });
                    }
                }
            }
            Random random = new Random(7);
            *total = 0;
            *missed = 0;
            *extra = 0;
            *worstT = 0;
            for (int k = 0; k < rayCount; ++k)
            {
                Vector3<double> dir = SafeNormalize(new Vector3<double>(random.NextDouble() - 0.5, random.NextDouble() - 0.5, random.NextDouble() - 0.5));
                Vector3<double> target = new Vector3<double>(random.NextDouble() * 2.4 - 1.2, random.NextDouble() * 2.4 - 1.2, random.NextDouble() * 4);
                Vector3<double> origin = target - dir * 8;
                double expected = double.MaxValue;
                foreach (Vector3<double>[] triangle in triangles)
                {
                    double t;
                    if (SubdivisionSurfaceTests.MoellerHit(origin, dir, triangle, &t) && t < expected)
                    {
                        expected = t;
                    }
                }
                double actual = double.MaxValue;
                foreach (RibbonSegment segment in segments)
                {
                    if (segment.Intersect(origin, dir, 0, 1e30, 0, out double t, out double u, out double v) && t < actual)
                    {
                        actual = t;
                    }
                }
                if (expected < double.MaxValue)
                {
                    ++*total;
                    if (actual == double.MaxValue)
                    {
                        ++*missed;
                    }
                    else
                    {
                        *worstT = std.max(*worstT, std.abs(actual - expected));
                    }
                }
                else if (actual < double.MaxValue)
                {
                    ++*extra;
                }
            }
        }

        [TEST("Ribbon", "Ribbon3MatchesTheTessellation")]
        public static void Ribbon3MatchesTheTessellation()
        {
            Vector3<double>[] points = Spiral(9, 1.0, 0.35);
            List<RibbonSegment> segments = RibbonBuilder.Build(points, null, Widths(points.Length, 0.18));
            CHECK_EQ(segments.Count, 7);
            double worstT;
            int extra;
            int missed;
            int total;
            AgainstTessellation(segments, 3000, &total, &missed, &extra, &worstT);
            Console.WriteLine("ribbon3: hits " + total + " missed " + missed + " extra " + extra + " worst t " + worstT);
            CHECK_GT(total, 150);
            CHECK_LT(missed, 3);
            CHECK_LT(extra, 3);
            CHECK_LT(worstT, 5e-3);
        }

        [TEST("Ribbon", "Ribbon3WithNormalsMatchesTheTessellation")]
        public static void Ribbon3WithNormalsMatchesTheTessellation()
        {
            Vector3<double>[] points = Spiral(9, 1.0, 0.35);
            Vector3<double>[] normals = new Vector3<double>[points.Length];
            for (int i = 0; i < normals.Length; ++i)
            {
                // the normals of a cone around the axis of the spiral
                normals[i] = SafeNormalize(new Vector3<double>(points[i].x, points[i].y, 0.6));
            }
            List<RibbonSegment> segments = RibbonBuilder.Build(points, normals, Widths(points.Length, 0.18));
            double worstT;
            int extra;
            int missed;
            int total;
            AgainstTessellation(segments, 3000, &total, &missed, &extra, &worstT);
            Console.WriteLine("ribbon3 with normals: hits " + total + " missed " + missed + " extra " + extra + " worst t " + worstT);
            CHECK_GT(total, 150);
            CHECK_LT(missed, 3);
            CHECK_LT(extra, 3);
            CHECK_LT(worstT, 5e-3);
        }

        [TEST("Ribbon", "SegmentsAreConnectedSmoothly")]
        public static void SegmentsAreConnectedSmoothly()
        {
            Vector3<double>[] points = Spiral(9, 1.0, 0.35);
            List<RibbonSegment> segments = RibbonBuilder.Build(points, null, Widths(points.Length, 0.18));
            double worstPosition = 0, worstAngle = 0, worstUnconnected = 0;
            for (int i = 0; i + 1 < segments.Count; ++i)
            {
                for (int k = 0; k <= 4; ++k)
                {
                    double v = -1 + 0.5 * k;
                    Vector3<double> end = segments[i].Position(1, v), start = segments[i + 1].Position(0, v);
                    worstPosition = std.max(worstPosition, Length(end - start));
                    segments[i].Derivatives(1, v, out Vector3<double> dpdu0, out Vector3<double> dpdv0);
                    segments[i + 1].Derivatives(0, v, out Vector3<double> dpdu1, out Vector3<double> dpdv1);
                    Vector3<double> n0 = SafeNormalize(Cross(dpdu0, dpdv0)), n1 = SafeNormalize(Cross(dpdu1, dpdv1));
                    worstAngle = std.max(worstAngle, std.acos(std.min(1, std.abs(Dot(n0, n1)))));
                    // The same joint without the terms of the connection
                    RibbonSegment plain = new RibbonSegment();
                    plain.b0 = segments[i + 1].b0;
                    plain.b1 = segments[i + 1].b1;
                    plain.b2 = segments[i + 1].b2;
                    plain.bitangent0 = segments[i + 1].bitangent0;
                    plain.bitangent1 = SafeNormalize(segments[i + 1].bitangent1);
                    plain.width0 = segments[i + 1].width0;
                    plain.width1 = segments[i + 1].width1;
                    plain.width2 = segments[i + 1].width2;
                    plain.Derivatives(0, v, out Vector3<double> dpdu2, out Vector3<double> dpdv2);
                    Vector3<double> n2 = SafeNormalize(Cross(dpdu2, dpdv2));
                    worstUnconnected = std.max(worstUnconnected, std.acos(std.min(1, std.abs(Dot(n0, n2)))));
                }
            }
            Console.WriteLine("joints: worst gap " + worstPosition + " worst angle between the normals " + worstAngle + " (without the connection terms " + worstUnconnected + ")");
            CHECK_LT(worstPosition, 1e-9);
            CHECK_LT(worstAngle, 1e-3);
        }

    }
}
