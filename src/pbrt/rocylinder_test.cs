// (not in pbrt-v4) rocylinder_test.cs
//
// Tests of the swept disks (rocap.cs, RocapSegment.Disks): the hits against fine meshes of the tube just inside and just
// outside the surface, against the cylinder and the cone, and at low angles to the strand.

using System;
using testing;

namespace pbrt
{
    public static unsafe class RocylinderTests
    {
        // RocylinderMesh Definition: the rings of the circles of the disks, with the disks of the two ends, as triangles
        private sealed class RocylinderMesh
        {
            private readonly Vector3<double>[] corners;
            private readonly int rings, sides;
            private readonly Vector3<double> startCenter, endCenter;

            public RocylinderMesh(RocapSegment segment, int rings, int sides, double scale)
            {
                this.rings = rings;
                this.sides = sides;
                corners = new Vector3<double>[(rings + 1) * sides];
                Vector3<double> across = new Vector3<double>(0.3, 0.5, 0.8);
                for (int i = 0; i <= rings; ++i)
                {
                    double u = (double)i / rings;
                    Vector3<double> along = SafeNormalize(segment.Velocity(u));
                    across = SafeNormalize(across - along * Dot(across, along));
                    Vector3<double> other = Cross(along, across);
                    Vector3<double> center = segment.Position(u);
                    double r = segment.Radius(u) * scale;
                    for (int j = 0; j < sides; ++j)
                    {
                        double angle = 2 * Math.PI * j / sides;
                        corners[i * sides + j] = center + across * (r * std.cos(angle)) + other * (r * std.sin(angle));
                    }
                }
                startCenter = segment.Position(0);
                endCenter = segment.Position(1);
            }

            private static void Triangle(Vector3<double> o, Vector3<double> d, Vector3<double> a, Vector3<double> b, Vector3<double> c, ref double best)
            {
                Vector3<double> e1 = b - a, e2 = c - a;
                Vector3<double> p = Cross(d, e2);
                double det = Dot(e1, p);
                if (det == 0)
                {
                    return;
                }
                Vector3<double> s = o - a;
                double x = Dot(s, p) / det;
                if (x < 0 || x > 1)
                {
                    return;
                }
                Vector3<double> q = Cross(s, e1);
                double y = Dot(d, q) / det;
                if (y < 0 || x + y > 1)
                {
                    return;
                }
                double t = Dot(e2, q) / det;
                if (t > 0 && t < best)
                {
                    best = t;
                }
            }

            public double Intersect(Vector3<double> o, Vector3<double> d)
            {
                double best = double.MaxValue;
                for (int i = 0; i < rings; ++i)
                {
                    for (int j = 0; j < sides; ++j)
                    {
                        int k = (j + 1) % sides;
                        Vector3<double> a = corners[i * sides + j], b = corners[i * sides + k], c = corners[(i + 1) * sides + j], e = corners[(i + 1) * sides + k];
                        Triangle(o, d, a, b, c, ref best);
                        Triangle(o, d, b, e, c, ref best);
                    }
                }
                for (int j = 0; j < sides; ++j)
                {
                    int k = (j + 1) % sides;
                    Triangle(o, d, startCenter, corners[j], corners[k], ref best);
                    Triangle(o, d, endCenter, corners[rings * sides + j], corners[rings * sides + k], ref best);
                }
                return best;
            }
        }

        private static RocapSegment Hook(double r0, double r1, double r2, double r3)
        {
            Vector3<double>[] p =
            {
                new Vector3<double>(-1, 0, 0), new Vector3<double>(-0.6, 2.2, 0.4), new Vector3<double>(0.8, -1.8, -0.5), new Vector3<double>(1.1, 0.3, 0.2)
            };
            return new RocapSegment(p, new double[] { r0, r1, r2, r3 }, 0, 1) { Disks = true, FlatCaps = true, Polynomial = mode > 0 };
        }

        // The intersector under test: 0 the search between samples, 1 the polynomial
        private static int mode;

        private static string Mode()
        {
            return mode == 0 ? "search" : "polynomial";
        }

