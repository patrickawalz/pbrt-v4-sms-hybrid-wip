// (not in pbrt-v4) sdfgradientstudy_test.cs
//
// A measurement, not a check: the gradient of an SDF in Float by the tetrahedral difference, by the central difference and by
// the analytic form, against the reference that the build with the SDFs in double wrote (/tmp/sdfgradient_reference.txt), and
// what each costs. Without the reference the test does nothing.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using testing;

namespace pbrt
{
    // A sphere of radius 1 whose value is (|p|^2 - 1) / (|p| + 1), the difference by the compensated inner product of pbrt: the
    // value keeps its digits near the surface, where |p| - 1 loses them
    public sealed class CompensatedSphereStudy : SdfNode
    {
        public override Float Evaluate(Vector3f p)
        {
            Float difference = InnerProduct(p.x, p.x, p.y, p.y, p.z, p.z, -1, 1);
            Float length = std.sqrt(InnerProduct(p.x, p.x, p.y, p.y, p.z, p.z));
            return difference / (length + 1);
        }
    }

    public static unsafe class SdfGradientStudyTests
    {
        public static readonly string[] Expressions =
        {
            "sphere(1)",
            "torus(0.8, 0.25)",
            "box(0.6, 0.4, 0.5, 0.1)",
            "smoothunion(sphere(1), translate(box(.6,.6,.6), 1, 0, 0), .3)",
            "translate(sphere(1), 100, 0, 0)",
            "translate(smoothunion(sphere(1), translate(box(.6,.6,.6), 1, 0, 0), .3), 100, 50, -70)"
        };

        public const string ReferencePath = "/tmp/sdfgradient_reference.txt";

        private static Vector3f Tetrahedral(SdfNode field, Vector3f p, Float h)
        {
            Vector3f k0 = new Vector3f(1, -1, -1), k1 = new Vector3f(-1, -1, 1), k2 = new Vector3f(-1, 1, -1), k3 = new Vector3f(1, 1, 1);
            Vector3f sum = k0 * field.Evaluate(p + h * k0) + k1 * field.Evaluate(p + h * k1) + k2 * field.Evaluate(p + h * k2) + k3 * field.Evaluate(p + h * k3);
            return sum / (4 * h);
        }

        private static Vector3f Central(SdfNode field, Vector3f p, Float h)
        {
            return new Vector3f(field.Evaluate(new Vector3f(p.x + h, p.y, p.z)) - field.Evaluate(new Vector3f(p.x - h, p.y, p.z)),
                                field.Evaluate(new Vector3f(p.x, p.y + h, p.z)) - field.Evaluate(new Vector3f(p.x, p.y - h, p.z)),
                                field.Evaluate(new Vector3f(p.x, p.y, p.z + h)) - field.Evaluate(new Vector3f(p.x, p.y, p.z - h))) / (2 * h);
        }

        // The central difference over the steps that the points really are apart: p + h and p - h are rounded, and their
        // difference (which a float holds exactly) is what the values are divided by
        private static Vector3f CentralTrueStep(SdfNode field, Vector3f p, Float h)
        {
            Float xa = p.x + h, xb = p.x - h, ya = p.y + h, yb = p.y - h, za = p.z + h, zb = p.z - h;
            return new Vector3f((field.Evaluate(new Vector3f(xa, p.y, p.z)) - field.Evaluate(new Vector3f(xb, p.y, p.z))) / (xa - xb),
                                (field.Evaluate(new Vector3f(p.x, ya, p.z)) - field.Evaluate(new Vector3f(p.x, yb, p.z))) / (ya - yb),
                                (field.Evaluate(new Vector3f(p.x, p.y, za)) - field.Evaluate(new Vector3f(p.x, p.y, zb))) / (za - zb));
        }

        private static double Angle(Vector3f g, double rx, double ry, double rz)
        {
            double gx = g.x, gy = g.y, gz = g.z;
            double gl = std.sqrt(gx * gx + gy * gy + gz * gz), rl = std.sqrt(rx * rx + ry * ry + rz * rz);
            if (!(gl > 0) || !(rl > 0))
            {
                return Math.PI;
            }
            double cx = gy * rz - gz * ry, cy = gz * rx - gx * rz, cz = gx * ry - gy * rx;
            return std.atan2(std.sqrt(cx * cx + cy * cy + cz * cz), gx * rx + gy * ry + gz * rz);
        }

