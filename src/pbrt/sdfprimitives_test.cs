// (not in pbrt-v4) sdfprimitives_test.cs

using System;
using testing;

namespace pbrt
{
    public static unsafe class SdfPrimitiveTests
    {
        // An exact distance has a gradient of length 1, and the point p - f(p) grad f(p) is on the surface (the closest point):
        // both are checked at random points, with a few of them allowed to fail where the gradient jumps (the medial axis, the
        // edges). `inside` is a point of the solid, which has to be negative.
        private const int Points = 20000;

        // What the difference gradient (SdfNode.Gradient, a central difference over DifferenceStep) is good for where Float is float:
        // the rounding of the two values over the step is some 1e-4 of the gradient
        private static readonly Float LandingTolerance = sizeof(Float) == sizeof(float) ? 1e-3f : 1e-4f;
        private static readonly Float DifferenceTolerance = sizeof(Float) == sizeof(float) ? 1e-3f : 1e-4f;
        // (a distance found by iteration, as that to a curve, has its own rounding over the step on top)
        private static readonly Float SlopeTolerance = sizeof(Float) == sizeof(float) ? 3e-3f : 1e-3f;
        // The share of the points whose difference straddles a crease of the field grows with the step: one in DifferentShare is let through
        private static readonly int DifferentShare = sizeof(Float) == sizeof(float) ? 100 : 200;
        // How close to zero the field of a point walked to the surface has to be
        private static readonly Float OnSurface = sizeof(Float) == sizeof(float) ? 2e-6f : (Float)1e-9;

        private static void CheckExact(string expression, Vector3f inside, Float extent)
        {
            CheckSide(expression, inside, extent, 0);
        }

        // side: -1 looks only at the points inside the solid, 1 only at those outside, 0 at all of them
        private static void CheckSide(string expression, Vector3f inside, Float extent, int side)
        {
            Measure(expression, inside, extent, side, out int tested, out int slopes, out int landings, out int tooFar);
            if (slopes > tested / 25 || landings > tested / 100 || tooFar > 0)
            {
                Console.WriteLine("{0} (side {5}): {1} of {2} points with a slope that is not 1, {3} that do not land on the surface, {4} farther than a point of the surface",
                                  expression, slopes, tested, landings, tooFar, side);
            }
            if (tested <= 150)
            {
                Console.WriteLine("{0} (side {1}): only {2} points tested", expression, side, tested);
            }
            CHECK_GT(tested, 150);
            CHECK_LE(slopes, tested / 25);
            CHECK_LE(landings, tested / 100);
            CHECK_EQ(tooFar, 0);
        }

        private static bool Fails(string expression, Vector3f inside, Float extent, int side)
        {
            Measure(expression, inside, extent, side, out int tested, out int slopes, out int landings, out int tooFar);
            return slopes > tested / 25 || landings > tested / 100 || tooFar > 0;
        }

        // The sides that a field claims to be exact on are exact
        private static void CheckClaims(string expression, Vector3f inside, Float extent, bool exactInside, bool exactOutside)
        {
            SdfNode field = SdfParser.Parse(expression, new SdfParseContext());
            CHECK_EQ(field.IsExactInside(), exactInside);
            CHECK_EQ(field.IsExactOutside(), exactOutside);
            if (exactInside)
            {
                CheckSide(expression, inside, extent, -1);
            }
            if (exactOutside)
            {
                CheckSide(expression, inside, extent, 1);
            }
        }

        private static void Measure(string expression, Vector3f inside, Float extent, out int slopes, out int landings, out int tooFar)
        {
            Measure(expression, inside, extent, 0, out int tested, out slopes, out landings, out tooFar);
        }

        private static void Measure(string expression, Vector3f inside, Float extent, int side, out int tested, out int slopes,
                                    out int landings, out int tooFar)
        {
            System.Collections.Generic.List<Vector3f> cloud = new System.Collections.Generic.List<Vector3f>();
            SdfParseContext context = new SdfParseContext();
            context.domainRadius = extent * std.sqrt(3f);
            SdfNode field = SdfParser.Parse(expression, context);
            CHECK_LT(field.Evaluate(inside), 0);
            CHECK_GT(field.Evaluate(new Vector3f(3 * extent, 2.7f * extent, -3.3f * extent)), 0);
            RNG rng = new RNG(11);
            int count = Points;
            tested = 0;
            slopes = 0;
            landings = 0;
            for (int i = 0; i < count; ++i)
            {
                Vector3f p = new Vector3f(extent * (2 * rng.Uniform<Float>() - 1), extent * (2 * rng.Uniform<Float>() - 1),
                                            extent * (2 * rng.Uniform<Float>() - 1));
                Float value = field.Evaluate(p);
                bool counted = side == 0 || (side < 0) == (value < 0);
                tested += counted ? 1 : 0;
                Vector3f gradient = field.Gradient(p, SdfNode.DifferenceStep);
                Float slope = Length(gradient);
                if (std.abs(slope - 1) > SlopeTolerance)
                {
                    slopes += counted ? 1 : 0;
                    continue;
                }
                Vector3f landed = p - gradient * (value / (slope * slope));
                if (std.abs(field.Evaluate(landed)) > LandingTolerance * std.max(1.0f, std.abs(value)))
                {
                    landings += counted ? 1 : 0;
                }
                else
                {
                    cloud.Add(landed);
                }
            }

            // The distance is never more than the distance to a point of the surface: against the points that landed on it
            tooFar = 0;
            for (int i = 0; i < 4000; ++i)
            {
                Vector3f p = new Vector3f(extent * (2 * rng.Uniform<Float>() - 1), extent * (2 * rng.Uniform<Float>() - 1),
                                            extent * (2 * rng.Uniform<Float>() - 1));
                Float signed = field.Evaluate(p);
                if (side != 0 && (side < 0) != (signed < 0))
                {
                    continue;
                }
                Float value = std.abs(signed), nearest = Float.PositiveInfinity;
                foreach (Vector3f point in cloud)
                {
                    nearest = std.min(nearest, Length(p - point));
                }
                if (value > nearest + 1e-3f)
                {
                    ++tooFar;
                }
            }
        }

        // The check tells a bound from an exact distance: the ellipsoid (a first-order estimate) and a smooth union fail it
        [TEST("SdfPrimitives", "CheckSeesABound")]
        public static void SdfPrimitives_CheckSeesABound()
        {
            Measure("ellipsoid(0.8, 0.3, 0.5)", new Vector3f(0, 0, 0), 1.2f, out int slopes, out int landings, out int tooFar);
            CHECK_GT(slopes, Points / 25);
            Measure("smoothunion(sphere(0.5), translate(sphere(0.4), 0.6, 0, 0), 0.3)", new Vector3f(0, 0, 0), 1.2f, out slopes, out landings, out tooFar);
            CHECK_GT(slopes + landings, Points / 100);
        }

