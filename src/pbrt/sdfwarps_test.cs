// (not in pbrt-v4) sdfwarps_test.cs

using System;
using testing;

namespace pbrt
{
    public static unsafe class SdfWarpsTests
    {
        internal static SdfNode Parse(string expression)
        {
            SdfParseContext context = new SdfParseContext();
            context.domainRadius = 3;
            return SdfParser.Parse(expression, context);
        }

        internal static Vector3f Random(ref RNG rng, Float extent)
        {
            return new Vector3f(extent * (2 * rng.Uniform<Float>() - 1), extent * (2 * rng.Uniform<Float>() - 1), extent * (2 * rng.Uniform<Float>() - 1));
        }

        // The compiled form (next to a sphere far away, so that two nodes are compiled) against the field as it is walked
        internal static void CheckCompiled(string field, Float extent)
        {
            SdfNode walked = Parse("union(" + field + ", translate(sphere(0.05), 9, 9, 9))");
            SdfNode compiled = SdfCompiledNode.Compile(walked);
            CHECK(compiled is SdfCompiledNode);
            RNG rng = new RNG(41);
            int different = 0;
            for (int i = 0; i < 20000; ++i)
            {
                Vector3f p = Random(ref rng, extent);
                Float expected = walked.Evaluate(p), value = compiled.Evaluate(p);
                different += std.abs(expected - value) > 1e-5f * std.max(1.0f, std.abs(expected)) ? 1 : 0;
            }
            if (different > 0)
            {
                Console.WriteLine("{0}: {1} of 20000 compiled values differ", field, different);
            }
            CHECK_EQ(different, 0);
        }

        // No step of the field is longer than its Lipschitz bound allows, and the analytic gradient is the slope of the field
        internal static void CheckSlope(string field, Float extent, Float minimumRadius)
        {
            SdfNode node = Parse(field);
            RNG rng = new RNG(43);
            int tooSteep = 0, badGradient = 0, tested = 0;
            for (int i = 0; i < 6000; ++i)
            {
                Vector3f p = Random(ref rng, extent);
                if (Length(p) < minimumRadius)
                {
                    continue;
                }
                ++tested;
                Vector3f q = p + new Vector3f(0.002f, -0.003f, 0.0025f);
                tooSteep += std.abs(node.Evaluate(p) - node.Evaluate(q)) > Length(q - p) * node.Lipschitz() + 1e-5f ? 1 : 0;
                Vector3f analytic = node.AnalyticGradient(p, SdfNode.DifferenceStep), numeric = node.Gradient(p, SdfNode.DifferenceStep);
                badGradient += Length(analytic - numeric) > 2e-3f * std.max(1.0f, Length(numeric)) ? 1 : 0;
            }
            Console.WriteLine("{0}: {1} steps above the bound, {2} gradients off, of {3} points", field, tooSteep, badGradient, tested);
            // (the columns of hg_sdf jump where one of the two fields crosses the width of the blend, by as much as the radius of a
            // column: a step across the jump is above any bound, and one or two of the points are next to it)
            CHECK_LE(tooSteep, field.StartsWith("columns") ? tested / 2000 : 0);
            CHECK(badGradient <= tested / 100);
        }

        // The box holds the solid: a point outside it is outside the field
        internal static void CheckBox(string field, Float extent)
        {
            SdfNode node = Parse(field);
            bool boxed = node.Bounds(out Vector3f lower, out Vector3f upper, out bool grows);
            CHECK(boxed);
                        RNG rng = new RNG(47);
            int inside = 0, wrong = 0;
            for (int i = 0; i < 100000; ++i)
            {
                Vector3f p = Random(ref rng, extent);
                bool inBox = p.x >= lower.x && p.x <= upper.x && p.y >= lower.y && p.y <= upper.y && p.z >= lower.z && p.z <= upper.z;
                if (!inBox)
                {
                    wrong += node.Evaluate(p) <= 0 ? 1 : 0;
                }
                else
                {
                    ++inside;
                }
            }
            Console.WriteLine("{0}: {1} points inside its box, {2} of the ones outside are in the solid", field, inside, wrong);
            CHECK(inside > 20);
            CHECK_EQ(wrong, 0);
        }