        private static double Time(Action action, int count)
        {
            double best = double.MaxValue;
            for (int repeat = 0; repeat < 40; ++repeat)
            {
                Stopwatch watch = Stopwatch.StartNew();
                action();
                best = std.min(best, watch.Elapsed.TotalSeconds * 1e9 / count);
            }
            return best;
        }

        private static void Report(string expression, string method, SdfNode field, Func<SdfNode, Vector3f, Vector3f> gradient, List<Vector3f> points,
                                   List<double[]> reference)
        {
            double sum = 0, worst = 0, lengthWorst = 0;
            double[] angles = new double[points.Count];
            for (int i = 0; i < points.Count; ++i)
            {
                Vector3f g = gradient(field, points[i]);
                angles[i] = Angle(g, reference[i][0], reference[i][1], reference[i][2]);
                sum += angles[i];
                worst = std.max(worst, angles[i]);
                double rl = std.sqrt(reference[i][0] * reference[i][0] + reference[i][1] * reference[i][1] + reference[i][2] * reference[i][2]);
                lengthWorst = std.max(lengthWorst, std.abs((double)Length(g) - rl));
            }
            Array.Sort(angles);
            Float keep = 0;
            double time = Time(() => { for (int i = 0; i < points.Count; ++i) { keep += gradient(field, points[i]).x; } }, points.Count);
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                                            "STUDY {0} | {1,-28} | angle mean {2:E2} median {3:E2} 99% {4:E2} worst {5:E2} rad | length off by up to {6:E2} | {7,6:F1} ns",
                                            expression, method, sum / points.Count, angles[points.Count / 2], angles[(int)(0.99 * points.Count)], worst, lengthWorst,
                                            time));
        }

        [TEST("SdfGradientStudy", "Measure")]
        public static void Measure()
        {
            if (!File.Exists(ReferencePath))
            {
                return;
            }
            List<Vector3f>[] points = new List<Vector3f>[Expressions.Length];
            List<double[]>[] reference = new List<double[]>[Expressions.Length];
            for (int e = 0; e < Expressions.Length; ++e)
            {
                points[e] = new List<Vector3f>();
                reference[e] = new List<double[]>();
            }
            foreach (string line in File.ReadLines(ReferencePath))
            {
                string[] part = line.Split(' ');
                int e = int.Parse(part[0]);
                points[e].Add(new Vector3f(float.Parse(part[1], CultureInfo.InvariantCulture), float.Parse(part[2], CultureInfo.InvariantCulture),
                                           float.Parse(part[3], CultureInfo.InvariantCulture)));
                reference[e].Add(new double[] { double.Parse(part[4], CultureInfo.InvariantCulture), double.Parse(part[5], CultureInfo.InvariantCulture),
                                                double.Parse(part[6], CultureInfo.InvariantCulture) });
            }
            Float rootStep = std.sqrt(2 * MachineEpsilon), cubeStep = (Float)std.cbrt(2 * (double)MachineEpsilon);
            for (int e = 0; e < Expressions.Length; ++e)
            {
                SdfNode walked = SdfParser.Parse(Expressions[e], new SdfParseContext());
                SdfNode field = SdfCompiledNode.Compile(walked);
                foreach (Float h in new Float[] { 1e-6f, 1e-5f, rootStep, 1e-3f, cubeStep })
                {
                    Float step = h;
                    Report(Expressions[e], "tetrahedral h " + step.ToString("E1", CultureInfo.InvariantCulture), field,
                           (SdfNode f, Vector3f p) => Tetrahedral(f, p, step), points[e], reference[e]);
                }
                foreach (Float h in new Float[] { 1e-5f, rootStep, 1e-3f, cubeStep, 1e-2f })
                {
                    Float step = h;
                    Report(Expressions[e], "central h " + step.ToString("E1", CultureInfo.InvariantCulture), field,
                           (SdfNode f, Vector3f p) => Central(f, p, step), points[e], reference[e]);
                }
                foreach (Float h in new Float[] { rootStep, 1e-3f, cubeStep })
                {
                    Float step = h;
                    Report(Expressions[e], "central true step h " + step.ToString("E1", CultureInfo.InvariantCulture), field,
                           (SdfNode f, Vector3f p) => CentralTrueStep(f, p, step), points[e], reference[e]);
                }
                Report(Expressions[e], "analytic (walked)", walked, (SdfNode f, Vector3f p) => f.AnalyticGradient(p, cubeStep), points[e], reference[e]);
                SdfGradientFunction function = SdfGradientCompiler.Compile(walked, cubeStep);
                if (function != null)
                {
                    Report(Expressions[e], "analytic (compiled)", walked, (SdfNode f, Vector3f p) =>
                    {
                        function(p.x, p.y, p.z, out Float gx, out Float gy, out Float gz);
                        return new Vector3f(gx, gy, gz);
                    }, points[e], reference[e]);
                }
                Float sum = 0;
                double valueWalked = Time(() => { for (int i = 0; i < points[e].Count; ++i) { sum += walked.Evaluate(points[e][i]); } }, points[e].Count);
                double valueCompiled = Time(() => { for (int i = 0; i < points[e].Count; ++i) { sum += field.Evaluate(points[e][i]); } }, points[e].Count);
                Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "STUDY float {0}: value walked {1:F1} ns, compiled {2:F1} ns", Expressions[e], valueWalked,
                                                valueCompiled));
            }

            // The sphere with the value that keeps its digits (the points and the reference of sphere(1))
            SdfNode compensated = new CompensatedSphereStudy();
            foreach (Float h in new Float[] { 1e-6f, 1e-5f, rootStep, 1e-3f, cubeStep })
            {
                Float step = h;
                Report("compensated sphere", "tetrahedral h " + step.ToString("E1", CultureInfo.InvariantCulture), compensated,
                       (SdfNode f, Vector3f p) => Tetrahedral(f, p, step), points[0], reference[0]);
                Report("compensated sphere", "central true step h " + step.ToString("E1", CultureInfo.InvariantCulture), compensated,
                       (SdfNode f, Vector3f p) => CentralTrueStep(f, p, step), points[0], reference[0]);
            }

            // Rays against the shape
            foreach (string expression in new string[] { Expressions[0], Expressions[3] })
            {
                SdfParseContext context = new SdfParseContext();
                context.domainRadius = 3 * std.sqrt(3f);
                SdfShapeOptions options = new SdfShapeOptions();
                options.countEvaluations = true;
                SdfShape shape = new SdfShape(new Transform(), new Transform(), false, SdfParser.Parse(expression, context), new Point3f(-3, -3, -3), new Point3f(3, 3, 3),
                                              options);
                int rays = 40000;
                Ray[] ray = new Ray[rays];
                RNG rng = new RNG(11);
                for (int i = 0; i < rays; ++i)
                {
                    Vector3f from = SampleUniformSphere(new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()));
                    Vector3f jitter = new Vector3f(1.6f * (rng.Uniform<Float>() - .5f), 1.6f * (rng.Uniform<Float>() - .5f), 1.6f * (rng.Uniform<Float>() - .5f));
                    Point3f o = new Point3f(0, 0, 0) + 6 * from;
                    ray[i] = new Ray(o, Normalize(new Point3f(0, 0, 0) + jitter - o));
                }
                int hits = 0;
                double best = double.MaxValue;
                for (int repeat = 0; repeat < 5; ++repeat)
                {
                    hits = 0;
                    Stopwatch watch = Stopwatch.StartNew();
                    for (int i = 0; i < rays; ++i)
                    {
                        hits += shape.Intersect(ray[i]) ? 1 : 0;
                    }
                    best = std.min(best, watch.Elapsed.TotalSeconds * 1e9 / rays);
                }
                Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "STUDY float rays on {0}: {1:F0} ns a ray, {2} of {3} hit, {4:F1} values of the march a ray",
                                                expression, best, hits, rays, shape.marchEvaluations / (5.0 * rays)));
            }
        }
    }
}
