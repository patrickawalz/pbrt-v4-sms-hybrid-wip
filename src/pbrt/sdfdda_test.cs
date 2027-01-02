// (not in pbrt-v4) sdfdda_test.cs

using System;
using testing;

namespace pbrt
{
    public static unsafe class SdfDdaTests
    {
        // Rays from outside, from inside the solid and from its surface, traced with and without the grid of cells
        private static void Compare(string expression, Point3f lower, Point3f upper)
        {
            SdfParseContext context = new SdfParseContext();
            context.domainRadius = 3;
            SdfNode field = SdfCompiledNode.Compile(SdfParser.Parse(expression, context));
            SdfShapeOptions with = new SdfShapeOptions();
            with.ddaResolution = 64;
            SdfShape plain = new SdfShape(new Transform(), new Transform(), false, field, lower, upper, new SdfShapeOptions());
            SdfShape cells = new SdfShape(new Transform(), new Transform(), false, field, lower, upper, with);
            RNG rng = new RNG(71);
            int rays = 0, onlyPlain = 0, onlyCells = 0, apart = 0, shadows = 0;
            Float worst = 0;
            for (int i = 0; i < 300000; ++i)
            {
                Point3f o = new Point3f((Float)(1.2f * (2 * rng.Uniform<Float>() - 1)), (Float)(1.2f * (2 * rng.Uniform<Float>() - 1)),
                                        (Float)(1.2f * (2 * rng.Uniform<Float>() - 1)));
                Vector3f d = Normalize(new Vector3f((Float)(2 * rng.Uniform<Float>() - 1), (Float)(2 * rng.Uniform<Float>() - 1),
                                                    (Float)(2 * rng.Uniform<Float>() - 1)));
                if (i % 3 == 2)
                {
                    // From a point of the surface: the hit of another ray, as a bounce starts
                    pstd.optional<ShapeIntersection> first = plain.Intersect(new Ray(o, d));
                    if (!first.has_value())
                    {
                        continue;
                    }
                    o = first.value().intr.p();
                    d = Normalize(new Vector3f((Float)(2 * rng.Uniform<Float>() - 1), (Float)(2 * rng.Uniform<Float>() - 1),
                                               (Float)(2 * rng.Uniform<Float>() - 1)));
                }
                Ray ray = new Ray(o, d);
                ++rays;
                pstd.optional<ShapeIntersection> a = plain.Intersect(ray), b = cells.Intersect(ray);
                shadows += plain.IntersectP(ray) != cells.IntersectP(ray) ? 1 : 0;
                if (a.has_value() != b.has_value())
                {
                    if (a.has_value())
                    {
                        ++onlyPlain;
                        if (onlyPlain <= 3)
                        {
                            Float t = a.value().tHit;
                            Vector3f p = new Vector3f(o.x + t * d.x, o.y + t * d.y, o.z + t * d.z);
                            Console.WriteLine("  only without the grid: start value {0:E3}, hit at {1:E6}, value there {2:E3}",
                                              field.Evaluate(new Vector3f(o.x, o.y, o.z)), t, field.Evaluate(p));
                        }
                    }
                    else
                    {
                        ++onlyCells;
                        if (onlyCells <= 3)
                        {
                            Float t = b.value().tHit;
                            Vector3f p = new Vector3f(o.x + t * d.x, o.y + t * d.y, o.z + t * d.z);
                            Console.WriteLine("  only with the grid: start value {0:E3}, hit at {1:E6}, value there {2:E3}",
                                              field.Evaluate(new Vector3f(o.x, o.y, o.z)), t, field.Evaluate(p));
                        }
                    }
                }
                else if (a.has_value())
                {
                    Float gap = std.abs(a.value().tHit - b.value().tHit);
                    worst = std.max(worst, gap);
                    if (SdfTesting.HitsApart(a.value(), b.value(), d, 1e-5f))
                    {
                        ++apart;
                        if (apart <= 3)
                        {
                            Console.WriteLine("  hits apart: start value {0:E3}, without {1:E6}, with {2:E6}", field.Evaluate(new Vector3f(o.x, o.y, o.z)),
                                              a.value().tHit, b.value().tHit);
                        }
                    }
                }
            }
            Console.WriteLine("{0}: {1} rays, hit only without the grid {2}, only with it {3}, hits apart by more than 1e-5: {4} (largest gap {5:E2}), shadow rays that differ {6}",
                              expression, rays, onlyPlain, onlyCells, apart, worst, shadows);
            CHECK_EQ(onlyPlain, 0);
            CHECK_EQ(onlyCells, 0);
            CHECK_EQ(apart, 0);
            CHECK_EQ(shadows, 0);
        }