        // The round, the bevelled and the root blends
        [TEST("SdfWarps", "BlendKinds")]
        public static void SdfWarps_BlendKinds()
        {
            // The formulas of hg_sdf (fOpUnionRound, fOpUnionChamfer) at a few values
            Float k = 0.4f;
            CHECK(std.abs(SdfBlend.SmoothMin(0.1f, 0.2f, k, SdfBlendKind.Circular) -
                           (std.max(k, 0.1f) - std.sqrt((k - 0.1f) * (k - 0.1f) + (k - 0.2f) * (k - 0.2f)))) < 1e-5f);
            CHECK(std.abs(SdfBlend.SmoothMin(0.1f, 0.2f, k, SdfBlendKind.Chamfer) - std.min(0.1f, (0.1f + 0.2f - k) * std.sqrt(0.5f))) < 1e-5f);
            CHECK(std.abs(SdfBlend.SmoothMin(0.3f, 0.3f, k, SdfBlendKind.Root) - (0.3f - 0.5f * k)) < 1e-5f);
            // The blend is the plain minimum far from the surfaces, the round and the bevelled one exactly
            CHECK(std.abs(SdfBlend.SmoothMin(1.0f, 2.0f, k, SdfBlendKind.Circular) - 1.0f) < 1e-5f);
            CHECK(std.abs(SdfBlend.SmoothMin(1.0f, 2.0f, k, SdfBlendKind.Chamfer) - 1.0f) < 1e-5f);
            // The smooth maximum is minus the minimum of the negatives: the round intersection of hg_sdf (fOpIntersectionRound)
            Float u = std.max(k + 0.1f, 0), v = std.max(k + 0.2f, 0);
            CHECK(std.abs(SdfBlend.SmoothMax(0.1f, 0.2f, k, SdfBlendKind.Circular) - (std.min(-k, std.max(0.1f, 0.2f)) + std.sqrt(u * u + v * v))) < 1e-5f);
            CHECK(std.abs(SdfBlend.SmoothMax(0.1f, 0.2f, k, SdfBlendKind.Chamfer) - std.max(std.max(0.1f, 0.2f), (0.1f + 0.2f + k) * std.sqrt(0.5f))) < 1e-5f);

            string[] kinds = { "root", "round", "chamfer" };
            foreach (string kind in kinds)
            {
                string a = "box(0.5, 0.5, 0.5)", b = "translate(sphere(0.55), 0.7, 0.6, 0.2)";
                string[] fields = { "smoothunion(" + a + ", " + b + ", 0.35, \"" + kind + "\")", "smoothintersect(" + a + ", " + b + ", 0.35, \"" + kind + "\")",
                                    "smoothsubtract(" + a + ", " + b + ", 0.35, \"" + kind + "\")" };
                foreach (string field in fields)
                {
                    CheckCompiled(field, 1.6f);
                    CheckSlope(field, 1.4f, 0);
                }
                // The blended solid holds the plain union and is held by the plain intersection
                SdfNode plainUnion = Parse("union(" + a + ", " + b + ")"), blendUnion = Parse(fields[0]);
                SdfNode plainIntersection = Parse("intersect(" + a + ", " + b + ")"), blendIntersection = Parse(fields[1]);
                RNG rng = new RNG(51);
                int unionShrunk = 0, intersectionGrown = 0;
                for (int i = 0; i < 20000; ++i)
                {
                    Vector3f p = Random(ref rng, 1.6f);
                    unionShrunk += blendUnion.Evaluate(p) > plainUnion.Evaluate(p) + 1e-5f ? 1 : 0;
                    intersectionGrown += blendIntersection.Evaluate(p) < plainIntersection.Evaluate(p) - 1e-5f ? 1 : 0;
                }
                CHECK_EQ(unionShrunk, 0);
                CHECK_EQ(intersectionGrown, 0);
                CheckBox(fields[0], 2.2f);
            }
            // The round and the bevelled blends are steeper than their operands by sqrt(2)
            CHECK(std.abs(Parse("smoothunion(sphere(1), sphere(1), 0.3, \"round\")").Lipschitz() - std.sqrt(2f)) < 1e-5f);
            CHECK(std.abs(Parse("smoothunion(sphere(1), sphere(1), 0.3, \"poly\")").Lipschitz() - 1) < 1e-5f);
        }

