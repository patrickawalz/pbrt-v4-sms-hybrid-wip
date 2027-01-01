// Tests of the native (u, v) of the sheets and the curve tubes

using System;
using testing;

namespace pbrt
{
    public static unsafe class SdfUvTests
    {
        private static Float WrapDifference(Float a, Float b)
        {
            Float d = a - b;
            return std.abs(d - std.rint(d));
        }

        [TEST("SdfUv", "Sheets")]
        public static void SdfUv_Sheets()
        {
            // A point of each sheet at a known (u, v), moved a little off it along no particular direction: the native (u, v) is
            // that of the point of the sheet (within the spacing of the mesh for the meshed sheets)
            Float radius = 0.8f, halfWidth = 0.32f, neck = 0.45f, halfHeight = 0.7f;
            SdfNode moebius = SdfSurfaces.Moebius(radius, halfWidth, 0.03f);
            SdfNode catenoid = SdfSurfaces.Catenoid(neck, halfHeight, 0.03f);
            SdfNode helicoid = SdfSurfaces.Helicoid(0.9f, 0.2f, 1.5f, 0.03f);
            SdfNode klein = SdfSurfaces.Klein(0.9f, 0.04f);
            RNG rng = new RNG(11);
            Float worst = 0;
            for (int i = 0; i < 400; ++i)
            {
                Float u = 0.03f + 0.94f * rng.Uniform<Float>(), v = 0.1f + 0.8f * rng.Uniform<Float>();
                Float angle = 2 * Pi * u, s = (2 * v - 1);
                Float ring = radius + halfWidth * s * std.cos(angle / 2);
                Vector3f onMoebius = new Vector3f(ring * std.cos(angle), halfWidth * s * std.sin(angle / 2), ring * std.sin(angle));
                CHECK(moebius.NativeUv(onMoebius, out Float mu, out Float mv));
                worst = std.max(worst, std.max(WrapDifference(mu, u), std.abs(mv - v)));
                Float y = -halfHeight + 2 * halfHeight * v, rho = neck * std.cosh(y / neck);
                Vector3f onCatenoid = new Vector3f(rho * std.cos(angle), y, rho * std.sin(angle));
                CHECK(catenoid.NativeUv(onCatenoid, out Float cu, out Float cv));
                worst = std.max(worst, std.max(WrapDifference(cu, u), std.abs(cv - v)));
                Float hu = (u * 2 - 1) * Pi * 1.5f, hv = 0.9f * s;
                Vector3f onHelicoid = new Vector3f(hv * std.cos(hu), 0.2f * hu, hv * std.sin(hu));
                CHECK(helicoid.NativeUv(onHelicoid, out Float hU, out Float hV));
                worst = std.max(worst, std.max(WrapDifference(hU, u), std.abs(hV - v)));
            }
            foreach (string diniMode in new string[] { "search", "exact" })
            {
                SdfNode dini = SdfSurfaces.Dini(0.7f, 0.2f, 2, 0.03f, diniMode);
                Float diniWorst = 0;
                for (int i = 0; i < 3000; ++i)
                {
                    Float u = 0.05f + 0.9f * rng.Uniform<Float>(), v = 0.1f + 0.8f * rng.Uniform<Float>();
                    Float angle = 2 * Pi * 2 * u, profile = 0.08f + (2.0f - 0.08f) * v;
                    Vector3f onDini = new Vector3f(0.7f * std.cos(angle) * std.sin(profile), 0.7f * (std.cos(profile) + std.log(std.tan(profile / 2))) + 0.2f * angle, 0.7f * std.sin(angle) * std.sin(profile));
                    CHECK(dini.NativeUv(onDini, out Float du, out Float dv));
                    // (the surface crosses itself, so a point can be reached by two (u, v): the check is that the (u, v) given is a point of
                    // the surface that is the point)
                    Float gotAngle = 2 * Pi * 2 * du, gotProfile = 0.08f + (2.0f - 0.08f) * dv;
                    Vector3f got = new Vector3f(0.7f * std.cos(gotAngle) * std.sin(gotProfile), 0.7f * (std.cos(gotProfile) + std.log(std.tan(gotProfile / 2))) + 0.2f * gotAngle, 0.7f * std.sin(gotAngle) * std.sin(gotProfile));
                    diniWorst = std.max(diniWorst, Length(got - onDini));
                }
                Console.WriteLine("worst distance of the native (u, v) point of dini ({0}) from the point: {1}", diniMode, diniWorst);
                // (the exact mode keeps the mesh's parameters where its descent does not improve on them, at the cusp: the chords of the mesh)
            CHECK_LE(diniWorst, diniMode == "exact" ? 1e-4f : 1e-6f);
            }
            Console.WriteLine("worst native (u, v) error of the sheets: {0}", worst);
            CHECK_LE(worst, 1e-5f);
            // The meshed sheet: the nearest point of the mesh is within the spacing of the grid
            Float kleinWorst = 0;
            for (int i = 0; i < 200; ++i)
            {
                Float u = 0.05f + 0.9f * rng.Uniform<Float>(), v = 0.05f + 0.9f * rng.Uniform<Float>();
                Float a = 2 * Pi * u, b = 2 * Pi * v;
                Float ring = 0.9f + std.cos(a / 2) * std.sin(b) - std.sin(a / 2) * std.sin(2 * b);
                Vector3f point = new Vector3f(ring * std.cos(a), std.sin(a / 2) * std.sin(b) + std.cos(a / 2) * std.sin(2 * b), ring * std.sin(a));
                CHECK(klein.NativeUv(point, out Float ku, out Float kv));
                // (the bottle crosses itself, so the nearest point may be on the other pass: count only where it is the same point)
                Vector3f found = new Vector3f(0, 0, 0);
                Float fa = 2 * Pi * ku, fb = 2 * Pi * kv;
                Float fring = 0.9f + std.cos(fa / 2) * std.sin(fb) - std.sin(fa / 2) * std.sin(2 * fb);
                found = new Vector3f(fring * std.cos(fa), std.sin(fa / 2) * std.sin(fb) + std.cos(fa / 2) * std.sin(2 * fb), fring * std.sin(fa));
                kleinWorst = std.max(kleinWorst, Length(found - point));
            }
            Console.WriteLine("worst distance of the native (u, v) point of klein from the point: {0}", kleinWorst);
            CHECK_LE(kleinWorst, 0.02f);
        }

