// (not in pbrt-v4) Tests of path guiding (cpu/pathguiding.cs, the port of Open PGL in src/ext/openpgl): the image of a guided integrator is
// that of the integrator without guiding, on a closed box with surfaces, a fog, a glass sphere and a set of materials whose sampling
// densities are of every kind (exact, estimated by random walks, with a delta part), with and without polarisation.

using System;
using testing;
using static pbrt.pbrt;

namespace pbrt
{
    public static unsafe class PathGuidingTests
    {
        const string Light =
            "AttributeBegin\n  AreaLightSource \"diffuse\" \"rgb L\" [14 14 14] \"bool twosided\" true\n  Material \"diffuse\" \"rgb reflectance\" [0 0 0]\n" +
            "  Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-0.35 1.98 -0.35  0.35 1.98 -0.35  0.35 1.98 0.35  -0.35 1.98 0.35]\nAttributeEnd\n";

        const string Walls =
            "Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-1 2 -1  1 2 -1  1 2 1  -1 2 1]\n" +
            "Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-1 0 1  1 0 1  1 2 1  -1 2 1]\n" +
            "Material \"diffuse\" \"rgb reflectance\" [0.65 0.05 0.05]\n" +
            "Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-1 0 -1  -1 0 1  -1 2 1  -1 2 -1]\n";

        const string Floor = "Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-1 0 -1  1 0 -1  1 0 1  -1 0 1]\n";

        const string RightWall = "Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [1 0 -1  1 0 1  1 2 1  1 2 -1]\n";

        const string GlassSphere = "AttributeBegin\n  Material \"dielectric\" \"float eta\" 1.5\n  Translate 0.3 0.45 -0.1\n  Shape \"sphere\" \"float radius\" 0.4\nAttributeEnd\n";

        const string RoughGlassSphere =
            "AttributeBegin\n  Material \"dielectric\" \"float eta\" 1.5 \"float roughness\" 0.4\n  Translate 0.3 0.45 -0.1\n  Shape \"sphere\" \"float radius\" 0.4\nAttributeEnd\n";

        const string SmokeSphere =
            "AttributeBegin\n  MediumInterface \"smoke\" \"\"\n  Material \"interface\"\n  Translate 0.1 0.9 0\n  Shape \"sphere\" \"float radius\" 0.55\nAttributeEnd\n";

        // (kind 4: the diffuse surfaces with a sphere of a medium whose density varies, a grid of 2 x 2 x 2 densities)
        // kind 0: diffuse surfaces; 1: with a fog; 2: with a glass sphere; 3: a coated diffuse floor (a density estimated by random walks), a rough
        // conductor wall and a rough glass sphere (transmission)
        static string Scene(string integrator, string integratorOptions, int kind)
        {
            // (a medium with a grid is placed by the transformation that is current where it is made: in the world)
            string world = (kind == 4 ? "MakeNamedMedium \"smoke\" \"string type\" \"uniformgrid\" \"integer nx\" 2 \"integer ny\" 2 \"integer nz\" 2 " +
                                        "\"float density\" [0.2 1 0.6 0.1 1 0.3 0.8 0.5] \"rgb sigma_a\" [0.05 0.05 0.05] \"rgb sigma_s\" [1 0.9 0.8] \"float scale\" 5 " +
                                        "\"point3 p0\" [-0.6 0.3 -0.6] \"point3 p1\" [0.8 1.5 0.6]\n" : "") +
                           Light + "Material \"diffuse\" \"rgb reflectance\" [0.73 0.73 0.73]\n";
            if (kind == 3)
            {
                world += Walls + "Material \"coateddiffuse\" \"rgb reflectance\" [0.6 0.6 0.3] \"float roughness\" 0.3\n" + Floor +
                         "Material \"conductor\" \"float roughness\" 0.35\n" + RightWall + RoughGlassSphere;
            }
            else
            {
                world += Floor + Walls + "Material \"diffuse\" \"rgb reflectance\" [0.12 0.45 0.15]\n" + RightWall + (kind == 2 ? GlassSphere : "") + (kind == 4 ? SmokeSphere : "");
            }
            // (the medium of the camera is the one that is current where the camera is declared)
            return "LookAt 0 1 -3.4  0 1 0  0 1 0\n" +
                   (kind == 1 ? "MakeNamedMedium \"fog\" \"string type\" \"homogeneous\" \"rgb sigma_a\" [0.02 0.02 0.02] \"rgb sigma_s\" [0.35 0.35 0.35] \"float g\" 0.3\nMediumInterface \"\" \"fog\"\n" : "") +
                   "Camera \"perspective\" \"float fov\" 40\nSampler \"independent\"\n" +
                   "Integrator \"" + integrator + "\" \"string passorder\" \"scatter\" \"integer maxdepth\" 6 " + integratorOptions + "\n" +
                   "Film \"rgb\" \"integer xresolution\" 40 \"integer yresolution\" 40 \"string filename\" \"out.exr\"\n" +
                   "WorldBegin\n" + world;
        }

