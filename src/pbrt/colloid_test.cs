// (not in pbrt-v4) Tests of the colloid presets of the Mie medium (mie_medium.cs).

using System;
using testing;
using static pbrt.pbrt;

namespace pbrt
{
    public static unsafe class ColloidTests
    {
        static string Scene(string integrator, string options, string medium)
        {
            return "LookAt 0 -6 1  0 0 0  0 0 1\nCamera \"perspective\" \"float fov\" 30\nSampler \"independent\"\n" +
                   "Integrator \"" + integrator + "\" \"string passorder\" \"scatter\" \"integer maxdepth\" 30 " + options + "\n" +
                   "Film \"rgb\" \"float iso\" 100 \"integer xresolution\" 16 \"integer yresolution\" 12 \"string filename\" \"out.exr\"\nWorldBegin\n" +
                   "MakeNamedMedium \"colloid\" \"string type\" \"homogeneous\" \"string phase\" \"mie\" " + medium + "\n" +
                   "LightSource \"infinite\" \"rgb L\" [0.1 0.1 0.1]\nLightSource \"distant\" \"point3 from\" [3 4 2] \"point3 to\" [0 0 0] \"rgb L\" [3 3 3]\n" +
                   "AttributeBegin\n  MediumInterface \"colloid\" \"\"\n  Material \"interface\"\n  Shape \"sphere\" \"float radius\" 1.5\nAttributeEnd\n";
        }

        // The single-scattered light (the image less the empty sphere): blue above red for the small silica spheres, whole milk (thick) nearly white, smoke dimmer than the Tyndall sol
        [TEST("Colloid", "Colours")]
        public static void Colours()
        {
            double[] background = OslRenderTools.Render("col_none", Scene("volpath", "", "\"string preset\" \"milk\" \"float extinction\" 0"), 256, 3).ChannelMeans();
            double[][] part = new double[3][];
            string[] names = { "tyndall", "milk", "smoke" };
            for (int i = 0; i < 3; ++i)
            {
                OslRender render = OslRenderTools.Render("col_" + names[i], Scene("volpath", "", "\"string preset\" \"" + names[i] + "\" \"float extinction\" " + (i == 1 ? "6" : "0.3")), 256, 3);
                ASSERT_TRUE(render != null);
                double[] mean = render.ChannelMeans();
                part[i] = new double[3];
                for (int c = 0; c < 3; ++c)
                {
                    part[i][c] = mean[c] - background[c];
                }
                Console.WriteLine("[Colloid] " + names[i] + " scattered rgb " + part[i][0].ToString("F4") + " " + part[i][1].ToString("F4") + " " + part[i][2].ToString("F4"));
            }
            EXPECT_TRUE(part[0][2] > 1.5 * part[0][0]);
            EXPECT_NEAR(part[1][2] / part[1][0], 1.0, 0.3);
            EXPECT_TRUE(part[2][1] < part[0][1]);
        }

        // The four integrators give one image of a smoke sphere (absorbing, polarised too)
        [TEST("Colloid", "IntegratorsAgree")]
        public static void IntegratorsAgree()
        {
            string medium = "\"string preset\" \"smoke\" \"float extinction\" 1.5";
            OslRender reference = OslRenderTools.Render("col_ref", Scene("volpath", "", medium), 1024, 9);
            ASSERT_TRUE(reference != null);
            double[] expected = reference.ChannelMeans();
            foreach (string integrator in new string[] { "integralvolpath", "bdpt", "integralbdpt" })
            {
                foreach (string options in new string[] { "", "\"bool polarised\" true" })
                {
                    OslRender render = OslRenderTools.Render("col_" + integrator + (options.Length > 0 ? "p" : ""), Scene(integrator, options, medium), 1024, 11);
                    ASSERT_TRUE(render != null);
                    double[] mean = render.ChannelMeans();
                    for (int c = 0; c < 3; ++c)
                    {
                        Console.WriteLine("[Colloid] " + integrator + " " + options + " channel " + c + ": ratio " + (mean[c] / expected[c]).ToString("F4"));
                        EXPECT_NEAR(mean[c] / expected[c], 1.0, 0.08);
                    }
                }
            }
        }
    }
}