        [TEST("SdfUv", "Tubes")]
        public static void SdfUv_Tubes()
        {
            SdfNode knot = SdfSurfaces.TorusKnot(2, 3, 0.62f, 0.3f, 0.13f);
            RNG rng = new RNG(13);
            Float worst = 0;
            for (int i = 0; i < 300; ++i)
            {
                Float t = 2 * Pi * rng.Uniform<Float>();
                Float ring = 0.62f + 0.3f * std.cos(3 * t);
                Vector3f onCurve = new Vector3f(ring * std.cos(2 * t), -0.3f * std.sin(3 * t), ring * std.sin(2 * t));
                CHECK(knot.NativeUv(onCurve + new Vector3f(0.01f, 0.005f, -0.004f), out Float u, out Float v));
                worst = std.max(worst, WrapDifference(u, t / (2 * Pi)));
                CHECK(v >= 0 && v <= 1);
            }
            Console.WriteLine("worst native u error of the torus knot: {0}", worst);
            CHECK_LE(worst, 4e-3f);  // (the offset has a part along the curve, which moves the nearest point by about that over the speed)
        }
    
        [TEST("SdfUv", "DiniFarBound")]
        public static void SdfUv_DiniFarBound()
        {
            SdfNode dini = SdfSurfaces.Dini(0.7f, 0.2f, 2, 0.03f, "search");
            dini.Bounds(out Vector3f lower, out Vector3f upper, out bool grows);
            RNG rng = new RNG(5);
            Vector3f[] points = new Vector3f[4000];
            for (int i = 0; i < points.Length; ++i)
            {
                points[i] = new Vector3f(lower.x + (upper.x - lower.x) * rng.Uniform<Float>(), lower.y + (upper.y - lower.y) * rng.Uniform<Float>(), lower.z + (upper.z - lower.z) * rng.Uniform<Float>());
            }
            Float[] exact = new Float[points.Length], bounded = new Float[points.Length];
            SdfDini.UseFarBound = false;
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < points.Length; ++i)
            {
                exact[i] = dini.Evaluate(points[i]);
            }
            Float exactMicroseconds = (Float)watch.Elapsed.TotalMilliseconds * 1000 / points.Length;
            SdfDini.UseFarBound = true;
            watch.Restart();
            for (int i = 0; i < points.Length; ++i)
            {
                bounded[i] = dini.Evaluate(points[i]);
            }
            Float boundedMicroseconds = (Float)watch.Elapsed.TotalMilliseconds * 1000 / points.Length;
            Float worstAbove = 0, worstBelow = 0;
            int far = 0;
            for (int i = 0; i < points.Length; ++i)
            {
                worstAbove = std.max(worstAbove, bounded[i] - exact[i]);
                worstBelow = std.max(worstBelow, exact[i] - bounded[i]);
                far += exact[i] - bounded[i] > 1e-5f ? 1 : 0;
            }
            Console.WriteLine("dini far bound: {0} of 4000 points in the box use it, above the exact value by {1}, below it by {2}; {3} microseconds per value against {4} exact",
                              far, worstAbove, worstBelow, boundedMicroseconds, exactMicroseconds);
            CHECK_LE(worstAbove, 1e-5f);
            CHECK_LE(worstBelow, 0.2f);
        }