        static void Agrees(string integrator, int first, int last, string options = "", string guidedOptions = "", string tag = "")
        {
            string[] names = new string[] { "surface", "fog", "glass", "materials", "smoke" };
            // (for a longer check of one scene: MAGI_GUIDING_TEST_SPP samples per pixel, MAGI_GUIDING_TEST_KIND the scene alone)
            int spp = int.TryParse(System.Environment.GetEnvironmentVariable("MAGI_GUIDING_TEST_SPP"), out int sppAsked) ? sppAsked : 384;
            bool oneKind = int.TryParse(System.Environment.GetEnvironmentVariable("MAGI_GUIDING_TEST_KIND"), out int kindAsked);
            for (int kind = first; kind <= last; ++kind)
            {
                if (oneKind && kind != kindAsked)
                {
                    continue;
                }
                OslRender reference = OslRenderTools.Render("guiding_ref_" + integrator + "_" + names[kind], Scene(integrator, options, kind), spp, 9);
                ASSERT_TRUE(reference != null);
                double[] expected = reference.ChannelMeans();
                // (the field is trained through the whole render, so that every pass draws from a field that differs from the one before)
                string[] variants = new string[] { "\"bool guiding\" true \"integer guidingtrainingsamples\" 0",
                                                   "\"bool guiding\" true \"integer guidingtrainingsamples\" 0 \"bool polarised\" true",
                                                   "\"bool guiding\" true \"float guidingprobability\" 0.9 \"float guidingvolumeprobability\" 0.9" };
                string[] suffixes = new string[] { "", "_p", "_9" };
                bool oneVariant = int.TryParse(System.Environment.GetEnvironmentVariable("MAGI_GUIDING_TEST_VARIANT"), out int variantAsked);
                for (int variant = 0; variant < variants.Length; ++variant)
                {
                    if (oneVariant && variant != variantAsked)
                    {
                        continue;
                    }
                    OslRender render = OslRenderTools.Render("guiding_" + integrator + tag + "_" + names[kind] + suffixes[variant],
                                                             Scene(integrator, options + " " + guidedOptions + " " + variants[variant], kind), spp, 21 + variant);
                    ASSERT_TRUE(render != null);
                    double[] means = render.ChannelMeans();
                    for (int c = 0; c < 3; ++c)
                    {
                        Console.WriteLine("[PathGuiding] " + integrator + tag + " " + names[kind] + " " + variants[variant] + " channel " + c + ": ratio " +
                                          (means[c] / expected[c]).ToString("F4"));
                        EXPECT_NEAR(means[c] / expected[c], 1.0, 0.03);
                    }
                }
            }
        }

        [TEST("PathGuiding", "IntegralVolPathAgreesWithoutGuiding")]
        public static void IntegralVolPathAgreesWithoutGuiding()
        {
            Agrees("integralvolpath", 0, 3);
        }

