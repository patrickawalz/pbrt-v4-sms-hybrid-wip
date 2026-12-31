// (not in pbrt-v4) Tests of the leaf material (leafmaterial.cs).

using System;
using testing;

namespace pbrt
{
    public static unsafe class LeafTests
    {
        // A leaf (a quad across the picture) seen from the front or the back, with a lamp on the side the camera is on or on the other side
        static string Scene(string integrator, string polarised, string leafParameters, bool fromBelow, bool lampBehind)
        {
            string eye = fromBelow ? "0 -0.5 -5" : "0 -0.5 5";
            double lampZ = (fromBelow ? -1 : 1) * (lampBehind ? -1 : 1) * 2.5;
            return "LookAt " + eye + "  0 0 0  0 0 1\nCamera \"perspective\" \"float fov\" 30\nSampler \"independent\"\n" +
                   "Integrator \"" + integrator + "\" \"string passorder\" \"scatter\" \"integer maxdepth\" 12 " + polarised + "\n" +
                   "Film \"rgb\" \"float iso\" 40 \"integer xresolution\" 32 \"integer yresolution\" 24 \"string filename\" \"out.exr\"\nWorldBegin\n" +
                   
                   "AttributeBegin\n  Material \"leaf\" " + leafParameters + "\n  Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-6 -6 0 6 -6 0 6 6 0 -6 6 0]\nAttributeEnd\n" +
                   "AttributeBegin\n  Translate 4 0 " + lampZ + "\n  AreaLightSource \"diffuse\" \"blackbody L\" 5500 \"float power\" 900\n  Shape \"sphere\" \"float radius\" 0.8\nAttributeEnd\n";
        }

        // The pigment spectra: chlorophyll absorbs the blue and the red and lets the green through; nothing absorbs in the near infrared; more pigment absorbs more
        [TEST("Leaf", "Absorption")]
        public static void Absorption()
        {
            Float blue = LeafMaterial.Absorption(450, 40, 8, 0), green = LeafMaterial.Absorption(550, 40, 8, 0), red = LeafMaterial.Absorption(665, 40, 8, 0),
                  infrared = LeafMaterial.Absorption(800, 40, 8, 0);
            EXPECT_TRUE(blue > 2.5 * green);
            EXPECT_TRUE(red > 2.5 * green);
            EXPECT_TRUE(infrared < 0.05 * green);
            EXPECT_TRUE(LeafMaterial.Absorption(550, 20, 8, 0) < green);
            EXPECT_TRUE(LeafMaterial.Absorption(535, 40, 8, 20) > 1.5 * green);
        }

        // A leaf is green from the front, a yellower green with more light from behind, and it lets light through
        [TEST("Leaf", "Colours")]
        public static void Colours()
        {
            double[] front = OslRenderTools.Render("leaf_front", Scene("integralvolpath", "", "", false, false), 256, 3).ChannelMeans();
            double[] back = OslRenderTools.Render("leaf_back", Scene("integralvolpath", "", "", true, true), 256, 3).ChannelMeans();
            double[] dead = OslRenderTools.Render("leaf_dead", Scene("integralvolpath", "", "\"float chlorophyll\" 2 \"float carotenoid\" 6", true, true), 256, 3).ChannelMeans();
            Console.WriteLine("[Leaf] front rgb " + front[0].ToString("F4") + " " + front[1].ToString("F4") + " " + front[2].ToString("F4"));
            Console.WriteLine("[Leaf] behind rgb " + back[0].ToString("F4") + " " + back[1].ToString("F4") + " " + back[2].ToString("F4"));
            Console.WriteLine("[Leaf] pale leaf behind rgb " + dead[0].ToString("F4") + " " + dead[1].ToString("F4") + " " + dead[2].ToString("F4"));
            EXPECT_TRUE(front[1] > 1.1 * front[0]);
            EXPECT_TRUE(front[1] > 1.5 * front[2]);
            EXPECT_TRUE(back[1] > 1.5 * back[2]);
            EXPECT_TRUE(back[1] > 0.003);
            EXPECT_TRUE(dead[1] > 1.3 * back[1]);
        }

        // The polarised path and the unpolarised one find the same mean, from either side
        [TEST("Leaf", "PolarisedAndUnpolarisedAgree")]
        public static void PolarisedAndUnpolarisedAgree()
        {
            foreach (bool behind in new bool[] { false, true })
            {
                double[] a = OslRenderTools.Render("leaf_plain", Scene("integralvolpath", "", "", behind, behind), 1024, 9).ChannelMeans();
                double[] b = OslRenderTools.Render("leaf_polarised", Scene("integralvolpath", "\"bool polarised\" true", "", behind, behind), 1024, 11).ChannelMeans();
                for (int c = 0; c < 3; ++c)
                {
                    Console.WriteLine("[Leaf] polarised over unpolarised, channel " + c + (behind ? " (behind)" : "") + ": " + (b[c] / a[c]).ToString("F4"));
                    EXPECT_NEAR(b[c] / a[c], 1.0, 0.05);
                }
            }
        }
    }
}