        // The hit is between the mesh just inside the surface and the mesh just outside it, on the circle of its u, with the
        // normal of the surface there (across the two tangents of the surface)
        private static void Check(RocapSegment segment, Vector3<double> origin, Vector3<double> dir, RocylinderMesh inside, RocylinderMesh outside, double size, ref int total,
                                  ref int missed, ref int extra, ref double worstT, ref double worstSurface, ref double worstNormal)
        {
            double inner = inside.Intersect(origin, dir), outer = outside.Intersect(origin, dir);
            bool hit = segment.Intersect(origin, dir, 0, 1e30, out double t, out double u, out Vector3<double> normal);
            if (inner < double.MaxValue)
            {
                ++total;
                if (!hit)
                {
                    ++missed;
                    return;
                }
            }
            if (!hit)
            {
                return;
            }
            if (outer == double.MaxValue)
            {
                ++extra;
                return;
            }
            if (inner == double.MaxValue)
            {
                // (between the two meshes, at the outline)
                return;
            }
            worstT = std.max(worstT, std.max(outer - t, t - inner) / size);
            Vector3<double> radial = origin + dir * t - segment.Position(u);
            Vector3<double> along = SafeNormalize(segment.Velocity(u));
            if (u > 0 && u < 1)
            {
                worstSurface = std.max(worstSurface, std.max(std.abs(Length(radial) - segment.Radius(u)), std.abs(Dot(radial, along))) / size);
                // The tangents of the surface c(u) + r(u) (cos N + sin B): around the circle, and along the strand by differences
                Vector3<double> around = SafeNormalize(Cross(along, radial));
                worstNormal = std.max(worstNormal, std.abs(Dot(normal, around)));
                CHECK_GT(Dot(normal, radial), 0);
                CHECK_LT(std.abs(Length(normal) - 1), 1e-9);
            }
        }

        private static void Compare(RocapSegment segment, int rays, out int total, out int missed, out int extra, out double worstT, out double worstSurface,
                                    out double worstNormal)
        {
            const int sides = 96;
            double chord = std.cos(Math.PI / sides);
            RocylinderMesh inside = new RocylinderMesh(segment, 1500, sides, chord * (1 - 1e-4)), outside = new RocylinderMesh(segment, 1500, sides, (1 + 1e-4) / chord);
            Random random = new Random(11);
            Vector3<double> high;
            Vector3<double> low;
            segment.Bounds(&low, &high);
            Vector3<double> center = 0.5 * (low + high);
            double size = Length(high - low);
            total = missed = extra = 0;
            worstT = worstSurface = worstNormal = 0;
            for (int k = 0; k < rays; ++k)
            {
                Vector3<double> dir = SafeNormalize(new Vector3<double>(random.NextDouble() - 0.5, random.NextDouble() - 0.5, random.NextDouble() - 0.5));
                Vector3<double> target = center + new Vector3<double>(random.NextDouble() - 0.5, random.NextDouble() - 0.5, random.NextDouble() - 0.5) * size * 0.7;
                if (k % 2 == 1)
                {
                    // (at the strand)
                    double u = random.NextDouble();
                    target = segment.Position(u) + new Vector3<double>(random.NextDouble() - 0.5, random.NextDouble() - 0.5, random.NextDouble() - 0.5) * (2.4 * segment.Radius(u));
                }
                Vector3<double> origin = target - dir * (3 * size);
                Check(segment, origin, dir, inside, outside, size, ref total, ref missed, ref extra, ref worstT, ref worstSurface, ref worstNormal);
            }
        }