        // The exact-inside and exact-outside flags: every side that a field claims is exact, and the sides that the minimum and
        // the maximum are known to get wrong are not claimed (and are seen to be wrong)
        [TEST("SdfPrimitives", "ExactSides")]
        public static void SdfPrimitives_ExactSides()
        {
            Vector3f origin = new Vector3f(0, 0, 0);
            CheckClaims("sphere(0.6)", origin, 1.2f, true, true);
            CheckClaims("box(0.6, 0.4, 0.5, 0.1)", origin, 1.2f, true, true);
            CheckClaims("torus(0.6, 0.2)", new Vector3f(0.6f, 0, 0), 1.2f, true, true);
            CheckClaims("cylinder(0.4, 0.5)", origin, 1.2f, true, true);
            CheckClaims("capsule(-0.4,0,0, 0.4,0.2,0, 0.2)", origin, 1.2f, true, true);
            CheckClaims("cone(0.5, 0.8)", new Vector3f(0, 0.3f, 0), 1.2f, true, true);
            CheckClaims("octahedron(0.7)", origin, 1.2f, true, true);
            CheckClaims("ellipsoid(0.8, 0.3, 0.5)", origin, 1.2f, false, false);

            string two = "sphere(0.5), translate(sphere(0.5), 0.5, 0, 0)";
            CheckClaims("union(" + two + ")", origin, 1.2f, false, true);
            CHECK(Fails("union(" + two + ")", origin, 1.2f, -1));
            CheckClaims("intersect(" + two + ")", new Vector3f(0.25f, 0, 0), 1.2f, true, false);
            CHECK(Fails("intersect(" + two + ")", new Vector3f(0.25f, 0, 0), 1.2f, 1));
            CheckClaims("subtract(box(0.6, 0.6, 0.6), translate(sphere(0.5), 0.6, 0.6, 0))", origin, 1.2f, true, false);
            CHECK(Fails("subtract(box(0.6, 0.6, 0.6), translate(sphere(0.5), 0.6, 0.6, 0))", origin, 1.2f, 1));

            CheckClaims("offset(box(0.5, 0.4, 0.3), 0.1)", origin, 1.2f, false, true);
            CheckClaims("offset(box(0.5, 0.4, 0.3), -0.1)", origin, 1.2f, true, false);
            CheckClaims("shell(sphere(0.6), 0.1)", new Vector3f(0.6f, 0, 0), 1.2f, false, true);
            CheckClaims("rotate(box(0.5, 0.4, 0.3), 20, 30, 40)", origin, 1.2f, true, true);
            CheckClaims("translate(scale(box(0.5, 0.4, 0.3), 1.5), 0.1, 0, 0)", origin, 1.2f, true, true);
            CheckClaims("scale(box(0.5, 0.4, 0.3), 1, 2, 1)", origin, 1.2f, false, false);
            CheckClaims("label(union(" + two + "), 1)", origin, 1.2f, false, true);
            CheckClaims("smoothunion(" + two + ", 0.2)", origin, 1.2f, false, false);
        }

        // The closed-form gradient is the central difference, but for the few points next to a crease
        private static void CheckGradient(string expression, Float extent)
        {
            SdfParseContext context = new SdfParseContext();
            context.domainRadius = extent * std.sqrt(3f);
            SdfNode field = SdfParser.Parse(expression, context);
            RNG rng = new RNG(5);
            int different = 0;
            Float worst = 0;
            for (int i = 0; i < Points; ++i)
            {
                Vector3f p = new Vector3f(extent * (2 * rng.Uniform<Float>() - 1), extent * (2 * rng.Uniform<Float>() - 1),
                                            extent * (2 * rng.Uniform<Float>() - 1));
                Float error = Length(field.AnalyticGradient(p, SdfNode.DifferenceStep) - field.Gradient(p, SdfNode.DifferenceStep));
                if (error > DifferenceTolerance)
                {
                    ++different;
                    worst = std.max(worst, error);
                }
            }
            if (different > Points / DifferentShare)
            {
                Console.WriteLine("{0}: the gradient differs at {1} of {2} points (by up to {3})", expression, different, Points, worst);
            }
            CHECK_LE(different, Points / DifferentShare);
        }

        [TEST("SdfPrimitives", "AnalyticGradients")]
        public static void SdfPrimitives_AnalyticGradients()
        {
            string two = "box(0.5, 0.3, 0.4, 0.05), translate(torus(0.4, 0.15), 0.3, 0.2, 0)";
            CheckGradient("sphere(0.6)", 1.2f);
            CheckGradient("box(0.6, 0.4, 0.5)", 1.2f);
            CheckGradient("box(0.6, 0.4, 0.5, 0.1)", 1.2f);
            CheckGradient("torus(0.6, 0.2)", 1.2f);
            CheckGradient("cylinder(0.4, 0.5)", 1.2f);
            CheckGradient("capsule(-0.4,0,0, 0.4,0.2,0, 0.2)", 1.2f);
            CheckGradient("plane(0.3, 1, 0.2, 0.1)", 1.2f);
            CheckGradient("ellipsoid(0.8, 0.3, 0.5)", 1.2f);
            CheckGradient("octahedron(0.7)", 1.2f);
            CheckGradient("link(0.3, 0.4, 0.1)", 1.2f);
            CheckGradient("roundedcylinder(0.5, 0.1, 0.4)", 1.2f);
            CheckGradient("cappedcone(0.5, 0.6, 0.2)", 1.2f);
            CheckGradient("cappedcone(0.5, 0.2, 0.6)", 1.2f);
            CheckGradient("roundcone(0.4, 0.15, 0.6)", 1.2f);
            CheckGradient("infinitecylinder(0.4)", 1.2f);
            CheckGradient("union(" + two + ")", 1.2f);
            CheckGradient("intersect(" + two + ")", 1.2f);
            CheckGradient("subtract(" + two + ")", 1.2f);
            CheckGradient("smoothunion(" + two + ", 0.2)", 1.2f);
            CheckGradient("smoothunion(" + two + ", 0.2, \"cubic\")", 1.2f);
            CheckGradient("smoothunion(" + two + ", 0.2, \"exp\")", 1.2f);
            CheckGradient("smoothintersect(" + two + ", 0.2)", 1.2f);
            CheckGradient("smoothsubtract(" + two + ", 0.2)", 1.2f);
            CheckGradient("smoothsubtract(" + two + ", 0.2, \"exp\")", 1.2f);
            CheckGradient("offset(box(0.5, 0.3, 0.4), 0.1)", 1.2f);
            CheckGradient("shell(torus(0.5, 0.3), 0.1)", 1.2f);
            CheckGradient("rotate(translate(box(0.5, 0.3, 0.4), 0.1, 0.2, -0.1), 20, 30, 40)", 1.2f);
            CheckGradient("scale(torus(0.4, 0.15), 1.5)", 1.2f);
            CheckGradient("scale(torus(0.4, 0.15), 1, 2, 1.5)", 1.2f);
            CheckGradient("twist(box(0.5, 0.3, 0.4), 1.5)", 1.2f);
            CheckGradient("bend(box(0.6, 0.2, 0.3), 0.8)", 1.2f);
            CheckGradient("repeat(sphere(0.2), 0.6, 0.6, 0.6)", 1.2f);
            CheckGradient("mirror(translate(box(0.3, 0.2, 0.2), 0.1, 0, 0), \"x\")", 1.2f);
            CheckGradient("elongate(torus(0.3, 0.1), 0.2, 0.1, 0)", 1.2f);
            CheckGradient("label(sphere(0.5), 1)", 1.2f);
            // A node without a closed form (the cone) below one with: the difference of its own subtree fills in
            CheckGradient("union(cone(0.4, 0.6), translate(sphere(0.3), 0.4, 0, 0))", 1.2f);
        }

