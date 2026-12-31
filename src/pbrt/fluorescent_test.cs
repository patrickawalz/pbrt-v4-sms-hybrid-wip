// (not in pbrt-v4) Tests of the fluorescent material and of the three wavelengths it asks for (fluorescent.cs).

using System;
using testing;
using static pbrt.pbrt;

namespace pbrt
{
    public static unsafe class FluorescentTests
    {
        const string Surfaces = "AttributeBegin\n  Material MATERIAL\n  Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-4 -4 0 4 -4 0 4 4 0 -4 4 0]\nAttributeEnd\n" +
                                "AttributeBegin\n  Material \"diffuse\" \"rgb reflectance\" [0.5 0.5 0.5]\n  Translate 0 0 0.5\n  Shape \"sphere\" \"float radius\" 0.5\nAttributeEnd\n" +
                                "AttributeBegin\n  Translate 0 0 3\n  AreaLightSource \"diffuse\" \"spectrum L\" [ 400 0 430 1 480 1 500 0 ] \"float power\" 300 \"bool twosided\" false\n" +
                                "  Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-1 -1 0 -1 1 0 1 1 0 1 -1 0]\nAttributeEnd\n";

        const string Diffuse = "\"diffuse\" \"rgb reflectance\" [0.5 0.5 0.5]";
        const string Fluorescein = "\"fluorescent\" \"rgb reflectance\" [0.5 0.5 0.5] \"string fluorophore\" \"fluorescein\"";

        static string Scene(string integrator, string integratorOptions, string material)
        {
            return "LookAt 0 -6 3.5  0 0 0.3  0 0 1\nCamera \"perspective\" \"float fov\" 40\nSampler \"independent\"\n" +
                   "Integrator \"" + integrator + "\" \"string passorder\" \"scatter\" \"integer maxdepth\" 6 " + integratorOptions + "\n" +
                   "Film \"rgb\" \"float iso\" 100 \"integer xresolution\" 40 \"integer yresolution\" 30 \"string filename\" \"out.exr\"\nWorldBegin\n" +
                   Surfaces.Replace("MATERIAL", material);
        }

        // The three bins hold a third of the visible wavelengths' density each, so that the lanes of one path (u, u + 1/3, u + 2/3) have one wavelength per bin
        [TEST("Fluorescent", "OneWavelengthInEachBin")]
        public static void OneWavelengthInEachBin()
        {
            Fluorescence.Enable();
            Random random = new Random(7);
            for (int i = 0; i < 2000; ++i)
            {
                SampledWavelengths lambda = SampledWavelengths.SampleVisible((Float)random.NextDouble());
                bool[] seen = new bool[3];
                for (int lane = 0; lane < 3; ++lane)
                {
                    seen[FluorescenceBins.BinOf(lambda[lane])] = true;
                }
                EXPECT_TRUE(seen[0] && seen[1] && seen[2]);
            }
            Fluorescence.Disable();
        }

        // The rows of the matrix: the elastic part on the diagonal, and the energy that a bin absorbs comes out as quantum yield times the ratio of the mean emission
        // wavelength to the wavelength: the emission of every lane sums (over the emission spectrum) to the absorbed energy times the yield
        [TEST("Fluorescent", "EmissionShapeIsNormalised")]
        public static void EmissionShapeIsNormalised()
        {
            Spectrum absorption, emission;
            Float yield;
            ASSERT_TRUE(Fluorophore.Preset("fluorescein", out absorption, out emission, out yield));
            Fluorophore fluorophore = new Fluorophore(absorption, emission, yield, 1.0f);
            double integral = 0;
            for (Float l = Lambda_min + 0.5f; l < Lambda_max; l += 1)
            {
                integral += fluorophore.Emission(l);
            }
            EXPECT_NEAR(integral, 1.0, 1e-3);
            for (int b = 0; b < 3; ++b)
            {
                EXPECT_TRUE(fluorophore.binAbsorption[b] >= 0);
            }
            // fluorescein takes in the blue and green and none of the red bin
            EXPECT_TRUE(fluorophore.binAbsorption[0] + fluorophore.binAbsorption[1] > 10 * fluorophore.binAbsorption[2]);
        }

        // A fluorophore that does not absorb is a diffuse surface: the same image from every integrator
        [TEST("Fluorescent", "NoAbsorptionIsDiffuse")]
        public static void NoAbsorptionIsDiffuse()
        {
            foreach (string integrator in new string[] { "volpath", "integralbdpt" })
            {
                OslRender plain = OslRenderTools.Render("fluor_plain_" + integrator, Scene(integrator, "", Diffuse), 256, 5);
                OslRender none = OslRenderTools.Render("fluor_none_" + integrator, Scene(integrator, "", "\"fluorescent\" \"rgb reflectance\" [0.5 0.5 0.5] \"float concentration\" 0 \"string fluorophore\" \"fluorescein\""), 256, 5);
                ASSERT_TRUE(plain != null && none != null);
                double[] a = plain.ChannelMeans(), b = none.ChannelMeans();
                for (int c = 0; c < 3; ++c)
                {
                    Console.WriteLine("[Fluorescent] no absorption, " + integrator + " channel " + c + ": diffuse " + a[c].ToString("F5") + ", fluorescent " + b[c].ToString("F5"));
                    // (the light is a blue band: the red and green of the image are near zero, so they are compared by their difference to the blue)
                    EXPECT_NEAR((b[c] - a[c]) / a[2], 0.0, 0.003);
                }
            }
        }

        // The four integrators and the polarised walk give one image
        [TEST("Fluorescent", "IntegratorsAgree")]
        public static void IntegratorsAgree()
        {
            string material = Fluorescein;
            OslRender reference = OslRenderTools.Render("fluor_ref", Scene("volpath", "", material), 512, 9);
            ASSERT_TRUE(reference != null);
            double[] expected = reference.ChannelMeans();
            foreach (string integrator in new string[] { "integralvolpath", "bdpt", "integralbdpt" })
            {
                foreach (string options in new string[] { "", "\"bool polarised\" true" })
                {
                    OslRender render = OslRenderTools.Render("fluor_" + integrator + (options.Length > 0 ? "p" : ""), Scene(integrator, options, material), 512, 11);
                    ASSERT_TRUE(render != null);
                    double[] means = render.ChannelMeans();
                    for (int c = 1; c < 3; ++c)
                    {
                        Console.WriteLine("[Fluorescent] " + integrator + " " + options + " channel " + c + ": ratio " + (means[c] / expected[c]).ToString("F4"));
                        EXPECT_NEAR(means[c] / expected[c], 1.0, 0.03);
                    }
                }
            }
        }

        // Fluorescence adds light: under a blue-band light the fluorescent floor is brighter in green than the same floor without the dye
        [TEST("Fluorescent", "ReEmissionAddsGreen")]
        public static void ReEmissionAddsGreen()
        {
            OslRender plain = OslRenderTools.Render("fluor_green_plain", Scene("volpath", "", Diffuse), 256, 5);
            OslRender dye = OslRenderTools.Render("fluor_green_dye", Scene("volpath", "", Fluorescein), 256, 5);
            ASSERT_TRUE(plain != null && dye != null);
            EXPECT_TRUE(dye.ChannelMeans()[1] > 1.5 * plain.ChannelMeans()[1]);
        }
    }
}
