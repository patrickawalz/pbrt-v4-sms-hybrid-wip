// (not in pbrt-v4) sdflod_test.cs: the acceleration nodes of Hubert-Brierre et al. 2025 (sdflod.cs)

using System;
using testing;

namespace pbrt
{
    public static unsafe class SdfLodTests
    {
        private static SdfNode Detailed()
        {
            return SdfParser.Parse("union(translate(sphere(0.3), 0.2, 0.1, 0), translate(torus(0.35, 0.08), -0.25, 0, 0.1))", new SdfParseContext());
        }

        // The conservative proxy: the solid is the same, and outside the volume the value is a bound of the distance (below the field, above 0)
        [TEST("SdfLod", "ConservativeProxy")]
        public static void ConservativeProxy()
        {
            SdfNode field = Detailed();
            SdfConvexVolume volume = new SdfSphereVolume(new Vector3f(0, 0, 0), 0.9f);
            SdfConservativeProxy proxy = new SdfConservativeProxy(field, volume, false, -1);
            RNG rng = new RNG(7);
            int signChanged = 0, above = 0, outside = 0;
            for (int i = 0; i < 200000; ++i)
            {
                Vector3f p = new Vector3f(2.5f * (2 * rng.Uniform<Float>() - 1), 2.5f * (2 * rng.Uniform<Float>() - 1), 2.5f * (2 * rng.Uniform<Float>() - 1));
                Float a = field.Evaluate(p), b = proxy.Evaluate(p);
                signChanged += (a < 0) != (b < 0) ? 1 : 0;
                if (!volume.Contains(p))
                {
                    ++outside;
                    above += b > a + 1e-4f ? 1 : 0;
                }
            }
            Console.WriteLine("  epsilon " + proxy.Epsilon() + ", outside " + outside + ", sign changes " + signChanged + ", above the field " + above);
            CHECK_EQ(signChanged, 0);
            CHECK_EQ(above, 0);
            // epsilon is a lower bound of the field on the boundary of the volume (checked against a dense sampling), and not a vacuous one
            Float least = Float.MaxValue;
            for (int i = 0; i < 200000; ++i)
            {
                Vector3f d = new Vector3f(2 * rng.Uniform<Float>() - 1, 2 * rng.Uniform<Float>() - 1, 2 * rng.Uniform<Float>() - 1);
                Float length = Length(d);
                if (length < 1e-6f || length > 1)
                {
                    continue;
                }
                least = std.min(least, field.Evaluate((0.9f / length) * d));
            }
            Console.WriteLine("  least sampled value on the boundary " + least);
            CHECK_LT(proxy.Epsilon(), least + 1e-5f);
            CHECK(proxy.Epsilon() > 0.5f * least);
        }

        // The 1-Lipschitz proxy: the same sign, and 1-Lipschitz everywhere, across the boundary of the volume and of the transition region too
        [TEST("SdfLod", "LipschitzProxy")]
        public static void LipschitzProxy()
        {
            SdfNode field = Detailed();
            foreach (bool smooth in new bool[] { false, true })
            {
                SdfConvexVolume volume = new SdfSphereVolume(new Vector3f(0, 0, 0), 0.9f);
                SdfLipschitzProxy proxy = new SdfLipschitzProxy(field, volume, 0.4f, smooth);
                RNG rng = new RNG(9);
                int signChanged = 0, steep = 0;
                Float steepest = 0;
                for (int i = 0; i < 300000; ++i)
                {
                    Vector3f p = new Vector3f(2.5f * (2 * rng.Uniform<Float>() - 1), 2.5f * (2 * rng.Uniform<Float>() - 1), 2.5f * (2 * rng.Uniform<Float>() - 1));
                    Vector3f d = new Vector3f(2 * rng.Uniform<Float>() - 1, 2 * rng.Uniform<Float>() - 1, 2 * rng.Uniform<Float>() - 1);
                    Float length = Length(d);
                    if (length < 1e-6f)
                    {
                        continue;
                    }
                    Vector3f q = p + (0.05f / length) * d;
                    Float a = proxy.Evaluate(p), b = proxy.Evaluate(q);
                    Float slope = std.abs(a - b) / Length(q - p);
                    steepest = std.max(steepest, slope);
                    steep += slope > 1 + 1e-4f ? 1 : 0;
                    signChanged += (field.Evaluate(p) < 0) != (a < 0) ? 1 : 0;
                }
                Console.WriteLine("  smooth " + smooth + ": lambda " + proxy.Lambda() + ", steepest slope " + steepest + ", sign changes " + signChanged);
                CHECK_EQ(steep, 0);
                CHECK_EQ(signChanged, 0);
            }
        }