        // The cut-down fields of the cells give the hits and the normals of the whole field
        private static int ComparePruned(string expression, Point3f lower, Point3f upper)
        {
            SdfParseContext context = new SdfParseContext();
            context.domainRadius = 3;
            SdfNode field = SdfCompiledNode.Compile(SdfParser.Parse(expression, context));
            SdfShapeOptions with = new SdfShapeOptions();
            with.ddaResolution = 48;
            with.prune = true;
            SdfShape plain = new SdfShape(new Transform(), new Transform(), false, field, lower, upper, new SdfShapeOptions());
            SdfShape cells = new SdfShape(new Transform(), new Transform(), false, field, lower, upper, with);
            RNG rng = new RNG(73);
            int rays = 0, hits = 0, different = 0, apart = 0, turned = 0, shadows = 0;
            for (int i = 0; i < 150000; ++i)
            {
                Point3f o = new Point3f((Float)(1.6f * (2 * rng.Uniform<Float>() - 1)), (Float)(1.6f * (2 * rng.Uniform<Float>() - 1)),
                                        (Float)(1.6f * (2 * rng.Uniform<Float>() - 1)));
                Vector3f d = Normalize(new Vector3f((Float)(2 * rng.Uniform<Float>() - 1), (Float)(2 * rng.Uniform<Float>() - 1),
                                                    (Float)(2 * rng.Uniform<Float>() - 1)));
                Ray ray = new Ray(o, d);
                ++rays;
                pstd.optional<ShapeIntersection> a = plain.Intersect(ray), b = cells.Intersect(ray);
                shadows += plain.IntersectP(ray) != cells.IntersectP(ray) ? 1 : 0;
                if (a.has_value() != b.has_value())
                {
                    ++different;
                    continue;
                }
                if (a.has_value())
                {
                    ++hits;
                    apart += SdfTesting.HitsApart(a.value(), b.value(), ray.d, 1e-5f) ? 1 : 0;
                    turned += Dot(a.value().intr.n, b.value().intr.n) < 1 - (1e-6f + 4096 * MachineEpsilon) ? 1 : 0;
                }
            }
            Console.WriteLine("{0}...: {1} different fields for the cells; {2} rays, {3} hits, {4} hit on one side only, {5} hits apart, {6} normals turned, {7} shadow rays that differ",
                              expression.Substring(0, std.min(60, expression.Length)), cells.PrunedFields(), rays, hits, different, apart, turned, shadows);
            CHECK_GT(hits, 2000);
            CHECK_EQ(different, 0);
            CHECK_EQ(apart, 0);
            // (a hit on an edge of the solid is now and then on the other face of the edge: two hits within the
            // tolerance of each other whose normals are those of the two faces)
            CHECK_LE(turned, (int)(hits * 8192 * MachineEpsilon));
            CHECK_EQ(shadows, 0);
            return cells.PrunedFields();
        }