        // The camera subpaths of "integralbdpt" are guided, and the weights of its strategies take the densities of the guided directions
        [TEST("PathGuiding", "IntegralBdptAgreesWithoutGuiding")]
        public static void IntegralBdptAgreesWithoutGuiding()
        {
            Agrees("integralbdpt", 0, 3);
        }

        // "vcm": the camera subpaths are guided, and the weights of the connections and of the mergings take the densities of the guided
        // directions (the radius is large enough for the merging to carry a good share of the light)
        [TEST("PathGuiding", "VcmAgreesWithoutGuiding")]
        public static void VcmAgreesWithoutGuiding()
        {
            Agrees("vcm", 0, 3, "\"float radiusfactor\" 0.02 \"float mediumradiusfactor\" 0.02");
        }

        // "guidingtype" "ris": the resampling of Cycles between the scattering function and the guide (the diffuse walls, the rough conductor and
        // the rough glass are resampled; the coated floor, whose density is an estimate, keeps the mixture)
        [TEST("PathGuiding", "ResamplingAgreesWithoutGuiding")]
        public static void ResamplingAgreesWithoutGuiding()
        {
            Agrees("integralvolpath", 0, 3, "", "\"string guidingtype\" \"ris\"", "_ris");
        }

        // "guidingtype" "ris" in the bidirectional integrators: the throughput of a camera subpath takes the weight of the resampling, and the
        // weights of the strategies take half the sum of the two densities for the vertex
        [TEST("PathGuiding", "ResamplingIntegralBdptAgreesWithoutGuiding")]
        public static void ResamplingIntegralBdptAgreesWithoutGuiding()
        {
            Agrees("integralbdpt", 0, 3, "", "\"string guidingtype\" \"ris\"", "_ris");
        }

        [TEST("PathGuiding", "ResamplingVcmAgreesWithoutGuiding")]
        public static void ResamplingVcmAgreesWithoutGuiding()
        {
            Agrees("vcm", 0, 3, "\"float radiusfactor\" 0.02 \"float mediumradiusfactor\" 0.02", "\"string guidingtype\" \"ris\"", "_ris");
        }

        // "guidingvsp": volume scattering probability guiding (volumescatterguiding.cs), in the fog (the distance in closed form) and in the
        // sphere of smoke (the candidates of ratio tracking), with the target of the contributions and with that of the variance
        [TEST("PathGuiding", "VolumeScatterProbabilityIntegralVolPath")]
        public static void VolumeScatterProbabilityIntegralVolPath()
        {
            Agrees("integralvolpath", 1, 1, "", "\"bool guidingvsp\" true", "_vsp");
            Agrees("integralvolpath", 4, 4, "", "\"bool guidingvsp\" true", "_vsp");
            Agrees("integralvolpath", 4, 4, "", "\"bool guidingvsp\" true \"bool guidingvspvariance\" true \"float guidingvspmix\" 0.9", "_vspv");
        }

        // ("guidingrr") The Russian roulette of Open PGL from the field and the image-space guiding buffer: the means stay those of the
        // integrator without guiding (plain, polarised, in fog, through glass, in smoke)
        [TEST("PathGuiding", "GuidedRouletteIntegralVolPath")]
        public static void GuidedRouletteIntegralVolPath()
        {
            Agrees("integralvolpath", 0, 4, "", "\"bool guidingrr\" true", "_rr");
            Agrees("integralvolpath", 0, 0, "", "\"bool guidingrr\" true \"float guidingrrmin\" 0.01 \"string guidingtype\" \"ris\"", "_rrris");
            Agrees("integralvolpath", 4, 4, "", "\"bool guidingrr\" true \"bool guidingvsp\" true", "_rrvsp");
        }

        [TEST("PathGuiding", "GuidedRouletteIntegralBdpt")]
        public static void GuidedRouletteIntegralBdpt()
        {
            Agrees("integralbdpt", 0, 4, "", "\"bool guidingrr\" true", "_rr");
            Agrees("integralbdpt", 4, 4, "", "\"bool guidingrr\" true \"bool guidingvsp\" true", "_rrvsp");
        }

