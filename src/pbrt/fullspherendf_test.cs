// (not in pbrt-v4) Tests of fullspherendf.cs: the closed forms against the integrals that define them, the limits that the paper
// names, and the samplers against the distributions they are said to draw.

using System;
using testing;

namespace pbrt
{
    public static unsafe class FullSphereNdfTests
    {
        private static FullSphereNormalDistribution Make(bool ggx, Vector3f mean, Float xx, Float xy, Float xz, Float yy, Float yz, Float zz)
        {
            if (ggx)
            {
                return new FullSphereGGXDistribution(mean, xx, xy, xz, yy, yz, zz);
            }
            return new FullSphereBeckmannDistribution(mean, xx, xy, xz, yy, yz, zz);
        }

        private static Vector3f Direction(double cosine, double phi)
        {
            double sine = Math.Sqrt(Math.Max(0, 1 - cosine * cosine));
            return new Vector3f((Float)(sine * Math.Cos(phi)), (Float)(sine * Math.Sin(phi)), (Float)cosine);
        }

        // The integral of <w, n> D(n) over the sphere is the projected area, and (Beckmann) the integral of n D(n) is the mean
        [TEST("FullSphereNdf", "ProjectedArea")]
        public static void ProjectedArea()
        {
            Vector3f[] means = new Vector3f[] { new Vector3f(0, 0, 0), new Vector3f(0.1f, 0.2f, 0.8f), new Vector3f(0.6f, -0.3f, 1.5f) };
            Vector3f[] views = new Vector3f[] { pbrt.Normalize(new Vector3f(0.3f, 0.2f, 1)), pbrt.Normalize(new Vector3f(1, 0.1f, 0.05f)),
                                                pbrt.Normalize(new Vector3f(-0.4f, 0.5f, -0.9f)) };
            foreach (bool ggx in new bool[] { false, true })
            {
                foreach (Vector3f mean in means)
                {
                    FullSphereNormalDistribution distribution = Make(ggx, mean, 0.5f, 0.1f, -0.05f, 0.3f, 0.08f, 0.2f);
                    int nTheta = 500, nPhi = 1000;
                    double[] sums = new double[views.Length];
                    double mx = 0, my = 0, mz = 0;
                    for (int i = 0; i < nTheta; ++i)
                    {
                        double cosine = -1 + 2 * (i + 0.5) / nTheta;
                        for (int j = 0; j < nPhi; ++j)
                        {
                            Vector3f n = Direction(cosine, 2 * Math.PI * (j + 0.5) / nPhi);
                            double d = distribution.D(n) * (2.0 / nTheta) * (2 * Math.PI / nPhi);
                            mx += n.x * d;
                            my += n.y * d;
                            mz += n.z * d;
                            for (int v = 0; v < views.Length; ++v)
                            {
                                sums[v] += Math.Max(pbrt.Dot(views[v], n), 0f) * d;
                            }
                        }
                    }
                    for (int v = 0; v < views.Length; ++v)
                    {
                        Float area = distribution.ProjectedArea(views[v]);
                        Console.WriteLine("MEASURE {0} mean {1}: projected area {2:F5}, integral {3:F5}", ggx ? "ggx" : "beckmann", mean, area, sums[v]);
                        EXPECT_LT(Math.Abs(area - sums[v]), 2e-3 * Math.Max(1.0, area));
                    }
                    if (!ggx)
                    {
                        EXPECT_LT(Math.Abs(mx - mean.x) + Math.Abs(my - mean.y) + Math.Abs(mz - mean.z), 3e-3);
                    }
                }
            }
        }

        // No mean: SGGX of S = Sigma / (2 pi). A flat Sigma along a unit mean: the Beckmann and the GGX distributions of a height field.
        [TEST("FullSphereNdf", "Limits")]
        public static void Limits()
        {
            FullSphereBeckmannDistribution centered = new FullSphereBeckmannDistribution(new Vector3f(0, 0, 0), 0.5f, 0, 0, 0.3f, 0, 0.2f);
            Float alpha = 0.4f;
            Float flat = 1e-7f;
            FullSphereBeckmannDistribution beckmann = new FullSphereBeckmannDistribution(new Vector3f(0, 0, 1), alpha * alpha / 2, 0, 0, alpha * alpha / 2, 0, flat);
            FullSphereGGXDistribution ggx = new FullSphereGGXDistribution(new Vector3f(0, 0, 1), alpha * alpha / 2, 0, 0, alpha * alpha / 2, 0, flat);
            BeckmannDistribution classicBeckmann = new BeckmannDistribution(alpha, alpha);
            TrowbridgeReitzDistribution classicGgx = new TrowbridgeReitzDistribution(alpha, alpha);
            double worstSggx = 0, worstBeckmann = 0, worstGgx = 0, worstArea = 0;
            for (int i = 0; i < 40; ++i)
            {
                Vector3f n = Direction(-0.95 + 1.9 * i / 39, 0.7 + 0.31 * i);
                double sx = 0.5 / (2 * Math.PI), sy = 0.3 / (2 * Math.PI), sz = 0.2 / (2 * Math.PI);
                double quadratic = n.x * n.x / sx + n.y * n.y / sy + n.z * n.z / sz;
                double sggx = 1 / (Math.PI * Math.Sqrt(sx * sy * sz) * quadratic * quadratic);
                worstSggx = Math.Max(worstSggx, Math.Abs(centered.D(n) - sggx) / sggx);
                Vector3f up = Direction(0.35 + 0.64 * i / 39, 0.7 + 0.31 * i);
                worstBeckmann = Math.Max(worstBeckmann, Math.Abs(beckmann.D(up) - classicBeckmann.D(up)) / Math.Max(classicBeckmann.D(up), 1e-3f));
                worstGgx = Math.Max(worstGgx, Math.Abs(ggx.D(up) - classicGgx.D(up)) / Math.Max(classicGgx.D(up), 1e-3f));
                // (the projected area of the height field: cos / G1)
                worstArea = Math.Max(worstArea, Math.Abs(ggx.ProjectedArea(up) - up.z / classicGgx.G1(up)) / up.z);
                worstArea = Math.Max(worstArea, Math.Abs(beckmann.ProjectedArea(up) - up.z / classicBeckmann.G1(up)) / up.z);
            }
            Console.WriteLine("MEASURE limits: SGGX {0:E2}, Beckmann {1:E2}, GGX {2:E2}, projected areas {3:E2}", worstSggx, worstBeckmann, worstGgx, worstArea);
            EXPECT_LT(worstSggx, 1e-4);
            EXPECT_LT(worstBeckmann, 2e-3);
            EXPECT_LT(worstGgx, 2e-3);
            EXPECT_LT(worstArea, 2e-3);
        }