        // The box of a field holds every point of its surface (found by walking random points down the gradient), is not much
        // larger than the surface, and where the field says that it grows with the distance to the box, it does
        private static void CheckBounds(string expression, Float extent)
        {
            SdfParseContext context = new SdfParseContext();
            context.domainRadius = extent * std.sqrt(3f);
            SdfNode field = SdfParser.Parse(expression, context);
            bool bounded = field.Bounds(out Vector3f lower, out Vector3f upper, out bool grows);
            CHECK(bounded);
            RNG rng = new RNG(3);
            int found = 0, outside = 0, below = 0;
            Vector3f least = new Vector3f(1e30f, 1e30f, 1e30f), most = new Vector3f(-1e30f, -1e30f, -1e30f);
            for (int i = 0; i < Points; ++i)
            {
                Vector3f p = new Vector3f(extent * (2 * rng.Uniform<Float>() - 1), extent * (2 * rng.Uniform<Float>() - 1),
                                            extent * (2 * rng.Uniform<Float>() - 1));
                Float toBox = SdfExtent.Distance(p, lower, upper);
                if (grows && toBox > 0 && field.Evaluate(p) < toBox - 1e-4f)
                {
                    ++below;
                }
                for (int step = 0; step < 40 && std.abs(field.Evaluate(p)) > OnSurface; ++step)
                {
                    Vector3f gradient = field.Gradient(p, SdfNode.DifferenceStep);
                    Float squared = LengthSquared(gradient);
                    if (squared < 1e-5f)
                    {
                        break;
                    }
                    p = p - gradient * (field.Evaluate(p) / squared);
                }
                if (std.abs(field.Evaluate(p)) > OnSurface || std.abs(p.x) > 4 * extent || std.abs(p.y) > 4 * extent || std.abs(p.z) > 4 * extent)
                {
                    continue;
                }
                ++found;
                least = new Vector3f(std.min(least.x, p.x), std.min(least.y, p.y), std.min(least.z, p.z));
                most = new Vector3f(std.max(most.x, p.x), std.max(most.y, p.y), std.max(most.z, p.z));
                if (SdfExtent.Distance(p, lower, upper) > 8 * OnSurface)
                {
                    ++outside;
                }
            }
            Float slack = 0;
            for (int axis = 0; axis < 3; ++axis)
            {
                slack = std.max(slack, std.max(least[axis] - lower[axis], upper[axis] - most[axis]));
            }
            if (outside > 0 || below > 0 || slack > 0.5f * extent || found <= Points / 50)
            {
                Console.WriteLine("{0}: {1} of {2} surface points outside the box, {3} points below the distance to it, slack {4}",
                                  expression, outside, found, below, slack);
            }
            // (a field that is flat far from its surface, such as the metaballs, only lets the nearby points walk to it)
            CHECK_GT(found, Points / 50);
            CHECK_EQ(outside, 0);
            CHECK_EQ(below, 0);
            CHECK_LT(slack, 0.5f * extent);
        }

        private static void CheckUnbounded(string expression)
        {
            SdfNode field = SdfParser.Parse(expression, new SdfParseContext());
            CHECK(!field.Bounds(out Vector3f lower, out Vector3f upper, out bool grows));
        }

        [TEST("SdfPrimitives", "Bounds")]
        public static void SdfPrimitives_Bounds()
        {
            string two = "box(0.5, 0.3, 0.4, 0.05), translate(torus(0.4, 0.15), 0.3, 0.2, 0)";
            string[] expressions = {
                "sphere(0.6)", "box(0.6, 0.4, 0.5, 0.1)", "torus(0.6, 0.2)", "cylinder(0.4, 0.5)", "capsule(-0.4,0,0, 0.4,0.2,0, 0.2)",
                "cone(0.5, 0.8)", "ellipsoid(0.8, 0.3, 0.5)", "octahedron(0.7)", "menger(2)",
                "boxframe(0.7, 0.5, 0.6, 0.08)", "cappedtorus(60, 0.6, 0.15)", "link(0.3, 0.4, 0.1)", "hexprism(0.5, 0.3)",
                "triprism(0.5, 0.3)", "roundedcylinder(0.5, 0.1, 0.4)", "cappedcone(0.5, 0.6, 0.2)", "roundcone(0.4, 0.15, 0.6)",
                "roundcone(0.15, 0.4, 0.6)", "solidangle(35, 0.8)", "cutsphere(0.7, 0.2)", "cuthollowsphere(0.6, 0.2, 0.06)",
                "deathstar(0.7, 0.5, 0.8)", "rhombus(0.6, 0.4, 0.2, 0.05)", "pyramid(0.8)",
                "triangle(-0.5,0,0.2, 0.6,0.1,-0.3, 0,0.5,0.4, 0.05)", "quad(-0.5,0,-0.5, 0.5,0,-0.5, 0.5,0,0.5, -0.5,0,0.5, 0.05)",
                "union(" + two + ")", "intersect(" + two + ")", "subtract(" + two + ")", "intersect(infinitecylinder(0.4), box(0.8, 0.6, 0.8))",
                "intersect(plane(0, 1, 0, 0.1), sphere(0.7))",
                "smoothunion(" + two + ", 0.2)", "smoothunion(" + two + ", 0.2, \"cubic\")", "smoothunion(" + two + ", 0.2, \"exp\")",
                "smoothintersect(" + two + ", 0.2)", "smoothsubtract(" + two + ", 0.2)", "mix(" + two + ", 0.4)",
                "offset(box(0.5, 0.3, 0.4), 0.1)", "offset(box(0.5, 0.3, 0.4), -0.1)", "shell(torus(0.5, 0.3), 0.1)",
                "offset(smoothunion(" + two + ", 0.2), 0.1)",
                "rotate(translate(box(0.5, 0.3, 0.4), 0.1, 0.2, -0.1), 20, 30, 40)", "scale(torus(0.4, 0.15), 1.5)",
                "scale(torus(0.4, 0.15), 1, 2, 1.5)", "twist(box(0.5, 0.3, 0.4), 1.5)", "bend(box(0.6, 0.2, 0.3), 0.8)",
                "repeat(sphere(0.2), 0.6, 0.6, 0.6, 1)", "mirror(translate(box(0.3, 0.2, 0.2), 0.2, 0, 0), \"x\")",
                "elongate(torus(0.3, 0.1), 0.2, 0.1, 0)", "displace(sphere(0.6), 0.05, 4, 3)", "label(sphere(0.5), 1)",
                "metaballs(0.3, 0,0,0,0.5,1, 0.4,0.1,0,0.4,1)", "inset(sphere(0.7), box(0.3, 0.3, 2), 0.1)",
                "ink(sphere(0.7), box(0.3, 0.3, 2), 0.05)" };
            foreach (string expression in expressions)
            {
                CheckBounds(expression, 1.2f);
            }
            CheckUnbounded("plane(0, 1, 0, 0)");
            CheckUnbounded("infinitecylinder(0.4)");
            CheckUnbounded("repeat(sphere(0.2), 0.6, 0.6, 0.6)");
            CheckUnbounded("union(sphere(0.5), plane(0, 1, 0, 0))");
            CheckUnbounded("gyroid(0.5, 0.05)");
            // A field that is not known to grow with the distance has no box once its surface is moved outward
            CheckUnbounded("offset(ellipsoid(0.8, 0.3, 0.5), 0.1)");
        }

