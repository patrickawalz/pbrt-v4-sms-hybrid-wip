// (not in pbrt-v4) Tests of sdfmultiscale.cs: the Lipschitz bounds hold, the cells that are looked at are enough (a lower bound of the
// distance to every particle), the rules of the lattice, the formula language.

using System;
using System.Collections.Generic;
using testing;

namespace pbrt
{
    public static unsafe class SdfMultiscaleTests
    {
        private static SdfNode Make(string expression)
        {
            return SdfParser.Parse(expression, new SdfParseContext());
        }

        // The largest ratio |f(a) - f(b)| / |a - b| over random pairs, divided by the bound that the field states
        private static Float LipschitzRatio(SdfNode node, Float extent, int pairs, int seed)
        {
            Random random = new Random(seed);
            Float worst = 0;
            for (int i = 0; i < pairs; ++i)
            {
                Vector3f a = new Vector3f(((Float)random.NextDouble() * 2 - 1) * extent, ((Float)random.NextDouble() * 2 - 1) * extent, ((Float)random.NextDouble() * 2 - 1) * extent);
                Float h = (Float)std.pow(10, -4 + 3.5f * (Float)random.NextDouble());
                Vector3f direction = SafeNormalize(new Vector3f((Float)random.NextDouble() - 0.5f, (Float)random.NextDouble() - 0.5f, (Float)random.NextDouble() - 0.5f));
                Vector3f b = a + h * direction;
                // (where Float is float: over the step the two points are apart once rounded, and less the rounding of the two values,
                // which over the shortest of the steps is as much as a thousandth of the slope)
                Float first = node.Evaluate(a), second = node.Evaluate(b);
                Float rounding = sizeof(Float) == sizeof(float) ? 16 * MachineEpsilon * std.max(1.0f, std.abs(first)) : 0;
                Float slope = std.max(std.abs(first - second) - rounding, 0) / (sizeof(Float) == sizeof(float) ? Length(b - a) : h);
                worst = std.max(worst, slope / node.Lipschitz());
            }
            return worst;
        }

        [TEST("SdfMultiscale", "CellRules")]
        public static void CellRules()
        {
            // The gelation condition of the paper's equation 13 with the polynomials 11 and 12 (n = 2, no curve)
            SdfCellRule rule = new SdfCellRule("((qx + qy + 2) % 31 == 7) || ((qy + qx*qy + 2) % 11 == 7)");
            int agree = 0;
            for (int qx = -20; qx < 20; ++qx)
            {
                for (int qy = -20; qy < 20; ++qy)
                {
                    bool expected = SdfCellRule.Mod(qx + qy + 2, 31) == 7 || SdfCellRule.Mod(qy + qx * qy + 2, 11) == 7;
                    if (rule.Holds(qx, qy, 0) == expected)
                    {
                        ++agree;
                    }
                }
            }
            EXPECT_EQ(1600, agree);
            // The mesoscale rule of the supplement (the polynomial P of its equation 8 within an interval)
            SdfCellRule shell = new SdfCellRule("2*qx + qy*qy + qz*qz - qx*qy - qy*qz - qz*qx > 3 && 2*qx + qy*qy + qz*qz - qx*qy - qy*qz - qz*qx < 9");
            EXPECT_TRUE(shell.Holds(2, 1, 0) == (2 * 2 + 1 - 2 > 3 && 2 * 2 + 1 - 2 < 9));
            EXPECT_TRUE(new SdfCellRule("!(qx < 0) && min(qx, qy) == mod(-1, 5) - 4 + abs(-4)").Holds(4, 9, 0) == (!(4 < 0) && std.min(4, 9) == 4));
        }

        [TEST("SdfMultiscale", "FormulaMatchesGyroid")]
        public static void FormulaMatchesGyroid()
        {
            SdfNode formula = Make("formula(\"abs(sin(x)*cos(y)+sin(y)*cos(z)+sin(z)*cos(x))/6 - 0.1\", 1)");
            Random random = new Random(2);
            for (int i = 0; i < 100; ++i)
            {
                Float x = (Float)random.NextDouble() * 6, y = (Float)random.NextDouble() * 6, z = (Float)random.NextDouble() * 6;
                Float expected = std.abs(std.sin(x) * std.cos(y) + std.sin(y) * std.cos(z) + std.sin(z) * std.cos(x)) / 6 - 0.1f;
                EXPECT_TRUE(std.abs(formula.Evaluate(new Vector3f(x, y, z)) - expected) < 1e-5f);
            }
            // The bound is a bound and not far off for the gyroid (the gradient of the sum has a norm of at most sqrt(6)... the sum rule gives 6 / 6)
            EXPECT_TRUE(LipschitzRatio(formula, 6, 20000, 1) <= 1.0000001f);
            EXPECT_TRUE(LipschitzRatio(formula, 6, 20000, 1) > 0.1f);
        }