        // The level of detail: the high field near the viewer and the low one far away (both over lambda), 1-Lipschitz between, with the deviation of the two
        [TEST("SdfLod", "LevelOfDetail")]
        public static void LevelOfDetail()
        {
            SdfNode high = Detailed();
            SdfNode low = SdfParser.Parse("sphere(0.7)", new SdfParseContext());
            Vector3f viewer = new Vector3f(0, 0, 5);
            SdfLevelOfDetail lod = new SdfLevelOfDetail(high, low, viewer, 3, 2, -1);
            RNG rng = new RNG(11);
            int steep = 0, wrongEnds = 0;
            for (int i = 0; i < 200000; ++i)
            {
                Vector3f p = new Vector3f(2.5f * (2 * rng.Uniform<Float>() - 1), 2.5f * (2 * rng.Uniform<Float>() - 1), 2.5f * (2 * rng.Uniform<Float>() - 1));
                Float alpha = lod.Alpha(p);
                Float value = lod.Evaluate(p) * lod.Lambda();
                Float expected = (1 - alpha) * high.Evaluate(p) + alpha * low.Evaluate(p);
                wrongEnds += std.abs(value - expected) > 1e-4f ? 1 : 0;
                Vector3f d = new Vector3f(2 * rng.Uniform<Float>() - 1, 2 * rng.Uniform<Float>() - 1, 2 * rng.Uniform<Float>() - 1);
                Float length = Length(d);
                if (length < 1e-6f)
                {
                    continue;
                }
                Vector3f q = p + (0.05f / length) * d;
                steep += std.abs(lod.Evaluate(p) - lod.Evaluate(q)) / Length(q - p) > 1 + 1e-4f ? 1 : 0;
            }
            Console.WriteLine("  lambda " + lod.Lambda() + ", not 1-Lipschitz " + steep + ", interpolation mismatches " + wrongEnds);
            CHECK_EQ(steep, 0);
            CHECK_EQ(wrongEnds, 0);
            CHECK_EQ(lod.Alpha(new Vector3f(0, 0, 2)), 0.0f);
            CHECK_EQ(lod.Alpha(new Vector3f(0, 0, 0)), 1.0f);
        }

        // The warped normal: the direction of the gradient of the detailed field at the projection (0 steps: at p), the geometric normal where it points inward
        [TEST("SdfLod", "NormalWarp")]
        public static void NormalWarp()
        {
            SdfNode simplified = SdfParser.Parse("sphere(1)", new SdfParseContext());
            SdfNode detailed = SdfParser.Parse("translate(sphere(1), 0.15, 0, 0)", new SdfParseContext());
            SdfNormalWarp zero = new SdfNormalWarp(simplified, detailed, 0), one = new SdfNormalWarp(simplified, detailed, 1);
            Vector3f p = new Vector3f(0, 1, 0);
            Vector3f g0 = SafeNormalize(zero.Gradient(p, SdfNode.DifferenceStep, false));
            Vector3f expected0 = SafeNormalize(detailed.Gradient(p, SdfNode.DifferenceStep, false));
            Console.WriteLine("  0 steps " + g0.x + " " + g0.y + " " + g0.z + ", detailed " + expected0.x + " " + expected0.y + " " + expected0.z);
            CHECK_LT(Length(g0 - expected0), 1e-6f);
            // one step: p is on the surface of the sphere already, so the projection is p
            Vector3f g1 = SafeNormalize(one.Gradient(p, SdfNode.DifferenceStep, false));
            CHECK_LT(Length(g1 - expected0), 1e-6f);
            // the length is that of the geometric gradient
            CHECK_LT(std.abs(Length(zero.Gradient(p, SdfNode.DifferenceStep, false)) - Length(simplified.Gradient(p, SdfNode.DifferenceStep, false))), 1e-4f);
            // a detailed field whose normal points inward: the geometric normal
            SdfNode flipped = SdfParser.Parse("sphere(2)", new SdfParseContext());
            SdfNode inverted = new SdfNegated(flipped);
            SdfNormalWarp warp = new SdfNormalWarp(simplified, inverted, 0);
            Vector3f fallback = warp.Gradient(new Vector3f(1.2f, 0, 0), SdfNode.DifferenceStep, false);
            Vector3f geometric = simplified.Gradient(new Vector3f(1.2f, 0, 0), SdfNode.DifferenceStep, false);
            CHECK_LT(Length(fallback - geometric), 1e-4f);
        }

