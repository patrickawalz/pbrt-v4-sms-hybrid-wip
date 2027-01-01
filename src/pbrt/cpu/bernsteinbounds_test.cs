// (not in pbrt-v4) bernsteinbounds_test.cs
//
// The Bernstein bounds for caustics (bernsteinbounds.cs): the polynomials bound what they should, the bounds of a reflecting triangle hold all the light
// that it sends to the receiver (every point that a reflected ray reaches lies in a cell that has the triangle, with a bound that is not below the
// irradiance there), and the sampler of a cell takes each triangle with the probability that it reports.

using System;
using System.Collections.Generic;
using testing;

namespace pbrt
{
    public static unsafe class BernsteinBoundsTests
    {
        [TEST("BernsteinBounds", "PolynomialBoundsHold")]
        public static void PolynomialBoundsHold()
        {
            Random random = new Random(7);
            for (int trial = 0; trial < 200; ++trial)
            {
                int sizeA = 2 + random.Next(4);
                int sizeB = 2 + random.Next(4);
                BernsteinPolynomial a = RandomPolynomial(random, sizeA, 0);
                // (a denominator that keeps its sign over the square: a large constant)
                BernsteinPolynomial b = RandomPolynomial(random, sizeB, 4.0 * sizeB * sizeB);
                BernsteinPolynomial product = a * b;
                BoundingValue bound = product.Bound();
                BoundingValue quotient = a.FBound(b);
                for (int k = 0; k < 50; ++k)
                {
                    double u = random.NextDouble();
                    double v = random.NextDouble();
                    double value = product.Evaluate(u, v);
                    EXPECT_LT(std.abs(value - a.Evaluate(u, v) * b.Evaluate(u, v)), 1e-9 * (1 + std.abs(value)));
                    EXPECT_GE(value, bound.m - 1e-9 * (1 + std.abs(bound.m)));
                    EXPECT_LE(value, bound.M + 1e-9 * (1 + std.abs(bound.M)));
                    double ratio = a.Evaluate(u, v) / b.Evaluate(u, v);
                    EXPECT_GE(ratio, quotient.m - 1e-9 * (1 + std.abs(quotient.m)));
                    EXPECT_LE(ratio, quotient.M + 1e-9 * (1 + std.abs(quotient.M)));
                }
                // the derivatives, against differences
                double h = 1e-5;
                double du = (a.Evaluate(0.3 + h, 0.6) - a.Evaluate(0.3 - h, 0.6)) / (2 * h);
                double dv = (a.Evaluate(0.3, 0.6 + h) - a.Evaluate(0.3, 0.6 - h)) / (2 * h);
                EXPECT_LT(std.abs(du - a.Du().Evaluate(0.3, 0.6)), 1e-5 * (1 + std.abs(du)));
                EXPECT_LT(std.abs(dv - a.Dv().Evaluate(0.3, 0.6)), 1e-5 * (1 + std.abs(dv)));
            }
        }

        static BernsteinPolynomial RandomPolynomial(Random random, int size, double constant)
        {
            BernsteinPolynomial p = new BernsteinPolynomial(size);
            for (int i = 0; i < size; ++i)
            {
                for (int j = 0; i + j < size; ++j)
                {
                    p.coeffs[i, j] = 2 * random.NextDouble() - 1;
                }
            }
            p.coeffs[0, 0] += constant;
            return p;
        }

        // The point of the receiver that the light reaches by the reflection at the point (u, v) of the triangle, in the parameters of the receiver;
        // false where the path is not valid (the light behind the surface or behind its interpolated normal, or the reflected ray away from the receiver)
        static bool Reflect(Vector3<double> light, Vector3<double> p0, Vector3<double> e1, Vector3<double> e2, Vector3<double> n0, Vector3<double> m1, Vector3<double> m2,
                            Vector3<double> origin, Vector3<double> edgeU, Vector3<double> edgeV, double u, double v, double* u2, double* v2)
        {
            *u2 = 0;
            *v2 = 0;
            Vector3<double> x = p0 + e1 * u + e2 * v;
            Vector3<double> n = n0 + m1 * u + m2 * v;
            Vector3<double> d0 = x - light;
            if (Dot(n, d0) >= 0)
            {
                return false;
            }
            // (the light is on the same side of the triangle as its interpolated normal says: the sign s2 of the authors' code)
            Vector3<double> geometric = Cross(e1, e2);
            if (Dot(geometric, d0) * Dot(geometric, n) >= 0)
            {
                return false;
            }
            Vector3<double> d1 = d0 * Dot(n, n) - n * (2 * Dot(n, d0));
            Vector3<double> normal = Cross(edgeU, edgeV);
            double along = Dot(normal, d1);
            if (along == 0)
            {
                return false;
            }
            double t = Dot(normal, origin - x) / along;
            if (t <= 0)
            {
                return false;
            }
            Vector3<double> hit = x + d1 * t - origin;
            // (the receiver's edges are at right angles in the tests)
            *u2 = Dot(hit, edgeU) / Dot(edgeU, edgeU);
            *v2 = Dot(hit, edgeV) / Dot(edgeV, edgeV);
            return true;
        }