        // The outlines: the sign against an inside test written by hand (on a grid, so that many points are level with a corner
        // of the outline, where a ray-crossing count is easy to get wrong), then the exact distance, the gradient and the box of
        // the solids over them
        private static int WrongSigns(SdfContour contour, Func<Float, Float, bool> inside)
        {
            int wrong = 0;
            for (int i = -60; i <= 60; ++i)
            {
                for (int j = -60; j <= 60; ++j)
                {
                    Float x = 0.02f * i, y = 0.02f * j, distance = contour.Distance(x, y);
                    // A point on the outline may fall to either side
                    if (std.abs(distance) > 1e-4f && (distance < 0) != inside(x, y))
                    {
                        ++wrong;
                    }
                }
            }
            return wrong;
        }

        [TEST("SdfPrimitives", "OutlineSigns")]
        public static void SdfPrimitives_OutlineSigns()
        {
            CHECK_EQ(WrongSigns(SdfShapes2D.Circle(0.5f), (Float x, Float y) => x * x + y * y < 0.25f), 0);
            CHECK_EQ(WrongSigns(SdfShapes2D.Rectangle(0.6f, 0.4f, 0), (Float x, Float y) => std.abs(x) < 0.6f && std.abs(y) < 0.4f), 0);
            CHECK_EQ(WrongSigns(SdfShapes2D.Cross(0.8f, 0.2f), (Float x, Float y) => (std.abs(x) < 0.8f && std.abs(y) < 0.2f) ||
                                                                                      (std.abs(x) < 0.2f && std.abs(y) < 0.8f)), 0);
            Float a = 50 * Pi / 180;
            CHECK_EQ(WrongSigns(SdfShapes2D.Pie(a, 0.8f), (Float x, Float y) => x * x + y * y < 0.64f && std.atan2(std.abs(x), y) < a), 0);
            CHECK_EQ(WrongSigns(SdfShapes2D.Vesica(0.8f, 0.4f), (Float x, Float y) => (x - 0.4f) * (x - 0.4f) + y * y < 0.64f &&
                                                                                       (x + 0.4f) * (x + 0.4f) + y * y < 0.64f), 0);
            // A thick arc is the set of the points within the half width of the middle arc
            CHECK_EQ(WrongSigns(SdfShapes2D.Arc(a, 0.6f, 0.12f), (Float x, Float y) =>
            {
                Float angle = std.atan2(std.abs(x), y), radius = std.sqrt(x * x + y * y);
                if (angle <= a)
                {
                    return std.abs(radius - 0.6f) < 0.12f;
                }
                Float ex = std.abs(x) - 0.6f * std.sin(a), ey = y - 0.6f * std.cos(a);
                return ex * ex + ey * ey < 0.12f * 0.12f;
            }), 0);
            CHECK_EQ(WrongSigns(SdfShapes2D.RegularPolygon(8, 0.6f), (Float x, Float y) =>
            {
                for (int side = 0; side < 8; ++side)
                {
                    if (x * std.cos(0.25f * Pi * side) + y * std.sin(0.25f * Pi * side) >= 0.6f)
                    {
                        return false;
                    }
                }
                return true;
            }), 0);
            // A square with a round hole, and the same turned and moved
            SdfContour holed = SdfShapes2D.Path("M -0.6 -0.6 L 0.6 -0.6 L 0.6 0.6 L -0.6 0.6 Z M 0.3 0 A -0.3 0 1 A 0.3 0 1", out string error);
            CHECK(holed != null && holed.IsClosed());
            CHECK_EQ(WrongSigns(holed, (Float x, Float y) => std.abs(x) < 0.6f && std.abs(y) < 0.6f && x * x + y * y > 0.09f), 0);
            SdfContour moved = holed.Transformed(0.5f * Pi, 0.2f, 0.1f);
            CHECK_EQ(WrongSigns(moved, (Float x, Float y) => std.abs(x - 0.2f) < 0.6f && std.abs(y - 0.1f) < 0.6f &&
                                                               (x - 0.2f) * (x - 0.2f) + (y - 0.1f) * (y - 0.1f) > 0.09f), 0);
            // Under a parabola: the Bezier from (-0.8, 0) to (0.8, 0) with the control point (0, 1.6) is y = 0.8 - 1.25 x^2
            SdfContour parabola = SdfShapes2D.Path("M -0.8 0 Q 0 1.6 0.8 0 Z", out error);
            CHECK_EQ(WrongSigns(parabola, (Float x, Float y) => y > 0 && y < 0.8f - 1.25f * x * x), 0);
        }

