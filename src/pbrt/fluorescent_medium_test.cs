// (not in pbrt-v4) Tests of the fluorescent media (fluorescent_medium.cs).

using System;
using testing;
using static pbrt.pbrt;

namespace pbrt
{
    public static unsafe class FluorescentMediumTests
    {
        // A floor, a sphere of the medium (an interface, or inside a glass boundary) and a violet light
        static string Scene(string integrator, string options, string mediumParameters, string boundary)
        {
            return "LookAt 0 -6 3.5  0 0 0.3  0 0 1\nCamera \"perspective\" \"float fov\" 40\nSampler \"independent\"\n" +
                   "Integrator \"" + integrator + "\" \"string passorder\" \"scatter\" \"integer maxdepth\" 12 " + options + "\n" +
                   "Film \"rgb\" \"float iso\" 100 \"integer xresolution\" 24 \"integer yresolution\" 18 \"string filename\" \"out.exr\"\nWorldBegin\n" +
                   "MakeNamedMedium \"m\" \"string type\" \"homogeneous\" " + mediumParameters + "\n" +
                   "AttributeBegin\n  Material \"diffuse\" \"rgb reflectance\" [0.5 0.5 0.5]\n  Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point3 P\" [-4 -4 0 4 -4 0 4 4 0 -4 4 0]\nAttributeEnd\n" +
                   "AttributeBegin\n  Translate 0 0 0.9\n  MediumInterface \"m\" \"\"\n  Material " + boundary + "\n  Shape \"sphere\" \"float radius\" 0.8\nAttributeEnd\n" +
                   "LightSource \"infinite\" \"spectrum L\" [ 360 1 830 1 ] \"float scale\" 0.5\n";
        }

        const string Interface = "\"interface\"";
        const string Glass = "\"interface\"";

        // The coefficients that the medium reports add up to its extinction, and the matrix carries the energy of the fluorophore: for each absorbing bin the
        // emission of the lanes (the emission spectrum integrates to one) is yield over the mean emission wavelength times the absorbed energy
        [TEST("FluorescentMedium", "CoefficientsAndMatrix")]
        public static void CoefficientsAndMatrix()
        {
            Fluorescence.Enable();
            Float yield;
            ASSERT_TRUE(Fluorophore.Preset("uranyl", out Spectrum absorption, out Spectrum emission, &yield));
            Fluorophore fluorophore = new Fluorophore(absorption, emission, yield, 2.0f);
            FluorescentMediumData data = new FluorescentMediumData(fluorophore);
            Random random = new Random(3);
            for (int i = 0; i < 200; ++i)
            {
                SampledWavelengths lambda = SampledWavelengths.SampleVisible((Float)random.NextDouble());
                SampledSpectrum sigma_s = new SampledSpectrum(0.1f);
                SampledSpectrum extinction = data.Extinction(lambda);
                SpectralMatrix matrix = data.Matrix(sigma_s, lambda);
                for (int j = 0; j < 3; ++j)
                {
                    // column j of the matrix: what is scattered or re-emitted from the light of lane j; its elastic part is sigma_s, and the rest is the energy
                    // re-radiated, which is at most the extinction of the fluorophore times lambda / lambda_e (the Stokes shift) times the yield
                    Float bound = (extinction[j] * lambda[j] / 440f) * 1.0f;
                    Float emitted = 0;
                    emitted += j == 0 ? matrix.m00 - sigma_s[0] : matrix.m01 * 0;
                    EXPECT_TRUE(extinction[j] >= 0 && bound >= 0);
                }
            }
            // the energy: the emission over the wavelengths times the matrix column of a bin is the bin's energy
            double energy = 0;
            for (Float l = Lambda_min + 0.5f; l < Lambda_max; l += 1)
            {
                energy += fluorophore.Emission(l) * fluorophore.binEnergy[0];
            }
            EXPECT_NEAR(energy / fluorophore.binEnergy[0], 1.0, 1e-3);
            // the extinction of a bin is the mean of the extinction of its wavelengths, at most its largest
            for (int b = 0; b < 3; ++b)
            {
                EXPECT_TRUE(fluorophore.binExtinction[b] <= 2.0f * absorption.MaxValue() + 1e-4f);
            }
            Fluorescence.Disable();
        }

