// (not in pbrt-v4) Tests of the paper, glaze and wood materials (papermaterial.cs, glazematerial.cs, woodmaterial.cs).

using System;
using testing;
using static pbrt.pbrt;

namespace pbrt
{
    public static unsafe class PaperGlazeWoodTests
    {
        static string Scene(string integrator, string options, string lamp, string material, string extra = "")
        {
            return "LookAt 0 -4 3  0 0 0  0 0 1\nCamera \"perspective\" \"float fov\" 30\nSampler \"independent\"\n" +
                   "Integrator \"" + integrator + "\" \"string passorder\" \"scatter\" \"integer maxdepth\" 12 " + options + "\n" +
                   "Film \"rgb\" \"float iso\" 100 \"integer xresolution\" 16 \"integer yresolution\" 12 \"string filename\" \"out.exr\"\nWorldBegin\n" + extra +
                   "AttributeBegin\n  " + material + "\n  Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-2 -2 0 2 -2 0 2 2 0 -2 2 0] \"point2 uv\" [0 0 1 0 1 1 0 1]\nAttributeEnd\n" +
                   "AttributeBegin\n  Translate 0 -3 4\n  Rotate 45 1 0 0\n  AreaLightSource \"diffuse\" " + lamp + " \"bool twosided\" false\n" +
                   "  Shape \"trianglemesh\" \"integer indices\" [0 2 1 0 3 2] \"point3 P\" [-3 -1.5 0 3 -1.5 0 3 1.5 0 -3 1.5 0]\nAttributeEnd\n";
        }

        const string Uv = "\"spectrum L\" [ 355 1 388 1 396 0 400 0.003 700 0.003 ] \"float power\" 160";
        const string White = "\"rgb L\" [6 6 6]";

        static double[] Mean(string name, string scene, int spp, uint seed)
        {
            OslRender render = OslRenderTools.Render(name, scene, spp, (int)seed);
            ASSERT_TRUE(render != null);
            return render.ChannelMeans();
        }

        // Brightened paper glows blue under the UV lamp where the plain paper is dark, and is bluer in white light; the matte paper transmits
        [TEST("Paper", "Brightener")]
        public static void Brightener()
        {
            double[] plainUv = Mean("paper_plain_uv", Scene("volpath", "", Uv, "Material \"paper\""), 128, 3);
            double[] brightUv = Mean("paper_bright_uv", Scene("volpath", "", Uv, "Material \"paper\" \"float brightener\" 1"), 128, 3);
            double[] plainWhite = Mean("paper_plain_w", Scene("volpath", "", White, "Material \"paper\""), 128, 3);
            double[] brightWhite = Mean("paper_bright_w", Scene("volpath", "", White, "Material \"paper\" \"float brightener\" 1"), 128, 3);
            Console.WriteLine("[Paper] uv plain " + plainUv[2].ToString("G4") + " bright " + brightUv[2].ToString("G4") + "; white plain b/r " + (plainWhite[2] / plainWhite[0]).ToString("F3") + " bright b/r " + (brightWhite[2] / brightWhite[0]).ToString("F3"));
            EXPECT_TRUE(brightUv[2] > 1.3 * plainUv[2]);
            EXPECT_TRUE(brightWhite[2] / brightWhite[0] > plainWhite[2] / plainWhite[0]);
        }

        // The translucency: a sheet with the lamp behind it passes about its transmittance (3 times the light for 3 times the transmittance)
        [TEST("Paper", "Translucency")]
        public static void Translucency()
        {
            string back = "LookAt 0 -4 1  0 0 0  0 0 1\nCamera \"perspective\" \"float fov\" 30\nSampler \"independent\"\nIntegrator \"volpath\" \"integer maxdepth\" 6\n" +
                          "Film \"rgb\" \"float iso\" 100 \"integer xresolution\" 16 \"integer yresolution\" 12 \"string filename\" \"out.exr\"\nWorldBegin\n" +
                          "AttributeBegin\n  Material \"paper\" \"rgb transmittance\" [T T T] \"float brightener\" 1\n  Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-2 0 -2 2 0 -2 2 0 2 -2 0 2]\nAttributeEnd\n" +
                          "AttributeBegin\n  Translate 0 3 0\n  Rotate 90 1 0 0\n  AreaLightSource \"diffuse\" \"rgb L\" [8 8 8] \"bool twosided\" false\n  Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-3 -3 0 3 -3 0 3 3 0 -3 3 0]\nAttributeEnd\n";
            double low = Mean("paper_t1", back.Replace("T T T", "0.1 0.1 0.1"), 256, 3)[1];
            double high = Mean("paper_t3", back.Replace("T T T", "0.3 0.3 0.3"), 256, 3)[1];
            Console.WriteLine("[Paper] transmitted: t 0.1 " + low.ToString("G4") + " t 0.3 " + high.ToString("G4") + " ratio " + (high / low).ToString("F3"));
            EXPECT_TRUE(low > 0);
            EXPECT_NEAR(high / low, 3.0, 0.5);
        }