        [TEST("BernsteinBounds", "ReflectionBoundsHoldAllTheLight")]
        public static void ReflectionBoundsHoldAllTheLight()
        {
            Random random = new Random(11);
            BernsteinBoundOptions options = new BernsteinBoundOptions();
            options.resolution = 32;
            int checkedPoints = 0;
            int missed = 0;
            int below = 0;
            for (int trial = 0; trial < 40; ++trial)
            {
                // A light above a triangle that faces up, with normals that lean; the receiver is a square of the floor
                Vector3<double> light = new Vector3<double>(3 * random.NextDouble() - 1.5, 2 + 2 * random.NextDouble(), 3 * random.NextDouble() - 1.5);
                Vector3<double>[] positions = new Vector3<double>[3];
                Vector3<double>[] normals = new Vector3<double>[3];
                Vector3<double> centre = new Vector3<double>(2 * random.NextDouble() - 1, 0.5 + 0.5 * random.NextDouble(), 2 * random.NextDouble() - 1);
                for (int k = 0; k < 3; ++k)
                {
                    positions[k] = centre + new Vector3<double>(0.6 * random.NextDouble() - 0.3, 0.1 * random.NextDouble(), 0.6 * random.NextDouble() - 0.3);
                    // (a mirror that faces down and to the side, so that the light goes to the floor)
                    normals[k] = Normalize(new Vector3<double>(0.5 * random.NextDouble() - 0.25, 1, 0.5 * random.NextDouble() - 0.25));
                }
                // (the floor below cannot be reached by a mirror that faces up: the receiver is a ceiling above the light)
                Vector3<double> origin = new Vector3<double>(-6, 5, -6);
                Vector3<double> edgeU = new Vector3<double>(12, 0, 0);
                Vector3<double> edgeV = new Vector3<double>(0, 0, 12);
                SpecularDistribution distribution = new SpecularDistribution(options);
                distribution.BoundReflection(light, positions, normals, origin, edgeU, edgeV);

                Vector3<double> p0 = positions[0], e1 = positions[1] - positions[0], e2 = positions[2] - positions[0];
                Vector3<double> n0 = normals[0], m1 = normals[1] - normals[0], m2 = normals[2] - normals[0];
                double height = std.abs(Dot(Normalize(Cross(e1, e2)), p0 - light));
                double areaRatio = Length(Cross(e1, e2)) / Length(Cross(edgeU, edgeV));
                for (int k = 0; k < 400; ++k)
                {
                    double u = random.NextDouble();
                    double v = random.NextDouble();
                    if (u + v > 1)
                    {
                        u = 1 - u;
                        v = 1 - v;
                    }
                    double v2;
                    double u2;
                    if (!Reflect(light, p0, e1, e2, n0, m1, m2, origin, edgeU, edgeV, u, v, &u2, &v2))
                    {
                        continue;
                    }
                    if (u2 <= 0 || u2 >= 1 || v2 <= 0 || v2 >= 1)
                    {
                        continue;
                    }
                    ++checkedPoints;
                    int i = std.min(options.resolution - 1, (int)(v2 * options.resolution));
                    int j = std.min(options.resolution - 1, (int)(u2 * options.resolution));
                    List<BoundEntry> cell = distribution.cells[i, j];
                    double bound = -1;
                    if (cell != null)
                    {
                        for (int n = 0; n < cell.Count; ++n)
                        {
                            if (cell[n].triangle == 0)
                            {
                                bound = cell[n].bound;
                            }
                        }
                    }
                    if (bound < 0)
                    {
                        ++missed;
                        continue;
                    }
                    // The irradiance of a unit intensity: the solid angle at the light per area of the receiver, by differences
                    double h = 1e-5;
                    double v2d;
                    double u2d;
                    double v2c;
                    double u2c;
                    double v2b;
                    double u2b;
                    double v2a;
                    double u2a;
                    if (!Reflect(light, p0, e1, e2, n0, m1, m2, origin, edgeU, edgeV, u + h, v, &u2a, &v2a) ||
                        !Reflect(light, p0, e1, e2, n0, m1, m2, origin, edgeU, edgeV, u - h, v, &u2b, &v2b) ||
                        !Reflect(light, p0, e1, e2, n0, m1, m2, origin, edgeU, edgeV, u, v + h, &u2c, &v2c) ||
                        !Reflect(light, p0, e1, e2, n0, m1, m2, origin, edgeU, edgeV, u, v - h, &u2d, &v2d))
                    {
                        continue;
                    }
                    double jacobian = std.abs(((u2a - u2b) * (v2c - v2d) - (u2c - u2d) * (v2a - v2b)) / (4 * h * h));
                    double r = Length(p0 + e1 * u + e2 * v - light);
                    double irradiance = height / (r * r * r) * areaRatio / jacobian;
                    irradiance = std.min(irradiance, options.irradianceMax);
                    if (irradiance > bound * 1.001)
                    {
                        ++below;
                    }
                }
            }
            EXPECT_GT(checkedPoints, 2000);
            EXPECT_EQ(missed, 0, "points of the receiver that the bounds left out, of " + checkedPoints);
            EXPECT_EQ(below, 0, "points whose irradiance is above the bound, of " + checkedPoints);
        }