        [TEST("PathGuiding", "GuidedRouletteVcm")]
        public static void GuidedRouletteVcm()
        {
            Agrees("vcm", 0, 4, "", "\"bool guidingrr\" true", "_rr");
            Agrees("vcm", 4, 4, "", "\"bool guidingrr\" true \"bool guidingvsp\" true", "_rrvsp");
        }

        // (ears.cs) Efficiency-aware Russian roulette and splitting: the means stay those of the integrator with its own roulette, plain
        // and polarised, alone and with guiding and its roulette, with the bounds of the factor wide and narrow
        static void EarsAgrees(int first, int last)
        {
            string[] names = new string[] { "surface", "fog", "glass", "materials", "smoke" };
            int spp = int.TryParse(System.Environment.GetEnvironmentVariable("MAGI_GUIDING_TEST_SPP"), out int sppAsked) ? sppAsked : 384;
            bool oneKind = int.TryParse(System.Environment.GetEnvironmentVariable("MAGI_GUIDING_TEST_KIND"), out int kindAsked);
            for (int kind = first; kind <= last; ++kind)
            {
                if (oneKind && kind != kindAsked)
                {
                    continue;
                }
                OslRender reference = OslRenderTools.Render("ears_ref_" + names[kind], Scene("integralvolpath", "", kind), spp, 9);
                ASSERT_TRUE(reference != null);
                double[] expected = reference.ChannelMeans();
                string[] variants = new string[] { "\"string rrs\" \"ears\"",
                                                   "\"string rrs\" \"ears\" \"bool polarised\" true",
                                                   "\"string rrs\" \"ear\"",
                                                   "\"string rrs\" \"ears\" \"float splittingmax\" 4 \"float splittingmin\" 0.2 \"bool guiding\" true \"bool guidingrr\" true",
                                                   "\"string rrs\" \"mars\"",
                                                   "\"string rrs\" \"mars\" \"bool polarised\" true \"bool guiding\" true" };
                string[] suffixes = new string[] { "", "_p", "_r", "_g", "_m", "_mp" };
                for (int variant = 0; variant < variants.Length; ++variant)
                {
                    OslRender render = OslRenderTools.Render("ears_" + names[kind] + suffixes[variant], Scene("integralvolpath", variants[variant], kind), spp, 31 + variant);
                    ASSERT_TRUE(render != null);
                    double[] means = render.ChannelMeans();
                    for (int c = 0; c < 3; ++c)
                    {
                        Console.WriteLine("[Ears] " + names[kind] + " " + variants[variant] + " channel " + c + ": ratio " + (means[c] / expected[c]).ToString("F4"));
                        EXPECT_NEAR(means[c] / expected[c], 1.0, 0.03);
                    }
                }
            }
        }

        [TEST("Ears", "IntegralVolPathAgreesWithItsOwnRoulette")]
        public static void EarsIntegralVolPathAgreesWithItsOwnRoulette()
        {
            EarsAgrees(0, 4);
        }