        // Shear, the wave and the swirl
        [TEST("SdfWarps", "ShearWaveSwirl")]
        public static void SdfWarps_ShearWaveSwirl()
        {
            // A sheared box: its corner (0.5, 0.5, 0) goes to (0.75, 0.5, 0)
            SdfNode shear = Parse("shear(box(0.5, 0.5, 0.5), 0.5)");
            CHECK(std.abs(shear.Evaluate(new Vector3f(0.75f, 0.5f, 0.5f))) < 1e-5f);
            CHECK(shear.Evaluate(new Vector3f(0.6f, 0.4f, 0)) < 0);
            CHECK(shear.Evaluate(new Vector3f(0.6f, -0.4f, 0)) > 0);
            // The wave: the sphere is moved along y by 0.2 sin(2 pi x / 2), so its center at x = 0.5 is at y = 0.2
            SdfNode wave = Parse("wave(sphere(0.3), \"y\", \"x\", 0.2, 2)");
            CHECK(wave.Evaluate(new Vector3f(0, 0, 0)) < 0 && std.abs(wave.Evaluate(new Vector3f(0, 0.3f, 0)) ) < 1e-5f);
            SdfNode shifted = Parse("sphere(0.3)");
            CHECK(std.abs(wave.Evaluate(new Vector3f(0.5f, 0.9f, 0.1f)) - shifted.Evaluate(new Vector3f(0.5f, 0.9f - 0.2f * std.sin(Pi * 0.5f), 0.1f))) < 1e-5f);
            // The swirl turns nothing at the axis and nothing beyond its radius
            SdfNode box = Parse("translate(box(0.2, 0.3, 0.1), 0, 0, 0)");
            SdfNode swirl = Parse("swirl(box(0.2, 0.3, 0.1), 90, 1.0)");
            CHECK(std.abs(swirl.Evaluate(new Vector3f(0, 0.1f, 0)) - box.Evaluate(new Vector3f(0, 0.1f, 0))) < 1e-5f);
            CHECK(std.abs(swirl.Evaluate(new Vector3f(1.5f, 0.1f, 0.4f)) - box.Evaluate(new Vector3f(1.5f, 0.1f, 0.4f))) < 1e-5f);
            // At r = radius / 2 the angle is 90 (1 / 2)^2 = 22.5 degrees
            Vector3f at = new Vector3f(0.5f, 0.2f, 0);
            Float angle = -22.5f * Pi / 180;
            CHECK(std.abs(swirl.Evaluate(at) - box.Evaluate(new Vector3f(std.cos(angle) * 0.5f, 0.2f, -std.sin(angle) * 0.5f))) < 1e-5f);

            string[] fields = { "shear(box(0.4, 0.3, 0.2), 0.5, 0.2, 0.1, 0, 0.3, 0.2)", "wave(torus(0.6, 0.2), \"y\", \"x\", 0.25, 1.5, 30)",
                                "wave(box(0.5, 0.5, 0.5), \"z\", \"y\", 0.2, 1)", "swirl(box(0.7, 0.2, 0.2), 150, 1.2)",
                                "swirl(torus(0.5, 0.15), -200, 1.0)" };
            foreach (string field in fields)
            {
                CheckCompiled(field, 1.5f);
                CheckSlope(field, 1.4f, 0);
                CheckBox(field, 2.2f);
            }
        }