        // The same for the refraction into a medium of the relative index eta (the ray goes on to the far side of the normal)
        static bool Refract(Vector3<double> light, Vector3<double> p0, Vector3<double> e1, Vector3<double> e2, Vector3<double> n0, Vector3<double> m1, Vector3<double> m2,
                            Vector3<double> origin, Vector3<double> edgeU, Vector3<double> edgeV, double eta, double u, double v, out double u2, out double v2)
        {
            u2 = 0;
            v2 = 0;
            Vector3<double> x = p0 + e1 * u + e2 * v;
            Vector3<double> n = n0 + m1 * u + m2 * v;
            Vector3<double> d0 = x - light;
            if (Dot(n, d0) >= 0)
            {
                return false;
            }
            double nn = Dot(n, n);
            double beta = nn * Dot(d0, d0) - (nn * Dot(d0, d0) - Dot(n, d0) * Dot(n, d0)) * eta * eta;
            if (beta <= 0)
            {
                return false;
            }
            Vector3<double> d1 = (d0 * nn - n * Dot(n, d0)) * eta - n * std.sqrt(beta);
            Vector3<double> normal = Cross(edgeU, edgeV);
            double along = Dot(normal, d1);
            if (along == 0)
            {
                return false;
            }
            double t = Dot(normal, origin - x) / along;
            if (t <= 0)
            {
                return false;
            }
            Vector3<double> hit = x + d1 * t - origin;
            u2 = Dot(hit, edgeU) / Dot(edgeU, edgeU);
            v2 = Dot(hit, edgeV) / Dot(edgeV, edgeV);
            return true;
        }

        [TEST("BernsteinBounds", "RefractionBoundsHoldTheLight")]
        public static void RefractionBoundsHoldTheLight()
        {
            Random random = new Random(13);
            BernsteinBoundOptions options = new BernsteinBoundOptions();
            options.resolution = 32;
            double eta = 1 / 1.5;
            // (the variant of two variables, then the one of four that carries the error of the square root)
            for (int variant = 0; variant < 2; ++variant)
            {
            int checkedPoints = 0;
            int missed = 0;
            int below = 0;
            long entries = 0;
            System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
            for (int trial = 0; trial < 40; ++trial)
            {
                Vector3<double> light = new Vector3<double>(3 * random.NextDouble() - 1.5, 2 + 2 * random.NextDouble(), 3 * random.NextDouble() - 1.5);
                Vector3<double>[] positions = new Vector3<double>[3];
                Vector3<double>[] normals = new Vector3<double>[3];
                Vector3<double> centre = new Vector3<double>(2 * random.NextDouble() - 1, 0.5 + 0.5 * random.NextDouble(), 2 * random.NextDouble() - 1);
                for (int k = 0; k < 3; ++k)
                {
                    positions[k] = centre + new Vector3<double>(0.6 * random.NextDouble() - 0.3, 0.1 * random.NextDouble(), 0.6 * random.NextDouble() - 0.3);
                    normals[k] = Normalize(new Vector3<double>(0.5 * random.NextDouble() - 0.25, 1, 0.5 * random.NextDouble() - 0.25));
                }
                // (the receiver is a floor below the glass)
                Vector3<double> origin = new Vector3<double>(-6, -3, -6);
                Vector3<double> edgeU = new Vector3<double>(12, 0, 0);
                Vector3<double> edgeV = new Vector3<double>(0, 0, 12);
                SpecularDistribution distribution = new SpecularDistribution(options);
                watch.Start();
                distribution.BoundRefraction(light, positions, normals, origin, edgeU, edgeV, eta, variant == 0);
                watch.Stop();
                foreach (List<BoundEntry> filled in distribution.cells)
                {
                    entries += filled == null ? 0 : filled.Count;
                }

                Vector3<double> p0 = positions[0], e1 = positions[1] - positions[0], e2 = positions[2] - positions[0];
                Vector3<double> n0 = normals[0], m1 = normals[1] - normals[0], m2 = normals[2] - normals[0];
                double height = std.abs(Dot(Normalize(Cross(e1, e2)), p0 - light));
                double areaRatio = Length(Cross(e1, e2)) / Length(Cross(edgeU, edgeV));
                for (int k = 0; k < 400; ++k)
                {
                    double u = random.NextDouble();
                    double v = random.NextDouble();
                    if (u + v > 1)
                    {
                        u = 1 - u;
                        v = 1 - v;
                    }
                    if (!Refract(light, p0, e1, e2, n0, m1, m2, origin, edgeU, edgeV, eta, u, v, out double u2, out double v2))
                    {
                        continue;
                    }
                    if (u2 <= 0 || u2 >= 1 || v2 <= 0 || v2 >= 1)
                    {
                        continue;
                    }
                    ++checkedPoints;
                    int i = std.min(options.resolution - 1, (int)(v2 * options.resolution));
                    int j = std.min(options.resolution - 1, (int)(u2 * options.resolution));
                    List<BoundEntry> cell = distribution.cells[i, j];
                    double bound = -1;
                    if (cell != null)
                    {
                        for (int n = 0; n < cell.Count; ++n)
                        {
                            if (cell[n].triangle == 0)
                            {
                                bound = cell[n].bound;
                            }
                        }
                    }
                    if (bound < 0)
                    {
                        ++missed;
                        continue;
                    }
                    double h = 1e-5;
                    if (!Refract(light, p0, e1, e2, n0, m1, m2, origin, edgeU, edgeV, eta, u + h, v, out double u2a, out double v2a) ||
                        !Refract(light, p0, e1, e2, n0, m1, m2, origin, edgeU, edgeV, eta, u - h, v, out double u2b, out double v2b) ||
                        !Refract(light, p0, e1, e2, n0, m1, m2, origin, edgeU, edgeV, eta, u, v + h, out double u2c, out double v2c) ||
                        !Refract(light, p0, e1, e2, n0, m1, m2, origin, edgeU, edgeV, eta, u, v - h, out double u2d, out double v2d))
                    {
                        continue;
                    }
                    double jacobian = std.abs(((u2a - u2b) * (v2c - v2d) - (u2c - u2d) * (v2a - v2b)) / (4 * h * h));
                    double r = Length(p0 + e1 * u + e2 * v - light);
                    double irradiance = height / (r * r * r) * areaRatio / jacobian;
                    irradiance = std.min(irradiance, options.irradianceMax);
                    if (irradiance > bound * 1.001)
                    {
                        ++below;
                    }
                }
            }
            Console.WriteLine("refraction bounds, " + (variant == 0 ? "two variables" : "four variables") + ": " + checkedPoints + " points, " + missed +
                              " outside their cells, " + below + " above the bound; " + entries + " cells filled, " +
                              (1000 * watch.Elapsed.TotalSeconds / 40).ToString("F1") + " ms a triangle");
            EXPECT_GT(checkedPoints, 2000);
            EXPECT_EQ(missed, 0, "points of the receiver that the bounds left out, of " + checkedPoints);
            EXPECT_EQ(below, 0, "points whose irradiance is above the bound, of " + checkedPoints);
            }
        }

