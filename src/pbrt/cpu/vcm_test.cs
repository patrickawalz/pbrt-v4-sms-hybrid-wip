// (not in pbrt-v4) Tests of the integrator "vcm" (cpu/vcm.cs): the hash grid, and the image of "vcm" against that of "integralbdpt" on a closed box
// with surfaces, a fog and a glass sphere, with and without polarisation.

using System;
using System.Collections.Generic;
using testing;
using static pbrt.pbrt;

namespace pbrt
{
    public static unsafe class VcmTests
    {
        const string Box =
            "AttributeBegin\n  AreaLightSource \"diffuse\" \"rgb L\" [14 14 14] \"bool twosided\" true\n  Material \"diffuse\" \"rgb reflectance\" [0 0 0]\n" +
            "  Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-0.35 1.98 -0.35  0.35 1.98 -0.35  0.35 1.98 0.35  -0.35 1.98 0.35]\nAttributeEnd\n" +
            "Material \"diffuse\" \"rgb reflectance\" [0.73 0.73 0.73]\n" +
            "Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-1 0 -1  1 0 -1  1 0 1  -1 0 1]\n" +
            "Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-1 2 -1  1 2 -1  1 2 1  -1 2 1]\n" +
            "Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-1 0 1  1 0 1  1 2 1  -1 2 1]\n" +
            "Material \"diffuse\" \"rgb reflectance\" [0.65 0.05 0.05]\n" +
            "Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-1 0 -1  -1 0 1  -1 2 1  -1 2 -1]\n" +
            "Material \"diffuse\" \"rgb reflectance\" [0.12 0.45 0.15]\n" +
            "Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [1 0 -1  1 0 1  1 2 1  1 2 -1]\n";

        const string GlassSphere = "AttributeBegin\n  Material \"dielectric\" \"float eta\" 1.5\n  Translate 0.3 0.45 -0.1\n  Shape \"sphere\" \"float radius\" 0.4\nAttributeEnd\n";

        static string Scene(string integrator, string integratorOptions, bool fog, bool glass)
        {
            return "LookAt 0 1 -3.4  0 1 0  0 1 0\nCamera \"perspective\" \"float fov\" 40\nSampler \"independent\"\n" +
                   "Integrator \"" + integrator + "\" \"string passorder\" \"scatter\" \"integer maxdepth\" 6 " + integratorOptions + "\n" +
                   "Film \"rgb\" \"integer xresolution\" 40 \"integer yresolution\" 40 \"string filename\" \"out.exr\"\n" +
                   (fog ? "MakeNamedMedium \"fog\" \"string type\" \"homogeneous\" \"rgb sigma_a\" [0.02 0.02 0.02] \"rgb sigma_s\" [0.35 0.35 0.35] \"float g\" 0.3\nMediumInterface \"\" \"fog\"\n" : "") +
                   "WorldBegin\n" + Box + (glass ? GlassSphere : "");
        }

        // The F-test of "vcmplus" (cpu/vcmplus.cs): contributions that are even over the sectors are not rejected (at the level 0.99, in about one
        // of a hundred trials), contributions with a slope over the disc are
        [TEST("Vcm", "PlusTestRejectsASlope")]
        public static void PlusTestRejectsASlope()
        {
            Random random = new Random(5);
            int evenRejected = 0, slopeRejected = 0;
            const int Trials = 400;
            for (int trial = 0; trial < Trials; ++trial)
            {
                VcmAnova even = new VcmAnova();
                VcmAnova slope = new VcmAnova();
                even.Clear();
                slope.Clear();
                // (2000 light subpaths, each with a vertex in the disc with probability 0.2; with the slope, twice as often on one side of the disc)
                for (int path = 0; path < 2000; ++path)
                {
                    if (random.NextDouble() < 0.2)
                    {
                        even.Put(random.Next(VcmAnova.Sectors), 0.5 + random.NextDouble());
                    }
                    if (random.NextDouble() < 0.2)
                    {
                        double angle = 2 * Math.PI * random.NextDouble();
                        if (random.NextDouble() < 0.5 * (1 + 0.5 * Math.Cos(angle)) / 0.75)
                        {
                            Frame frame = Frame.FromZ(new Vector3f(0, 0, 1));
                            int sector = VcmPlus.Sector(frame, new Point3f(1, 2, 3), new Point3f(1 + (Float)Math.Cos(angle), 2 + (Float)Math.Sin(angle), 3));
                            slope.Put(sector, 0.5 + random.NextDouble());
                        }
                    }
                }
                even.AddSamples(2000);
                slope.AddSamples(2000);
                if (even.Rejected())
                {
                    ++evenRejected;
                }
                if (slope.Rejected())
                {
                    ++slopeRejected;
                }
            }
            Console.WriteLine($"[Vcm] F-test: even rejected {evenRejected} of {Trials}, slope rejected {slopeRejected} of {Trials}");
            EXPECT_LE(evenRejected, Trials / 25);
            EXPECT_GE(slopeRejected, Trials * 9 / 10);
        }