        [TEST("SdfUv", "DistanceGrid")]
        public static void SdfUv_DistanceGrid()
        {
            // Far from a meshed sheet the field is the lower bound of the grid: never above the distance to the triangles, within
            // two half diagonals of a cell of it, and the same as it near the sheet
            foreach (string sheet in new string[] { "klein(0.9, 0.04)", "dini(0.7, 0.2, 2, 0.03)", "seashell(0.38, 0.03)", "roman(1.6, 0.03)" })
            {
                SdfNode field = SdfParser.Parse(sheet, new SdfParseContext());
                CHECK(field.Bounds(out Vector3f lower, out Vector3f upper, out bool grows));
                Float halfDiagonal = 0.5f * Length(upper - lower) / 64;
                RNG rng = new RNG(17);
                Float worstAbove = 0, worstBelow = 0;
                int near = 0;
                for (int i = 0; i < 3000; ++i)
                {
                    Vector3f p = new Vector3f(lower.x + (upper.x - lower.x) * rng.Uniform<Float>(), lower.y + (upper.y - lower.y) * rng.Uniform<Float>(),
                                                lower.z + (upper.z - lower.z) * rng.Uniform<Float>());
                    SdfParametricSurface.UseDistanceGrid = true;
                    Float with = field.Evaluate(p);
                    SdfParametricSurface.UseDistanceGrid = false;
                    Float without = field.Evaluate(p);
                    SdfParametricSurface.UseDistanceGrid = true;
                    worstAbove = std.max(worstAbove, with - without);
                    worstBelow = std.max(worstBelow, without - with);
                    if (without < 4 * halfDiagonal)
                    {
                        ++near;
                        CHECK_LE(std.abs(with - without), 1e-5f);
                    }
                }
                Console.WriteLine("{0}: grid above by {1}, below by {2} (two half diagonals {3}), {4} near points exact", sheet, worstAbove, worstBelow, 2 * halfDiagonal, near);
                CHECK_LE(worstAbove, 1e-5f);
                CHECK_LE(worstBelow, 2 * halfDiagonal + 1e-5f);
            }
        }
    