        // The solver of a triangle finds the point through which a path was made (the light, a point of the triangle, and a point along the ray that
        // leaves it), and every point that it gives is a path
        [TEST("BernsteinBounds", "TriangleSolverFindsThePaths")]
        public static void TriangleSolverFindsThePaths()
        {
            Random random = new Random(17);
            double[] etas = new double[] { 0, 1 / 1.5, 1.5 };
            for (int mode = 0; mode < etas.Length; ++mode)
            {
                double eta = etas[mode];
                int made = 0;
                int found = 0;
                int wrong = 0;
                int solutions = 0;
                List<double> roots = new List<double>();
                for (int trial = 0; trial < 3000; ++trial)
                {
                    Vector3<double> light = new Vector3<double>(3 * random.NextDouble() - 1.5, 2 + 2 * random.NextDouble(), 3 * random.NextDouble() - 1.5);
                    Vector3<double> centre = new Vector3<double>(2 * random.NextDouble() - 1, 0.5 + 0.5 * random.NextDouble(), 2 * random.NextDouble() - 1);
                    Vector3<double>[] positions = new Vector3<double>[3];
                    Vector3<double>[] normals = new Vector3<double>[3];
                    for (int k = 0; k < 3; ++k)
                    {
                        positions[k] = centre + new Vector3<double>(0.6 * random.NextDouble() - 0.3, 0.1 * random.NextDouble(), 0.6 * random.NextDouble() - 0.3);
                        normals[k] = Normalize(new Vector3<double>(1.2 * random.NextDouble() - 0.6, 1, 1.2 * random.NextDouble() - 0.6));
                    }
                    Vector3<double> p0 = positions[0], e1 = positions[1] - positions[0], e2 = positions[2] - positions[0];
                    Vector3<double> n0 = normals[0], m1 = normals[1] - normals[0], m2 = normals[2] - normals[0];
                    double u = random.NextDouble();
                    double v = random.NextDouble();
                    if (u + v > 1)
                    {
                        u = 1 - u;
                        v = 1 - v;
                    }
                    Vector3<double> x = p0 + e1 * u + e2 * v;
                    Vector3<double> n = n0 + m1 * u + m2 * v;
                    Vector3<double> leaving;
                    if (!SpecularTriangleSolver.Leaving(x - light, n, eta, &leaving))
                    {
                        continue;
                    }
                    Vector3<double> xD = x + Normalize(leaving) * (0.5 + 3 * random.NextDouble());
                    ++made;
                    roots.Clear();
                    SpecularTriangleSolver.Solve(xD, light, p0, e1, e2, n0, m1, m2, eta, roots);
                    bool has = false;
                    for (int k = 0; k + 1 < roots.Count; k += 2)
                    {
                        ++solutions;
                        if (std.abs(roots[k] - u) + std.abs(roots[k + 1] - v) < 1e-6)
                        {
                            has = true;
                        }
                        // every root is a path: the light leaves its point towards xD
                        Vector3<double> xr = p0 + e1 * roots[k] + e2 * roots[k + 1];
                        Vector3<double> nr = n0 + m1 * roots[k] + m2 * roots[k + 1];
                        Vector3<double> lr;
                        if (!SpecularTriangleSolver.Leaving(xr - light, nr, eta, &lr) ||
                            Length(Cross(Normalize(lr), Normalize(xD - xr))) > 1e-5)
                        {
                            ++wrong;
                        }
                    }
                    if (has)
                    {
                        ++found;
                    }
                }
                Console.WriteLine("triangle solver, eta " + eta + ": " + made + " paths made, " + found + " found, " + solutions + " solutions in all, " + wrong + " that are no paths");
                EXPECT_GT(made, 1000);
                EXPECT_EQ(found, made, "eta " + eta);
                EXPECT_EQ(wrong, 0, "eta " + eta);
            }
        }