        // The grid finds the vertices that a search of all of them finds
        [TEST("Vcm", "HashGridFindsTheVerticesInRange")]
        public static void HashGridFindsTheVerticesInRange()
        {
            Random random = new Random(11);
            VcmPhoton[] photons = new VcmPhoton[800];
            int inMedium = 0;
            for (int i = 0; i < photons.Length; ++i)
            {
                photons[i].p = new Point3f((Float)random.NextDouble(), (Float)random.NextDouble(), (Float)random.NextDouble());
                photons[i].medium = i % 4 != 0;
                inMedium += photons[i].medium ? 1 : 0;
            }
            Float radius = 0.07f;
            VcmHashGrid grid = new VcmHashGrid(photons, true, radius);
            // (the vertices of the surfaces are in the other grid)
            EXPECT_EQ(grid.Count, inMedium);
            List<int> found = new List<int>();
            for (int q = 0; q < 300; ++q)
            {
                Point3f p = new Point3f((Float)random.NextDouble(), (Float)random.NextDouble(), (Float)random.NextDouble());
                found.Clear();
                grid.Query(p, radius, found);
                int expected = 0;
                for (int i = 0; i < photons.Length; ++i)
                {
                    if (photons[i].medium && DistanceSquared(photons[i].p, p) <= radius * radius)
                    {
                        ++expected;
                    }
                }
                EXPECT_EQ(found.Count, expected);
                HashSet<int> seen = new HashSet<int>();
                foreach (int index in found)
                {
                    EXPECT_TRUE(photons[index].medium && DistanceSquared(photons[index].p, p) <= radius * radius);
                    EXPECT_TRUE(seen.Add(index));
                }
            }
        }

        // The image of "vcm" is that of "integralbdpt": surfaces, a fog, a glass sphere, each with a radius large enough for the merging to carry a
        // good share of the light: plain, polarised, with the footprint heuristic, and with the tested radius of VCM+ (polarised)
        [TEST("Vcm", "AgreesWithIntegralBdpt")]
        public static void AgreesWithIntegralBdpt()
        {
            string[] names = new string[] { "surface", "fog", "glass" };
            for (int scene = 0; scene < names.Length; ++scene)
            {
                bool fog = scene == 1, glass = scene == 2;
                OslRender reference = OslRenderTools.Render("vcm_ref_" + names[scene], Scene("integralbdpt", "", fog, glass), 256, 9);
                ASSERT_TRUE(reference != null);
                double[] expected = reference.ChannelMeans();
                string[] variants = new string[] { "", "\"bool polarised\" true", "\"bool footprint\" true", "\"bool vcmplus\" true \"bool polarised\" true",
                                                   "\"bool vcmplus\" true \"bool footprint\" true" };
                string[] suffixes = new string[] { "", "_p", "_f", "_plus", "_plusf" };
                for (int variant = 0; variant < variants.Length; ++variant)
                {
                    string options = variants[variant];
                    // (one set of wavelengths for the plain variant, the default sets for the polarised one and the one with the footprint heuristic)
                    int sets = options.Length > 0 ? 8 : 1;
                    OslRender render = OslRenderTools.Render("vcm_" + names[scene] + suffixes[variant],
                                                             Scene("vcm", "\"float radiusfactor\" 0.02 \"float mediumradiusfactor\" 0.02 \"integer wavelengthsets\" " + sets + " " + options, fog, glass), 256, 11);
                    ASSERT_TRUE(render != null);
                    double[] means = render.ChannelMeans();
                    for (int c = 0; c < 3; ++c)
                    {
                        Console.WriteLine("[Vcm] " + names[scene] + " " + options + " channel " + c + ": ratio " + (means[c] / expected[c]).ToString("F4"));
                        EXPECT_NEAR(means[c] / expected[c], 1.0, 0.03);
                    }
                }
            }
        }

        // Without the merging the integrator is "integralbdpt" with the sets of wavelengths of a pass
        [TEST("Vcm", "ConnectionsAloneAgree")]
        public static void ConnectionsAloneAgree()
        {
            OslRender reference = OslRenderTools.Render("vcm_ref_fog", Scene("integralbdpt", "", true, false), 256, 9);
            OslRender render = OslRenderTools.Render("vcm_nomerge_fog", Scene("vcm", "\"bool merging\" false", true, false), 256, 13);
            ASSERT_TRUE(reference != null && render != null);
            double[] expected = reference.ChannelMeans(), means = render.ChannelMeans();
            for (int c = 0; c < 3; ++c)
            {
                Console.WriteLine("[Vcm] connections alone, channel " + c + ": ratio " + (means[c] / expected[c]).ToString("F4"));
                EXPECT_NEAR(means[c] / expected[c], 1.0, 0.03);
            }
        }
    }
}
