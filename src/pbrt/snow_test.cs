// (not in pbrt-v4) Tests of the snow material (snow.cs).

using System;
using testing;
using static pbrt.pbrt;

namespace pbrt
{
    public static unsafe class SnowTests
    {
        static SnowBxDF Make(Float radiusMm, Float sparkle)
        {
            SampledWavelengths lambda = SampledWavelengths.SampleVisible(0.5f);
            SampledSpectrum y = default;
            for (int i = 0; i < NSpectrumSamples; ++i)
            {
                lambda[i] = i == 0 ? 450 : (i == 1 ? 550 : (i == 2 ? 650 : 800));
                y[i] = 4 * (Float)Math.Sqrt(IceAbsorption.CoAlbedo(lambda[i], radiusMm * 1e-3f, 1.6f) / (3 * (1 - 0.89f)));
            }
            BxDF facets = new DielectricBxDF(1.31f, new TrowbridgeReitzDistribution(0.3f, 0.3f));
            return new SnowBxDF(y, 0.89f, 0.05f, -0.4f, facets, sparkle, 1.31f);
        }

        // The ice absorbs far less in the blue than in the red: the table of Warren and Brandt
        [TEST("Snow", "IceTable")]
        public static void IceTable()
        {
            EXPECT_NEAR(IceAbsorption.K(450) / 9.239e-11, 1.0, 1e-3);
            EXPECT_NEAR(IceAbsorption.K(650) / 1.43e-8, 1.0, 1e-3);
            EXPECT_NEAR(IceAbsorption.K(655) / (0.5 * (1.43e-8 + 1.66e-8)), 1.0, 1e-3);
            EXPECT_TRUE(IceAbsorption.K(450) < IceAbsorption.K(550) && IceAbsorption.K(550) < IceAbsorption.K(650));
        }

        // The plane albedo of the body against the formula of the paper, exp(-y K0(mu0)): within a few percent, and never above 1
        [TEST("Snow", "PlaneAlbedo")]
        public static void PlaneAlbedo()
        {
            foreach (Float radius in new Float[] { 0.05f, 0.5f, 3f })
            {
                SnowBxDF snow = Make(radius, 0);
                foreach (Float mu0 in new Float[] { 1.0f, 0.7f, 0.4f, 0.15f })
                {
                    Float albedo = snow.BodyAlbedo(mu0, 160);
                    Float yGreen = 4 * (Float)Math.Sqrt(IceAbsorption.CoAlbedo(550, radius * 1e-3f, 1.6f) / (3 * (1 - 0.89f)));
                    Float expected = (Float)Math.Exp(-yGreen * (3.0f / 7) * (1 + 2 * mu0));
                    Console.WriteLine("[Snow] radius " + radius + " mm, mu0 " + mu0 + ": albedo " + albedo.ToString("F4") + ", asymptotic " + expected.ToString("F4"));
                    EXPECT_TRUE(albedo <= 1.0f);
                    EXPECT_NEAR(albedo / expected, 1.0, 0.08);
                }
            }
        }

        // Reciprocity, and the value against the samples: the mean of f cos / pdf over the samples is the albedo of the BxDF (the same as the integral of f cos)
        [TEST("Snow", "ReciprocityAndSampling")]
        public static void ReciprocityAndSampling()
        {
            SnowBxDF snow = Make(0.2f, 0.3f);
            Random random = new Random(5);
            for (int i = 0; i < 100; ++i)
            {
                Vector3f a = Normalize(new Vector3f((Float)random.NextDouble() - 0.5f, (Float)random.NextDouble() - 0.5f, (Float)random.NextDouble() + 0.1f));
                Vector3f b = Normalize(new Vector3f((Float)random.NextDouble() - 0.5f, (Float)random.NextDouble() - 0.5f, (Float)random.NextDouble() + 0.1f));
                SampledSpectrum fab = snow.f(a, b, TransportMode.Radiance), fba = snow.f(b, a, TransportMode.Radiance);
                EXPECT_NEAR(fab[1] / fba[1], 1.0, 2e-3);
            }
            Vector3f wo = Normalize(new Vector3f(0.4f, 0.1f, 0.8f));
            double viaSamples = 0, viaIntegral = 0;
            int n = 400000;
            for (int i = 0; i < n; ++i)
            {
                pstd.optional<BSDFSample> s = snow.Sample_f(wo, (Float)random.NextDouble(), new Point2f((Float)random.NextDouble(), (Float)random.NextDouble()), TransportMode.Radiance,
                                                            BxDFReflTransFlags.All);
                if (s.has_value() && s.value().pdf > 0)
                {
                    viaSamples += s.value().f[1] * AbsCosTheta(s.value().wi) / s.value().pdf;
                }
                Vector3f w = SampleUniformHemisphere(new Point2f((Float)random.NextDouble(), (Float)random.NextDouble()));
                viaIntegral += snow.f(wo, w, TransportMode.Radiance)[1] * AbsCosTheta(w) / UniformHemispherePDF();
            }
            viaSamples /= n;
            viaIntegral /= n;
            Console.WriteLine("[Snow] albedo by the samples " + viaSamples.ToString("F4") + ", by the integral " + viaIntegral.ToString("F4"));
            EXPECT_NEAR(viaSamples / viaIntegral, 1.0, 0.03);
        }

