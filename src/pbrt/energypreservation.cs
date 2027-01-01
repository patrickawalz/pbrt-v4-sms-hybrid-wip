// (not in pbrt-v4) energypreservation.cs
//
// Sforza and Pellacini, "Enforcing Energy Preservation in Microfacet Models" (STAG 2022): the directional albedo of the single
// scattering GGX lobe as a rational polynomial of degree three, in the place of a table, and the lobe scaled by it so that the
// energy its microsurface loses to the second and later bounces is put back.
//   conductor   f (1 + F0 (1 - Ess) / Ess)                (their equations 1 and 13, after Turquin 2019)
//   dielectric  (f_R + f_T) / Ess                          (their equation 19)
//   glossy      the albedo of the specular layer over a diffuse one (their equation 17): GlossyAlbedo
// The coefficients are those of resources/coefficients of the code of the paper (conductors.csv, dielectrics.csv,
// dielectrics_inv_eta.csv, glossy.csv), in the order that its fit.py has them: the monomials of scikit-learn's
// PolynomialFeatures(3) over (roughness, cosine) or (reflectivity, roughness, cosine), the numerator first, then the denominator
// without its constant 1. The roughness of the fits is the square root of the alpha of GGX, and the reflectivity runs from
// F0 = 0.0125 to 0.25 (an index from 1.25 to 3) over [0, 1].
//
// This is a model of the energy of the multiple scattering, not its shape: the walk of Heitz et al. 2016
// (MultiScatterConductorBxDF, MultiScatterDielectricBxDF) is what it approximates. The fits are for the isotropic GGX
// distribution; an anisotropic one is given the geometric mean of its two alphas. The scale is that of the direction of the
// eye (wo in Radiance mode, wi in Importance mode), as for LuxCompensatedBxDF, so the two directions of transport agree.

using System;
using Attenuation = pbrt.PolarisedLightSystem.Attenuation;

namespace pbrt
{
    // EnergyPreservation Definition
    public static class EnergyPreservation
    {
        private static readonly Float[] Conductors =
        {
            1.0247217f, -10.984229f, 10.918318f, 46.93353f, -54.779343f, 21.742077f,
            -30.368898f, 31.919222f, -8.013965f, -6.2407165f, -10.218104f, 10.955399f,
            44.08196f, -55.33452f, 21.437538f, -23.744568f, 33.265057f, -7.9268975f,
            -5.930959f
        };

        private static readonly Float[] Dielectrics =
        {
            0.88204753f, 2.9100745f, -0.48650393f, -0.6869693f, -2.6111116f, 1.280099f,
            -3.0361037f, 6.0099907f, 1.5584689f, 5.0413747f, 0.08679456f, 1.7977521f,
            2.4122913f, 3.0965478f, -13.059173f, 6.5015526f, -5.8326087f, 2.8601415f,
            -2.823629f, -1.9989978f, 2.576616f, -0.88472295f, -0.2968001f, -1.9873656f,
            7.7758255f, 11.823093f, 11.806131f, 0.77912694f, 8.370924f, -0.21419774f,
            -3.3057156f, -7.3967423f, 26.120386f, -38.740086f, 18.952562f, -7.097557f,
            0.06018523f, -1.6995846f, -4.2700834f
        };

        private static readonly Float[] DielectricsInverseEta =
        {
            0.9058252f, 0.66886765f, -0.5890898f, -2.6440134f, 0.07883829f, -0.12923713f,
            -1.3578774f, 0.14004363f, 1.4652854f, 2.3356364f, 0.01411426f, -0.03098078f,
            -0.09350643f, -0.02803441f, 0.20931004f, 0.6555231f, -0.05532918f, -0.04199969f,
            -0.9421887f, -0.5506359f, 0.69983786f, -0.25523397f, -3.26283f, 0.02724928f,
            -0.11726277f, -1.3839414f, 0.05079598f, 0.6582459f, 3.4458249f, -0.00991515f,
            -0.01989372f, 0.00908284f, -0.02355992f, 0.16388047f, 0.63573486f, 0.00930539f,
            -0.02168169f, -0.43173444f, -1.1592134f
        };