        [TEST("SdfPrimitives", "Outlines")]
        public static void SdfPrimitives_Outlines()
        {
            Vector3f origin = new Vector3f(0, 0, 0);
            string blade = "path(\"M -0.7 -0.2 Q 0 -0.6 0.7 -0.2 A 0.7 0.2 1 Q 0 0.7 -0.7 0.2 L -0.4 0 Z\")";
            string holed = "path(\"M -0.6 -0.5 L 0.6 -0.5 L 0.6 0.5 L -0.6 0.5 Z M 0.25 0 A -0.25 0 1 A 0.25 0 1\")";
            string profile = "path(\"M 0 -0.6 L 0.5 -0.6 L 0.5 -0.4 Q 0.1 -0.2 0.2 0.2 A 0.4 0.5 0.4 L 0 0.7\")";
            string[] solids = {
                "extrude(circle(0.5), 0.3)", "extrude(rect(0.6, 0.4), 0.3)", "extrude(rect(0.6, 0.4, 0.15), 0.3)",
                "extrude(polygon(-0.6,-0.4, 0.6,-0.4, 0.1,0, 0.6,0.5, -0.6,0.5), 0.3)", "extrude(ngon(5, 0.5), 0.3)",
                "extrude(octagon(0.5), 0.3)", "extrude(cross(0.7, 0.2), 0.3)", "extrude(pie(50, 0.8), 0.3)",
                "extrude(arc(60, 0.6, 0.12), 0.3)", "extrude(arc(130, 0.6, 0.12), 0.3)", "extrude(horseshoe(90, 0.45, 0.4, 0.1), 0.3)",
                "extrude(vesica(0.8, 0.4), 0.3)", "extrude(" + blade + ", 0.25)", "extrude(" + holed + ", 0.3)",
                "extrude(rotate2(translate2(cross(0.5, 0.15), 0.1, 0.05), 30), 0.3)",
                "revolve(circle(0.2), 0.6)", "revolve(rect(0.15, 0.3, 0.05), 0.5)", "revolve(translate2(cross(0.25, 0.08), 0.6, 0))",
                "revolve(arc(120, 0.2, 0.05), 0.6)", "lathe(" + profile + ")" };
            Vector3f[] inside = {
                origin, origin, origin, new Vector3f(-0.3f, 0, 0), origin, origin, origin, new Vector3f(0, 0.4f, 0),
                new Vector3f(0, 0.6f, 0), new Vector3f(0, 0.6f, 0), new Vector3f(0, 0.45f, 0), origin, origin, new Vector3f(0.45f, 0, 0),
                new Vector3f(0.1f, 0.05f, 0),
                new Vector3f(0.6f, 0, 0), new Vector3f(0.5f, 0, 0), new Vector3f(0.6f, 0, 0), new Vector3f(0.6f, 0.2f, 0), origin };
            for (int i = 0; i < solids.Length; ++i)
            {
                CheckClaims(solids[i], inside[i], 1.2f, true, true);
                CheckGradient(solids[i], 1.2f);
                CheckBounds(solids[i], 1.2f);
            }
            // Grown outlines are exact on the side that they grew toward; one that crosses the axis of a revolution is not exact
            CheckClaims("extrude(offset2(cross(0.5, 0.15), 0.1), 0.3)", origin, 1.2f, false, true);
            CheckClaims("extrude(offset2(cross(0.6, 0.25), -0.1), 0.3)", origin, 1.2f, true, false);
            CheckClaims("revolve(rect(0.5, 0.3))", origin, 1.2f, false, false);
            CheckBounds("extrude(offset2(cross(0.5, 0.15), 0.1), 0.3)", 1.2f);

            // The exclusive or is exact on both sides, and a | b ^ c reads from the left
            string two = "sphere(0.5), translate(box(0.4, 0.3, 0.3), 0.4, 0, 0)";
            CheckClaims("xor(" + two + ")", new Vector3f(-0.3f, 0, 0), 1.2f, true, true);
            CheckGradient("xor(" + two + ")", 1.2f);
            CheckBounds("xor(" + two + ")", 1.2f);
            CheckClaims("sphere(0.5) ^ translate(box(0.4, 0.3, 0.3), 0.4, 0, 0)", new Vector3f(-0.3f, 0, 0), 1.2f, true, true);

            // The changed metric: bounds of the distance (a gradient that is never longer than 1), with their boxes
            foreach (string expression in new string[] { "torusnorm(0.6, 0.2, 2, 8)", "torusnorm(0.6, 0.2, 8, 8)", "ballnorm(0.6, 4)" })
            {
                SdfNode field = SdfParser.Parse(expression, new SdfParseContext());
                CHECK(!field.IsExactInside() && !field.IsExactOutside());
                RNG rng = new RNG(9);
                Float steepest = 0;
                for (int i = 0; i < Points; ++i)
                {
                    Vector3f p = new Vector3f(1.2f * (2 * rng.Uniform<Float>() - 1), 1.2f * (2 * rng.Uniform<Float>() - 1),
                                                1.2f * (2 * rng.Uniform<Float>() - 1));
                    steepest = std.max(steepest, Length(field.Gradient(p, SdfNode.DifferenceStep)));
                }
                CHECK_LE(steepest, 1 + (sizeof(Float) == sizeof(float) ? DifferenceTolerance : (Float)1e-6));
                CheckBounds(expression, 1.2f);
            }
        }

        // A chain of unions compiled as a hierarchy that skips the operands that are too far gives the values of the plain chain,
        // bit for bit (the smooth unions are compiled as before)
        [TEST("SdfPrimitives", "CulledUnions")]
        public static void SdfPrimitives_CulledUnions()
        {
            string[] kinds = { "union(A, B)", "smoothunion(A, B, 0.08)", "smoothunion(A, B, 0.15, \"cubic\")", "smoothunion(A, B, 0.1, \"exp\")" };
            foreach (string kind in kinds)
            {
                RNG rng = new RNG(61);
                string chain = "";
                for (int i = 0; i < (kind == kinds[0] ? 150 : 24); ++i)
                {
                    Float x = 2 * rng.Uniform<Float>() - 1, y = 2 * rng.Uniform<Float>() - 1, z = 2 * rng.Uniform<Float>() - 1;
                    string part = i % 4 == 0 ? "torus(0.15, 0.05)" : (i % 4 == 1 ? "box(0.1, 0.06, 0.08)" : (i % 4 == 2 ? "sphere(0.12)" : "ellipsoid(0.2, 0.1, 0.1)"));
                    part = "translate(" + part + ", " + x.ToString("F3") + ", " + y.ToString("F3") + ", " + z.ToString("F3") + ")";
                    // One operand without an end, which is never skipped
                    if (i == 9)
                    {
                        part = "plane(0, 1, 0, 1.4)";
                    }
                    chain = i == 0 ? part : kind.Replace("A", chain).Replace("B", part);
                }
                SdfNode field = SdfParser.Parse(chain, new SdfParseContext());
                SdfNode plain = SdfCompiledNode.Compile(field), culled = SdfCompiledNode.Compile(field, true);
                int different = 0;
                for (int i = 0; i < 200000; ++i)
                {
                    Vector3f p = new Vector3f(1.6f * (2 * rng.Uniform<Float>() - 1), 1.6f * (2 * rng.Uniform<Float>() - 1),
                                                1.6f * (2 * rng.Uniform<Float>() - 1));
                    different += plain.Evaluate(p) != culled.Evaluate(p) ? 1 : 0;
                }
                if (different > 0)
                {
                    Console.WriteLine("{0}: {1} of 200000 values differ", kind, different);
                }
                CHECK_EQ(different, 0);
            }
        }

        [TEST("SdfPrimitives", "ExactDistances")]
        public static void SdfPrimitives_ExactDistances()
        {
            CheckExact("boxframe(0.7, 0.5, 0.6, 0.08)", new Vector3f(0.66f, 0.46f, 0), 1.2f);
            CheckExact("cappedtorus(60, 0.6, 0.15)", new Vector3f(0, 0.6f, 0), 1.2f);
            CheckExact("link(0.3, 0.4, 0.1)", new Vector3f(0.4f, 0, 0), 1.2f);
            CheckExact("hexprism(0.5, 0.3)", new Vector3f(0, 0, 0), 1.2f);
            CheckExact("triprism(0.5, 0.3)", new Vector3f(0, 0, 0), 1.2f);
            CheckExact("roundedcylinder(0.5, 0.1, 0.4)", new Vector3f(0, 0, 0), 1.2f);
            CheckExact("cappedcone(0.5, 0.6, 0.2)", new Vector3f(0, 0, 0), 1.2f);
            CheckExact("roundcone(0.4, 0.15, 0.6)", new Vector3f(0, 0.3f, 0), 1.2f);
            CheckExact("solidangle(35, 0.8)", new Vector3f(0, 0.5f, 0), 1.2f);
            CheckExact("cutsphere(0.7, 0.2)", new Vector3f(0, 0.5f, 0), 1.2f);
            CheckExact("cuthollowsphere(0.6, 0.2, 0.06)", new Vector3f(0, -0.6f, 0), 1.2f);
            CheckExact("deathstar(0.7, 0.5, 0.8)", new Vector3f(-0.3f, 0, 0), 1.2f);
            CheckExact("rhombus(0.6, 0.4, 0.2, 0.05)", new Vector3f(0, 0, 0), 1.2f);
            CheckExact("pyramid(0.8)", new Vector3f(0, 0.2f, 0), 1.2f);
            CheckExact("triangle(-0.5,0,0.2, 0.6,0.1,-0.3, 0,0.5,0.4, 0.05)", new Vector3f(0.03f, 0.2f, 0.1f), 1.2f);
            CheckExact("quad(-0.5,0,-0.5, 0.5,0,-0.5, 0.5,0,0.5, -0.5,0,0.5, 0.05)", new Vector3f(0, 0, 0), 1.2f);
            CheckExact("intersect(infinitecylinder(0.4), box(3, 3, 3))", new Vector3f(0, 0, 0), 1.2f);
            CheckExact("intersect(infinitecone(30), box(3, 3, 3))", new Vector3f(0, -0.5f, 0), 1.2f);
        }

