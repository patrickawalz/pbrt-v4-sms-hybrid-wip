// (not in pbrt-v4) Tests of energypreservation.cs: the fitted albedo against the albedo of the single scattering lobe, and the
// albedo of the scaled lobe against the single scattering lobe and against the walk of Heitz et al. 2016.

using System;
using testing;

namespace pbrt
{
    public static unsafe class EnergyPreservationTests
    {
        private static SampledSpectrum S(Float value)
        {
            return new SampledSpectrum(value);
        }

        // The albedo of a lobe for the direction wo, by its own sampling, in Radiance mode
        private static Float SampledAlbedo(BxDF bxdf, Vector3f wo, int samples, ulong seed, TransportMode mode)
        {
            RNG rng = new RNG(seed);
            double sum = 0;
            for (int i = 0; i < samples; ++i)
            {
                pstd.optional<BSDFSample> sampled = bxdf.Sample_f(wo, rng.Uniform<Float>(), new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()),
                                                                  mode);
                if ((bool)sampled && sampled.value().pdf > 0)
                {
                    sum += sampled.value().f[0] * std.abs(sampled.value().wi.z) / sampled.value().pdf;
                }
            }
            return (Float)(sum / samples);
        }

        // The part of the energy that a lobe keeps for the direction wo of the eye: the albedo in radiance, with the square of the
        // relative index of the other side on what is transmitted
        private static Float SampledEnergy(BxDF bxdf, Vector3f wo, Float relative, int samples, ulong seed)
        {
            RNG rng = new RNG(seed);
            double sum = 0;
            for (int i = 0; i < samples; ++i)
            {
                pstd.optional<BSDFSample> sampled = bxdf.Sample_f(wo, rng.Uniform<Float>(), new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()),
                                                                  TransportMode.Radiance);
                if ((bool)sampled && sampled.value().pdf > 0)
                {
                    Float weight = sampled.value().f[0] * std.abs(sampled.value().wi.z) / sampled.value().pdf;
                    sum += sampled.value().wi.z * wo.z > 0 ? weight : weight * relative * relative;
                }
            }
            return (Float)(sum / samples);
        }

        // The albedo of the GGX lobe without Fresnel and with the separable masking G1(wo) G1(wi): what the paper's code integrates
        private static Float SeparableAlbedo(TrowbridgeReitzDistribution distribution, Vector3f wo, int samples, ulong seed)
        {
            BxDF lobe = new ConductorBxDF(distribution, S(0f), S(1000f));
            RNG rng = new RNG(seed);
            double sum = 0;
            for (int i = 0; i < samples; ++i)
            {
                pstd.optional<BSDFSample> sampled = lobe.Sample_f(wo, rng.Uniform<Float>(), new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()),
                                                                  TransportMode.Radiance);
                if ((bool)sampled && sampled.value().pdf > 0)
                {
                    Vector3f wi = sampled.value().wi;
                    sum += sampled.value().f[0] * std.abs(wi.z) / sampled.value().pdf * distribution.G1(wo) * distribution.G1(wi) / distribution.G(wo, wi);
                }
            }
            return (Float)(sum / samples);
        }

        // The fit of the conductors is the albedo of the GGX lobe without Fresnel: a conductor that reflects everything
        [TEST("EnergyPreservation", "ConductorFit")]
        public static void ConductorFit()
        {
            Float worst = 0;
            foreach (Float alpha in new Float[] { 0.1f, 0.3f, 0.6f, 0.9f })
            {
                foreach (Float cosine in new Float[] { 0.95f, 0.7f, 0.4f, 0.15f })
                {
                    TrowbridgeReitzDistribution distribution = new TrowbridgeReitzDistribution(alpha, alpha);
                    Vector3f wo = new Vector3f(std.sqrt(1f - cosine * cosine), 0f, cosine);
                    Float measured = SeparableAlbedo(distribution, wo, 200000, 7);
                    Float fitted = EnergyPreservation.ConductorAlbedo(alpha, cosine);
                    Console.WriteLine("MEASURE conductor fit alpha {0} cos {1}: lobe {2:F4}, fit {3:F4}", alpha, cosine, measured, fitted);
                    worst = std.max(worst, std.abs(measured - fitted));
                }
            }
            // (the fit: a mean error of 4e-3 and 2.7e-2 at its worst over the table of the paper's code)
            EXPECT_LT(worst, 0.03f);
        }

        [TEST("EnergyPreservation", "Conductor")]
        public static void Conductor()
        {
            Float[] alphas = new Float[] { 0.3f, 0.6f, 0.9f };
            Float[] cosines = new Float[] { 0.9f, 0.5f, 0.2f };
            for (int a = 0; a < alphas.Length; ++a)
            {
                TrowbridgeReitzDistribution distribution = new TrowbridgeReitzDistribution(alphas[a], alphas[a]);
                // A conductor that reflects everything: the scaled lobe returns all of the light
                EnergyPreservingBxDF white = new EnergyPreservingBxDF(new ConductorBxDF(distribution, S(0f), S(1000f)), distribution);
                BxDF single = new ConductorBxDF(distribution, S(0.2f), S(3.9f));
                EnergyPreservingBxDF preserved = new EnergyPreservingBxDF(new ConductorBxDF(distribution, S(0.2f), S(3.9f)), distribution);
                MultiScatterConductorBxDF walk = new MultiScatterConductorBxDF(distribution, new MicrosurfaceHeightUniform(), S(0.2f), S(3.9f), 32);
                for (int c = 0; c < cosines.Length; ++c)
                {
                    Vector3f wo = new Vector3f(std.sqrt(1f - cosines[c] * cosines[c]), 0f, cosines[c]);
                    Float albedoWhite = SampledAlbedo(white, wo, 200000, 3, TransportMode.Radiance);
                    Float albedoSingle = SampledAlbedo(single, wo, 200000, 3, TransportMode.Radiance);
                    Float albedoPreserved = SampledAlbedo(preserved, wo, 200000, 3, TransportMode.Radiance);
                    Float albedoWalk = SampledAlbedo(walk, wo, 200000, 3, TransportMode.Radiance);
                    Console.WriteLine("MEASURE conductor alpha {0} cos {1}: white {2:F4}; single {3:F4}, energy preservation {4:F4}, walk {5:F4}", alphas[a],
                                      cosines[c], albedoWhite, albedoSingle, albedoPreserved, albedoWalk);
                    EXPECT_LT(std.abs(albedoWhite - 1f), 0.03f, "a white conductor does not return all of the light");
                    EXPECT_GT(albedoPreserved, albedoSingle - 1e-3f);
                    EXPECT_LT(std.abs(albedoPreserved - albedoWalk), 0.06f, "the scaled lobe is far from the walk");
                    EXPECT_LT(std.abs(albedoPreserved - albedoWalk), std.abs(albedoSingle - albedoWalk) + 0.01f, "further from the walk than the single lobe");
                }
                BxDFCheckOptions options = new BxDFCheckOptions();
                options.bothSides = false;
                BxDFCheckResult result = BxDFCheck.Run(preserved, "EnergyPreserving conductor alpha " + alphas[a], options);
                EXPECT_EQ(0, result.invalid, "negative or non finite values");
                EXPECT_LT(result.sampleF, 2e-3);
                EXPECT_LT(result.samplePdf, 2e-3);
            }
        }

        [TEST("EnergyPreservation", "Dielectric")]
        public static void Dielectric()
        {
            Float[] etas = new Float[] { 1.33f, 1.5f, 2.0f };
            Float[] alphas = new Float[] { 0.3f, 0.7f };
            Float[] cosines = new Float[] { 0.9f, 0.5f, 0.2f };
            for (int e = 0; e < etas.Length; ++e)
            {
                for (int a = 0; a < alphas.Length; ++a)
                {
                    TrowbridgeReitzDistribution distribution = new TrowbridgeReitzDistribution(alphas[a], alphas[a]);
                    BxDF single = new DielectricBxDF(etas[e], distribution);
                    EnergyPreservingBxDF preserved = new EnergyPreservingBxDF(new DielectricBxDF(etas[e], distribution), distribution);
                    MultiScatterDielectricBxDF walk = new MultiScatterDielectricBxDF(distribution, new MicrosurfaceHeightUniform(), etas[e], 32);
                    for (int c = 0; c < cosines.Length; ++c)
                    {
                        foreach (Float sign in new Float[] { 1f, -1f })
                        {
                            Vector3f wo = new Vector3f(std.sqrt(1f - cosines[c] * cosines[c]), 0f, sign * cosines[c]);
                            Float albedoSingle = SampledAlbedo(single, wo, 200000, 5, TransportMode.Radiance);
                            Float albedoPreserved = SampledAlbedo(preserved, wo, 200000, 5, TransportMode.Radiance);
                            Float albedoWalk = SampledAlbedo(walk, wo, 200000, 5, TransportMode.Radiance);
                            // In energy: the transmitted part without the square of the index that radiance has on it
                            Float relative = sign > 0 ? etas[e] : 1f / etas[e];
                            Float energySingle = SampledEnergy(single, wo, relative, 200000, 5);
                            Float energyPreserved = SampledEnergy(preserved, wo, relative, 200000, 5);
                            Float energyWalk = SampledEnergy(walk, wo, relative, 200000, 5);
                            Console.WriteLine("MEASURE dielectric eta {0} alpha {1} cos {2}: radiance single {3:F4}, energy preservation {4:F4}, walk {5:F4}; " +
                                              "energy single {6:F4}, energy preservation {7:F4}, walk {8:F4}",
                                              etas[e], alphas[a], sign * cosines[c], albedoSingle, albedoPreserved, albedoWalk, energySingle, energyPreserved,
                                              energyWalk);
                            EXPECT_LT(std.abs(energyPreserved - 1f), 0.08f, "the scaled lobe does not keep the energy");
                            EXPECT_LT(std.abs(albedoPreserved - albedoWalk), std.abs(albedoSingle - albedoWalk) + 0.03f, "further from the walk than the single lobe");
                        }
                    }
                }
            }
        }
    }
}