        [TEST("SdfDda", "PrunedCells")]
        public static void SdfDda_PrunedCells()
        {
            Point3f lower = new Point3f(-1.4f, -1.4f, -1.4f), upper = new Point3f(1.4f, 1.4f, 1.4f);
            foreach (string kind in new string[] { "union(A, B)", "smoothunion(A, B, 0.08)", "smoothunion(A, B, 0.1, \"cubic\")", "smoothunion(A, B, 0.06, \"exp\")" })
            {
                RNG rng = new RNG(75);
                string chain = "";
                for (int i = 0; i < 40; ++i)
                {
                    Float x = 2 * rng.Uniform<Float>() - 1, y = 2 * rng.Uniform<Float>() - 1, z = 2 * rng.Uniform<Float>() - 1;
                    string part = i % 3 == 0 ? "torus(0.15, 0.05)" : (i % 3 == 1 ? "box(0.1, 0.06, 0.08)" : "sphere(0.12)");
                    part = "translate(" + part + ", " + x.ToString("F3") + ", " + y.ToString("F3") + ", " + z.ToString("F3") + ")";
                    chain = i == 0 ? part : kind.Replace("A", chain).Replace("B", part);
                }
                int fields = ComparePruned(chain, lower, upper);
                // The exponential blend never lets go of an operand, so every cell keeps the whole field
                CHECK(kind.Contains("exp") ? fields == 1 : fields > 20);
            }
            string cut = "subtract(intersect(smoothunion(sphere(0.9), translate(box(0.5, 0.5, 0.5), 0.6, 0.3, 0), 0.1), box(1.2, 0.8, 1.2)), " +
                         "union(translate(sphere(0.4), -0.6, 0.5, 0.4), translate(cylinder(0.2, 2), 0.3, 0, -0.3)))";
            ComparePruned(cut, lower, upper);
            ComparePruned("rotate(offset(smoothsubtract(" + cut + ", translate(torus(0.5, 0.2), 0, -0.5, 0), 0.05), 0.02), 20, 30, 10)", lower, upper);
            ComparePruned("label(smoothintersect(sphere(1.0), union(translate(box(0.6, 0.6, 0.6), 0.3, 0, 0), translate(sphere(0.5), -0.6, 0, 0)), 0.1), 1)", lower, upper);
        }

        // A field without its local bounds, to see what they are worth
        private sealed class GlobalOnly : SdfNode
        {
            public GlobalOnly(SdfNode source)
            {
                this.source = source;
            }

            public override Float Evaluate(Vector3f p)
            {
                return source.Evaluate(p);
            }

            public override Float Lipschitz()
            {
                return source.Lipschitz();
            }

            private readonly SdfNode source;
        }

        // The values of the field that marching asks for per ray, for rays aimed at the box from outside
        private static Float Evaluations(SdfNode field, SdfShapeOptions options, Point3f lower, Point3f upper, int* hits)
        {
            options.countEvaluations = true;
            SdfShape shape = new SdfShape(new Transform(), new Transform(), false, field, lower, upper, options);
            RNG rng = new RNG(77);
            *hits = 0;
            int rays = 60000;
            for (int i = 0; i < rays; ++i)
            {
                Vector3f from = Normalize(new Vector3f((Float)(2 * rng.Uniform<Float>() - 1), (Float)(2 * rng.Uniform<Float>() - 1),
                                                       (Float)(2 * rng.Uniform<Float>() - 1)));
                Point3f target = new Point3f((Float)(lower.x + (upper.x - lower.x) * rng.Uniform<Float>()), (Float)(lower.y + (upper.y - lower.y) * rng.Uniform<Float>()),
                                             (Float)(lower.z + (upper.z - lower.z) * rng.Uniform<Float>()));
                Point3f o = new Point3f(4 * from.x, 4 * from.y, 4 * from.z);
                *hits += shape.Intersect(new Ray(o, Normalize(target - o))).has_value() ? 1 : 0;
            }
            return shape.marchEvaluations / (Float)rays;
        }