        // The new solids: the claims of exactness, inside and outside (the knot and the ellipsoid by their own search)
        [TEST("SdfPrimitives", "ShapesExact")]
        public static void SdfPrimitives_ShapesExact()
        {
            Vector3f origin = new Vector3f(0, 0, 0);
            CheckClaims("tetrahedron(0.9)", origin, 1.2f, true, true);
            CheckClaims("dodecahedron(0.9)", origin, 1.2f, true, true);
            CheckClaims("icosahedron(0.9)", origin, 1.2f, true, true);
            CheckClaims("tetrahedron(0.9, 0.1)", origin, 1.2f, true, true);
            CheckClaims("icosahedron(0.9, 0.08)", origin, 1.2f, true, true);
            CheckClaims("ngonprism(5, 0.4, 0.3, 0.1, 0.05)", origin, 1.2f, true, true);
            CheckClaims("ngonprism(8, 0.5, 0.4)", origin, 1.2f, true, true);
            CheckClaims("roundedpyramid(0.5, 0.9, 0.08)", new Vector3f(0, 0.2f, 0), 1.2f, true, true);
            CheckClaims("polyhedron(0.03, 1,0,0,0.5, -1,0,0,0.4, 0,1,0,0.45, 0,-1,0,0.3, 0,0,1,0.5, 0,0,-1,0.4, 1,1,1,0.9)", origin, 1.2f, true, true);
            CheckClaims("roundedbox(0.6, 0.4, 0.5, 0.05, 0.15, 0.25, 0.35, 0.05)", origin, 1.2f, true, true);
            CheckClaims("exactellipsoid(0.8, 0.3, 0.5)", origin, 1.2f, true, true);
            CheckClaims("exactellipsoid(0.9, 0.9, 0.4)", origin, 1.2f, true, true);
            CheckClaims("cappedconeab(-0.4,0.1,0, 0.4,-0.2,0.2, 0.45,0.3)", new Vector3f(0, -0.05f, 0.1f), 1.2f, true, true);
            CheckClaims("roundconeab(-0.4,0,0, 0.4,0.2,0.1, 0.3,0.15)", new Vector3f(-0.4f, 0, 0), 1.2f, true, true);
            CheckClaims("torusknot(2, 3, 0.55, 0.25, 0.1)", new Vector3f(0.8f, 0, 0), 1.0f, true, true);
        }

        // Edges with different radii: still an exact distance
        [TEST("SdfPrimitives", "RoundedBoxCorners")]
        public static void SdfPrimitives_RoundedBoxCorners()
        {
            CheckExact("roundedbox(0.6, 0.4, 0.5, 0.05, 0.15, 0.25, 0.35, 0.05)", new Vector3f(0, 0, 0), 1.2f);
            SdfNode field = SdfParser.Parse("roundedbox(0.6, 0.4, 0.5, 0.05, 0.15, 0.25, 0.35, 0.05)", new SdfParseContext());
            // The edge at (+x, +y) has the radius 0.05 and the one at (-x, -y) the radius 0.35: the corners of the box are further
            // from the shape at the larger radius
            Float small = field.Evaluate(new Vector3f(0.6f, 0.4f, 0)), large = field.Evaluate(new Vector3f(-0.6f, -0.4f, 0));
            CHECK_GT(large, small + 0.05f);
        }

        // The shapes that are others with new names or new limits agree with them
        [TEST("SdfPrimitives", "ShapesAgree")]
        public static void SdfPrimitives_ShapesAgree()
        {
            string[][] pairs = {
                new string[] { "ngonprism(6, 0.5, 0.3)", "hexprism(0.5, 0.3)" },
                new string[] { "roundedpyramid(0.5, 0.8, 0)", "pyramid(0.8)" },
                new string[] { "roundedbox(0.6, 0.4, 0.5, 0.1, 0.1, 0.1, 0.1, 0.1)", "box(0.6, 0.4, 0.5, 0.1)" },
                new string[] { "exactellipsoid(0.7, 0.7, 0.7)", "sphere(0.7)" },
                new string[] { "cappedconeab(0,-0.5,0, 0,0.5,0, 0.6, 0.2)", "cappedcone(0.5, 0.6, 0.2)" },
                new string[] { "roundconeab(0,0,0, 0,0.6,0, 0.4, 0.15)", "roundcone(0.4, 0.15, 0.6)" },
            };
            RNG rng = new RNG(19);
            for (int pair = 0; pair < pairs.Length; ++pair)
            {
                SdfNode first = SdfParser.Parse(pairs[pair][0], new SdfParseContext()), second = SdfParser.Parse(pairs[pair][1], new SdfParseContext());
                int different = 0;
                for (int i = 0; i < 20000; ++i)
                {
                    Vector3f p = new Vector3f(1.4f * (2 * rng.Uniform<Float>() - 1), 1.4f * (2 * rng.Uniform<Float>() - 1), 1.4f * (2 * rng.Uniform<Float>() - 1));
                    different += std.abs(first.Evaluate(p) - second.Evaluate(p)) > 1e-4f ? 1 : 0;
                }
                if (different > 0)
                {
                    Console.WriteLine("{0} and {1} differ at {2} points", pairs[pair][0], pairs[pair][1], different);
                }
                CHECK_EQ(different, 0);
            }
        }