        [TEST("SdfMultiscale", "LipschitzBounds")]
        public static void LipschitzBounds()
        {
            string[] fields =
            {
                "particles(0.3, 0.1, 0.8)",
                "particles(0.3, 0.2, 0.6, \"size=normal:0.4,0.05 shapes=sphere:0.5,box:0.5 reject=prob:0.7 seed=3\")",
                "particles(0.4, 0.2, 0.7, \"widthgradient=0,0,0.05,0.2,0.6,4\")",
                "lattice(0.4, \"sphere\", 0.7)",
                "lattice(0.4, \"cylinder\", 0.2, 0.5, \"axis=y rule=(qx+qy)%3==0\")",
                "piling(0.4, 0.5, \"rotation=15,20,0 amplitude=0.04 noisecell=0.8\")",
                "turbulence(particles(0.3, 0.1, 0.8), 0.5,0.2,0, 0.1,0.6,0.3, 0,0.2,0.4, 2)",
                "warp(particles(0.3, 0.1, 0.8), 0.1, 0.05, 0.08, 6)",
                "sum(particles(0.3, 0.1, 0.8), gyroid(2, 0.1), 0.02)",
                "gyroid3d(30, 7, 1.2)",
                "fibers(30, 0.2, 0.01, 0, 45)",
            };
            for (int i = 0; i < fields.Length; ++i)
            {
                Float ratio = LipschitzRatio(Make(fields[i]), 2, 30000, 7 + i);
                Console.WriteLine(fields[i] + ": largest slope / bound = " + ratio.ToString("F3"));
                EXPECT_TRUE(ratio <= 1.0000001f);
            }
        }

        [TEST("SdfMultiscale", "EightCellsAreEnough")]
        public static void EightCellsAreEnough()
        {
            string[] options = { "", "size=normal:0.4,0.1 reject=prob:0.6 seed=5", "shapes=box:1 reject=modular:4" };
            Float smax = 0.9f;
            for (int o = 0; o < options.Length; ++o)
            {
                SdfParticleCloud cloud = (SdfParticleCloud)Make("particles(0.5, 0.1, " + smax + ", \"" + options[o] + "\")");
                Random random = new Random(40 + o);
                int checkedPoints = 0, notAbove = 0, tight = 0;
                for (int i = 0; i < 20000; ++i)
                {
                    Vector3f p = new Vector3f((Float)random.NextDouble() * 4 - 2, (Float)random.NextDouble() * 4 - 2, (Float)random.NextDouble() * 4 - 2);
                    Float f = cloud.Evaluate(p);
                    Float reference = cloud.ReferenceDistance(p, 3);
                    ++checkedPoints;
                    // never above the distance to the nearest particle of the cells within 3 (what a lower bound must be)
                    if (f <= reference + 1e-5f)
                    {
                        ++notAbove;
                    }
                    // and equal to it unless the bound of the cells outside is the smaller one
                    if (std.abs(f - reference) < 1e-5f || f < reference)
                    {
                        ++tight;
                    }
                }
                EXPECT_EQ(checkedPoints, notAbove);
                EXPECT_EQ(checkedPoints, tight);
            }
        }