        // The inversion: the sphere of radius 0.5 about (2, 0, 0) inverted in the unit sphere is the sphere of radius
        // 0.5 / (4 - 0.25) about (2 / 3.75, 0, 0)
        [TEST("SdfWarps", "Inversion")]
        public static void SdfWarps_Inversion()
        {
            SdfNode field = Parse("invert(translate(sphere(0.5), 2, 0, 0))");
            Float radius = 0.5f / 3.75f, center = 2 / 3.75f;
            CHECK(std.abs(field.Evaluate(new Vector3f(center + radius, 0, 0))) < 1e-4f);
            CHECK(std.abs(field.Evaluate(new Vector3f(center - radius, 0, 0))) < 1e-4f);
            CHECK(field.Evaluate(new Vector3f(center, 0, 0)) < 0);
            CHECK(field.Evaluate(new Vector3f(1.0f, 0, 0)) > 0);
            // Near the surface the field is the distance to it
            Float near = field.Evaluate(new Vector3f(center + radius + 0.01f, 0, 0));
            CHECK(near > 0.009f && near < 0.011f);
            CHECK(field.Evaluate(new Vector3f(0, 0, 0)) > 0);
            bool boxed = field.Bounds(out Vector3f lower, out Vector3f upper, out bool grows);
            CHECK(boxed);
            CHECK(lower.x <= center - radius + 1e-4f && upper.x >= center + radius - 1e-4f);

            string[] fields = { "invert(translate(box(0.4, 0.3, 0.2), 1.6, 0.3, 0.2), 1.0, 0, 0, 0)",
                                "invert(translate(sphere(0.5), 1.5, 0, 0), 0.8, 0.1, 0.2, 0.3)" };
            foreach (string text in fields)
            {
                CheckCompiled(text, 1.6f);
                CheckBox(text, 2.0f);
                // The slope is bounded away from the center of the inversion
                CheckSlope(text, 1.5f, 0.15f);
            }
        }

        // The union of the copies of a child that a polar symmetry makes, written out
        private static SdfNode PolarUnion(string child, int sides, bool mirrored)
        {
            SdfNode union = null;
            for (int i = 0; i < sides; ++i)
            {
                SdfNode turned = Parse("rotate(" + child + ", 0, " + (360.0f * i / sides).ToString("R") + ", 0)");
                union = union == null ? turned : new SdfUnion(union, turned);
                if (mirrored)
                {
                    union = new SdfUnion(union, new ReflectedZ(turned));
                }
            }
            return union;
        }

        // A field with z reflected, the mirror image of the shape in the xy plane
        private sealed class ReflectedZ : SdfNode
        {
            public ReflectedZ(SdfNode child)
            {
                this.child = child;
            }

            public override Float Evaluate(Vector3f p)
            {
                return child.Evaluate(new Vector3f(p.x, p.y, -p.z));
            }

            private readonly SdfNode child;
        }