        // The compiled forms give the values of the nodes that are walked
        [TEST("SdfPrimitives", "ShapesCompile")]
        public static void SdfPrimitives_ShapesCompile()
        {
            string[] fields = {
                "tetrahedron(0.9)", "dodecahedron(0.9, 0.05)", "icosahedron(0.9)", "ngonprism(5, 0.4, 0.3, 0.1, 0.05)", "ngonprism(7, 0.5, 0.3)",
                "roundedpyramid(0.5, 0.9, 0.08)", "roundedbox(0.6, 0.4, 0.5, 0.05, 0.15, 0.25, 0.35, 0.05)",
                "cappedcone(0.5, 0.6, 0.2)", "cappedcone(0.5, 0.2, 0.6)", "roundcone(0.4, 0.15, 0.6)", "roundcone(0.15, 0.4, 0.6)",
                "cappedconeab(-0.4,0.1,0, 0.4,-0.2,0.2, 0.45,0.3)", "roundconeab(-0.4,0,0, 0.4,0.2,0.1, 0.3,0.15)",
                "union(union(dodecahedron(0.5), translate(exactellipsoid(0.4, 0.2, 0.3), 0.6, 0, 0)), translate(torusknot(2, 3, 0.3, 0.1, 0.04), -0.7, 0, 0))" };
            foreach (string field in fields)
            {
                // (next to a sphere that is far away, so that there are two nodes to compile)
                SdfNode walked = SdfParser.Parse("union(" + field + ", translate(sphere(0.05), 3, 3, 3))", new SdfParseContext());
                SdfNode compiled = SdfCompiledNode.Compile(walked);
                CHECK(compiled is SdfCompiledNode);
                RNG rng = new RNG(23);
                int different = 0;
                for (int i = 0; i < 30000; ++i)
                {
                    Vector3f p = new Vector3f(1.3f * (2 * rng.Uniform<Float>() - 1), 1.3f * (2 * rng.Uniform<Float>() - 1), 1.3f * (2 * rng.Uniform<Float>() - 1));
                    Float expected = walked.Evaluate(p), value = compiled.Evaluate(p);
                    different += std.abs(expected - value) > 1e-5f * std.max(1.0f, std.abs(expected)) ? 1 : 0;
                }
                if (different > 0)
                {
                    Console.WriteLine("{0}: {1} of 30000 compiled values differ", field, different);
                }
                CHECK_EQ(different, 0);
            }
        }

        // The boxes of the new shapes hold their surfaces
        [TEST("SdfPrimitives", "ShapesBounds")]
        public static void SdfPrimitives_ShapesBounds()
        {
            string[] expressions = { "tetrahedron(0.9)", "dodecahedron(0.8, 0.05)", "icosahedron(0.9)", "ngonprism(5, 0.4, 0.3, 0.1, 0.05)",
                                     "roundedpyramid(0.5, 0.9, 0.08)", "roundedbox(0.6, 0.4, 0.5, 0.05, 0.15, 0.25, 0.35, 0.05)",
                                     "exactellipsoid(0.8, 0.3, 0.5)", "cappedconeab(-0.4,0.1,0, 0.4,-0.2,0.2, 0.45,0.3)",
                                     "roundconeab(-0.4,0,0, 0.4,0.2,0.1, 0.3,0.15)", "torusknot(2, 3, 0.55, 0.25, 0.07)" };
            foreach (string expression in expressions)
            {
                CheckBounds(expression, 1.2f);
            }
        }

        // The supershape: the sign, the box, and that the gradient never exceeds the bound that is given for it (so that a
        // step of |f| / Lipschitz never crosses the surface)
        [TEST("SdfPrimitives", "Supershape")]
        public static void SdfPrimitives_Supershape()
        {
            string[] shapes = { "supershape(6, 1, 1, 1, 3, 1, 1, 1, 0.5)", "supershape(5, 0.3, 1.7, 1.7, 3, 0.5, 1.7, 1.7, 0.4)",
                                "supershape(4, 12, 15, 20, 4, 12, 15, 20, 0.5)", "supershape(7, 0.2, 1.7, 1.7, 7, 0.2, 1.7, 1.7, 0.3)" };
            foreach (string shape in shapes)
            {
                SdfNode field = SdfParser.Parse(shape, new SdfParseContext());
                CHECK(field.Bounds(out Vector3f lower, out Vector3f upper, out bool grows));
                CHECK_LT(field.Evaluate(new Vector3f(0, 0, 0)), 0);
                CHECK_GT(field.Evaluate(new Vector3f(3, 0.2f, 0.1f)), 0);
                Float bound = field.Lipschitz();
                RNG rng = new RNG(29);
                int steeper = 0, wrongSign = 0;
                Float steepest = 0;
                for (int i = 0; i < 40000; ++i)
                {
                    Vector3f a = new Vector3f(upper.x * 1.5f * (2 * rng.Uniform<Float>() - 1), upper.y * 1.5f * (2 * rng.Uniform<Float>() - 1),
                                                upper.z * 1.5f * (2 * rng.Uniform<Float>() - 1));
                    Vector3f b = a + new Vector3f(2 * rng.Uniform<Float>() - 1, 2 * rng.Uniform<Float>() - 1, 2 * rng.Uniform<Float>() - 1) * (1e-3f * (1 + 100 * rng.Uniform<Float>()));
                    Float slope = std.abs(field.Evaluate(a) - field.Evaluate(b)) / Length(a - b);
                    steepest = std.max(steepest, slope);
                    steeper += slope > bound ? 1 : 0;
                    // (a point farther than the box is outside)
                    wrongSign += SdfExtent.Distance(a, lower, upper) > 0 && field.Evaluate(a) <= 0 ? 1 : 0;
                }
                Console.WriteLine("{0}: gradient at most {1:F3} for the bound {2:F3}", shape, steepest, bound);
                CHECK_EQ(steeper, 0);
                CHECK_EQ(wrongSign, 0);
            }
        }

        // The sheets: the distance of the node against the nearest of a much finer grid of points of the surface itself
        [TEST("SdfPrimitives", "Sheets")]
        public static void SdfPrimitives_Sheets()
        {
            string[] sheets = { "mobius(0.6, 0.25, 0.02)", "klein(0.5, 0.02)", "helicoid(0.7, 0.15, 2, 0.02)", "catenoid(0.3, 0.5, 0.02)", "roman(1.2, 0.02)",
                                "dini(0.4, 0.15, 2, 0.02)", "dini(0.4, 0.15, 2, 0.02, \"exact\")", "dini(0.4, 0.15, 2, 0.02, \"search\")", "seashell(0.3, 0.02)" };
            SdfParametricSurface.UseDistanceGrid = false;
            SdfDini.UseFarBound = false;
            foreach (string sheet in sheets)
            {
                SdfNode field = SdfParser.Parse(sheet, new SdfParseContext());
                CHECK(field.Bounds(out Vector3f lower, out Vector3f upper, out bool grows));
                Vector3f[] cloud = SheetPoints(sheet);
                RNG rng = new RNG(31);
                int tooSmall = 0, tooLarge = 0, tested = 0;
                for (int i = 0; i < 300; ++i)
                {
                    Vector3f p = new Vector3f(lower.x + (upper.x - lower.x) * rng.Uniform<Float>(), lower.y + (upper.y - lower.y) * rng.Uniform<Float>(),
                                                lower.z + (upper.z - lower.z) * rng.Uniform<Float>());
                    Float nearest = Float.PositiveInfinity;
                    foreach (Vector3f point in cloud)
                    {
                        nearest = std.min(nearest, Length(p - point));
                    }
                    Float value = field.Evaluate(p) + 0.02f;
                    ++tested;
                    // Never below the true distance (which the cloud is above by its spacing), and not far above the cloud's
                    tooSmall += value < nearest - 0.03f ? 1 : 0;
                    tooLarge += value > nearest + 5e-3f ? 1 : 0;
                    if (value > nearest + 5e-3f && tooLarge < 4)
                    {
                        Console.WriteLine("  {0} against {1} at ({2:F3}, {3:F3}, {4:F3})", value, nearest, p.x, p.y, p.z);
                    }
                }
                Console.WriteLine("{0}: {1} below and {2} above the nearest of a fine grid, of {3}", sheet, tooSmall, tooLarge, tested);
                CHECK_EQ(tooSmall, 0);
                CHECK_LE(tooLarge, tested / 50);
            }
            SdfParametricSurface.UseDistanceGrid = true;
            SdfDini.UseFarBound = true;
        }