        // The two solvers on the same triangles: the paths that each finds of those that were made, all the solutions that each gives, and the time
        [TEST("BernsteinBounds", "SolversCompared")]
        public static void SolversCompared()
        {
            double[] etas = new double[] { 0, 1 / 1.5, 1.5 };
            // (the cut-off of the resultant: the authors' 12, and none; -1 is the solver by subdivision)
            int[] cutoffs = new int[] { -1, 12, 36, 1036 };
            // (the triangles of the other tests, then large triangles whose normals turn a lot: several paths each, some near the fold of a caustic)
            for (int mode = 0; mode < 3 * etas.Length; ++mode)
            {
                double eta = etas[mode % etas.Length];
                bool hard = mode >= etas.Length && mode < 2 * etas.Length;
                // (the third round: the point xD is where the components of xL - xD sum to zero, the case that the authors note for their second polynomial)
                bool degenerate = mode >= 2 * etas.Length;
                double extent = hard ? 2.0 : 0.6;
                double lean = hard ? 4.0 : 1.2;
                for (int c = 0; c < cutoffs.Length; ++c)
                {
                    Random random = new Random(23);
                    int made = 0;
                    int found = 0;
                    int solutions = 0;
                    List<double> roots = new List<double>();
                    System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
                    for (int trial = 0; trial < 4000; ++trial)
                    {
                        Vector3<double> light = new Vector3<double>(3 * random.NextDouble() - 1.5, 2 + 2 * random.NextDouble(), 3 * random.NextDouble() - 1.5);
                        Vector3<double> centre = new Vector3<double>(2 * random.NextDouble() - 1, 0.5 + 0.5 * random.NextDouble(), 2 * random.NextDouble() - 1);
                        Vector3<double>[] positions = new Vector3<double>[3];
                        Vector3<double>[] normals = new Vector3<double>[3];
                        for (int k = 0; k < 3; ++k)
                        {
                            positions[k] = centre + new Vector3<double>(extent * (random.NextDouble() - 0.5), 0.1 * random.NextDouble(), extent * (random.NextDouble() - 0.5));
                            normals[k] = Normalize(new Vector3<double>(lean * (random.NextDouble() - 0.5), 1, lean * (random.NextDouble() - 0.5)));
                        }
                        Vector3<double> p0 = positions[0], e1 = positions[1] - positions[0], e2 = positions[2] - positions[0];
                        Vector3<double> n0 = normals[0], m1 = normals[1] - normals[0], m2 = normals[2] - normals[0];
                        double u = random.NextDouble();
                        double v = random.NextDouble();
                        if (u + v > 1)
                        {
                            u = 1 - u;
                            v = 1 - v;
                        }
                        Vector3<double> x = p0 + e1 * u + e2 * v;
                        Vector3<double> n = n0 + m1 * u + m2 * v;
                        double distance = 0.5 + 3 * random.NextDouble();
                        Vector3<double> leaving;
                        if (!SpecularTriangleSolver.Leaving(x - light, n, eta, &leaving))
                        {
                            continue;
                        }
                        if (degenerate)
                        {
                            Vector3<double> unit = Normalize(leaving);
                            Vector3<double> toLight = light - x;
                            double sumUnit = unit.x + unit.y + unit.z;
                            distance = sumUnit != 0 ? (toLight.x + toLight.y + toLight.z) / sumUnit : -1;
                            if (!(distance > 0.2 && distance < 10))
                            {
                                continue;
                            }
                        }
                        Vector3<double> xD = x + Normalize(leaving) * distance;
                        ++made;
                        roots.Clear();
                        watch.Start();
                        if (cutoffs[c] < 0)
                        {
                            SpecularTriangleSolver.Solve(xD, light, p0, e1, e2, n0, m1, m2, eta, roots);
                        }
                        else
                        {
                            // (1036: the resultant of the polynomials of the solver by subdivision, without a cut-off)
                            SpecularResultantSolver.Solve(xD, light, p0, e1, e2, n0, m1, m2, eta, cutoffs[c] % 1000, cutoffs[c] >= 1000, roots);
                        }
                        watch.Stop();
                        solutions += roots.Count / 2;
                        for (int k = 0; k + 1 < roots.Count; k += 2)
                        {
                            if (std.abs(roots[k] - u) + std.abs(roots[k + 1] - v) < 1e-6)
                            {
                                ++found;
                                break;
                            }
                        }
                    }
                    Console.WriteLine("COMPARE " + (degenerate ? "degenerate " : hard ? "hard " : "easy ") + "eta " + eta.ToString("F3") + " " + (cutoffs[c] < 0 ? "subdivision" : cutoffs[c] >= 1000 ? "resultant of the other polynomials" : "resultant cut at " + cutoffs[c]) + ": made " + made +
                                      ", found " + found + " (missed " + (made - found) + "), solutions " + solutions + ", " +
                                      (1e6 * watch.Elapsed.TotalSeconds / made).ToString("F1") + " microseconds each");
                    if (cutoffs[c] < 0)
                    {
                        EXPECT_EQ(found, made, "eta " + eta);
                    }
                }
            }
            EXPECT_EQ(SpecularTriangleSolver.capReached, 0L);
        }

        [TEST("BernsteinBounds", "SamplerTakesEachWithItsProbability")]
        public static void SamplerTakesEachWithItsProbability()
        {
            Random random = new Random(3);
            List<float> bounds = new List<float>();
            List<int> triangles = new List<int>();
            for (int i = 0; i < 40; ++i)
            {
                bounds.Add((float)std.exp(6 * random.NextDouble() - 3));
                triangles.Add(100 + i);
            }
            BoundedSampler sampler = new BoundedSampler();
            sampler.Init(bounds, triangles);
            sampler.PrepareP(1e-2f, 0, 0, true);
            int[] counts = new int[40];
            int rounds = 200000;
            List<KeyValuePair<int, float>> taken = new List<KeyValuePair<int, float>>();
            for (int k = 0; k < rounds; ++k)
            {
                taken.Clear();
                sampler.Sample(() => (float)random.NextDouble(), taken);
                for (int n = 0; n < taken.Count; ++n)
                {
                    counts[taken[n].Key - 100] += 1;
                    EXPECT_LT(std.abs(taken[n].Value - sampler.Probability(taken[n].Key)), 1e-6);
                }
            }
            for (int i = 0; i < 40; ++i)
            {
                double p = sampler.Probability(100 + i);
                EXPECT_GT(p, 0.0);
                // (in proportion to the bound, at most 1)
                EXPECT_LT(std.abs(p - std.min(1.0, bounds[i] / sampler.slope)), 1e-5);
                double frequency = counts[i] / (double)rounds;
                EXPECT_LT(std.abs(frequency - p), 5 * std.sqrt(p * (1 - p) / rounds) + 1e-4, "triangle " + i + ": " + frequency + " for " + p);
            }
        }