        [TEST("SdfWarps", "PolarSymmetry")]
        public static void SdfWarps_PolarSymmetry()
        {
            string[] children = { "translate(box(0.12, 0.15, 0.3), 0.55, 0.1, 0.2)", "translate(sphere(0.3), 0.5, 0, 0.1)",
                                  "translate(rotate(box(0.4, 0.05, 0.1), 0, 0, 20), 0.3, 0, 0.15)" };
            foreach (string child in children)
            {
                foreach (int sides in new int[] { 1, 3, 5, 8 })
                {
                    foreach (bool mirrored in new bool[] { false, true })
                    {
                        SdfNode symmetry = Parse((mirrored ? "kaleido(" : "polar(") + child + ", " + sides + ")");
                        SdfNode written = PolarUnion(child, sides, mirrored);
                        RNG rng = new RNG(53);
                        int different = 0;
                        for (int i = 0; i < 4000; ++i)
                        {
                            Vector3f p = Random(ref rng, 1.4f);
                            different += std.abs(symmetry.Evaluate(p) - written.Evaluate(p)) > 1e-4f ? 1 : 0;
                        }
                        if (different > 0)
                        {
                            Console.WriteLine("{0}, {1} sides{2}: {3} of 4000 values differ from the written out union", child, sides, mirrored ? " mirrored" : "", different);
                        }
                        CHECK_EQ(different, 0);
                    }
                }
            }
            CheckBox("kaleido(translate(box(0.12, 0.15, 0.3), 0.55, 0.1, 0.2), 6)", 1.6f);
            CheckCompiled("kaleido(translate(box(0.12, 0.15, 0.3), 0.55, 0.1, 0.2), 6)", 1.4f);
            CheckCompiled("polar(translate(sphere(0.3), 0.5, 0, 0.1), 5)", 1.4f);
            CheckSlope("kaleido(translate(box(0.12, 0.15, 0.3), 0.55, 0.1, 0.2), 6)", 1.4f, 0);
        }