        private static Vector3f[] SheetPoints(string sheet)
        {
            // The same surface on a grid four times as fine in each direction, taken from the node through its expression with
            // the thickness taken off (a fine copy of the same sheet)
            if (sheet.StartsWith("catenoid("))
            {
                string[] numbers = sheet.Substring(9).TrimEnd(')').Split(',');
                Float neck = Float.Parse(numbers[0], System.Globalization.CultureInfo.InvariantCulture), half = Float.Parse(numbers[1], System.Globalization.CultureInfo.InvariantCulture);
                System.Collections.Generic.List<Vector3f> ring = new System.Collections.Generic.List<Vector3f>();
                for (int i = 0; i <= 480; ++i)
                {
                    for (int j = 0; j <= 160; ++j)
                    {
                        Float angle = 2 * Pi * i / 480, y = -half + 2 * half * j / 160, radius = neck * std.cosh(y / neck);
                        ring.Add(new Vector3f(radius * std.cos(angle), y, radius * std.sin(angle)));
                    }
                }
                return ring.ToArray();
            }
            if (sheet.StartsWith("mobius(") || sheet.StartsWith("helicoid("))
            {
                bool strip = sheet.StartsWith("mobius(");
                string[] values = sheet.Substring(sheet.IndexOf('(') + 1).TrimEnd(')').Split(',');
                Float first = Float.Parse(values[0], System.Globalization.CultureInfo.InvariantCulture), second = Float.Parse(values[1], System.Globalization.CultureInfo.InvariantCulture);
                Float third = Float.Parse(values[2], System.Globalization.CultureInfo.InvariantCulture);
                System.Collections.Generic.List<Vector3f> sheetPoints = new System.Collections.Generic.List<Vector3f>();
                for (int i = 0; i <= 960; ++i)
                {
                    for (int j = 0; j <= 160; ++j)
                    {
                        Float s = j / 160.0f * 2 - 1;
                        if (strip)
                        {
                            Float u = 2 * Pi * i / 960, ring = first + second * s * std.cos(u / 2);
                            sheetPoints.Add(new Vector3f(ring * std.cos(u), second * s * std.sin(u / 2), ring * std.sin(u)));
                        }
                        else
                        {
                            Float u = (i / 960.0f * 2 - 1) * Pi * third, v = first * s;
                            sheetPoints.Add(new Vector3f(v * std.cos(u), second * u, v * std.sin(u)));
                        }
                    }
                }
                return sheetPoints.ToArray();
            }
            if (sheet.StartsWith("dini("))
            {
                string[] values = sheet.Substring(5).TrimEnd(')').Split(',');
                Float da = Float.Parse(values[0], System.Globalization.CultureInfo.InvariantCulture), db = Float.Parse(values[1], System.Globalization.CultureInfo.InvariantCulture);
                Float dturns = Float.Parse(values[2], System.Globalization.CultureInfo.InvariantCulture);
                System.Collections.Generic.List<Vector3f> diniPoints = new System.Collections.Generic.List<Vector3f>();
                for (int i = 0; i <= 1280; ++i)
                {
                    for (int j = 0; j <= 640; ++j)
                    {
                        Float u = 2 * Pi * dturns * i / 1280, v = 0.08f + (2.0f - 0.08f) * j / 640;
                        diniPoints.Add(new Vector3f(da * std.cos(u) * std.sin(v), da * (std.cos(v) + std.log(std.tan(v / 2))) + db * u, da * std.sin(u) * std.sin(v)));
                    }
                }
                return diniPoints.ToArray();
            }
            string fine = sheet;
            SdfNode node = SdfParser.Parse(fine, new SdfParseContext());
            System.Reflection.FieldInfo surface = node.GetType().GetField("surface", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            SdfSurfaceFunction function = (SdfSurfaceFunction)surface.GetValue(node);
            Float u0 = (Float)node.GetType().GetField("u0", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(node);
            Float u1 = (Float)node.GetType().GetField("u1", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(node);
            Float v0 = (Float)node.GetType().GetField("v0", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(node);
            Float v1 = (Float)node.GetType().GetField("v1", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(node);
            System.Collections.Generic.List<Vector3f> points = new System.Collections.Generic.List<Vector3f>();
            for (int i = 0; i <= 480; ++i)
            {
                for (int j = 0; j <= 160; ++j)
                {
                    points.Add(function(u0 + (u1 - u0) * i / 480, v0 + (v1 - v0) * j / 160));
                }
            }
            return points.ToArray();
        }

        // What one evaluation of each new shape costs (not a check, but it must stay in the range that sphere tracing can afford)
        [TEST("SdfPrimitives", "ShapeSpeed")]
        public static void SdfPrimitives_ShapeSpeed()
        {
            string[] fields = { "torus(0.6, 0.2)", "dodecahedron(0.9)", "exactellipsoid(0.8, 0.3, 0.5)", "torusknot(2, 3, 0.55, 0.25, 0.1)",
                                "mobius(0.6, 0.25, 0.02)", "klein(0.5, 0.02)", "helicoid(0.7, 0.15, 2, 0.02)", "catenoid(0.3, 0.5, 0.02)",
                                "dini(0.4, 0.15, 2, 0.02)", "dini(0.4, 0.15, 2, 0.02, \"exact\")", "dini(0.4, 0.15, 2, 0.02, \"search\")", "seashell(0.3, 0.02)", "supershape(6, 1, 1, 1, 3, 1, 1, 1, 0.5)" };
            foreach (string field in fields)
            {
                SdfNode node = SdfParser.Parse(field, new SdfParseContext());
                RNG rng = new RNG(41);
                Vector3f[] points = new Vector3f[20000];
                for (int i = 0; i < points.Length; ++i)
                {
                    points[i] = new Vector3f(1.2f * (2 * rng.Uniform<Float>() - 1), 1.2f * (2 * rng.Uniform<Float>() - 1), 1.2f * (2 * rng.Uniform<Float>() - 1));
                }
                Float sum = 0;
                System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < points.Length; ++i)
                {
                    sum += node.Evaluate(points[i]);
                }
                watch.Stop();
                Console.WriteLine("{0}: {1:F2} microseconds per evaluation ({2:F3})", field, (Float)watch.Elapsed.TotalMilliseconds * 1000 / points.Length, sum);
            }
        }
    }
}