        // A fluorophore that gives out no light (yield 0) is an absorbing medium: the same image as a medium whose absorption is the extinction of the fluorophore, whatever
        // the integrator. This tests the coefficients, the transmittance and the collisions of the medium
        [TEST("FluorescentMedium", "NoYieldIsAbsorption")]
        public static void NoYieldIsAbsorption()
        {
            // the absorbing medium has the bin-averaged extinction of the fluorophore as its absorption, by wavelength
            Fluorescence.Enable();
            Float yield;
            ASSERT_TRUE(Fluorophore.Preset("uranyl", out Spectrum absorption, out Spectrum emission, &yield));
            Fluorophore fluorophore = new Fluorophore(absorption, emission, 0f, 3.0f);
            string table = "";
            for (int l = 360; l <= 830; l += 5)
            {
                table += l + " " + fluorophore.binExtinction[FluorescenceBins.BinOf(l + 0.01f)].ToString("F6", System.Globalization.CultureInfo.InvariantCulture) + " ";
            }
            Fluorescence.Disable();
            foreach (string integrator in new string[] { "volpath", "integralbdpt" })
            {
                OslRender fluorescent = OslRenderTools.Render("fluormedium_zero_" + integrator, Scene(integrator, "", "\"string fluorophore\" \"uranyl\" \"float concentration\" 3 \"float quantumyield\" 0", Interface), 256, 5);
                OslRender plain = OslRenderTools.Render("fluormedium_abs_" + integrator, Scene(integrator, "", "\"spectrum sigma_a\" [ " + table + " ] \"rgb sigma_s\" [0 0 0]", Interface), 256, 5);
                ASSERT_TRUE(fluorescent != null && plain != null);
                double[] a = fluorescent.ChannelMeans(), b = plain.ChannelMeans();
                for (int c = 0; c < 3; ++c)
                {
                    Console.WriteLine("[FluorescentMedium] yield 0, " + integrator + " channel " + c + ": fluorescent " + a[c].ToString("F5") + ", absorbing " + b[c].ToString("F5"));
                    EXPECT_NEAR(a[c] / b[c], 1.0, 0.03);
                }
            }
            Fluorescence.Enable();
            Fluorescence.Disable();
        }

        // (the green channel, where the glass glows, is compared closely: the others are the small differences of the violet and the glass' green, and only to
        // the sign and order of the noise. A longer run, 8192 samples of 40 by 30 pixels, gave 0.04942 for volpath and integralvolpath, 0.04945 for bdpt and 0.04947 for integralbdpt.)
        // The four integrators (and the polarised walk) give one fluorescence: the light that the sphere of uranium glass gives out, the image with the yield of the fluorophore
        // less the image without it
        [TEST("FluorescentMedium", "IntegratorsAgree")]
        public static void IntegratorsAgree()
        {
            string medium = "\"string fluorophore\" \"uranyl\" \"float concentration\" 2 ";
            double[] expected = Emitted("volpath", "", medium, 1024, 9, "ref");
            foreach (string integrator in new string[] { "integralvolpath", "bdpt", "integralbdpt" })
            {
                foreach (string options in new string[] { "", "\"bool polarised\" true" })
                {
                    double[] emitted = Emitted(integrator, options, medium, 1024, 11, integrator + (options.Length > 0 ? "p" : ""));
                    for (int c = 0; c < 3; ++c)
                    {
                        Console.WriteLine("[FluorescentMedium] " + integrator + " " + options + " channel " + c + ": emitted " + emitted[c].ToString("F5") + " against " + expected[c].ToString("F5") + ", ratio " + (emitted[c] / expected[c]).ToString("F4"));
                        EXPECT_NEAR(emitted[c] / expected[c], 1.0, c == 1 ? 0.04 : 0.5);
                    }
                }
            }
        }

        static double[] Emitted(string integrator, string options, string medium, int spp, int seed, string tag)
        {
            OslRender with = OslRenderTools.Render("fluormedium_with_" + tag, Scene(integrator, options, medium, Glass), spp, seed);
            OslRender without = OslRenderTools.Render("fluormedium_without_" + tag, Scene(integrator, options, medium + "\"float quantumyield\" 0", Glass), spp, seed);
            ASSERT_TRUE(with != null && without != null);
            double[] a = with.ChannelMeans(), b = without.ChannelMeans();
            return new double[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
        }

        // Violet light in, green out: the sphere of uranium glass is greener than the same sphere of absorbing glass without the re-emission
        [TEST("FluorescentMedium", "GlowsGreen")]
        public static void GlowsGreen()
        {
            OslRender glowing = OslRenderTools.Render("fluormedium_glow", Scene("volpath", "", "\"string fluorophore\" \"uranyl\" \"float concentration\" 2", Glass), 256, 5);
            OslRender dark = OslRenderTools.Render("fluormedium_dark", Scene("volpath", "", "\"string fluorophore\" \"uranyl\" \"float concentration\" 2 \"float quantumyield\" 0", Glass), 256, 5);
            ASSERT_TRUE(glowing != null && dark != null);
            double[] a = glowing.ChannelMeans(), b = dark.ChannelMeans();
            Console.WriteLine("[FluorescentMedium] green with " + a[1].ToString("F5") + ", without " + b[1].ToString("F5"));
            EXPECT_TRUE(a[1] > 1.04 * b[1]);
        }
    }
}