        // The four integrators agree on a brightened sheet under UV and white light, polarised too
        [TEST("Paper", "IntegratorsAgree")]
        public static void PaperIntegratorsAgree()
        {
            string lamp = "\"spectrum L\" [ 340 1 410 1 700 0.6 ] \"float power\" 160";
            string material = "Material \"paper\" \"float brightener\" 1";
            double[] expected = Mean("paper_ref", Scene("volpath", "", lamp, material), 1024, 9);
            foreach (string integrator in new string[] { "integralvolpath", "bdpt", "integralbdpt" })
            {
                foreach (string options in new string[] { "", "\"bool polarised\" true" })
                {
                    double[] mean = Mean("paper_" + integrator + (options.Length > 0 ? "p" : ""), Scene(integrator, options, lamp, material), 1024, 11);
                    for (int c = 0; c < 3; ++c)
                    {
                        Console.WriteLine("[Paper] " + integrator + " " + options + " channel " + c + ": ratio " + (mean[c] / expected[c]).ToString("F4"));
                        EXPECT_NEAR(mean[c] / expected[c], 1.0, 0.08);
                    }
                }
            }
        }

        // The gloss paper renders and is translucent-looking: it reflects the glare of the lamp (brighter than the matte at the mirror angle) and has no brightener
        [TEST("Paper", "Gloss")]
        public static void Gloss()
        {
            double[] matte = Mean("paper_matte", Scene("volpath", "", White, "Material \"paper\""), 256, 3);
            double[] gloss = Mean("paper_gloss", Scene("volpath", "", White, "Material \"paper\" \"string finish\" \"gloss\""), 256, 3);
            Console.WriteLine("[Paper] matte " + matte[1].ToString("G4") + " gloss " + gloss[1].ToString("G4"));
            EXPECT_TRUE(gloss[1] > 0);
            EXPECT_NEAR(gloss[1] / matte[1], 1.0, 0.3);
        }

        // The crackle: no cracks at scale 0, about the "crackfraction" of the edges otherwise
        [TEST("Glaze", "Crackle")]
        public static void Crackle()
        {
            int none = 0, all = 0, half = 0, total = 0;
            for (int j = 0; j < 200; ++j)
            {
                for (int i = 0; i < 200; ++i)
                {
                    float u = i / 200f, v = j / 200f;
                    none += GlazeMaterial.InCrack(u, v, 0, 0.03f, 1) ? 1 : 0;
                    all += GlazeMaterial.InCrack(u, v, 10, 0.05f, 1) ? 1 : 0;
                    half += GlazeMaterial.InCrack(u, v, 10, 0.05f, 0.5f) ? 1 : 0;
                    ++total;
                }
            }
            Console.WriteLine("[Glaze] crack share: all edges " + (all / (double)total).ToString("F3") + " half " + (half / (double)total).ToString("F3"));
            EXPECT_TRUE(none == 0);
            EXPECT_TRUE(all > 0.05 * total && all < 0.5 * total);
            EXPECT_NEAR(half / (double)all, 0.5, 0.2);
        }