        // The compiled form of the proxy nodes gives the values of the nodes
        [TEST("SdfLod", "Compiled")]
        public static void Compiled()
        {
            SdfNode field = Detailed();
            SdfNode[] nodes = new SdfNode[]
            {
                new SdfConservativeProxy(field, new SdfSphereVolume(new Vector3f(0, 0, 0), 0.9f), false, -1),
                new SdfConservativeProxy(field, new SdfBoxVolume(new Vector3f(-0.8f, -0.8f, -0.8f), new Vector3f(0.8f, 0.8f, 0.8f)), false, -1),
                new SdfLipschitzProxy(field, new SdfSphereVolume(new Vector3f(0, 0, 0), 0.9f), 0.4f, false),
                new SdfLipschitzProxy(field, new SdfBoxVolume(new Vector3f(-0.8f, -0.8f, -0.8f), new Vector3f(0.8f, 0.8f, 0.8f)), 0.4f, true),
                new SdfLevelOfDetail(field, SdfParser.Parse("sphere(0.7)", new SdfParseContext()), new Vector3f(0, 0, 5), 3, 2, -1)
            };
            RNG rng = new RNG(13);
            foreach (SdfNode node in nodes)
            {
                SdfNode compiled = SdfCompiledNode.Compile(node);
                int different = 0;
                for (int i = 0; i < 50000; ++i)
                {
                    Vector3f p = new Vector3f(2.5f * (2 * rng.Uniform<Float>() - 1), 2.5f * (2 * rng.Uniform<Float>() - 1), 2.5f * (2 * rng.Uniform<Float>() - 1));
                    different += std.abs(compiled.Evaluate(p) - node.Evaluate(p)) > 1e-5f ? 1 : 0;
                }
                CHECK_EQ(different, 0);
            }
        }