        [TEST("SdfUv", "Solids")]
        public static void SdfUv_Solids()
        {
            // Every shape with a native (u, v) gives one from 0 to 1 (v of the infinite shapes and the outline excepted) anywhere
            string[] shapes = { "sphere(0.7)", "ellipsoid(0.7, 0.4, 0.5)", "torus(0.6, 0.2)", "cappedtorus(60, 0.6, 0.15)", "link(0.3, 0.4, 0.1)",
                                "torusnorm(0.6, 0.2, 4, 4)", "cylinder(0.5, 0.4)", "roundedcylinder(0.5, 0.1, 0.4)", "cappedcone(0.5, 0.6, 0.3)",
                                "cone(0.5, 0.9)", "roundcone(0.3, 0.15, 0.7)", "capsule(-0.3, -0.2, 0, 0.3, 0.4, 0.2, 0.2)", "cutsphere(0.7, 0.2)",
                                "cuthollowsphere(0.7, 0.2, 0.05)", "supershape(6, 1, 1, 1, 3, 1, 1, 1, 0.6)",
                                "extrude(circle(0.4), 0.3)", "extrude(path(\"M -0.8 0 Q 0 1.6 0.8 0 Z\"), 0.2)", "revolve(translate2(circle(0.15), 0.4, 0))",
                                "twist(torus(0.6, 0.2), 1)", "taper(cylinder(0.5, 0.4), 0.3)", "scale(torus(0.6, 0.2), 1, 2, 1)",
                                "translate(sphere(0.5), 0.2, 0.1, 0)" };
            RNG rng = new RNG(23);
            foreach (string shape in shapes)
            {
                SdfNode field = SdfWarpsTests.Parse(shape);
                bool supported = true;
                for (int i = 0; i < 400; ++i)
                {
                    Vector3f p = SdfWarpsTests.Random(ref rng, 1.0f);
                    if (!field.NativeUv(p, out Float u, out Float v))
                    {
                        supported = false;
                        break;
                    }
                    CHECK(u >= 0 && u <= 1);
                    CHECK(v >= 0 && v <= 1);
                }
                Console.WriteLine("{0}: native uv {1}", shape, supported ? "yes" : "NO");
                CHECK(supported);
            }
            // The torus: a point at (u, v) is given back as (u, v)
            SdfNode torus = SdfWarpsTests.Parse("torus(0.6, 0.2)");
            Float worst = 0;
            for (int i = 0; i < 300; ++i)
            {
                Float u = rng.Uniform<Float>(), v = rng.Uniform<Float>();
                Float a = 2 * Pi * u, b = 2 * Pi * v, ring = 0.6f + 0.2f * std.cos(b);
                CHECK(torus.NativeUv(new Vector3f(ring * std.cos(a), 0.2f * std.sin(b), ring * std.sin(a)), out Float gu, out Float gv));
                worst = std.max(worst, std.max(WrapDifference(gu, u), WrapDifference(gv, v)));
            }
            Console.WriteLine("worst error of the native (u, v) of the torus: {0}", worst);
            CHECK_LE(worst, 1e-4f);
            // The supershape (u is the longitude about z, v the latitude) and the cylinder (v runs from one cap's center to the other's)
            SdfNode supershape = SdfWarpsTests.Parse("supershape(6, 1, 1, 1, 3, 1, 1, 1, 0.6)");
            CHECK(supershape.NativeUv(new Vector3f(0.1f, 0, 0), out Float su, out Float sv));
            CHECK_LE(std.abs(su - 0.5f), 1e-5f);
            CHECK_LE(std.abs(sv - 0.5f), 1e-5f);
            SdfNode cylinder = SdfWarpsTests.Parse("cylinder(0.5, 0.4)");
            CHECK(cylinder.NativeUv(new Vector3f(0.5f, -0.4f, 0), out Float cu, out Float cv));
            CHECK_LE(std.abs(cv - 0.5f / 1.8f), 1e-5f);
            CHECK(cylinder.NativeUv(new Vector3f(0.5f, 0.4f, 0), out cu, out cv));
            CHECK_LE(std.abs(cv - 1.3f / 1.8f), 1e-5f);
        }
    }
}