        // The steps of MarchConvex on convex solids and unions of them against sphere tracing: the same hits at the same distances, and
        // the values per ray and the time of both
        [TEST("SdfDda", "ConvexStepsGiveTheSameHits")]
        public static void SdfDda_ConvexStepsGiveTheSameHits()
        {
            int clusterParts = int.TryParse(System.Environment.GetEnvironmentVariable("MAGI_CONVEX_PARTS"), out int partsAsked) ? partsAsked : 4;
            string cluster = "";
            RNG layout = new RNG(5);
            for (int i = 0; i < clusterParts; ++i)
            {
                string part = i % 3 == 0 ? "box(0.25, 0.18, 0.22, 0.03)" : (i % 3 == 1 ? "sphere(0.24)" : "capsule(-0.2, 0, 0, 0.2, 0.1, 0, 0.12)");
                part = "translate(" + part + ", " + (1.6f * layout.Uniform<Float>() - 0.8f).ToString("F3") + ", " + (1.6f * layout.Uniform<Float>() - 0.8f).ToString("F3") + ", " +
                       (1.6f * layout.Uniform<Float>() - 0.8f).ToString("F3") + ")";
                cluster = i == 0 ? part : "union(" + cluster + ", " + part + ")";
            }
            string[] names = { "sphere(0.8)", "box(0.7, 0.4, 0.5, 0.05)", "cylinder(0.5, 0.7)", "intersect(box(0.6, 0.6, 0.6), sphere(0.8))",
                               "rotate(scale(box(0.6, 0.3, 0.4), 1.2, 0.8, 1), 30, 20, 10)", "union(sphere(0.6), translate(box(0.4, 0.4, 0.4), 0.5, 0.3, 0))",
                               "cluster of " + clusterParts + " convex parts" };
            string[] expressions = { names[0], names[1], names[2], names[3], names[4], names[5], cluster };
            for (int e = 0; e < expressions.Length; ++e)
            {
                SdfParseContext context = new SdfParseContext();
                SdfNode parsed = SdfParser.Parse(expressions[e], context);
                parsed.Bounds(out Vector3f lo, out Vector3f up, out bool grows);
                Point3f lower = new Point3f((Float)(lo.x - 0.05f), (Float)(lo.y - 0.05f), (Float)(lo.z - 0.05f));
                Point3f upper = new Point3f((Float)(up.x + 0.05f), (Float)(up.y + 0.05f), (Float)(up.z + 0.05f));
                SdfNode field = SdfCompiledNode.Compile(parsed);
                EXPECT_GT(field.ConvexParts(), 0, names[e] + " is a union of convex fields");
                Float[][] distances = new Float[2][];
                Float[][] cosines = new Float[2][];
                Float[] values = new Float[2], best = { Float.MaxValue, Float.MaxValue };
                int[] hits = new int[2];
                const int rays = 40000;
                for (int repeat = 0; repeat < 3; ++repeat)
                {
                    for (int c = 0; c < 2; ++c)
                    {
                        SdfShapeOptions options = new SdfShapeOptions();
                        options.convexSteps = c == 1;
                        options.countEvaluations = true;
                        SdfShape shape = new SdfShape(new Transform(), new Transform(), false, field, lower, upper, options);
                        RNG rng = new RNG(77);
                        distances[c] = new Float[rays];
                        cosines[c] = new Float[rays];
                        hits[c] = 0;
                        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                        for (int i = 0; i < rays; ++i)
                        {
                            Vector3f from = Normalize(new Vector3f((Float)(2 * rng.Uniform<Float>() - 1), (Float)(2 * rng.Uniform<Float>() - 1),
                                                                   (Float)(2 * rng.Uniform<Float>() - 1)));
                            Point3f target = new Point3f((Float)(lower.x + (upper.x - lower.x) * rng.Uniform<Float>()),
                                                         (Float)(lower.y + (upper.y - lower.y) * rng.Uniform<Float>()),
                                                         (Float)(lower.z + (upper.z - lower.z) * rng.Uniform<Float>()));
                            Point3f o = new Point3f(4 * from.x, 4 * from.y, 4 * from.z);
                            Vector3f d = Normalize(target - o);
                            pstd.optional<ShapeIntersection> si = shape.Intersect(new Ray(o, d));
                            distances[c][i] = si.has_value() ? si.value().tHit : -1;
                            cosines[c][i] = si.has_value() ? AbsDot(si.value().intr.n, d) : 0;
                            hits[c] += si.has_value() ? 1 : 0;
                        }
                        best[c] = std.min(best[c], (Float)watch.Elapsed.TotalMilliseconds);
                        values[c] = shape.marchEvaluations / (Float)rays;
                    }
                }
                int mismatches = 0;
                Float largest = 0;
                for (int i = 0; i < rays; ++i)
                {
                    if ((distances[0][i] >= 0) != (distances[1][i] >= 0))
                    {
                        ++mismatches;
                    }
                    else if (distances[0][i] >= 0)
                    {
                        // (across the surface, as SdfTesting.HitsApart has it)
                        largest = std.max(largest, std.abs(distances[0][i] - distances[1][i]) *
                                                   std.min(cosines[0][i], cosines[1][i]));
                    }
                }
                Console.WriteLine("convex steps: {0}: sphere tracing {1:F1} values a ray, {2:F1} ms; convex steps {3:F1} values a ray, {4:F1} ms; {5} hits, {6} rays that differ in hit or miss, largest difference of distance {7:E1}",
                                  names[e], values[0], best[0], values[1], best[1], hits[0], mismatches, largest);
                EXPECT_LE(mismatches, rays / 2000, names[e]);
                EXPECT_LT(largest, 1e-5f + 2048 * MachineEpsilon, names[e]);
            }
        }