        // (not in the paper) The tables of the paper's code for the dielectrics hold the albedo in radiance: the reflected part plus
        // the transmitted part with the square of the index on it (over it, going in; times it, coming out), which is not 1 for a
        // surface that loses nothing. These two are fitted, with the fit.py of the paper's code, to the same tables weighted back to
        // energy (reflected + eta^2 transmitted going in, reflected + transmitted / eta^2 coming out): 1 where nothing is lost.
        private static readonly Float[] DielectricsEnergy =
        {
            1.02753389f, -0.176554739f, -2.54932952f, 13.7110186f, -1.43235278f, 4.6084404f,
            15.9869404f, 2.74756575f, -17.9014549f, 12.1239433f, 1.3811841f, -1.1292944f,
            0.354776978f, -2.2474339f, -11.2325125f, -14.2627296f, -0.774456084f, 7.14152193f,
            0.898333073f, 1.09054744f, -0.102097407f, -1.52189887f, 13.8278999f, -1.56030297f,
            4.4141717f, 16.0024815f, -0.817115366f, -17.0200195f, 10.9633093f, 1.46421111f,
            -0.965878785f, 0.119439133f, -1.9944427f, -9.4881115f, -14.4755983f, 3.12902927f,
            10.2534018f, -2.47706318f, 2.55300045f
        };

        private static readonly Float[] DielectricsInverseEtaEnergy =
        {
            0.995428622f, 1.25709152f, -2.85352135f, -0.83349669f, -1.37809289f, 1.89534068f,
            -1.58940291f, 3.80304837f, -1.62281728f, 3.19528198f, -0.446601033f, 1.3155154f,
            1.37014079f, -1.64896703f, -1.91253352f, 0.907738209f, -1.8865298f, 2.80350471f,
            -2.27663875f, -0.741061091f, 1.29539692f, -2.45048118f, -1.03758168f, -1.36944807f,
            2.00178218f, -1.79180801f, 3.14808702f, -2.15347385f, 3.66737056f, -0.470022887f,
            0.946991384f, 1.52999628f, -1.03522027f, -1.85223472f, 0.935604036f, -1.20271063f,
            3.23279023f, -2.18684173f, -0.98949492f
        };

        private static readonly Float[] Glossy =
        {
            0.04301317f, 132.98329f, -0.9273584f, -0.61434704f, -262.23462f, -137.75214f,
            -234.72151f, 5.125822f, -0.37465897f, 9.284745f, 129.71187f, 171.82188f,
            400.04813f, 206.99231f, 1.0847985f, 428.02484f, -2.2108653f, -6.056363f,
            0.95864034f, -11.775469f, 139.43494f, -24.177433f, -3.7300687f, -253.77824f,
            6.717145f, 98.03935f, 153.19194f, -184.53282f, 230.02286f, 113.9376f,
            66.64211f, 108.315094f, 23.577564f, 120.04127f, 102.90899f, 17.030241f,
            25.947954f, 75.77901f, 49.348934f
        };

        // The rational polynomial of degree three in two variables: the monomials 1, a, b, a^2, a b, b^2, a^3, a^2 b, a b^2, b^3
        private static Float RationalPolynomial(Float[] c, Float a, Float b)
        {
            Float a2 = a * a, b2 = b * b;
            Float numerator = c[0] + c[1] * a + c[2] * b + c[3] * a2 + c[4] * a * b + c[5] * b2 + c[6] * a2 * a + c[7] * a2 * b +
                              c[8] * a * b2 + c[9] * b2 * b;
            Float denominator = 1 + c[10] * a + c[11] * b + c[12] * a2 + c[13] * a * b + c[14] * b2 + c[15] * a2 * a + c[16] * a2 * b +
                                c[17] * a * b2 + c[18] * b2 * b;
            return numerator / denominator;
        }

        // The same in three variables: 1; a, b, c; a^2, a b, a c, b^2, b c, c^2; a^3, a^2 b, a^2 c, a b^2, a b c, a c^2, b^3, b^2 c,
        // b c^2, c^3
        private static Float RationalPolynomial(Float[] k, Float a, Float b, Float c)
        {
            Float a2 = a * a, b2 = b * b, c2 = c * c;
            Float numerator = k[0] + k[1] * a + k[2] * b + k[3] * c + k[4] * a2 + k[5] * a * b + k[6] * a * c + k[7] * b2 + k[8] * b * c +
                              k[9] * c2 + k[10] * a2 * a + k[11] * a2 * b + k[12] * a2 * c + k[13] * a * b2 + k[14] * a * b * c +
                              k[15] * a * c2 + k[16] * b2 * b + k[17] * b2 * c + k[18] * b * c2 + k[19] * c2 * c;
            Float denominator = 1 + k[20] * a + k[21] * b + k[22] * c + k[23] * a2 + k[24] * a * b + k[25] * a * c + k[26] * b2 +
                                k[27] * b * c + k[28] * c2 + k[29] * a2 * a + k[30] * a2 * b + k[31] * a2 * c + k[32] * a * b2 +
                                k[33] * a * b * c + k[34] * a * c2 + k[35] * b2 * b + k[36] * b2 * c + k[37] * b * c2 + k[38] * c2 * c;
            return numerator / denominator;
        }

