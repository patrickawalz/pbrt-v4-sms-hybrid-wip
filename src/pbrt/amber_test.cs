// (not in pbrt-v4) Tests of amber (fluorophore "amber" of fluorescent.cs in a dielectric stone with an absorbing medium).

using System;
using testing;
using static pbrt.pbrt;

namespace pbrt
{
    public static unsafe class AmberTests
    {
        static string Scene(string integrator, string options, string lamp, string medium)
        {
            return "LookAt 0 -6.5 3  0 0 0.8  0 0 1\nCamera \"perspective\" \"float fov\" 34\nSampler \"independent\"\n" +
                   "Integrator \"" + integrator + "\" \"string passorder\" \"scatter\" \"integer maxdepth\" 30 " + options + "\n" +
                   "Film \"rgb\" \"float iso\" 100 \"integer xresolution\" 16 \"integer yresolution\" 12 \"string filename\" \"out.exr\"\nWorldBegin\n" +
                   "MakeNamedMedium \"amber\" \"string type\" \"homogeneous\" \"string fluorophore\" \"amber\" \"float concentration\" 6 " + medium +
                   " \"spectrum sigma_a\" [ 400 5 450 2.5 500 1.0 550 0.4 600 0.15 700 0.08 ] \"spectrum sigma_s\" [ 360 0.2 830 0.2 ]\n" +
                   "LightSource \"infinite\" \"rgb L\" [0.004 0.004 0.004]\n" +
                   "AttributeBegin\n  Material \"diffuse\" \"rgb reflectance\" [0.3 0.3 0.3]\n  Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-12 -12 0 12 -12 0 12 12 0 -12 12 0]\nAttributeEnd\n" +
                   "AttributeBegin\n  Translate 0 0 0.75\n  MediumInterface \"amber\" \"\"\n  Material \"interface\"\n  Shape \"ellipsoid\" \"float rx\" 1.5 \"float ry\" 1.0 \"float rz\" 0.75\nAttributeEnd\n" +
                   "AttributeBegin\n  Translate 0 -3.5 4.5\n  Rotate 38 1 0 0\n  AreaLightSource \"diffuse\" " + lamp + " \"bool twosided\" false\n" +
                   "  Shape \"trianglemesh\" \"integer indices\" [0 2 1 0 3 2] \"point3 P\" [-3 -1.5 0 3 -1.5 0 3 1.5 0 -3 1.5 0]\nAttributeEnd\n";
        }

        const string Uv = "\"spectrum L\" [ 355 1 388 1 396 0 400 0.003 700 0.003 ] \"float power\" 160";
        const string White = "\"rgb L\" [9 9 9]";

        // Under the UV lamp the stone glows blue-green and the control (yield 0) does not; in white light the stone is yellow-brown (the blue is absorbed)
        [TEST("Amber", "Colours")]
        public static void Colours()
        {
            double[] glow = OslRenderTools.Render("amber_uv", Scene("volpath", "", Uv, ""), 256, 3).ChannelMeans();
            double[] control = OslRenderTools.Render("amber_uv0", Scene("volpath", "", Uv, "\"float quantumyield\" 0"), 256, 3).ChannelMeans();
            double[] white = OslRenderTools.Render("amber_white", Scene("volpath", "", White, ""), 256, 3).ChannelMeans();
            Console.WriteLine("[Amber] uv rgb " + glow[0].ToString("G4") + " " + glow[1].ToString("G4") + " " + glow[2].ToString("G4") + "; control " + control[0].ToString("G4") + " " + control[1].ToString("G4") + " " + control[2].ToString("G4") + "; white " + white[0].ToString("G4") + " " + white[1].ToString("G4") + " " + white[2].ToString("G4"));
            EXPECT_TRUE(glow[1] > 3 * control[1]);
            EXPECT_TRUE(glow[2] > control[2]);
            EXPECT_TRUE(glow[1] > 2 * glow[0]);
            EXPECT_TRUE(white[0] > 1.2 * white[2]);
        }

        // The four integrators give one image of the glowing stone, polarised too
        [TEST("Amber", "IntegratorsAgree")]
        public static void IntegratorsAgree()
        {
            double[] expected = OslRenderTools.Render("amber_ref", Scene("volpath", "", Uv, ""), 2048, 9).ChannelMeans();
            foreach (string integrator in new string[] { "integralvolpath", "bdpt", "integralbdpt" })
            {
                foreach (string options in new string[] { "", "\"bool polarised\" true" })
                {
                    double[] mean = OslRenderTools.Render("amber_" + integrator + (options.Length > 0 ? "p" : ""), Scene(integrator, options, Uv, ""), 2048, 11).ChannelMeans();
                    for (int c = 1; c < 3; ++c)
                    {
                        Console.WriteLine("[Amber] " + integrator + " " + options + " channel " + c + ": ratio " + (mean[c] / expected[c]).ToString("F4"));
                        EXPECT_NEAR(mean[c] / expected[c], 1.0, 0.1);
                    }
                }
            }
        }
    }
}