        // Not a check: the number of values per ray for each way of stepping, printed
        [TEST("SdfDda", "StepCounts")]
        public static void SdfDda_StepCounts()
        {
            RNG rng = new RNG(79);
            string chain = "";
            for (int i = 0; i < 36; ++i)
            {
                Float angle = 2 * Pi * i / 36;
                string part = (i % 3 == 0 ? "torus(0.16, 0.05)" : "sphere(0.14)");
                part = "translate(" + part + ", " + (1.1f * std.cos(angle)).ToString("F3") + ", " + (0.25f * std.sin(3 * angle)).ToString("F3") + ", " +
                       (1.1f * std.sin(angle)).ToString("F3") + ")";
                chain = i == 0 ? part : "smoothunion(" + chain + ", " + part + ", 0.08)";
            }
            string[] names = { "twist(box(0.5, 1.0, 0.25, 0.05), 1.2)", "bend(box(1.0, 0.2, 0.3), 0.8)", "ring of 36 blended parts",
                               "displace(sphere(0.8), 0.05, 4, 3)", "torus(0.8, 0.25)" };
            string[] expressions = { names[0], names[1], chain, names[3], names[4] };
            for (int e = 0; e < expressions.Length; ++e)
            {
                SdfParseContext context = new SdfParseContext();
                SdfNode parsed = SdfParser.Parse(expressions[e], context);
                parsed.Bounds(out Vector3f lo, out Vector3f up, out bool grows);
                Point3f lower = new Point3f((Float)(lo.x - 0.05f), (Float)(lo.y - 0.05f), (Float)(lo.z - 0.05f));
                Point3f upper = new Point3f((Float)(up.x + 0.05f), (Float)(up.y + 0.05f), (Float)(up.z + 0.05f));
                context = new SdfParseContext();
                context.domainRadius = std.max(Length(lo), Length(up));
                SdfLocalBounds.warps = true;
                parsed = SdfParser.Parse(expressions[e], context);
                SdfLocalBounds.warps = false;
                SdfNode field = SdfCompiledNode.Compile(parsed);
                SdfShapeOptions plain = new SdfShapeOptions();
                SdfShapeOptions none = new SdfShapeOptions();
                none.relaxation = 1;
                SdfShapeOptions fixed16 = new SdfShapeOptions();
                fixed16.relaxation = 1.6f;
                SdfShapeOptions slope2 = new SdfShapeOptions();
                slope2.slopeRelaxation = true;
                slope2.relaxation = 2;
                SdfShapeOptions slope3 = new SdfShapeOptions();
                slope3.slopeRelaxation = true;
                slope3.relaxation = 3;
                int h0;
                Float global = Evaluations(new GlobalOnly(field), plain, lower, upper, &h0);
                int h1;
                Float standard = Evaluations(field, plain, lower, upper, &h1);
                int h2;
                Float unrelaxed = Evaluations(field, none, lower, upper, &h2);
                int h3;
                Float wide = Evaluations(field, fixed16, lower, upper, &h3);
                int h4;
                Float two = Evaluations(field, slope2, lower, upper, &h4);
                int h5;
                Float three = Evaluations(field, slope3, lower, upper, &h5);
                SdfShapeOptions along = new SdfShapeOptions();
                along.rayBounds = true;
                int h6;
                Float ray = Evaluations(field, along, lower, upper, &h6);
                SdfShapeOptions alongSlope = new SdfShapeOptions();
                alongSlope.rayBounds = true;
                alongSlope.slopeRelaxation = true;
                alongSlope.relaxation = 2;
                int h7;
                Float raySlope = Evaluations(field, alongSlope, lower, upper, &h7);
                Console.WriteLine("  {0}: with the bound along the ray {1:F1}, with it and the slope relaxation {2:F1}; hits {3} {4}", names[e], ray, raySlope, h6, h7);
                CHECK(h6 == h1 && h7 == h1);
                Console.WriteLine("{0}: values per ray: no relaxation {1:F1}, fixed 1.2 {2:F1} (without local bounds {3:F1}), fixed 1.6 {4:F1}, slope up to 2 {5:F1}, slope up to 3 {6:F1}; hits {7} {8} {9} {10} {11} {12}",
                                  names[e], unrelaxed, standard, global, wide, two, three, h0, h1, h2, h3, h4, h5);
                CHECK(h0 == h1 && h1 == h2 && h2 == h3 && h3 == h4 && h4 == h5);
            }
        }