        // (focalguiding.cs) The density of a direction from the focal fields is the density that their directions are drawn with: over
        // uniform directions it averages to one over 4 pi, and over drawn directions one over it averages to 4 pi. With fields refined by
        // segments through a small region (a focal point), from a point inside the bounds and one outside.
        [TEST("FocalGuiding", "DensityMatchesSampling")]
        public static void FocalDensityMatchesSampling()
        {
            Bounds3f bounds = new Bounds3f(new Point3f(-1, 0, -1), new Point3f(1, 2, 1));
            FocalField field = new FocalField(bounds, 0.001f, 14, 0.5f);
            RNG rng = new RNG(7, 11);
            Point3f focus = new Point3f(0.3f, 1.2f, -0.2f);
            for (int iteration = 0; iteration < 6; ++iteration)
            {
                for (int i = 0; i < 20000; ++i)
                {
                    // (segments from points of the floor through the focus to the ceiling; some end at a glossy surface)
                    Point3f from = new Point3f(-1 + 2 * rng.Uniform<Float>(), 0, -1 + 2 * rng.Uniform<Float>());
                    Vector3f direction = Normalize(focus + new Vector3f(0.01f * (rng.Uniform<Float>() - 0.5f), 0, 0.01f * (rng.Uniform<Float>() - 0.5f)) - from);
                    Float distance = (2 - from.y) / direction.y;
                    field.Splat(from, direction, distance, 0.5f + rng.Uniform<Float>(), i % 5 == 0);
                }
                field.Build();
            }
            EXPECT_TRUE(field.ready);
            EXPECT_GT(field.converging.NodeCount(), 8);
            Point3f[] origins = new Point3f[] { new Point3f(-0.5f, 0.2f, 0.4f), new Point3f(2.5f, 1.0f, 0.3f), new Point3f(0.3f, 0.05f, -0.2f) };
            foreach (Point3f origin in origins)
            {
                double uniformMean = 0, drawnMean = 0, towardsFocus = 0;
                int n = 400000;
                for (int i = 0; i < n; ++i)
                {
                    Vector3f w = SampleUniformSphere(new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()));
                    uniformMean += field.Pdf(origin, w) * 4 * Pi / n;
                    Vector3f drawn = field.Sample(origin, rng.Uniform<Float>());
                    Float pdf = field.Pdf(origin, drawn);
                    ASSERT_TRUE(pdf > 0);
                    drawnMean += 1.0 / pdf / (4 * Pi) / n;
                    if (Dot(drawn, Normalize(focus - origin)) > 0.99f)
                    {
                        towardsFocus += 1.0 / n;
                    }
                }
                Console.WriteLine($"[FocalGuiding] from ({origin.x}, {origin.y}, {origin.z}): the density over uniform directions integrates to {uniformMean:F4}, one over the density of drawn directions to {drawnMean:F4} of 4 pi; {towardsFocus * 100:F1}% of the directions point at the focus (a cone of 8 degrees, 0.5% of the sphere)");
                EXPECT_NEAR(uniformMean, 1.0, 0.05);
                // (the directions that a point of the bounds can be seen in: all of them from inside, a part of them from outside)
                EXPECT_LE(drawnMean, 1.02);
                if (Inside(origin, bounds))
                {
                    EXPECT_NEAR(drawnMean, 1.0, 0.05);
                }
                EXPECT_GT(towardsFocus, 0.05);
            }
        }

        // The means with the focal fields stay those of the integrator without guiding: beside the field of Open PGL, alone, polarised
        // (Agrees adds the variants), and with resampling
        [TEST("FocalGuiding", "IntegralVolPathAgreesWithoutGuiding")]
        public static void FocalIntegralVolPathAgreesWithoutGuiding()
        {
            Agrees("integralvolpath", 0, 4, "", "\"bool guidingfocal\" true", "_focal");
            Agrees("integralvolpath", 2, 2, "", "\"bool guidingfocal\" true \"float guidingfocalfraction\" 1 \"string guidingtype\" \"ris\"", "_focalris");
        }

        [TEST("FocalGuiding", "IntegralBdptAgreesWithoutGuiding")]
        public static void FocalIntegralBdptAgreesWithoutGuiding()
        {
            Agrees("integralbdpt", 0, 4, "", "\"bool guidingfocal\" true", "_focal");
        }

        [TEST("FocalGuiding", "VcmAgreesWithoutGuiding")]
        public static void FocalVcmAgreesWithoutGuiding()
        {
            Agrees("vcm", 0, 4, "", "\"bool guidingfocal\" true", "_focal");
        }