        // Rays at a low angle to the strand (1 to 10 degrees), and rays across it within a degree of the planes of its disks
        private static void Graze(RocapSegment segment, int rays, bool across, int* total, int* missed, int* extra, double* worstT, double* worstSurface)
        {
            const int sides = 96;
            double chord = std.cos(Math.PI / sides);
            RocylinderMesh inside = new RocylinderMesh(segment, 1500, sides, chord * (1 - 1e-4)), outside = new RocylinderMesh(segment, 1500, sides, (1 + 1e-4) / chord);
            Random random = new Random(23);
            Vector3<double> high;
            Vector3<double> low;
            segment.Bounds(&low, &high);
            double size = Length(high - low);
            *total = *missed = *extra = 0;
            *worstT = *worstSurface = 0;
            double worstNormal = 0;
            for (int k = 0; k < rays; ++k)
            {
                double u = 0.02 + 0.96 * random.NextDouble();
                Vector3<double> along = SafeNormalize(segment.Velocity(u));
                Vector3<double> side = new Vector3<double>(random.NextDouble() - 0.5, random.NextDouble() - 0.5, random.NextDouble() - 0.5);
                side = SafeNormalize(side - along * Dot(side, along));
                Vector3<double> target = segment.Position(u) + side * (segment.Radius(u) * (0.7 + 0.4 * random.NextDouble()));
                Vector3<double> turn = new Vector3<double>(random.NextDouble() - 0.5, random.NextDouble() - 0.5, random.NextDouble() - 0.5);
                turn = SafeNormalize(turn - along * Dot(turn, along));
                Vector3<double> dir;
                if (across)
                {
                    double tilt = (2 * random.NextDouble() - 1) * Math.PI / 180;
                    dir = SafeNormalize(turn * std.cos(tilt) + along * std.sin(tilt));
                }
                else
                {
                    double tilt = (1 + 9 * random.NextDouble()) * Math.PI / 180 * (random.Next(2) == 0 ? 1 : -1);
                    dir = SafeNormalize(along * std.cos(tilt) + turn * std.sin(tilt));
                }
                if (random.Next(2) == 0)
                {
                    dir = -dir;
                }
                Vector3<double> origin = target - dir * (2 * size);
                Check(segment, origin, dir, inside, outside, size, ref *total, ref *missed, ref *extra, ref *worstT, ref *worstSurface, ref worstNormal);
            }
        }

        [TEST("Rocylinder", "MatchesTheMesh")]
        public static void MatchesTheMesh()
        {
            for (mode = 0; mode < 2; ++mode)
            for (int which = 0; which < 4; ++which)
            {
                RocapSegment segment = which == 0 ? Hook(0.12, 0.12, 0.12, 0.12) : which == 1 ? Hook(0.3, 0.2, 0.06, 0.02) : which == 2 ? Hook(0.01, 0.02, 0.01, 0.015) :
                                       Hook(0.02, 0.3, 0.02, 0.2);
                Compare(segment, 1200, out int total, out int missed, out int extra, out double worstT, out double worstSurface, out double worstNormal);
                Console.WriteLine("rocylinder (" + Mode() + ") " + (which == 0 ? "constant" : which == 1 ? "tapered" : which == 2 ? "thin" : "swelling") + ": hits " + total + " missed " + missed +
                                  " extra " + extra + " worst t " + worstT + " surface " + worstSurface + " normal " + worstNormal);
                CHECK_GT(total, 100);
                CHECK_EQ(missed, 0);
                CHECK_EQ(extra, 0);
                CHECK_LT(worstT, 1e-5);
                CHECK_LT(worstSurface, 1e-9);
                CHECK_LT(worstNormal, 1e-9);
            }
        }

        [TEST("Rocylinder", "GrazingAndCrossingRaysMatchTheMesh")]
        public static void GrazingAndCrossingRaysMatchTheMesh()
        {
            for (mode = 0; mode < 2; ++mode)
            for (int across = 0; across < 2; ++across)
            {
                for (int which = 0; which < 3; ++which)
                {
                    RocapSegment segment = which == 0 ? Hook(0.12, 0.12, 0.12, 0.12) : which == 1 ? Hook(0.02, 0.03, 0.02, 0.025) : Hook(0.3, 0.2, 0.06, 0.02);
                    double worstSurface;
                    double worstT;
                    int extra;
                    int missed;
                    int total;
                    Graze(segment, 800, across == 1, &total, &missed, &extra, &worstT, &worstSurface);
                    Console.WriteLine("rocylinder (" + Mode() + ") " + (across == 1 ? "rays across" : "grazing rays") + ", " + (which == 0 ? "constant" : which == 1 ? "thin" : "tapered") + ": hits " +
                                      total + " missed " + missed + " extra " + extra + " worst t " + worstT + " surface " + worstSurface);
                    CHECK_GT(total, 400);
                    CHECK_EQ(missed, 0);
                    CHECK_EQ(extra, 0);
                    CHECK_LT(worstT, 1e-5);
                    CHECK_LT(worstSurface, 1e-9);
                }
            }
        }

