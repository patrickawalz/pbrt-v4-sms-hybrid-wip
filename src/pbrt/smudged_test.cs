// (not in pbrt-v4) Tests of the smudged material (wetmaterial.cs, "smudged").

using System;
using testing;

namespace pbrt
{
    public static unsafe class SmudgedTests
    {
        // A pane of thin glass in front of a dark floor, lit from the side by a light that the pane would only pass on or reflect away
        const string Template = "LookAt 0 -6 1  0 0 0  0 0 1\nCamera \"perspective\" \"float fov\" 30\nSampler \"independent\"\n" +
                                "Integrator \"INTEGRATOR\" \"string passorder\" \"scatter\" \"integer maxdepth\" 8 POLARISED\n" +
                                "Film \"rgb\" \"float iso\" 100 \"integer xresolution\" 32 \"integer yresolution\" 24 \"string filename\" \"out.exr\"\nWorldBegin\n" +
                                "MakeNamedMaterial \"glass\" \"string type\" \"thindielectric\" \"float eta\" 1.5\n" +
                                "MakeNamedMaterial \"smudge\" \"string type\" \"smudged\" \"string base\" \"glass\" SMUDGEPARAMS\n" +
                                "LightSource \"distant\" \"point3 from\" [3 -1 0.5] \"point3 to\" [0 0 0] \"rgb L\" [6 6 6]\n" +
                                "AttributeBegin\n  NamedMaterial \"smudge\"\n  Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-3 0 -2 3 0 -2 3 0 2 -3 0 2]\nAttributeEnd\n" +
                                "AttributeBegin\n  Material \"diffuse\" \"rgb reflectance\" [0 0 0]\n  Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-9 4 -4 9 4 -4 9 4 4 -9 4 4]\nAttributeEnd\n";

        static string Scene(string integrator, string polarised, string smudgeParameters)
        {
            return Template.Replace("INTEGRATOR", integrator).Replace("POLARISED", polarised).Replace("SMUDGEPARAMS", smudgeParameters);
        }

        // With no coverage the pane is the glass: the same image
        [TEST("Smudged", "NoCoverageIsTheBase")]
        public static void NoCoverageIsTheBase()
        {
            OslRender clean = OslRenderTools.Render("smudge_clean", Scene("integralvolpath", "", "\"float coverage\" 0"), 128, 5);
            OslRender glass = OslRenderTools.Render("smudge_glass", Scene("integralvolpath", "", "\"float coverage\" 0 \"float sigma_s\" 0"), 128, 5);
            ASSERT_TRUE(clean != null && glass != null);
            double[] a = clean.ChannelMeans(), b = glass.ChannelMeans();
            for (int c = 0; c < 3; ++c)
            {
                EXPECT_NEAR(a[c], b[c], 1e-9 + 1e-6 * a[c]);
            }
        }

        // The grease scatters light into the camera that the clean pane does not (a haze), and a thicker smear scatters more
        [TEST("Smudged", "HazeScattersLight")]
        public static void HazeScattersLight()
        {
            OslRender clean = OslRenderTools.Render("smudge_c", Scene("integralvolpath", "", "\"float coverage\" 0"), 256, 5);
            OslRender thin = OslRenderTools.Render("smudge_thin", Scene("integralvolpath", "", "\"float coverage\" 1 \"float thickness\" 0.001"), 256, 5);
            OslRender thick = OslRenderTools.Render("smudge_thick", Scene("integralvolpath", "", "\"float coverage\" 1 \"float thickness\" 0.004"), 256, 5);
            ASSERT_TRUE(clean != null && thin != null && thick != null);
            double[] a = clean.ChannelMeans(), b = thin.ChannelMeans(), c = thick.ChannelMeans();
            Console.WriteLine("[Smudged] clean " + a[1].ToString("F5") + " thin " + b[1].ToString("F5") + " thick " + c[1].ToString("F5"));
            EXPECT_TRUE(b[1] > 3 * a[1] + 1e-6);
            EXPECT_TRUE(c[1] > 1.3 * b[1]);
        }

        // The polarised path and the unpolarised one find the same mean
        [TEST("Smudged", "PolarisedAndUnpolarisedAgree")]
        public static void PolarisedAndUnpolarisedAgree()
        {
            OslRender plain = OslRenderTools.Render("smudge_plain", Scene("integralvolpath", "", "\"float coverage\" 0.6"), 1024, 9);
            OslRender polarised = OslRenderTools.Render("smudge_polarised", Scene("integralvolpath", "\"bool polarised\" true", "\"float coverage\" 0.6"), 1024, 11);
            ASSERT_TRUE(plain != null && polarised != null);
            double[] a = plain.ChannelMeans(), b = polarised.ChannelMeans();
            for (int c = 0; c < 3; ++c)
            {
                Console.WriteLine("[Smudged] polarised over unpolarised, channel " + c + ": " + (b[c] / a[c]).ToString("F4"));
                EXPECT_NEAR(b[c] / a[c], 1.0, 0.05);
            }
        }
    }
}