        // Rays against two shapes of one field: the number that hit both, hit one only, and hit at different distances
        private static void CompareShapes(SdfShape first, SdfShape second, Float extent, int* hits, int* different, int* apart)
        {
            RNG rng = new RNG(83);
            *hits = 0;
            *different = 0;
            *apart = 0;
            for (int i = 0; i < 40000; ++i)
            {
                Vector3f from = Normalize(new Vector3f((Float)(2 * rng.Uniform<Float>() - 1), (Float)(2 * rng.Uniform<Float>() - 1), (Float)(2 * rng.Uniform<Float>() - 1)));
                Point3f target = new Point3f((Float)(extent * (2 * rng.Uniform<Float>() - 1)), (Float)(extent * (2 * rng.Uniform<Float>() - 1)),
                                             (Float)(extent * (2 * rng.Uniform<Float>() - 1)));
                Point3f o = new Point3f(5 * from.x, 5 * from.y, 5 * from.z);
                Ray ray = new Ray(o, Normalize(target - o));
                pstd.optional<ShapeIntersection> ha = first.Intersect(ray), hb = second.Intersect(ray);
                if (ha.has_value() != hb.has_value())
                {
                    ++*different;
                }
                else if (ha.has_value())
                {
                    ++*hits;
                    *apart += SdfTesting.HitsApart(ha.value(), hb.value(), ray.d, 1e-5f) ? 1 : 0;
                }
            }
        }