        // The light of a point through two triangles (into the glass through the first, out through the second), traced forward
        static bool RefractTwice(TrianglePairSequence q, double eta, double u, double v, double* u3, double* v3)
        {
            *u3 = 0;
            *v3 = 0;
            Vector3<double> x1 = q.p10 + q.p11 * u + q.p12 * v;
            Vector3<double> n1 = q.n10 + q.n11 * u + q.n12 * v;
            Vector3<double> d0 = x1 - q.pL;
            if (Dot(n1, d0) >= 0)
            {
                return false;
            }
            double nn = Dot(n1, n1);
            double beta = nn * Dot(d0, d0) - (nn * Dot(d0, d0) - Dot(n1, d0) * Dot(n1, d0)) * eta * eta;
            if (beta <= 0)
            {
                return false;
            }
            Vector3<double> d1 = (d0 * nn - n1 * Dot(n1, d0)) * eta - n1 * std.sqrt(beta);
            Vector3<double> face = Cross(q.p21, q.p22);
            double along = Dot(face, d1);
            if (along == 0)
            {
                return false;
            }
            double t = Dot(face, q.p20 - x1) / along;
            if (t <= 0)
            {
                return false;
            }
            Vector3<double> x2 = x1 + d1 * t;
            Vector3<double> local = x2 - q.p20;
            double area = Dot(face, face);
            double u2 = Dot(Cross(local, q.p22), face) / area;
            double v2 = Dot(Cross(q.p21, local), face) / area;
            if (u2 < 0 || v2 < 0 || u2 + v2 > 1)
            {
                return false;
            }
            // (the normal of the second triangle points out of the glass; the one against the ray is its opposite)
            Vector3<double> n2 = (q.n20 + q.n21 * u2 + q.n22 * v2) * -1.0;
            if (Dot(n2, d1) >= 0)
            {
                return false;
            }
            double eta2 = 1 / eta;
            double mm = Dot(n2, n2);
            double beta2 = mm * Dot(d1, d1) - (mm * Dot(d1, d1) - Dot(n2, d1) * Dot(n2, d1)) * eta2 * eta2;
            if (beta2 <= 0)
            {
                return false;
            }
            Vector3<double> d2 = (d1 * mm - n2 * Dot(n2, d1)) * eta2 - n2 * std.sqrt(beta2);
            Vector3<double> floor = Cross(q.p31, q.p32);
            double along2 = Dot(floor, d2);
            if (along2 == 0)
            {
                return false;
            }
            double t2 = Dot(floor, q.p30 - x2) / along2;
            if (t2 <= 0)
            {
                return false;
            }
            Vector3<double> hit = x2 + d2 * t2 - q.p30;
            double floorArea = Dot(floor, floor);
            *u3 = Dot(Cross(hit, q.p32), floor) / floorArea;
            *v3 = Dot(Cross(q.p31, hit), floor) / floorArea;
            return true;
        }