        // White in the blue, greyer in the red, and coarser grains absorb more
        [TEST("Snow", "ColourAndGrainSize")]
        public static void ColourAndGrainSize()
        {
            SnowBxDF fine = Make(0.05f, 0), coarse = Make(2f, 0);
            Float fineGreen = fine.BodyAlbedo(0.6f, 64), coarseGreen = coarse.BodyAlbedo(0.6f, 64);
            EXPECT_TRUE(fineGreen > 0.95f);
            EXPECT_TRUE(coarseGreen < fineGreen);
            Console.WriteLine("[Snow] fine " + fineGreen.ToString("F4") + ", coarse " + coarseGreen.ToString("F4"));
        }
        static string Scene(string integrator, string options)
        {
            return "LookAt 0 -6 3.5  0 0 0.3  0 0 1\nCamera \"perspective\" \"float fov\" 40\nSampler \"independent\"\n" +
                   "Integrator \"" + integrator + "\" \"string passorder\" \"scatter\" \"integer maxdepth\" 6 " + options + "\n" +
                   "Film \"rgb\" \"float iso\" 100 \"integer xresolution\" 16 \"integer yresolution\" 12 \"string filename\" \"out.exr\"\nWorldBegin\n" +
                   "LightSource \"infinite\" \"rgb L\" [0.3 0.4 0.6]\nLightSource \"distant\" \"point3 from\" [-2 -3 4] \"point3 to\" [0 0 0] \"rgb L\" [3 3 3]\n" +
                   "AttributeBegin\n  Material \"snow\" \"float grainradius\" 0.3 \"float sparkle\" 0.4\n  Shape \"trianglemesh\" \"integer indices\" [0 1 2 0 2 3] \"point2 uv\" [0 0 1 0 1 1 0 1] \"point3 P\" [-4 -4 0 4 -4 0 4 4 0 -4 4 0]\nAttributeEnd\n" +
                   "AttributeBegin\n  Translate 0 0 0.9\n  Material \"snow\" \"float grainradius\" 1\n  Shape \"sphere\" \"float radius\" 0.8\nAttributeEnd\n";
        }

        // The four integrators give one image of a snow scene (the glitter included), and the polarised walk too
        [TEST("Snow", "IntegratorsAgree")]
        public static void IntegratorsAgree()
        {
            OslRender reference = OslRenderTools.Render("snow_ref", Scene("volpath", ""), 384, 9);
            ASSERT_TRUE(reference != null);
            double[] expected = reference.ChannelMeans();
            foreach (string integrator in new string[] { "integralvolpath", "bdpt", "integralbdpt" })
            {
                foreach (string options in new string[] { "", "\"bool polarised\" true" })
                {
                    OslRender render = OslRenderTools.Render("snow_" + integrator + (options.Length > 0 ? "p" : ""), Scene(integrator, options), 384, 11);
                    ASSERT_TRUE(render != null);
                    double[] mean = render.ChannelMeans();
                    for (int c = 0; c < 3; ++c)
                    {
                        Console.WriteLine("[Snow] " + integrator + " " + options + " channel " + c + ": " + mean[c].ToString("F4") + " against " + expected[c].ToString("F4") + ", ratio " + (mean[c] / expected[c]).ToString("F4"));
                        EXPECT_NEAR(mean[c] / expected[c], 1.0, 0.05);
                    }
                }
            }
        }
    }
}