        // The fields of the cells cut down level by level against every cell from the whole field: the same hits, and (not a
        // check) what each takes to set up
        [TEST("SdfDda", "BlocksOfCells")]
        public static void SdfDda_BlocksOfCells()
        {
            int[] counts = { 200, 1500 };
            foreach (int count in counts)
            {
                for (int smooth = 0; smooth < (count > 1000 ? 1 : 2); ++smooth)
                {
                    RNG rng = new RNG(85);
                    System.Text.StringBuilder chain = new System.Text.StringBuilder();
                    string field = "";
                    for (int i = 0; i < count; ++i)
                    {
                        Float angle = 2 * Pi * i / count, turns = 7 * angle;
                        Float x = (1.0f + 0.25f * std.cos(turns)) * std.cos(angle), y = 0.25f * std.sin(turns), z = (1.0f + 0.25f * std.cos(turns)) * std.sin(angle);
                        string part = "translate(" + (i % 3 == 0 ? "torus(0.05, 0.015)" : "sphere(" + (0.02f + 0.03f * rng.Uniform<Float>()).ToString("F3") + ")") + ", " +
                                      x.ToString("F3") + ", " + y.ToString("F3") + ", " + z.ToString("F3") + ")";
                        field = i == 0 ? part : (smooth == 1 ? "smoothunion(" + field + ", " + part + ", 0.02)" : "union(" + field + ", " + part + ")");
                    }
                    SdfNode compiled = SdfCompiledNode.Compile(SdfParser.Parse(field, new SdfParseContext()));
                    Point3f lower = new Point3f(-1.4f, -0.4f, -1.4f), upper = new Point3f(1.4f, 0.4f, 1.4f);
                    SdfShapeOptions flat = new SdfShapeOptions();
                    flat.ddaResolution = 64;
                    flat.prune = true;
                    flat.pruneHierarchy = false;
                    SdfShapeOptions blocks = new SdfShapeOptions();
                    blocks.ddaResolution = 64;
                    blocks.prune = true;
                    System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                    SdfShape first = new SdfShape(new Transform(), new Transform(), false, compiled, lower, upper, flat);
                    Float flatSeconds = (Float)watch.Elapsed.TotalSeconds;
                    watch.Restart();
                    SdfShape second = new SdfShape(new Transform(), new Transform(), false, compiled, lower, upper, blocks);
                    Float blockSeconds = (Float)watch.Elapsed.TotalSeconds;
                    int apart;
                    int different;
                    int hits;
                    CompareShapes(first, second, 1.2f, &hits, &different, &apart);
                    SdfShapeOptions walkedFlat = new SdfShapeOptions(), walkedBlocks = new SdfShapeOptions();
                    walkedFlat.ddaResolution = walkedBlocks.ddaResolution = 64;
                    walkedFlat.prune = walkedBlocks.prune = true;
                    walkedFlat.pruneCompile = walkedBlocks.pruneCompile = false;
                    walkedFlat.pruneHierarchy = false;
                    watch.Restart();
                    new SdfShape(new Transform(), new Transform(), false, compiled, lower, upper, walkedFlat);
                    Float flatCut = (Float)watch.Elapsed.TotalSeconds;
                    watch.Restart();
                    new SdfShape(new Transform(), new Transform(), false, compiled, lower, upper, walkedBlocks);
                    Console.WriteLine("  of which finding and cutting down the cells, without compiling: {0:F2} s from the whole field, {1:F2} s level by level", flatCut, (Float)watch.Elapsed.TotalSeconds);
                    Console.WriteLine("{0} parts in a {1}: cells set up in {2:F2} s from the whole field ({3} fields), {4:F2} s level by level ({5} fields); {6} hits, {7} hit by one only, {8} apart",
                                      count, smooth == 1 ? "blend" : "union", flatSeconds, first.PrunedFields(), blockSeconds, second.PrunedFields(), hits, different, apart);
                    CHECK_GT(hits, 500);
                    CHECK_EQ(different, 0);
                    CHECK_EQ(apart, 0);
                }
            }
        }