        [TEST("BernsteinBounds", "DoubleRefractionBoundsHoldTheLight")]
        public static void DoubleRefractionBoundsHoldTheLight()
        {
            Random random = new Random(29);
            BernsteinBoundOptions options = new BernsteinBoundOptions();
            options.resolution = 32;
            options.minimumWidth = 1.0 / 16;
            options.infiniteAreaTolerance = 4.0 / (32 * 32);
            double eta = 1 / 1.5;
            int checkedPoints = 0;
            int missed = 0;
            long cells = 0;
            long nodes = 0;
            int pairsWithLight = 0;
            int trials = 60;
            System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
            for (int trial = 0; trial < trials; ++trial)
            {
                TrianglePairSequence q = new TrianglePairSequence();
                q.pL = new Vector3<double>(2 * random.NextDouble() - 1, 2 + 2 * random.NextDouble(), 2 * random.NextDouble() - 1);
                Vector3<double> centre = new Vector3<double>(random.NextDouble() - 0.5, 0.6 + 0.3 * random.NextDouble(), random.NextDouble() - 0.5);
                Vector3<double>[] p = new Vector3<double>[6];
                Vector3<double>[] n = new Vector3<double>[6];
                for (int k = 0; k < 3; ++k)
                {
                    p[k] = centre + new Vector3<double>(0.4 * random.NextDouble() - 0.2, 0.1 * random.NextDouble(), 0.4 * random.NextDouble() - 0.2);
                    n[k] = Normalize(new Vector3<double>(0.6 * random.NextDouble() - 0.3, 1, 0.6 * random.NextDouble() - 0.3));
                }
                // (the second triangle lies below the first, near where its light goes, and is of its size or larger)
                Vector3<double> below = new Vector3<double>(centre.x + 0.3 * random.NextDouble() - 0.15, -0.2 + 0.4 * random.NextDouble(),
                                                    centre.z + 0.3 * random.NextDouble() - 0.15);
                double spread = 0.2 + 0.6 * random.NextDouble();
                for (int k = 3; k < 6; ++k)
                {
                    p[k] = below + new Vector3<double>(spread * (2 * random.NextDouble() - 1), 0.1 * random.NextDouble(), spread * (2 * random.NextDouble() - 1));
                    n[k] = Normalize(new Vector3<double>(0.6 * random.NextDouble() - 0.3, -1, 0.6 * random.NextDouble() - 0.3));
                }
                q.p10 = p[0];
                q.p11 = p[1] - p[0];
                q.p12 = p[2] - p[0];
                q.n10 = n[0];
                q.n11 = n[1] - n[0];
                q.n12 = n[2] - n[0];
                q.p20 = p[3];
                q.p21 = p[4] - p[3];
                q.p22 = p[5] - p[3];
                q.n20 = n[3];
                q.n21 = n[4] - n[3];
                q.n22 = n[5] - n[3];
                q.p30 = new Vector3<double>(-4, -2, -4);
                q.p31 = new Vector3<double>(8, 0, 0);
                q.p32 = new Vector3<double>(0, 0, 8);
                DoubleRefractionBounder bounder = new DoubleRefractionBounder(options, eta);
                watch.Start();
                bounder.Compute(q);
                watch.Stop();
                cells += bounder.cells.Count;
                nodes += bounder.nodes;
                int before = checkedPoints;
                for (int k = 0; k < 2000; ++k)
                {
                    double u = random.NextDouble();
                    double v = random.NextDouble();
                    if (u + v > 1)
                    {
                        u = 1 - u;
                        v = 1 - v;
                    }
                    double v3;
                    double u3;
                    if (!RefractTwice(q, eta, u, v, &u3, &v3))
                    {
                        continue;
                    }
                    if (u3 <= 0 || u3 >= 1 || v3 <= 0 || v3 >= 1)
                    {
                        continue;
                    }
                    ++checkedPoints;
                    int i = std.min(options.resolution - 1, (int)(v3 * options.resolution));
                    int j = std.min(options.resolution - 1, (int)(u3 * options.resolution));
                    if (!bounder.cells.Contains(i * options.resolution + j))
                    {
                        ++missed;
                    }
                }
                if (checkedPoints > before)
                {
                    ++pairsWithLight;
                }
            }
            Console.WriteLine("double refraction bounds: " + checkedPoints + " points of " + pairsWithLight + " pairs with light (of " + trials + "), " +
                              missed + " outside their cells; " + (cells / (double)trials).ToString("F1") + " cells and " +
                              (nodes / (double)trials).ToString("F1") + " parts a pair, " + (1000 * watch.Elapsed.TotalSeconds / trials).ToString("F1") +
                              " ms a pair");
            EXPECT_GT(checkedPoints, 5000);
            EXPECT_EQ(missed, 0, "points of the receiver that the bounds left out, of " + checkedPoints);
        }

        static TrianglePairSequence RandomPair(Random random)
        {
            TrianglePairSequence q = new TrianglePairSequence();
            q.pL = new Vector3<double>(2 * random.NextDouble() - 1, 2 + 2 * random.NextDouble(), 2 * random.NextDouble() - 1);
            Vector3<double> centre = new Vector3<double>(random.NextDouble() - 0.5, 0.6 + 0.3 * random.NextDouble(), random.NextDouble() - 0.5);
            Vector3<double>[] p = new Vector3<double>[6];
            Vector3<double>[] n = new Vector3<double>[6];
            for (int k = 0; k < 3; ++k)
            {
                p[k] = centre + new Vector3<double>(0.4 * random.NextDouble() - 0.2, 0.1 * random.NextDouble(), 0.4 * random.NextDouble() - 0.2);
                n[k] = Normalize(new Vector3<double>(0.6 * random.NextDouble() - 0.3, 1, 0.6 * random.NextDouble() - 0.3));
            }
            Vector3<double> below = new Vector3<double>(centre.x + 0.3 * random.NextDouble() - 0.15, -0.2 + 0.4 * random.NextDouble(),
                                                centre.z + 0.3 * random.NextDouble() - 0.15);
            double spread = 0.2 + 0.6 * random.NextDouble();
            for (int k = 3; k < 6; ++k)
            {
                p[k] = below + new Vector3<double>(spread * (2 * random.NextDouble() - 1), 0.1 * random.NextDouble(), spread * (2 * random.NextDouble() - 1));
                n[k] = Normalize(new Vector3<double>(0.6 * random.NextDouble() - 0.3, -1, 0.6 * random.NextDouble() - 0.3));
            }
            q.p10 = p[0];
            q.p11 = p[1] - p[0];
            q.p12 = p[2] - p[0];
            q.n10 = n[0];
            q.n11 = n[1] - n[0];
            q.n12 = n[2] - n[0];
            q.p20 = p[3];
            q.p21 = p[4] - p[3];
            q.p22 = p[5] - p[3];
            q.n20 = n[3];
            q.n21 = n[4] - n[3];
            q.n22 = n[5] - n[3];
            q.p30 = new Vector3<double>(-4, -2, -4);
            q.p31 = new Vector3<double>(8, 0, 0);
            q.p32 = new Vector3<double>(0, 0, 8);
            return q;
        }