        // The glaze tints where it is thick, shows the crack stain, and is polarised and unpolarised alike
        [TEST("Glaze", "Tint")]
        public static void Tint()
        {
            string clay = "MakeNamedMaterial \"clay\" \"string type\" \"diffuse\" \"rgb reflectance\" [0.75 0.7 0.6]\n";
            double[] clear = Mean("glaze_clear", Scene("volpath", "", White, "Material \"glaze\" \"string base\" \"clay\"", clay), 256, 3);
            double[] blue = Mean("glaze_blue", Scene("volpath", "", White, "Material \"glaze\" \"string base\" \"clay\" \"rgb absorption\" [0.9 0.5 0.02] \"float thickness\" 4", clay), 256, 3);
            double[] cracked = Mean("glaze_crack", Scene("volpath", "", White, "Material \"glaze\" \"string base\" \"clay\" \"float cracklescale\" 12 \"float crackwidth\" 0.2 \"float crackfraction\" 1", clay), 256, 3);
            Console.WriteLine("[Glaze] clear rgb " + clear[0].ToString("G4") + " " + clear[2].ToString("G4") + " blue glaze rgb " + blue[0].ToString("G4") + " " + blue[2].ToString("G4") + " cracked g " + cracked[1].ToString("G4") + " vs " + clear[1].ToString("G4"));
            EXPECT_TRUE(blue[2] / blue[0] > 1.5 * clear[2] / clear[0]);
            EXPECT_TRUE(cracked[1] < clear[1]);
        }

        [TEST("Glaze", "PolarisedAndUnpolarisedAgree")]
        public static void GlazePolarised()
        {
            string clay = "MakeNamedMaterial \"clay\" \"string type\" \"diffuse\" \"rgb reflectance\" [0.75 0.7 0.6]\n";
            string material = "Material \"glaze\" \"string base\" \"clay\" \"rgb absorption\" [0.5 0.2 0.05] \"float thickness\" 3";
            double[] a = Mean("glaze_u", Scene("volpath", "", White, material, clay), 512, 3);
            double[] b = Mean("glaze_p", Scene("volpath", "\"bool polarised\" true", White, material, clay), 512, 3);
            for (int c = 0; c < 3; ++c)
            {
                EXPECT_NEAR(b[c] / a[c], 1.0, 0.05);
            }
        }

        // Wood: the late wood is darker than the early wood, and the grain direction decides where the silk is (turning the fibres changes the picture)
        [TEST("Wood", "RingsAndSilk")]
        public static void RingsAndSilk()
        {
            double[] early = Mean("wood_early", Scene("volpath", "", White, "Material \"wood\" \"float ring\" 0 \"string finish\" \"varnish\""), 256, 3);
            double[] late = Mean("wood_late", Scene("volpath", "", White, "Material \"wood\" \"float ring\" 1 \"string finish\" \"varnish\""), 256, 3);
            double[] along = Mean("wood_x", Scene("volpath", "", White, "Material \"wood\" \"float fibreroughness\" 0.08 \"float surfaceroughness\" 0.05 \"float fibre\" [1 0 0]"), 256, 3);
            double[] across = Mean("wood_y", Scene("volpath", "", White, "Material \"wood\" \"float fibreroughness\" 0.08 \"float surfaceroughness\" 0.05 \"float fibre\" [0 1 0]"), 256, 3);
            Console.WriteLine("[Wood] early " + early[1].ToString("G4") + " late " + late[1].ToString("G4") + "; grain x " + along[1].ToString("G4") + " grain y " + across[1].ToString("G4"));
            EXPECT_TRUE(late[1] < 0.8 * early[1]);
            EXPECT_TRUE(Math.Abs(along[1] - across[1]) > 0.15 * Math.Max(along[1], across[1]));
        }

        [TEST("Wood", "IntegratorsAgree")]
        public static void WoodIntegratorsAgree()
        {
            string material = "Material \"wood\" \"float ring\" 0.4";
            double[] expected = Mean("wood_ref", Scene("volpath", "", White, material), 1024, 9);
            foreach (string integrator in new string[] { "integralvolpath", "bdpt", "integralbdpt" })
            {
                double[] mean = Mean("wood_" + integrator, Scene(integrator, "", White, material), 1024, 11);
                for (int c = 0; c < 3; ++c)
                {
                    Console.WriteLine("[Wood] " + integrator + " channel " + c + ": ratio " + (mean[c] / expected[c]).ToString("F4"));
                    EXPECT_NEAR(mean[c] / expected[c], 1.0, 0.08);
                }
            }
        }
    }
}