        // The list of triangles of a region has the values of the whole mesh in it, and a mesh with lists for its cells is hit
        // like the mesh without
        [TEST("SdfDda", "TrianglesOfCells")]
        public static void SdfDda_TrianglesOfCells()
        {
            // A knotted tube: a torus knot swept by a circle
            int around = 240, across = 12;
            Vector3f[] vertices = new Vector3f[around * across];
            int[] indices = new int[around * across * 6];
            for (int i = 0; i < around; ++i)
            {
                Float t = 2 * Pi * i / around, h = 1e-4f;
                Vector3f center = Knot(t), tangent = SafeNormalize(Knot(t + h) - Knot(t - h));
                Vector3f side = SafeNormalize(Cross(tangent, new Vector3f(0, 1, 0))), up = Cross(side, tangent);
                for (int j = 0; j < across; ++j)
                {
                    Float a = 2 * Pi * j / across;
                    vertices[i * across + j] = center + side * (0.12f * std.cos(a)) + up * (0.12f * std.sin(a));
                    int i1 = (i + 1) % around, j1 = (j + 1) % across, at = 6 * (i * across + j);
                    // (counter clockwise seen from outside: the winding number is then 1 inside the tube)
                    indices[at] = i * across + j;
                    indices[at + 1] = i1 * across + j1;
                    indices[at + 2] = i * across + j1;
                    indices[at + 3] = i * across + j;
                    indices[at + 4] = i1 * across + j;
                    indices[at + 5] = i1 * across + j1;
                }
            }
            SdfMeshSign[] signs = { SdfMeshSign.Pseudonormal, SdfMeshSign.Winding };
            foreach (SdfMeshSign sign in signs)
            {
                SdfMeshDistance mesh = new SdfMeshDistance(vertices, indices, sign);
                RNG rng = new RNG(87);
                int lists = 0, wrong = 0, triedPoints = 0;
                for (int i = 0; i < 3000; ++i)
                {
                    Vector3f center = new Vector3f(1.2f * (2 * rng.Uniform<Float>() - 1), 0.5f * (2 * rng.Uniform<Float>() - 1), 1.2f * (2 * rng.Uniform<Float>() - 1));
                    Float radius = 0.01f + 0.05f * rng.Uniform<Float>();
                    SdfNode part = mesh.Prune(center, radius, out Float least, out Float most);
                    // A smaller ball inside it, from the list
                    Vector3f inner = center + new Vector3f(0.3f * radius, -0.2f * radius, 0.1f * radius);
                    SdfNode smaller = part.Prune(inner, 0.5f * radius, out Float innerLeast, out Float innerMost);
                    lists += part is SdfMeshPart ? 1 : 0;
                    for (int k = 0; k < 20; ++k)
                    {
                        Vector3f offset = new Vector3f(2 * rng.Uniform<Float>() - 1, 2 * rng.Uniform<Float>() - 1, 2 * rng.Uniform<Float>() - 1);
                        if (Length(offset) > 1)
                        {
                            continue;
                        }
                        Vector3f p = center + offset * radius, q = inner + offset * (0.5f * radius);
                        Float expected = mesh.Evaluate(p), value = part.Evaluate(p);
                        ++triedPoints;
                        wrong += std.abs(value - expected) > 1e-5f || expected < least - 1e-5f || expected > most + 1e-5f ? 1 : 0;
                        wrong += std.abs(smaller.Evaluate(q) - mesh.Evaluate(q)) > 1e-5f ? 1 : 0;
                    }
                }
                Point3f lower = new Point3f(-1.3f, -0.6f, -1.3f), upper = new Point3f(1.3f, 0.6f, 1.3f);
                SdfShapeOptions cells = new SdfShapeOptions();
                cells.ddaResolution = 64;
                cells.prune = true;
                SdfShape first = new SdfShape(new Transform(), new Transform(), false, mesh, lower, upper, new SdfShapeOptions());
                SdfShape second = new SdfShape(new Transform(), new Transform(), false, mesh, lower, upper, cells);
                int apart;
                int different;
                int hits;
                CompareShapes(first, second, 1.1f, &hits, &different, &apart);
                Console.WriteLine("mesh of {0} triangles, sign by {1}: {2} of 3000 balls got a list, {3} of {4} values wrong; {5} fields of cells; {6} hits, {7} hit by one only, {8} apart",
                                  indices.Length / 3, sign, lists, wrong, triedPoints, second.PrunedFields(), hits, different, apart);
                CHECK_GT(lists, 1000);
                CHECK_EQ(wrong, 0);
                CHECK_GT(hits, 500);
                CHECK_EQ(different, 0);
                CHECK_EQ(apart, 0);
            }
        }

        private static Vector3f Knot(Float t)
        {
            Float r = 0.8f + 0.3f * std.cos(3 * t);
            return new Vector3f(r * std.cos(2 * t), 0.3f * std.sin(3 * t), r * std.sin(2 * t));
        }

        [TEST("SdfDda", "SameHits")]
        public static void SdfDda_SameHits()
        {
            Compare("subtract(cylinder(0.5, 0.6), translate(cylinder(0.42, 0.6), 0, 0.1, 0))", new Point3f(-0.52f, -0.62f, -0.52f), new Point3f(0.52f, 0.62f, 0.52f));
            Compare("smoothunion(sphere(0.5), translate(torus(0.5, 0.15), 0.3, 0.2, 0), 0.15)", new Point3f(-0.6f, -0.6f, -0.7f), new Point3f(1.0f, 0.6f, 0.7f));
            Compare("twist(box(0.4, 0.5, 0.2, 0.05), 1.2)", new Point3f(-0.6f, -0.6f, -0.6f), new Point3f(0.6f, 0.6f, 0.6f));
        }
    }
}
