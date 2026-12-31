// (not in pbrt-v4) Tests of the weathered material (weatheredmaterial.cs).

using System;
using testing;

namespace pbrt
{
    public static unsafe class WeatheredTests
    {
        const string Template = "LookAt 0 -0.5 5  0 0 0  0 0 1\nCamera \"perspective\" \"float fov\" 30\nSampler \"independent\"\n" +
                                "Integrator \"INTEGRATOR\" \"string passorder\" \"scatter\" \"integer maxdepth\" 8 POLARISED\n" +
                                "Film \"rgb\" \"float iso\" 40 \"integer xresolution\" 48 \"integer yresolution\" 32 \"string filename\" \"out.exr\"\nWorldBegin\n" +
                                "LightSource \"infinite\" \"rgb L\" [0.25 0.3 0.4]\n" +
                                "MakeNamedMaterial \"base\" \"string type\" \"diffuse\" \"rgb reflectance\" [0.05 0.05 0.05]\n" +
                                "MakeNamedMaterial \"old\" \"string type\" \"weathered\" \"string base\" \"base\" PARAMS\n" +
                                "AttributeBegin\n  NamedMaterial \"old\"\n  Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-5 -3 0 5 -3 0 5 5 0 -5 5 0]\nAttributeEnd\n" +
                                "AttributeBegin\n  Translate 0 3 4\n  AreaLightSource \"diffuse\" \"blackbody L\" 5500 \"float power\" 600\n  Shape \"sphere\" \"float radius\" 0.35\nAttributeEnd\n";

        static string Scene(string integrator, string polarised, string parameters)
        {
            return Template.Replace("INTEGRATOR", integrator).Replace("POLARISED", polarised).Replace("PARAMS", parameters);
        }

        // With no coverage the material is its base
        [TEST("Weathered", "NoCoverageIsTheBase")]
        public static void NoCoverageIsTheBase()
        {
            OslRender bare = OslRenderTools.Render("weather_bare", Scene("integralvolpath", "", "\"float dustcoverage\" 0"), 64, 5);
            OslRender none = OslRenderTools.Render("weather_none", Scene("integralvolpath", "", ""), 64, 5);
            ASSERT_TRUE(bare != null && none != null);
            double[] a = bare.ChannelMeans(), b = none.ChannelMeans();
            for (int c = 0; c < 3; ++c)
            {
                EXPECT_NEAR(a[c], b[c], 1e-9 + 1e-6 * a[c]);
            }
        }

        // A thick coat of dust makes the dark base the colour of the dust (tan: red above blue), a thin one tints it less, grime darkens a light coat, and
        // dust that settles on what faces up covers the floor
        [TEST("Weathered", "CoatsHideTheBase")]
        public static void CoatsHideTheBase()
        {
            double[] bare = OslRenderTools.Render("weather_c0", Scene("integralvolpath", "", ""), 256, 5).ChannelMeans();
            double[] thin = OslRenderTools.Render("weather_c1", Scene("integralvolpath", "", "\"float dustcoverage\" 1 \"float dustthickness\" 0.0003"), 256, 5).ChannelMeans();
            double[] thick = OslRenderTools.Render("weather_c2", Scene("integralvolpath", "", "\"float dustcoverage\" 1"), 256, 5).ChannelMeans();
            double[] up = OslRenderTools.Render("weather_c3", Scene("integralvolpath", "", "\"float dustcoverage\" 1 \"float dustupfacing\" 2"), 256, 5).ChannelMeans();
            double[] sideways = OslRenderTools.Render("weather_c4", Scene("integralvolpath", "", "\"float dustcoverage\" 1 \"float dustupfacing\" 2 \"vector3 up\" [1 0 0]"), 256, 5).ChannelMeans();
            double[] grimy = OslRenderTools.Render("weather_c5", Scene("integralvolpath", "", "\"float dustcoverage\" 1 \"float grimecoverage\" 1 \"float dustthickness\" 0.0003"), 256, 5).ChannelMeans();
            Console.WriteLine("[Weathered] bare " + bare[1].ToString("F4") + " thin " + thin[1].ToString("F4") + " thick " + thick[1].ToString("F4") + " up " + up[1].ToString("F4") +
                              " sideways " + sideways[1].ToString("F4") + " grimy " + grimy[1].ToString("F4"));
            EXPECT_TRUE(thin[1] > 1.3 * bare[1]);
            EXPECT_TRUE(thick[1] > 1.2 * thin[1]);
            EXPECT_TRUE(thick[0] > 1.15 * thick[2]);
            EXPECT_NEAR(up[1], thick[1], 0.03 * thick[1]);
            EXPECT_NEAR(sideways[1], bare[1], 0.03 * bare[1]);
            EXPECT_TRUE(grimy[1] < thin[1]);
        }

        // The polarised path and the unpolarised one find the same mean
        [TEST("Weathered", "PolarisedAndUnpolarisedAgree")]
        public static void PolarisedAndUnpolarisedAgree()
        {
            string parameters = "\"float dustcoverage\" 0.6 \"float grimecoverage\" 0.4 \"float streakcoverage\" 0.3";
            OslRender plain = OslRenderTools.Render("weather_plain", Scene("integralvolpath", "", parameters), 1024, 9);
            OslRender polarised = OslRenderTools.Render("weather_polarised", Scene("integralvolpath", "\"bool polarised\" true", parameters), 1024, 11);
            ASSERT_TRUE(plain != null && polarised != null);
            double[] a = plain.ChannelMeans(), b = polarised.ChannelMeans();
            for (int c = 0; c < 3; ++c)
            {
                Console.WriteLine("[Weathered] polarised over unpolarised, channel " + c + ": " + (b[c] / a[c]).ToString("F4"));
                EXPECT_NEAR(b[c] / a[c], 1.0, 0.05);
            }
        }
    }
}