        // (photonguiding.cs) The directional transform of a Gaussian is the density of the directions towards its points, and the means
        // of the two bidirectional integrators stay theirs with the emission of the light subpaths guided
        [TEST("LightGuiding", "DirectionalTransformMatchesSampling")]
        public static void LightGuidingDirectionalTransformMatchesSampling()
        {
            GaussianEmissionMixture mixture = new GaussianEmissionMixture();
            RNG rng = new RNG(3, 5);
            // (points about one place: the Gaussians of the mixture are about it)
            double cx = 1.5, cy = 0.5, cz = -2;
            for (int i = 0; i < 4000; ++i)
            {
                mixture.Record(cx + 0.4 * (rng.Uniform<Float>() - 0.5), cy + 0.4 * (rng.Uniform<Float>() - 0.5), cz + 0.4 * (rng.Uniform<Float>() - 0.5), 1 + i % 3, 1);
            }
            mixture.Step();
            EXPECT_TRUE(mixture.ready);
            // (from inside the Gaussians, from near and from far)
            double[] distances = new double[] { 0.05, 0.6, 3, 12 };
            foreach (double distance in distances)
            {
                double ox = cx - distance * 0.6, oy = cy + distance * 0.0, oz = cz + distance * 0.8;
                Vector3f axis = Normalize(new Vector3f((Float)(cx - ox), (Float)(cy - oy), (Float)(cz - oz)));
                Frame frame = Frame.FromZ(axis);
                // The density integrated over the sphere, and over the caps about the direction to the place, by quadrature (the
                // cosine by steps that are fine near the axis, where the density of a far Gaussian is)
                int nTheta = 4000, nPhi = 48;
                double[] capCos = new double[] { 0.5, 0.9, 0.99 };
                double[] capIntegral = new double[3];
                double integral = 0;
                for (int a = 0; a < nTheta; ++a)
                {
                    // (theta uniform in [0, pi]: d(cos) = sin d(theta))
                    double theta = Math.PI * (a + 0.5) / nTheta;
                    double sinTheta = std.sin(theta), cosTheta = std.cos(theta);
                    double ring = 0;
                    for (int b = 0; b < nPhi; ++b)
                    {
                        double phi = 2 * Math.PI * (b + 0.5) / nPhi;
                        Vector3f w = frame.FromLocal(new Vector3f((Float)(sinTheta * std.cos(phi)), (Float)(sinTheta * std.sin(phi)), (Float)cosTheta));
                        ring += mixture.Pdf(ox, oy, oz, w);
                    }
                    double piece = ring / nPhi * 2 * Math.PI * sinTheta * Math.PI / nTheta;
                    integral += piece;
                    for (int c = 0; c < 3; ++c)
                    {
                        if (cosTheta > capCos[c])
                        {
                            capIntegral[c] += piece;
                        }
                    }
                }
                int n = 200000;
                double[] capDrawn = new double[3];
                for (int i = 0; i < n; ++i)
                {
                    ASSERT_TRUE(mixture.Sample(ox, oy, oz, rng.Uniform<Float>(), new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()),
                                               new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()), out Vector3f drawn));
                    for (int c = 0; c < 3; ++c)
                    {
                        if (Dot(drawn, axis) > capCos[c])
                        {
                            capDrawn[c] += 1.0 / n;
                        }
                    }
                }
                Console.WriteLine($"[LightGuiding] at distance {distance}: the density integrates to {integral:F4}; in the caps of cosine 0.5, 0.9, 0.99 it has {capIntegral[0]:F4}, {capIntegral[1]:F4}, {capIntegral[2]:F4} and the drawn directions are {capDrawn[0]:F4}, {capDrawn[1]:F4}, {capDrawn[2]:F4}");
                EXPECT_NEAR(integral, 1.0, 0.01);
                for (int c = 0; c < 3; ++c)
                {
                    EXPECT_NEAR(capIntegral[c], capDrawn[c], 0.01);
                }
            }
        }

        static void LightGuidingAgrees(string integrator, string options)
        {
            string[] names = new string[] { "surface", "fog", "glass", "materials", "smoke" };
            int spp = int.TryParse(System.Environment.GetEnvironmentVariable("MAGI_GUIDING_TEST_SPP"), out int sppAsked) ? sppAsked : 384;
            bool oneKind = int.TryParse(System.Environment.GetEnvironmentVariable("MAGI_GUIDING_TEST_KIND"), out int kindAsked);
            for (int kind = 0; kind <= 4; ++kind)
            {
                if (oneKind && kind != kindAsked)
                {
                    continue;
                }
                OslRender reference = OslRenderTools.Render("lightguiding_ref_" + integrator + "_" + names[kind], Scene(integrator, options, kind), spp, 9);
                ASSERT_TRUE(reference != null);
                double[] expected = reference.ChannelMeans();
                // (the ramp of 16 passes: most of the render is at the full probability)
                string[] variants = new string[] { "\"bool lightguiding\" true \"integer lightguidingramp\" 16",
                                                   "\"bool lightguiding\" true \"integer lightguidingramp\" 16 \"bool polarised\" true",
                                                   "\"bool lightguiding\" true \"integer lightguidingramp\" 0 \"float lightguidingfraction\" 0.9 \"bool guiding\" true" };
                string[] suffixes = new string[] { "", "_p", "_g" };
                for (int variant = 0; variant < variants.Length; ++variant)
                {
                    OslRender render = OslRenderTools.Render("lightguiding_" + integrator + "_" + names[kind] + suffixes[variant],
                                                             Scene(integrator, options + " " + variants[variant], kind), spp, 41 + variant);
                    ASSERT_TRUE(render != null);
                    double[] means = render.ChannelMeans();
                    for (int c = 0; c < 3; ++c)
                    {
                        Console.WriteLine("[LightGuiding] " + integrator + " " + names[kind] + " " + variants[variant] + " channel " + c + ": ratio " +
                                          (means[c] / expected[c]).ToString("F4"));
                        EXPECT_NEAR(means[c] / expected[c], 1.0, 0.03);
                    }
                }
            }
        }

        [TEST("LightGuiding", "VcmAgreesWithoutGuiding")]
        public static void LightGuidingVcmAgreesWithoutGuiding()
        {
            LightGuidingAgrees("vcm", "");
        }

        [TEST("LightGuiding", "IntegralBdptAgreesWithoutGuiding")]
        public static void LightGuidingIntegralBdptAgreesWithoutGuiding()
        {
            LightGuidingAgrees("integralbdpt", "");
        }

        // (photonguiding.cs) The lights that emit parallel rays from a disc outside the scene, a distant light and a light at infinity:
        // an open scene (a floor, a glass sphere, a diffuse sphere), where the light subpaths are guided through the points that they
        // were of use at
        static string OpenScene(string integrator, string integratorOptions, int kind)
        {
            string lights = (kind != 1 ? "LightSource \"distant\" \"point3 from\" [1 3 -1.5] \"point3 to\" [0 0 0] \"rgb L\" [3 2.8 2.5]\n" : "") +
                            (kind != 0 ? "LightSource \"infinite\" \"rgb L\" [0.3 0.4 0.6]\n" : "");
            return "LookAt 0 1.6 -4  0 0.5 0  0 1 0\n" +
                   "Camera \"perspective\" \"float fov\" 40\nSampler \"independent\"\n" +
                   "Integrator \"" + integrator + "\" \"string passorder\" \"scatter\" \"integer maxdepth\" 6 " + integratorOptions + "\n" +
                   "Film \"rgb\" \"integer xresolution\" 40 \"integer yresolution\" 40 \"string filename\" \"out.exr\"\n" +
                   "WorldBegin\n" + lights +
                   "Material \"diffuse\" \"rgb reflectance\" [0.6 0.6 0.6]\n" +
                   "Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-6 0 -6  6 0 -6  6 0 6  -6 0 6]\n" +
                   "AttributeBegin\nTranslate -0.7 0.5 0\nMaterial \"dielectric\" \"float eta\" 1.5\nShape \"sphere\" \"float radius\" 0.5\nAttributeEnd\n" +
                   "AttributeBegin\nTranslate 0.8 0.4 0.3\nMaterial \"diffuse\" \"rgb reflectance\" [0.7 0.3 0.2]\nShape \"sphere\" \"float radius\" 0.4\nAttributeEnd\n";
        }

        static void ParallelLightGuidingAgrees(string integrator)
        {
            string[] names = new string[] { "distant", "infinite", "both" };
            int spp = int.TryParse(System.Environment.GetEnvironmentVariable("MAGI_GUIDING_TEST_SPP"), out int sppAsked) ? sppAsked : 384;
            for (int kind = 0; kind < 3; ++kind)
            {
                OslRender reference = OslRenderTools.Render("parallelguiding_ref_" + integrator + "_" + names[kind], OpenScene(integrator, "", kind), spp, 9);
                ASSERT_TRUE(reference != null);
                double[] expected = reference.ChannelMeans();
                string[] variants = new string[] { "\"bool lightguiding\" true \"integer lightguidingramp\" 16",
                                                   "\"bool lightguiding\" true \"integer lightguidingramp\" 0 \"float lightguidingfraction\" 0.9 \"bool polarised\" true" };
                for (int variant = 0; variant < variants.Length; ++variant)
                {
                    OslRender render = OslRenderTools.Render("parallelguiding_" + integrator + "_" + names[kind] + "_" + variant, OpenScene(integrator, variants[variant], kind), spp, 41 + variant);
                    ASSERT_TRUE(render != null);
                    double[] means = render.ChannelMeans();
                    for (int c = 0; c < 3; ++c)
                    {
                        Console.WriteLine("[LightGuiding] " + integrator + " " + names[kind] + " " + variants[variant] + " channel " + c + ": ratio " +
                                          (means[c] / expected[c]).ToString("F4"));
                        EXPECT_NEAR(means[c] / expected[c], 1.0, 0.03);
                    }
                }
            }
        }

        [TEST("LightGuiding", "DistantAndInfiniteLightsVcm")]
        public static void LightGuidingDistantAndInfiniteLightsVcm()
        {
            ParallelLightGuidingAgrees("vcm");
        }

        [TEST("LightGuiding", "DistantAndInfiniteLightsIntegralBdpt")]
        public static void LightGuidingDistantAndInfiniteLightsIntegralBdpt()
        {
            ParallelLightGuidingAgrees("integralbdpt");
        }

        // (SignatureSTreeBuilder.cs) With the k-d tree of the field refined where the illumination varies: the means stay those of the
        // integrator without guiding, with the default thresholds and with thresholds that split readily
        [TEST("PathGuiding", "AdaptiveTreeAgreesWithoutGuiding")]
        public static void AdaptiveTreeAgreesWithoutGuiding()
        {
            Agrees("integralvolpath", 0, 4, "", "\"bool guidingadaptivetree\" true", "_tree");
            Agrees("integralvolpath", 1, 2, "", "\"bool guidingadaptivetree\" true \"float guidingtreethreshold\" 0.01 \"float guidingtreealpha\" 0.05 \"integer guidingtreeangle\" 1 \"bool guidingvsp\" true \"bool guidingrr\" true", "_treefine");
            Agrees("integralbdpt", 2, 2, "", "\"bool guidingadaptivetree\" true \"integer guidingtreestart\" 4", "_tree");
            Agrees("vcm", 3, 3, "", "\"bool guidingadaptivetree\" true", "_tree");
        }

        [TEST("PathGuiding", "VolumeScatterProbabilityIntegralBdpt")]
        public static void VolumeScatterProbabilityIntegralBdpt()
        {
            Agrees("integralbdpt", 1, 1, "", "\"bool guidingvsp\" true", "_vsp");
            Agrees("integralbdpt", 4, 4, "", "\"bool guidingvsp\" true", "_vsp");
        }

        [TEST("PathGuiding", "VolumeScatterProbabilityVcm")]
        public static void VolumeScatterProbabilityVcm()
        {
            Agrees("vcm", 1, 1, "\"float radiusfactor\" 0.02 \"float mediumradiusfactor\" 0.02", "\"bool guidingvsp\" true", "_vsp");
            Agrees("vcm", 4, 4, "\"float radiusfactor\" 0.02 \"float mediumradiusfactor\" 0.02", "\"bool guidingvsp\" true", "_vsp");
        }
    }
}