        [TEST("BernsteinBounds", "PairSolverFindsThePaths")]
        public static void PairSolverFindsThePaths()
        {
            Random random = new Random(41);
            double eta = 1 / 1.5;
            int planted = 0;
            int missed = 0;
            long found = 0;
            long parts = 0;
            long emptyParts = 0;
            int emptySolves = 0;
            int wrong = 0;
            List<double> roots = new List<double>();
            System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
            System.Diagnostics.Stopwatch emptyWatch = new System.Diagnostics.Stopwatch();
            for (int trial = 0; trial < 400; ++trial)
            {
                TrianglePairSequence q = RandomPair(random);
                for (int k = 0; k < 40; ++k)
                {
                    double u = random.NextDouble();
                    double v = random.NextDouble();
                    if (u + v > 1)
                    {
                        u = 1 - u;
                        v = 1 - v;
                    }
                    // (a point with no reason to have a path: the cost of a pair that has none)
                    Vector3<double> away = new Vector3<double>(8 * random.NextDouble() - 4, -2, 8 * random.NextDouble() - 4);
                    roots.Clear();
                    long partsBefore = SpecularPairSolver.partsLooked;
                    emptyWatch.Start();
                    SpecularPairSolver.Solve(q, eta, away, roots);
                    emptyWatch.Stop();
                    emptyParts += SpecularPairSolver.partsLooked - partsBefore;
                    ++emptySolves;
                    if (!SpecularPairSolver.Forward(q, eta, u, v, out double u2, out double v2, out Vector3<double> x1, out Vector3<double> x2, out Vector3<double> d2) ||
                        u2 < 1e-6 || v2 < 1e-6 || u2 + v2 > 1 - 1e-6 || u < 1e-6 || v < 1e-6 || u + v > 1 - 1e-6)
                    {
                        continue;
                    }
                    Vector3<double> xD = x2 + d2 * (0.5 + 3 * random.NextDouble());
                    ++planted;
                    roots.Clear();
                    partsBefore = SpecularPairSolver.partsLooked;
                    watch.Start();
                    SpecularPairSolver.Solve(q, eta, xD, roots);
                    watch.Stop();
                    parts += SpecularPairSolver.partsLooked - partsBefore;
                    found += roots.Count / 4;
                    bool has = false;
                    for (int r = 0; r + 3 < roots.Count; r += 4)
                    {
                        if (std.abs(roots[r] - u) + std.abs(roots[r + 1] - v) < 1e-6)
                        {
                            has = true;
                        }
                        // (every root is a path: the forward trace from it goes through the point)
                        if (!SpecularPairSolver.Forward(q, eta, roots[r], roots[r + 1], out double ru2, out double rv2, out Vector3<double> rx1, out Vector3<double> rx2,
                                                        out Vector3<double> rd2) ||
                            Length(Cross(xD - rx2, rd2)) > 1e-6 * (1 + Length(xD - rx2)))
                        {
                            ++wrong;
                        }
                    }
                    if (!has)
                    {
                        ++missed;
                    }
                }
            }
            Console.WriteLine("pair solver: " + planted + " planted paths, " + missed + " missed, " + found + " found in all, " + wrong + " that are no path; " +
                              (parts / (double)std.max(planted, 1)).ToString("F0") + " parts and " +
                              (1e6 * watch.Elapsed.TotalSeconds / std.max(planted, 1)).ToString("F0") + " us a solve with a path, " +
                              (emptyParts / (double)emptySolves).ToString("F0") + " parts and " +
                              (1e6 * emptyWatch.Elapsed.TotalSeconds / emptySolves).ToString("F0") + " us a solve of a random point; cap reached " +
                              SpecularPairSolver.capReached);
            EXPECT_GT(planted, 2000);
            EXPECT_EQ(missed, 0, "planted paths that the solver did not find, of " + planted);
            EXPECT_EQ(wrong, 0, "roots that are no path");
            EXPECT_EQ(SpecularPairSolver.capReached, 0L, "solves that filled the list of parts");
        }

        [TEST("BernsteinBounds", "IntervalPairBoundsHoldTheLight")]
        public static void IntervalPairBoundsHoldTheLight()
        {
            Random random = new Random(29);
            double eta = 1 / 1.5;
            for (int pass = 0; pass < 2; ++pass)
            {
                int resolution = pass == 0 ? 32 : 256;
                int checkedPoints = 0;
                int missed = 0;
                long cells = 0;
                int trials = 60;
                System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
                for (int trial = 0; trial < trials; ++trial)
                {
                    TrianglePairSequence q = RandomPair(random);
                    HashSet<int> listed = new HashSet<int>();
                    watch.Start();
                    SpecularPairSolver.BoundCells(q, eta, resolution, 1.0 / 256, listed);
                    watch.Stop();
                    cells += listed.Count;
                    for (int k = 0; k < 2000; ++k)
                    {
                        double u = random.NextDouble();
                        double v = random.NextDouble();
                        if (u + v > 1)
                        {
                            u = 1 - u;
                            v = 1 - v;
                        }
                        double v3;
                        double u3;
                        if (!RefractTwice(q, eta, u, v, &u3, &v3) || u3 <= 0 || u3 >= 1 || v3 <= 0 || v3 >= 1)
                        {
                            continue;
                        }
                        ++checkedPoints;
                        int i = std.min(resolution - 1, (int)(v3 * resolution));
                        int j = std.min(resolution - 1, (int)(u3 * resolution));
                        if (!listed.Contains(i * resolution + j))
                        {
                            ++missed;
                        }
                    }
                }
                Console.WriteLine("interval pair bounds, " + resolution + " cells an edge: " + checkedPoints + " points, " + missed + " outside their cells; " +
                                  (cells / (double)trials).ToString("F1") + " cells a pair, " + (1000 * watch.Elapsed.TotalSeconds / trials).ToString("F2") +
                                  " ms a pair");
                EXPECT_GT(checkedPoints, 5000);
                EXPECT_EQ(missed, 0, "points of the receiver that the bounds left out, of " + checkedPoints);
            }
        }
    }
}
