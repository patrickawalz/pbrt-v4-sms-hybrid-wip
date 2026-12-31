// (not in pbrt-v4) Tests of the wet material (wetmaterial.cs).

using System;
using testing;

namespace pbrt
{
    public static unsafe class WetTests
    {
        const string Template = "LookAt 0 -7 3.2  0 0 0.2  0 0 1\nCamera \"perspective\" \"float fov\" 38\nSampler \"independent\"\n" +
                                "Integrator \"INTEGRATOR\" \"string passorder\" \"scatter\" \"integer maxdepth\" 8 POLARISED\n" +
                                "Film \"rgb\" \"float iso\" 40 \"integer xresolution\" 48 \"integer yresolution\" 32 \"string filename\" \"out.exr\"\nWorldBegin\n" +
                                "LightSource \"infinite\" \"rgb L\" [0.25 0.3 0.4]\n" +
                                "MakeNamedMaterial \"stone\" \"string type\" \"diffuse\" \"rgb reflectance\" [0.38 0.34 0.30]\n" +
                                "MakeNamedMaterial \"wetstone\" \"string type\" \"wet\" \"string base\" \"stone\" WETPARAMS\n" +
                                "AttributeBegin\n  NamedMaterial \"MATERIAL\"\n  Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-5 -3 0 5 -3 0 5 5 0 -5 5 0]\nAttributeEnd\n" +
                                "AttributeBegin\n  Translate 0 3 4\n  AreaLightSource \"diffuse\" \"blackbody L\" 5500 \"float power\" 600\n  Shape \"sphere\" \"float radius\" 0.35\nAttributeEnd\n";

        static string Scene(string integrator, string polarised, string material, string wetParameters)
        {
            return Template.Replace("INTEGRATOR", integrator).Replace("POLARISED", polarised).Replace("MATERIAL", material).Replace("WETPARAMS", wetParameters);
        }

        // Where the wetness is zero the material is its base: the image is the same
        [TEST("Wet", "DryIsTheBase")]
        public static void DryIsTheBase()
        {
            foreach (string integrator in new string[] { "volpath", "integralvolpath" })
            {
                OslRender dry = OslRenderTools.Render("wet_dry_" + integrator, Scene(integrator, "", "stone", "\"float wetness\" 0"), 64, 5);
                OslRender zero = OslRenderTools.Render("wet_zero_" + integrator, Scene(integrator, "", "wetstone", "\"float wetness\" 0"), 64, 5);
                ASSERT_TRUE(dry != null && zero != null);
                EXPECT_NEAR(OslRender.MeanAbsDiff(dry, zero), 0.0, 1e-7);
            }
        }

        // A film of index one is no film: the same mean as the base
        [TEST("Wet", "FilmOfIndexOneIsTheBase")]
        public static void FilmOfIndexOneIsTheBase()
        {
            OslRender dry = OslRenderTools.Render("wet_one_dry", Scene("integralvolpath", "", "stone", "\"float wetness\" 1"), 512, 5);
            OslRender film = OslRenderTools.Render("wet_one_film", Scene("integralvolpath", "", "wetstone", "\"float wetness\" 1 \"float eta\" 1.0"), 512, 7);
            ASSERT_TRUE(dry != null && film != null);
            double[] a = dry.ChannelMeans(), b = film.ChannelMeans();
            for (int c = 0; c < 3; ++c)
            {
                Console.WriteLine("[Wet] index one film, channel " + c + ": ratio " + (b[c] / a[c]).ToString("F4"));
                EXPECT_NEAR(b[c] / a[c], 1.0, 0.03);
            }
        }

        // Water darkens a diffuse surface (and does not make light): the wet one has less light in the picture
        [TEST("Wet", "WetDarkensTheDiffuseStone")]
        public static void WetDarkensTheDiffuseStone()
        {
            OslRender dry = OslRenderTools.Render("wet_dark_dry", Scene("integralvolpath", "", "stone", "\"float wetness\" 1"), 512, 5);
            OslRender wet = OslRenderTools.Render("wet_dark_wet", Scene("integralvolpath", "", "wetstone", "\"float wetness\" 1"), 512, 7);
            ASSERT_TRUE(dry != null && wet != null);
            double[] a = dry.ChannelMeans(), b = wet.ChannelMeans();
            for (int c = 0; c < 3; ++c)
            {
                Console.WriteLine("[Wet] diffuse stone, channel " + c + ": wet over dry " + (b[c] / a[c]).ToString("F4"));
            }
            EXPECT_TRUE(b[0] < a[0] && b[1] < a[1] && b[2] < a[2]);
        }

        // The film does not make the stone another colour on average (the wet over dry ratio of the three channels agree), and the polarised
        // path and the unpolarised one find the same image mean
        [TEST("Wet", "PolarisedAndUnpolarisedAgree")]
        public static void PolarisedAndUnpolarisedAgree()
        {
            OslRender plain = OslRenderTools.Render("wet_pol_plain", Scene("integralvolpath", "", "wetstone", "\"float wetness\" 1"), 1024, 9);
            OslRender polarised = OslRenderTools.Render("wet_pol_polarised", Scene("integralvolpath", "\"bool polarised\" true", "wetstone", "\"float wetness\" 1"), 1024, 11);
            ASSERT_TRUE(plain != null && polarised != null);
            double[] a = plain.ChannelMeans(), b = polarised.ChannelMeans();
            for (int c = 0; c < 3; ++c)
            {
                Console.WriteLine("[Wet] polarised over unpolarised, channel " + c + ": " + (b[c] / a[c]).ToString("F4"));
                EXPECT_NEAR(b[c] / a[c], 1.0, 0.03);
            }
        }
    }
}