        // A straight strand with a radius that changes evenly is a cone cut off square: sides of the radius given (the swept
        // spheres give less), flat ends
        [TEST("Rocylinder", "StraightTaperedStrandIsACone")]
        public static void StraightTaperedStrandIsACone()
        {
            Vector3<double>[] p = { new Vector3<double>(0, 0, 0), new Vector3<double>(1, 0, 0), new Vector3<double>(2, 0, 0), new Vector3<double>(3, 0, 0) };
            const double r0 = 0.5, r1 = 0.2;
            double third = (r1 - r0) / 3;
            for (mode = 0; mode < 2; ++mode)
            {
            RocapSegment segment = new RocapSegment(p, new double[] { r0, r0 + third, r0 + 2 * third, r1 }, 0, 1) { Disks = true, FlatCaps = true, Polynomial = mode > 0 };
            Random random = new Random(5);
            int hits = 0, wrong = 0;
            double worst = 0, worstNormal = 0;
            for (int k = 0; k < 20000; ++k)
            {
                Vector3<double> dir = SafeNormalize(new Vector3<double>(random.NextDouble() - 0.5, random.NextDouble() - 0.5, random.NextDouble() - 0.5));
                Vector3<double> target = new Vector3<double>(-0.5 + 4 * random.NextDouble(), 1.4 * (random.NextDouble() - 0.5), 1.4 * (random.NextDouble() - 0.5));
                Vector3<double> o = target - dir * 10;
                // The cone |yz| = r0 + (r1 - r0) x / 3 between x = 0 and 3, and its ends
                double slope = (r1 - r0) / 3;
                double a = dir.y * dir.y + dir.z * dir.z - slope * slope * dir.x * dir.x;
                double radiusAtOrigin = r0 + slope * o.x;
                double b = o.y * dir.y + o.z * dir.z - slope * radiusAtOrigin * dir.x;
                double c = o.y * o.y + o.z * o.z - radiusAtOrigin * radiusAtOrigin;
                double expected = double.MaxValue;
                double discriminant = b * b - a * c;
                if (discriminant >= 0 && a != 0)
                {
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        double t = (-b + sign * std.sqrt(discriminant)) / a;
                        double x = o.x + dir.x * t;
                        if (t > 0 && x >= 0 && x <= 3 && r0 + slope * x >= 0 && t < expected)
                        {
                            expected = t;
                        }
                    }
                }
                for (int end = 0; end < 2; ++end)
                {
                    double t = (3 * end - o.x) / dir.x;
                    double y = o.y + dir.y * t, z = o.z + dir.z * t, r = end == 0 ? r0 : r1;
                    if (t > 0 && y * y + z * z <= r * r && t < expected)
                    {
                        expected = t;
                    }
                }
                bool hit = segment.Intersect(o, dir, 0, 1e30, out double found, out double u, out Vector3<double> normal);
                if (hit != (expected < double.MaxValue))
                {
                    ++wrong;
                    continue;
                }
                if (hit)
                {
                    ++hits;
                    worst = std.max(worst, std.abs(found - expected));
                    Vector3<double> point = o + dir * found;
                    if (point.x > 1e-6 && point.x < 3 - 1e-6)
                    {
                        // The normal of the cone: outward, and leaning to the thin end by the slope
                        double across = std.sqrt(point.y * point.y + point.z * point.z);
                        Vector3<double> cone = SafeNormalize(new Vector3<double>(-slope, point.y / across, point.z / across));
                        worstNormal = std.max(worstNormal, Length(cone - normal));
                    }
                }
            }
            Console.WriteLine("rocylinder (" + Mode() + ") cone: hits " + hits + " wrong " + wrong + " worst t " + worst + " normal " + worstNormal);
            CHECK_LT(worstNormal, 1e-8);
            CHECK_GT(hits, 2000);
            CHECK_EQ(wrong, 0);
            CHECK_LT(worst, 1e-8);
            }
        }
    }
}