        // Every proxy that the paper placement makes is a bound of the field outside its volume, over the whole of a scene field (path in SDFLOD_FIELD)
        [TEST("SdfLod", "PlacedProxies")]
        public static void PlacedProxies()
        {
            string path = System.Environment.GetEnvironmentVariable("SDFLOD_FIELD");
            if (path == null)
            {
                return;
            }
            string expression = System.IO.File.ReadAllText(path);
            SdfNode plain = SdfParser.Parse(expression, new SdfParseContext());
            SdfProxy.PaperNodes = true;
            SdfNode proxied = plain.WithProxies(6, 0);
            SdfProxy.PaperNodes = false;
            Console.WriteLine("  nodes " + plain.NodeCount() + " -> " + proxied.NodeCount());
            RNG rng = new RNG(5);
            int signs = 0, above = 0;
            Float worst = 0;
            for (int i = 0; i < 400000; ++i)
            {
                Vector3f p = new Vector3f(1.4f * (2 * rng.Uniform<Float>() - 1), 1.4f * (2 * rng.Uniform<Float>() - 1), 1.4f * (2 * rng.Uniform<Float>() - 1));
                Float a = plain.Evaluate(p), b = proxied.Evaluate(p);
                signs += (a < 0) != (b < 0) ? 1 : 0;
                if (b > a + 1e-4f)
                {
                    ++above;
                    worst = std.max(worst, b - a);
                }
            }
            Console.WriteLine("  sign changes " + signs + ", above the field " + above + ", worst " + worst);
            CHECK_EQ(signs, 0);
            CHECK_EQ(above, 0);
            SdfNode compiled = SdfCompiledNode.Compile(proxied);
            int different = 0;
            Float largest = 0;
            for (int i = 0; i < 200000; ++i)
            {
                Vector3f p = new Vector3f(1.4f * (2 * rng.Uniform<Float>() - 1), 1.4f * (2 * rng.Uniform<Float>() - 1), 1.4f * (2 * rng.Uniform<Float>() - 1));
                Float a = compiled.Evaluate(p), b = proxied.Evaluate(p), c = plain.Evaluate(p);
                if (std.abs(a - b) > 1e-4f)
                {
                    ++different;
                    largest = std.max(largest, std.abs(a - b));
                }
            }
            Console.WriteLine("  compiled differs from the nodes at " + different + " points, by up to " + largest);
            CHECK_EQ(different, 0);
            Point3f lower = new Point3f(-1.4f, -1.4f, -1.4f), upper = new Point3f(1.4f, 1.4f, 1.4f);
            SdfShapeOptions cells = new SdfShapeOptions();
            cells.ddaResolution = 48;
            cells.prune = true;
            SdfShape[] references = new SdfShape[] { new SdfShape(new Transform(), new Transform(), false, SdfCompiledNode.Compile(plain), lower, upper, new SdfShapeOptions()),
                                                     new SdfShape(new Transform(), new Transform(), false, SdfCompiledNode.Compile(plain), lower, upper, cells) };
            SdfShape[] tested = new SdfShape[] { new SdfShape(new Transform(), new Transform(), false, compiled, lower, upper, new SdfShapeOptions()),
                                                 new SdfShape(new Transform(), new Transform(), false, compiled, lower, upper, cells) };
            for (int mode = 0; mode < 2; ++mode)
            {
                int onlyOne = 0, apart = 0, hits = 0;
                for (int i = 0; i < 20000; ++i)
                {
                    Vector3f from = Normalize(new Vector3f((Float)(2 * rng.Uniform<Float>() - 1), (Float)(2 * rng.Uniform<Float>() - 1), (Float)(2 * rng.Uniform<Float>() - 1)));
                    Point3f target = new Point3f((Float)(1.2f * (2 * rng.Uniform<Float>() - 1)), (Float)(1.2f * (2 * rng.Uniform<Float>() - 1)), (Float)(1.2f * (2 * rng.Uniform<Float>() - 1)));
                    Point3f o = new Point3f(5 * from.x, 5 * from.y, 5 * from.z);
                    Ray ray = new Ray(o, Normalize(target - o));
                    pstd.optional<ShapeIntersection> ha = references[mode].Intersect(ray), hb = tested[mode].Intersect(ray);
                    if (ha.has_value() != hb.has_value())
                    {
                        if (onlyOne == 0)
                        {
                            Console.WriteLine("  first mismatch: reference hit " + ha.has_value() + (ha.has_value() ? " at t " + ha.value().tHit : "") + ", proxied hit " + hb.has_value() + (hb.has_value() ? " at t " + hb.value().tHit : ""));
                            Float t = 0;
                            for (int step = 0; step < 40; ++step)
                            {
                                Vector3f q = new Vector3f(o.x + t * ray.d.x, o.y + t * ray.d.y, o.z + t * ray.d.z);
                                Float fp = proxied.Evaluate(q), fq = plain.Evaluate(q);
                                Console.WriteLine("    t " + t + " proxied " + fp + " plain " + fq + " lip " + proxied.Lipschitz());
                                t += std.max(fp, 0) / std.max(1, proxied.Lipschitz());
                                if (std.abs(fp) < 1e-5f)
                                {
                                    break;
                                }
                            }
                        }
                        ++onlyOne;
                    }
                    else if (ha.has_value())
                    {
                        ++hits;
                        apart += std.abs(ha.value().tHit - hb.value().tHit) > 1e-5f ? 1 : 0;
                    }
                }
                Console.WriteLine("  mode " + (mode == 0 ? "plain" : "pruned cells") + ": hits " + hits + ", hit by one only " + onlyOne + ", apart " + apart);
                CHECK_EQ(onlyOne, 0);
                CHECK_EQ(apart, 0);
            }
        }

        private sealed class SdfNegated : SdfNode
        {
            public SdfNegated(SdfNode inner)
            {
                this.inner = inner;
            }

            public override Float Evaluate(Vector3f p)
            {
                return -inner.Evaluate(p);
            }

            private SdfNode inner;
        }
    }
}
