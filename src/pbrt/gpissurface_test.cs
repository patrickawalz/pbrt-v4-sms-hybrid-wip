// (not in pbrt-v4) Tests of gpissurface.cs: the height field limit against the Beckmann and GGX conductors, the energy of a surface of
// mirrors, and the agreement of f, Sample_f and PDF.

using System;
using testing;

namespace pbrt
{
    public static unsafe class GpisSurfaceTests
    {
        private static SampledSpectrum S(Float value)
        {
            return new SampledSpectrum(value);
        }

        private static Vector3f Direction(Float cosine, Float phi)
        {
            Float sine = pbrt.SafeSqrt(1 - cosine * cosine);
            return new Vector3f(sine * std.cos(phi), sine * std.sin(phi), cosine);
        }

        // With no depth and one reflection the surface is the Beckmann or the GGX conductor of the same alphas
        [TEST("GpisSurface", "HeightFieldLimit")]
        public static void HeightFieldLimit()
        {
            foreach (bool ggx in new bool[] { false, true })
            {
                Float alphaX = 0.35f, alphaY = 0.5f;
                FullSphereNormalDistribution distribution = GpisSurfaceMaterial.Distribution(alphaX, alphaY, 1e-4f, 0, 0, ggx);
                GpisSurfaceBxDF surface = new GpisSurfaceBxDF(distribution, S(0.2f), S(3.9f), 1);
                MicrofacetDistribution classic = ggx ? new TrowbridgeReitzDistribution(alphaX, alphaY) : new BeckmannDistribution(alphaX, alphaY);
                ConductorBxDF conductor = new ConductorBxDF(classic, S(0.2f), S(3.9f));
                RNG rng = new RNG(9);
                double worst = 0;
                for (int i = 0; i < 400; ++i)
                {
                    Vector3f wo = Direction(0.05f + 0.95f * rng.Uniform<Float>(), 2 * Pi * rng.Uniform<Float>());
                    Vector3f wi = Direction(0.05f + 0.95f * rng.Uniform<Float>(), 2 * Pi * rng.Uniform<Float>());
                    Float expected = conductor.f(wo, wi, TransportMode.Radiance)[0], value = surface.f(wo, wi, TransportMode.Radiance)[0];
                    worst = Math.Max(worst, Math.Abs(value - expected) / Math.Max(expected, 1e-2f));
                }
                Console.WriteLine("MEASURE {0}: single scattering against the conductor of the height field, worst relative difference {1:E2}", ggx ? "ggx" : "beckmann", worst);
                EXPECT_LT(worst, 5e-3);
            }
        }

        // A surface of perfect mirrors returns all of the light, whatever its depth; and f, Sample_f and PDF are of one function
        [TEST("GpisSurface", "EnergyAndSampling")]
        public static void EnergyAndSampling()
        {
            Float[] depths = new Float[] { 1e-4f, 0.4f, 1.5f };
            Float[] cosines = new Float[] { 0.9f, 0.5f, 0.2f };
            foreach (bool ggx in new bool[] { false, true })
            {
                foreach (Float depth in depths)
                {
                    FullSphereNormalDistribution distribution = GpisSurfaceMaterial.Distribution(0.5f, 0.8f, depth, 0.3f, -0.2f, ggx);
                    GpisSurfaceBxDF mirrors = new GpisSurfaceBxDF(distribution, S(0f), S(1000f), 64);
                    foreach (Float cosine in cosines)
                    {
                        Vector3f wo = Direction(cosine, 0.4f);
                        RNG rng = new RNG(17);
                        int samples = 100000;
                        double walked = 0, evaluated = 0;
                        for (int i = 0; i < samples; ++i)
                        {
                            pstd.optional<BSDFSample> sampled = mirrors.Sample_f(wo, rng.Uniform<Float>(), new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()),
                                                                                 TransportMode.Radiance);
                            if ((bool)sampled)
                            {
                                walked += sampled.value().f[0] * pbrt.AbsCosTheta(sampled.value().wi);
                            }
                            Vector3f wi = pbrt.SampleCosineHemisphere(new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()));
                            if (wi.z > 0)
                            {
                                evaluated += mirrors.f(wo, wi, TransportMode.Radiance)[0] * Pi;
                            }
                        }
                        walked /= samples;
                        evaluated /= samples;
                        Console.WriteLine("MEASURE {0} depth {1} cos {2}: albedo of the walks {3:F4}, of f {4:F4}", ggx ? "ggx" : "beckmann", depth, cosine, walked, evaluated);
                        EXPECT_LT(Math.Abs(walked - 1), 0.01);
                        EXPECT_LT(Math.Abs(evaluated - 1), 0.03);
                    }
                    GpisSurfaceBxDF copper = new GpisSurfaceBxDF(distribution, S(0.2f), S(3.9f), 64);
                    BxDFCheckOptions options = new BxDFCheckOptions();
                    options.bothSides = false;
                    BxDFCheckResult result = BxDFCheck.Run(copper, "GpisSurface " + (ggx ? "ggx" : "beckmann") + " depth " + depth, options);
                    EXPECT_EQ(0, result.invalid, "negative or non finite values");
                }
            }
        }
    }
}
