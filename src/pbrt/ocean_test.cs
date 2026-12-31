// (not in pbrt-v4) Tests of the ocean medium (ocean_medium.cs).

using System;
using testing;
using static pbrt.pbrt;

namespace pbrt
{
    public static unsafe class OceanTests
    {
        static string Scene(string integrator, string options, string medium)
        {
            return "LookAt 0 -6 1  0 0 0  0 0 1\nCamera \"perspective\" \"float fov\" 30\nSampler \"independent\"\n" +
                   "Integrator \"" + integrator + "\" \"string passorder\" \"scatter\" \"integer maxdepth\" 60 " + options + "\n" +
                   "Film \"rgb\" \"float iso\" 100 \"integer xresolution\" 16 \"integer yresolution\" 12 \"string filename\" \"out.exr\"\nWorldBegin\n" +
                   "MakeNamedMedium \"sea\" \"string type\" \"homogeneous\" \"string phase\" \"ocean\" " + medium + "\n" +
                   "LightSource \"distant\" \"point3 from\" [3 4 2] \"point3 to\" [0 0 0] \"rgb L\" [3 3 3]\n" +
                   "AttributeBegin\n  MediumInterface \"sea\" \"\"\n  Material \"interface\"\n  Shape \"sphere\" \"float radius\" 1.5\nAttributeEnd\n";
        }

        // The coefficients: pure water absorbs red 100 times more than blue; a bloom absorbs the blue and the Soret band of chlorophyll shows
        [TEST("Ocean", "Coefficients")]
        public static void Coefficients()
        {
            double a440 = OceanWater.PureWaterAbsorption(440), a550 = OceanWater.PureWaterAbsorption(550), a700 = OceanWater.PureWaterAbsorption(700);
            Console.WriteLine("[Ocean] pure water absorption 440/550/700 nm: " + a440.ToString("G4") + " " + a550.ToString("G4") + " " + a700.ToString("G4") + " 1/m");
            EXPECT_TRUE(a700 > 20 * a440);
            EXPECT_TRUE(a550 > a440);
            EXPECT_TRUE(a700 > 0.2 && a700 < 1.5);
            double clear440 = OceanWater.Absorption(440, 0.03, 0.0, 0.0, 0.0), bloom440 = OceanWater.Absorption(440, 10, 0.0, 0.0, 0.0), bloom550 = OceanWater.Absorption(550, 10, 0.0, 0.0, 0.0);
            EXPECT_TRUE(bloom440 > 3 * clear440);
            EXPECT_TRUE(bloom440 > 2 * bloom550);
            EXPECT_NEAR(OceanWater.PureWaterScattering(500), 0.00288, 1e-6);
        }

        // The colours of the scattered light: clear water is blue, a bloom greener, a muddy water redder than the clear water
        [TEST("Ocean", "Colours")]
        public static void Colours()
        {
            string[] names = { "clear", "bloom", "mud" };
            string[] media = { "\"float chlorophyll\" 0.03 \"float cdom\" 0.0 \"float detritus\" 0.0 \"float scale\" 3",
                               "\"float chlorophyll\" 20 \"float cdom\" 0.05 \"float scale\" 3",
                               "\"float chlorophyll\" 0.5 \"float sediment\" 40 \"float cdom\" 0.3 \"float scale\" 3" };
            double[][] mean = new double[3][];
            for (int i = 0; i < 3; ++i)
            {
                OslRender render = OslRenderTools.Render("ocean_" + names[i], Scene("volpath", "", media[i]), 256, 3);
                ASSERT_TRUE(render != null);
                mean[i] = render.ChannelMeans();
                Console.WriteLine("[Ocean] " + names[i] + " rgb " + mean[i][0].ToString("F4") + " " + mean[i][1].ToString("F4") + " " + mean[i][2].ToString("F4"));
            }
            EXPECT_TRUE(mean[0][2] > 1.5 * mean[0][0]);
            EXPECT_TRUE(mean[1][1] / mean[1][2] > 1.5 * mean[0][1] / mean[0][2]);
            EXPECT_TRUE(mean[2][0] / mean[2][2] > mean[0][0] / mean[0][2]);
        }

        // The four integrators give one image, polarised too
        [TEST("Ocean", "IntegratorsAgree")]
        public static void IntegratorsAgree()
        {
            string medium = "\"float chlorophyll\" 1 \"float sediment\" 3 \"float scale\" 2";
            OslRender reference = OslRenderTools.Render("ocean_ref", Scene("volpath", "", medium), 1024, 9);
            ASSERT_TRUE(reference != null);
            double[] expected = reference.ChannelMeans();
            foreach (string integrator in new string[] { "integralvolpath", "bdpt", "integralbdpt" })
            {
                foreach (string options in new string[] { "", "\"bool polarised\" true" })
                {
                    OslRender render = OslRenderTools.Render("ocean_" + integrator + (options.Length > 0 ? "p" : ""), Scene(integrator, options, medium), 1024, 11);
                    ASSERT_TRUE(render != null);
                    double[] mean = render.ChannelMeans();
                    for (int c = 0; c < 3; ++c)
                    {
                        Console.WriteLine("[Ocean] " + integrator + " " + options + " channel " + c + ": ratio " + (mean[c] / expected[c]).ToString("F4"));
                        EXPECT_NEAR(mean[c] / expected[c], 1.0, 0.08);
                    }
                }
            }
        }
    }
}