        // The place of an index of refraction on the reflectivity axis of the fits
        private static Float Reflectivity(Float eta)
        {
            Float root = (eta - 1) / (eta + 1);
            return pbrt.Clamp((root * root - 0.0125f) / (0.25f - 0.0125f), 0, 1);
        }

        // The directional albedo of the GGX lobe of the given alpha without its Fresnel term, seen from the cosine mu
        public static Float ConductorAlbedo(Float alpha, Float mu)
        {
            return RationalPolynomial(Conductors, pbrt.Clamp(std.sqrt(alpha), 0, 1), pbrt.Clamp(mu, 0, 1));
        }

        // The directional albedo (reflection and transmission) of a GGX dielectric interface seen from the cosine mu on the side
        // whose relative index is eta: above 1 from outside (dielectrics.csv), below 1 from inside (dielectrics_inv_eta.csv)
        public static Float DielectricAlbedo(Float alpha, Float mu, Float eta)
        {
            Float roughness = pbrt.Clamp(std.sqrt(alpha), 0, 1), cosine = pbrt.Clamp(mu, 0, 1);
            if (eta >= 1)
            {
                return RationalPolynomial(Dielectrics, Reflectivity(eta), roughness, cosine);
            }
            return RationalPolynomial(DielectricsInverseEta, Reflectivity(1 / eta), roughness, cosine);
        }

        // The part of the energy of a ray that a rough dielectric interface does not lose (reflected and transmitted), for a ray on
        // the side of the index 1 (eta >= 1) or inside (eta < 1, the index 1 / eta)
        public static Float DielectricEnergy(Float alpha, Float mu, Float eta)
        {
            Float roughness = pbrt.Clamp(std.sqrt(alpha), 0, 1), cosine = pbrt.Clamp(mu, 0, 1);
            if (eta >= 1)
            {
                return RationalPolynomial(DielectricsEnergy, Reflectivity(eta), roughness, cosine);
            }
            return RationalPolynomial(DielectricsInverseEtaEnergy, Reflectivity(1 / eta), roughness, cosine);
        }

        // The directional albedo of the specular GGX layer (with its Fresnel term and its own compensation) of a glossy material
        // of the index eta: what of the light does not reach the diffuse layer under it
        public static Float GlossyAlbedo(Float alpha, Float mu, Float eta)
        {
            return RationalPolynomial(Glossy, Reflectivity(eta), pbrt.Clamp(std.sqrt(alpha), 0, 1), pbrt.Clamp(mu, 0, 1));
        }
    }

    // EnergyPreservingBxDF Definition
    public sealed unsafe class EnergyPreservingBxDF : BxDF
    {
        // EnergyPreservingBxDF Public Methods
        public EnergyPreservingBxDF() { }

        // A rough conductor
        public EnergyPreservingBxDF(ConductorBxDF conductor, TrowbridgeReitzDistribution distribution)
        {
            inner = conductor;
            distrib = distribution;
            alpha = std.sqrt(distribution.AlphaX() * distribution.AlphaY());
            SampledSpectrum eta = conductor.Eta();
            SampledSpectrum k = conductor.K();
            SampledSpectrum numerator = (eta - new SampledSpectrum(1f)) * (eta - new SampledSpectrum(1f)) + k * k;
            SampledSpectrum denominator = (eta + new SampledSpectrum(1f)) * (eta + new SampledSpectrum(1f)) + k * k;
            normalIncidence = numerator / denominator;
        }

        // A rough dielectric interface
        public EnergyPreservingBxDF(DielectricBxDF dielectric, TrowbridgeReitzDistribution distribution)
        {
            inner = dielectric;
            distrib = distribution;
            alpha = std.sqrt(distribution.AlphaX() * distribution.AlphaY());
            dielectricEta = dielectric.Eta();
            isDielectric = true;
        }