        // The value of a mirrored repeat from its definition: the least of the child over the images of the point by the reflections
        // in the walls (which are at the half periods) written out
        private static Float MirroredTruth(SdfNode child, Vector3f p, Float px, Float py, Float pz)
        {
            Float best = Float.PositiveInfinity;
            int range = 5;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int mx = px > 0 ? -range : 0; mx <= (px > 0 ? range : 0); ++mx)
                {
                    Float ux = px > 0 ? sx * p.x + (sx > 0 ? 2 * mx * px : (2 * mx + 1) * px) : p.x;
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        for (int my = py > 0 ? -range : 0; my <= (py > 0 ? range : 0); ++my)
                        {
                            Float uy = py > 0 ? sy * p.y + (sy > 0 ? 2 * my * py : (2 * my + 1) * py) : p.y;
                            for (int sz = -1; sz <= 1; sz += 2)
                            {
                                for (int mz = pz > 0 ? -range : 0; mz <= (pz > 0 ? range : 0); ++mz)
                                {
                                    Float uz = pz > 0 ? sz * p.z + (sz > 0 ? 2 * mz * pz : (2 * mz + 1) * pz) : p.z;
                                    best = std.min(best, child.Evaluate(new Vector3f(ux, uy, uz)));
                                    if (pz <= 0)
                                    {
                                        break;
                                    }
                                }
                                if (pz <= 0)
                                {
                                    break;
                                }
                            }
                        }
                        if (py <= 0)
                        {
                            break;
                        }
                    }
                }
                if (px <= 0)
                {
                    break;
                }
            }
            return best;
        }

        [TEST("SdfWarps", "MirrorRepeat")]
        public static void SdfWarps_MirrorRepeat()
        {
            string child = "translate(box(0.3, 0.2, 0.25), 0.4, 0.1, 0.05)";
            SdfNode childNode = Parse(child);
            Float[][] periods = { new Float[] { 1, 0, 0 }, new Float[] { 1, 1, 0 }, new Float[] { 1, 1.2f, 0.9f } };
            foreach (Float[] period in periods)
            {
                SdfNode repeat = Parse("mirrorrepeat(" + child + ", " + period[0] + ", " + period[1] + ", " + period[2] + ")");
                RNG rng = new RNG(59);
                int wrong = 0, capped = 0, tested = 0;
                for (int i = 0; i < 6000; ++i)
                {
                    Vector3f p = Random(ref rng, 3.0f);
                    Float truth = MirroredTruth(childNode, p, period[0], period[1], period[2]), value = repeat.Evaluate(p);
                    ++tested;
                    // Never above the value of the written out copies, and the same where they are near
                    if (value > truth + 1e-4f || (truth < 0.25f && std.abs(value - truth) > 1e-4f))
                    {
                        ++wrong;
                    }
                    capped += value < truth - 1e-4f ? 1 : 0;
                }
                Console.WriteLine("mirrorrepeat {0}, {1}, {2}: {3} wrong of {4}, {5} capped", period[0], period[1], period[2], wrong, tested, capped);
                CHECK_EQ(wrong, 0);
            }
            // The mirror image is the same solid across a wall: x -> 1 - x is a reflection in the wall at 0.5
            SdfNode wall = Parse("mirrorrepeat(" + child + ", 1, 0, 0)");
            for (int i = 0; i < 100; ++i)
            {
                Vector3f p = new Vector3f(0.01f * i - 0.2f, 0.1f, 0.02f);
                CHECK(std.abs(wall.Evaluate(p) - wall.Evaluate(new Vector3f(1 - p.x, p.y, p.z))) < 1e-4f);
            }
            CheckSlope("mirrorrepeat(" + child + ", 1, 1.2, 0.9)", 2.5f, 0);
            CheckCompiled("mirrorrepeat(" + child + ", 1, 1.2, 0.9)", 2.5f);
        }

        [TEST("SdfWarps", "Lattice")]
        public static void SdfWarps_Lattice()
        {
            string child = "translate(box(0.3, 0.2, 0.25), 0.05, 0.02, 0)";
            SdfNode childNode = Parse(child);
            // (counts, A, B, C): a brick bond (every row moved half a cell), a skewed stack and a stack that steps up
            Float[][] lattices = {
                new Float[] { 5, 4, 1,  1, 0, 0,  0.5f, 1, 0,  0, 0, 1 },
                new Float[] { 3, 3, 3,  1, 0.2f, 0,  0.1f, 1, 0.3f,  0, 0.2f, 1.2f },
                new Float[] { 1, 6, 1,  1, 0, 0,  0.1f, 0.45f, 0.05f,  0, 0, 1 },
                new Float[] { 4, 1, 1,  0.8f, 0.1f, 0,  0, 1, 0,  0, 0, 1 } };
            foreach (Float[] lattice in lattices)
            {
                string text = "lattice(" + child + ", " + lattice[0] + ", " + lattice[1] + ", " + lattice[2];
                for (int i = 3; i < 12; ++i)
                {
                    text += ", " + lattice[i].ToString("R");
                }
                SdfNode field = Parse(text + ")");
                RNG rng = new RNG(61);
                int wrong = 0, tested = 0;
                for (int n = 0; n < 6000; ++n)
                {
                    Vector3f p = Random(ref rng, 3.0f);
                    Float truth = Float.PositiveInfinity;
                    for (int i = 0; i < (int)lattice[0]; ++i)
                    {
                        for (int j = 0; j < (int)lattice[1]; ++j)
                        {
                            for (int k = 0; k < (int)lattice[2]; ++k)
                            {
                                Vector3f cell = new Vector3f(i * lattice[3] + j * lattice[6] + k * lattice[9], i * lattice[4] + j * lattice[7] + k * lattice[10],
                                                               i * lattice[5] + j * lattice[8] + k * lattice[11]);
                                truth = std.min(truth, childNode.Evaluate(p - cell));
                            }
                        }
                    }
                    Float value = field.Evaluate(p);
                    ++tested;
                    if (value > truth + 1e-4f || (truth < 0.3f && std.abs(value - truth) > 1e-4f))
                    {
                        ++wrong;
                    }
                }
                Console.WriteLine("{0}: {1} wrong of {2}", text, wrong, tested);
                CHECK_EQ(wrong, 0);
                CheckBox(text + ")", 6);
            }
            CheckSlope("lattice(" + child + ", 3, 3, 3, 1, 0.2, 0, 0.1, 1, 0.3, 0, 0.2, 1.2)", 3.0f, 0);
            CheckCompiled("lattice(" + child + ", 5, 4, 1, 1, 0, 0, 0.5, 1, 0, 0, 0, 1)", 3.0f);
        }
    }
}