        [TEST("SdfMultiscale", "LatticeLowerBound")]
        public static void LatticeLowerBound()
        {
            SdfLatticeCloud lattice = (SdfLatticeCloud)Make("lattice(0.5, \"sphere\", 0.8, \"jitter=0.6 seed=2 rule=(qx*qx+qy+qz)%2==0\")");
            SdfCellRule rule = new SdfCellRule("(qx*qx+qy+qz)%2==0");
            Random random = new Random(9);
            int notAbove = 0, total = 0;
            for (int i = 0; i < 20000; ++i)
            {
                Vector3f p = new Vector3f((Float)random.NextDouble() * 6 - 3, (Float)random.NextDouble() * 6 - 3, (Float)random.NextDouble() * 6 - 3);
                Float f = lattice.Evaluate(p);
                // Brute force over the cells within 5 (jittered centres within 0.3 of the cell centre)
                Vector3f pw = p / 0.5f;
                long qx = (long)std.floor(pw.x), qy = (long)std.floor(pw.y), qz = (long)std.floor(pw.z);
                Float best = Float.PositiveInfinity;
                for (long z = qz - 5; z <= qz + 5; ++z)
                {
                    for (long y = qy - 5; y <= qy + 5; ++y)
                    {
                        for (long x = qx - 5; x <= qx + 5; ++x)
                        {
                            if (!rule.Holds(x, y, z))
                            {
                                continue;
                            }
                            ulong state = SdfCellRandom.Seed(x, y, z, 2, 3);
                            Vector3f centre = new Vector3f(x + 0.5f, y + 0.5f, z + 0.5f) +
                                               0.6f * new Vector3f(SdfCellRandom.Next(ref state) - 0.5f, SdfCellRandom.Next(ref state) - 0.5f, SdfCellRandom.Next(ref state) - 0.5f);
                            best = std.min(best, Length(pw - centre) - 0.8f);
                        }
                    }
                }
                ++total;
                if (f <= 0.5f * best + 1e-5f)
                {
                    ++notAbove;
                }
            }
            EXPECT_EQ(total, notAbove);
        }

        [TEST("SdfMultiscale", "PilingGrainsDoNotMerge")]
        public static void PilingGrainsDoNotMerge()
        {
            // Without deformation the lattice of spheres of radius half a cell: spheres touch but the field is zero only at the contacts and
            // positive between the spheres
            SdfNode piling = Make("piling(1, 0.5, \"\")");
            EXPECT_TRUE(std.abs(piling.Evaluate(new Vector3f(1, 0.5f, 0.5f))) < 1e-5f);
            EXPECT_TRUE(piling.Evaluate(new Vector3f(0.5f, 0.5f, 0.5f)) < -0.49f);
            EXPECT_TRUE(piling.Evaluate(new Vector3f(1, 1, 0.5f)) > 0.2f);
        }

        [TEST("SdfMultiscale", "FormulaGradientBoundHolds")]
        public static void FormulaGradientBoundHolds()
        {
            // The bound over a ball (gradient at the centre + second derivative bound times the radius) must hold for the slope between
            // any two points of the ball, for a smooth field (gyroid, squared) and one with a min of branches (fibres)
            string[] fields = { "gyroid3d(3, 1, 0.2)", "fibers(2, 0.3, 0.1, 0, 60)", "porous(5, 0.15, 1,0,0, 0,1,0, 0,0,1,  1,1,0, 0,1,1, 1,0,1,  0.5,0,0.5, 0,1,0, 0.5,0,1)" };
            foreach (string text in fields)
            {
                SdfNode node = Make(text);
                Random random = new Random(7);
                Float worst = 0;
                for (int i = 0; i < 4000; ++i)
                {
                    Vector3f c = new Vector3f((Float)random.NextDouble() * 2 - 1, (Float)random.NextDouble() * 2 - 1, (Float)random.NextDouble() * 2 - 1);
                    Float r = (Float)std.pow(10, -3 + 3 * (Float)random.NextDouble());
                    Vector3f d = SafeNormalize(new Vector3f((Float)random.NextDouble() - 0.5f, (Float)random.NextDouble() - 0.5f, (Float)random.NextDouble() - 0.5f));
                    Vector3f a = c + r * (Float)random.NextDouble() * d;
                    Vector3f e = SafeNormalize(new Vector3f((Float)random.NextDouble() - 0.5f, (Float)random.NextDouble() - 0.5f, (Float)random.NextDouble() - 0.5f));
                    Vector3f b = c + r * (Float)random.NextDouble() * e;
                    Float length = Length(a - b);
                    if (length < 1e-4f)
                    {
                        continue;
                    }
                    Float slope = std.abs(node.Evaluate(a) - node.Evaluate(b)) / length;
                    worst = std.max(worst, slope / node.Lipschitz(c, r));
                }
                EXPECT_TRUE(worst <= 1 + 1e-6f);
            }
        }
    }
}