        // The scale of the lobe. The albedo of the paper is that of the lobe with the separable masking and shadowing
        // G1(wo) G1(wi), where the lobes of pbrt have the height correlated 1 / (1 + Lambda(wo) + Lambda(wi)): the ratio of the two
        // makes the lobe the one that was fitted. The rest is for the direction of the eye.
        private SampledSpectrum Scale(Vector3f wo, Vector3f wi, TransportMode mode)
        {
            Float correlated = distrib.G(wo, wi);
            if (correlated <= 0f)
            {
                return new SampledSpectrum(0f);
            }
            Float separable = distrib.G1(wo) * distrib.G1(wi) / correlated;
            Vector3f eye = mode == TransportMode.Radiance ? wo : wi;
            Float mu = std.abs(eye.z);
            if (isDielectric)
            {
                Float energy = EnergyPreservation.DielectricEnergy(alpha, mu, eye.z > 0f ? dielectricEta : 1f / dielectricEta);
                return new SampledSpectrum(separable / pbrt.Clamp(energy, 0.05f, 1f));
            }
            Float ess = pbrt.Clamp(EnergyPreservation.ConductorAlbedo(alpha, mu), 1e-4f, 1f);
            return (new SampledSpectrum(1f) + normalIncidence * ((1f - ess) / ess)) * separable;
        }

        public override BxDFFlags Flags()
        {
            return inner.Flags();
        }

        public override bool HasMuellerMatrix()
        {
            return LobeMatrices.Has(inner);
        }

        public override SampledSpectrum f(Vector3f wo, Vector3f wi, TransportMode mode)
        {
            SampledSpectrum value = inner.f(wo, wi, mode);
            if (!(bool)value)
            {
                return value;
            }
            return value * Scale(wo, wi, mode);
        }

        public override pstd.optional<BSDFSample> Sample_f(Vector3f wo, Float uc, Point2f u, TransportMode mode, BxDFReflTransFlags sampleFlags)
        {
            pstd.optional<BSDFSample> sampled = inner.Sample_f(wo, uc, u, mode, sampleFlags);
            if (!(bool)sampled)
            {
                return sampled;
            }
            BSDFSample sample = sampled.value();
            sample.f = sample.f * Scale(wo, sample.wi, mode);
            return sample;
        }

        public override Float PDF(Vector3f wo, Vector3f wi, TransportMode mode, BxDFReflTransFlags sampleFlags)
        {
            return inner.PDF(wo, wi, mode, sampleFlags);
        }

        public override SampledSpectrum DiffusePart(Vector3f wo, Vector3f wi, TransportMode mode, SampledSpectrum f)
        {
            return new SampledSpectrum(0f);
        }

        // The Mueller matrix of the single scattering event, with the scale on its scalar weight: the bounces that the scale adds
        // are taken to keep the polarisation of the first
        public override SampledSpectrum f(BSDF bsdf, Vector3f wo, Vector3f wi, TransportMode mode, out bool polarised, out Attenuation matrix)
        {
            SampledSpectrum value = LobeMatrices.f(inner, bsdf, wo, wi, mode, out polarised, out matrix);
            if (!(bool)value)
            {
                return value;
            }
            return value * Scale(wo, wi, mode);
        }

        public override pstd.optional<BSDFSample> Sample_f(BSDF bsdf, Vector3f wo, Float uc, Point2f u, TransportMode mode, BxDFReflTransFlags sampleFlags,
                                                           out bool polarised, out Attenuation matrix)
        {
            pstd.optional<BSDFSample> sampled = LobeMatrices.Sample_f(inner, bsdf, wo, uc, u, mode, sampleFlags, out polarised, out matrix);
            if (!(bool)sampled)
            {
                return sampled;
            }
            BSDFSample sample = sampled.value();
            sample.f = sample.f * Scale(wo, sample.wi, mode);
            return sample;
        }

        public override void Regularize()
        {
            inner.Regularize();
            alpha = std.sqrt(distrib.AlphaX() * distrib.AlphaY());
        }

        public static string Name() { return "EnergyPreservingBxDF"; }

        public override string ToString()
        {
            return pbrt.StringPrintf("[ EnergyPreservingBxDF of: %s alpha: %f ]", inner, alpha);
        }

        // EnergyPreservingBxDF Private Members
        private BxDF inner;
        private TrowbridgeReitzDistribution distrib;
        private Float alpha;
        private SampledSpectrum normalIncidence;
        private Float dielectricEta = 1f;
        private bool isDielectric = false;
    }
}