        // The normals that are drawn have the distribution of the normals that the direction sees: the mean of a function of the normal
        // over the samples against its integral with that distribution, for functions that tell the distributions apart
        [TEST("FullSphereNdf", "Samplers")]
        public static void Samplers()
        {
            Vector3f[] means = new Vector3f[] { new Vector3f(0, 0, 0), new Vector3f(0.1f, 0.2f, 2f), new Vector3f(0.2f, -0.1f, 0.4f) };
            // (the views have the mean of the derivative along the ray at 0, above 0, below 0 by less and by more than a deviation)
            Vector3f[] views = new Vector3f[] { pbrt.Normalize(new Vector3f(0.3f, 0.2f, 1)), pbrt.Normalize(new Vector3f(1, 0.1f, 0.05f)),
                                                pbrt.Normalize(new Vector3f(-0.4f, 0.5f, -0.3f)), new Vector3f(0, 0, -1) };
            foreach (bool ggx in new bool[] { false, true })
            {
                foreach (Vector3f mean in means)
                {
                    FullSphereNormalDistribution distribution = Make(ggx, mean, 0.5f, 0.1f, -0.05f, 0.3f, 0.08f, 0.2f);
                    foreach (Vector3f w in views)
                    {
                        int nTheta = 300, nPhi = 600, functions = 6;
                        double[] expected = new double[functions], sampled = new double[functions], squares = new double[functions];
                        double total = 0;
                        for (int i = 0; i < nTheta; ++i)
                        {
                            double cosine = -1 + 2 * (i + 0.5) / nTheta;
                            for (int j = 0; j < nPhi; ++j)
                            {
                                Vector3f n = Direction(cosine, 2 * Math.PI * (j + 0.5) / nPhi);
                                double d = distribution.VisibleD(w, n) * (2.0 / nTheta) * (2 * Math.PI / nPhi);
                                total += d;
                                for (int f = 0; f < functions; ++f)
                                {
                                    expected[f] += Function(f, n, w) * d;
                                }
                            }
                        }
                        RNG rng = new RNG(5);
                        int samples = 200000, drawn = 0;
                        for (int i = 0; i < samples; ++i)
                        {
                            Vector3f n;
                            Float pdf;
                            if (!distribution.SampleNormal(w, new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()), out n, out pdf))
                            {
                                continue;
                            }
                            ++drawn;
                            for (int f = 0; f < functions; ++f)
                            {
                                double value = Function(f, n, w);
                                sampled[f] += value;
                                squares[f] += value * value;
                            }
                        }
                        double worst = 0;
                        for (int f = 0; f < functions; ++f)
                        {
                            double mean1 = sampled[f] / samples, deviation = Math.Sqrt(Math.Max(squares[f] / samples - mean1 * mean1, 0) / samples);
                            worst = Math.Max(worst, Math.Abs(mean1 - expected[f]) / (deviation + 2e-3));
                        }
                        Console.WriteLine("MEASURE {0} mean {1} view {2}: integral of the visible normals {3:F4}, drawn {4} of {5}, worst z {6:F2}", ggx ? "ggx" : "beckmann",
                                          mean, w, total, drawn, samples, worst);
                        EXPECT_LT(Math.Abs(total - 1), 5e-3);
                        EXPECT_LT(worst, 4.5);
                    }
                }
            }
        }

        private static double Function(int index, Vector3f n, Vector3f w)
        {
            switch (index)
            {
                case 0: return n.x;
                case 1: return n.y;
                case 2: return n.z;
                case 3: return pbrt.Dot(n, w);
                case 4: return n.x * n.y;
                default: return n.z * n.z;
            }
        }
    }
}
