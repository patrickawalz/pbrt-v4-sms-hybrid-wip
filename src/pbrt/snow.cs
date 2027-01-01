// (not in pbrt-v4) snow.cs
//
// Snow and frost: a bed of ice grains, with the glitter of its facets on top.
//
//   Material "snow" "float grainradius" 0.1 "float asymmetry" 0.89 "float sparkle" 0.3 "float glintdensity" 2000000
//
// The body is a snow cover thick enough to be semi-infinite. Its reflection is the asymptotic radiative transfer of Kokhanovsky and Zege (2004, "Scattering
// optics of snow", Applied Optics 43), the closed form for a weakly absorbing medium of large particles:
//
//     R(mu0, mu, phi) = R0 exp(-y K0(mu0) K0(mu) / R0),  R0 = (a + b (mu0 + mu) + c mu0 mu + p(theta)) / (4 (mu0 + mu)),  K0(mu) = 3 (1 + 2 mu) / 7,
//     y = 4 sqrt((1 - omega) / (3 (1 - g))),   BRDF = R / pi,
//
// with the coefficients a, b, c = 1.247, 1.186, 5.157 of the paper and p(theta) the phase function of a grain (a forward lobe and a weak backward one, with the
// asymmetry g). What the grains do to the colour is in 1 - omega, the share of the extinction that is absorbed: grains of the radius r in a weakly absorbing
// ice, (2 / 3) B (4 pi k / lambda) r, with the imaginary index k of ice (Warren and Brandt 2008, public domain, 390 to 850 nm) and B = 1.6 for grains that are not
// spheres. It does not depend on the density: the density sets only the depth the light goes into, which is outside what a BRDF has. So fine fresh snow is
// white and old coarse snow is greyer and, in the red, darker; and the light deep in a hole, which has met many grains, is blue.
//
// The glitter: a share `sparkle` of the surface is facets of ice (index 1.31), a rough dielectric (alpha `roughness`) with the glinty distribution of glinty.cs (the
// parameters glintdensity, glintroughness... of that file), reflection only. The body is dimmed by what the facets reflect on the way in and out.
// Polarised: the facets carry the Fresnel Mueller matrices, the body depolarises.
//
// What it leaves out: the light that spreads sideways in the snow (the BRDF is local; the translucent glow of a thin cover or of the edge of a shadow is not
// there), the snow cover that is not deep enough (mix with the ground by a texture), and the opposition surge of the grains' own shadows.

using System;
using System.Collections.Generic;
using Attenuation = pbrt.PolarisedLightSystem.Attenuation;

namespace pbrt
{
    // IceAbsorption Definition: the imaginary index of ice
    public static class IceAbsorption
    {
        // Warren and Brandt 2008 (refractiveindex.info, public domain), every 10 nm from 390 to 850 nm
        static readonly Float[] k = new Float[]
        {
            2.0e-11f, 2.365e-11f, 2.669e-11f, 3.135e-11f, 4.140e-11f, 6.268e-11f, 9.239e-11f, 1.325e-10f, 1.956e-10f, 2.861e-10f, 4.172e-10f, 5.889e-10f,
            8.036e-10f, 1.076e-09f, 1.409e-09f, 1.813e-09f, 2.289e-09f, 2.839e-09f, 3.461e-09f, 4.159e-09f, 4.930e-09f, 5.730e-09f, 6.890e-09f, 8.580e-09f,
            1.040e-08f, 1.220e-08f, 1.430e-08f, 1.660e-08f, 1.890e-08f, 2.090e-08f, 2.400e-08f, 2.900e-08f, 3.440e-08f, 4.030e-08f, 4.300e-08f, 4.920e-08f,
            5.870e-08f, 7.080e-08f, 8.580e-08f, 1.020e-07f, 1.180e-07f, 1.340e-07f, 1.400e-07f, 1.430e-07f, 1.450e-07f, 1.510e-07f, 1.830e-07f
        };

        // The imaginary index at a wavelength in nm (the ends of the table beyond it)
        public static Float K(Float lambda)
        {
            Float x = (lambda - 390) / 10;
            if (x <= 0)
            {
                return k[0];
            }
            if (x >= k.Length - 1)
            {
                return k[k.Length - 1];
            }
            int i = (int)x;
            Float t = x - i;
            return k[i] * (1 - t) + k[i + 1] * t;
        }

        // 1 - omega: the share of the extinction of grains of the radius r (metres) that is absorbed, at a wavelength in nm
        public static Float CoAlbedo(Float lambda, Float radiusMetres, Float B)
        {
            Float alpha = 4 * (Float)Math.PI * K(lambda) / (lambda * 1e-9f);
            return (2.0f / 3) * B * alpha * radiusMetres;
        }
    }

    // SnowBxDF Definition
    public sealed unsafe class SnowBxDF : BxDF
    {
        public SnowBxDF(SampledSpectrum y, Float g, Float backWeight, Float backAsymmetry, BxDF facets, Float sparkle, Float eta, Float[] normalisation = null)
        {
            this.normalisation = normalisation ?? Normalisation(g, backWeight, backAsymmetry);
            this.y = y;
            this.sparkle = sparkle;
            this.facets = facets;
            this.eta = eta;
            this.backWeight = backWeight;
            this.backAsymmetry = backAsymmetry;
            forwardAsymmetry = Clamp((g - backWeight * backAsymmetry) / (1 - backWeight), -0.99f, 0.99f);
        }

        public const Float A = 1.247f, B = 1.186f, C = 5.157f;

        // The closed form is the asymptotic one and is a few percent short of the albedo of conservative scattering at the grazing angles of the light. The factor
        // that brings the albedo of R0 (no absorption) to 1 at each cosine, on a table of 33 values: the body takes the square root of the factors of the two
        // directions, so that it stays reciprocal
        public static Float[] Normalisation(Float g, Float backWeight, Float backAsymmetry)
        {
            Float[] table = new Float[33];
            SnowBxDF probe = new SnowBxDF(new SampledSpectrum(0f), g, backWeight, backAsymmetry, null, 0, 1.31f, new Float[] { 1, 1 });
            for (int i = 0; i < table.Length; ++i)
            {
                Float mu0 = std.max(i / 32.0f, 0.01f);
                table[i] = 1 / std.max(1e-3f, probe.BodyAlbedo(mu0, 96));
            }
            return table;
        }

        Float Factor(Float mu)
        {
            if (normalisation.Length < 33)
            {
                return 1;
            }
            Float x = Clamp(mu, 0, 1) * 32;
            int i = std.min((int)x, 31);
            Float t = x - i;
            return normalisation[i] * (1 - t) + normalisation[i + 1] * t;
        }

        static Float HG(Float cosTheta, Float g)
        {
            Float denominator = 1 + g * g + 2 * g * cosTheta;
            return (1 - g * g) / (denominator * (Float)std.sqrt(denominator));
        }

        // The phase function of a grain (mean 1 over the sphere) at the angle between the directions of the light: cosTheta of the scattering is -dot(wi, wo)
        // for the directions that point away from the surface; the HG below takes the cosine of the angle of the propagation directions
        Float Phase(Float dotOutIn)
        {
            // propagation directions: in = -wi, out = wo: cos(theta) = dot(-wi, wo) = -dotOutIn. HG(cosTheta, g) with the sign as written above (+ 2 g cos)
            // is the density at the angle whose cosine is -cosTheta: so give it dotOutIn
            return (1 - backWeight) * HG(dotOutIn, forwardAsymmetry) + backWeight * HG(dotOutIn, backAsymmetry);
        }

        // The reflection function of the cover, for one wavelength
        Float ReflectionFunction(Float mu0, Float mu, Float dotOutIn, Float yLane)
        {
            Float R0 = (A + B * (mu0 + mu) + C * mu0 * mu + Phase(dotOutIn)) / (4 * (mu0 + mu));
            if (!(R0 > 0))
            {
                return 0;
            }
            Float K0 = (3.0f / 7) * (1 + 2 * mu0), K1 = (3.0f / 7) * (1 + 2 * mu);
            return R0 * (Float)std.exp(-yLane * K0 * K1 / R0);
        }

        Float FacetReflectance(Vector3f w)
        {
            return sparkle * FrDielectric(AbsCosTheta(w), eta);
        }

        SampledSpectrum Body(Vector3f wo, Vector3f wi)
        {
            Float mu0 = AbsCosTheta(wi), mu = AbsCosTheta(wo);
            if (mu0 == 0 || mu == 0)
            {
                return new SampledSpectrum(0f);
            }
            Float dim = (1 - FacetReflectance(wo)) * (1 - FacetReflectance(wi));
            Float dot = Dot(wo, wi);
            SampledSpectrum body = default;
            for (int i = 0; i < NSpectrumSamples; ++i)
            {
                body[i] = dim * (float)std.sqrt(Factor(mu0) * Factor(mu)) * ReflectionFunction(mu0, mu, wo.z * wi.z < 0 ? -dot : dot, y[i]) * InvPi;
            }
            return body;
        }

        SampledSpectrum Glitter(Vector3f wo, Vector3f wi, TransportMode mode)
        {
            return sparkle > 0 ? new SampledSpectrum(sparkle) * facets.f(wo, wi, mode) : new SampledSpectrum(0f);
        }

        public override BxDFFlags Flags()
        {
            return sparkle > 0 ? BxDFFlags.DiffuseReflection | BxDFFlags.GlossyReflection : BxDFFlags.DiffuseReflection;
        }

        public override SampledSpectrum f(Vector3f wo, Vector3f wi, TransportMode mode)
        {
            if (!SameHemisphere(wo, wi))
            {
                return new SampledSpectrum(0f);
            }
            return Body(wo, wi) + Glitter(wo, wi, mode);
        }

        // The probability of drawing the direction from the facets
        Float FacetShare()
        {
            return sparkle > 0 ? 0.3f : 0;
        }

        public override pstd.optional<BSDFSample> Sample_f(Vector3f wo, Float uc, Point2f u, TransportMode mode, BxDFReflTransFlags sampleFlags)
        {
            if ((sampleFlags & BxDFReflTransFlags.Reflection) == 0 || wo.z == 0)
            {
                return default;
            }
            Float share = FacetShare();
            Vector3f wi;
            if (uc < share)
            {
                pstd.optional<BSDFSample> s = facets.Sample_f(wo, uc / share, u, mode, BxDFReflTransFlags.Reflection);
                if (!s.has_value() || !(s.value().pdf > 0) || !SameHemisphere(wo, s.value().wi))
                {
                    return default;
                }
                wi = s.value().wi;
            }
            else
            {
                wi = SampleCosineHemisphere(u);
                if (wo.z < 0)
                {
                    wi.z *= -1;
                }
            }
            Float pdf = PDF(wo, wi, mode, sampleFlags);
            if (!(pdf > 0))
            {
                return default;
            }
            return new BSDFSample(f(wo, wi, mode), wi, pdf, BxDFFlags.DiffuseReflection);
        }

        public override Float PDF(Vector3f wo, Vector3f wi, TransportMode mode, BxDFReflTransFlags sampleFlags)
        {
            if ((sampleFlags & BxDFReflTransFlags.Reflection) == 0 || !SameHemisphere(wo, wi))
            {
                return 0;
            }
            Float share = FacetShare();
            Float pdf = (1 - share) * CosineHemispherePDF(AbsCosTheta(wi));
            if (share > 0)
            {
                pdf += share * facets.PDF(wo, wi, mode, BxDFReflTransFlags.Reflection);
            }
            return pdf;
        }

        public override void Regularize()
        {
            facets.Regularize();
        }

        public override string ToString()
        {
            return StringPrintf("[ SnowBxDF sparkle: %f ]", sparkle);
        }

        // (polarised) The facets carry the Fresnel Mueller matrix of the reflection, the body depolarises
        public override bool HasMuellerMatrix()
        {
            return sparkle > 0;
        }

        public override SampledSpectrum f(BSDF bsdf, Vector3f wo, Vector3f wi, TransportMode mode, out bool polarised, out Attenuation matrix)
        {
            polarised = false;
            matrix = default;
            SampledSpectrum value = f(wo, wi, mode);
            if (sparkle <= 0 || !SameHemisphere(wo, wi) || !(bool)value)
            {
                return value;
            }
            SampledSpectrum glitter = Glitter(wo, wi, mode), body = value - glitter;
            Float side = 1;
            if (wo.z < 0)
            {
                wo = -wo;
                wi = -wi;
                side = -1;
            }
            Attenuation sum = default;
            bool hasSum = false;
            Vector3f wm = wo + wi;
            if ((bool)glitter && LengthSquared(wm) > 0)
            {
                wm = Normalize(wm);
                Float scalar;
                Attenuation facet = PolarisedFacet.Dielectric(bsdf, side, wo, wi, wm, AbsDot(wo, wm), eta, true, mode == TransportMode.Radiance, &scalar);
                if (scalar > 1e-6f)
                {
                    bool fromCamera = mode == TransportMode.Radiance;
                    Vector3f woRender = bsdf.LocalToRender(side * wo), wiRender = bsdf.LocalToRender(side * wi);
                    Accumulate(ref sum, ref hasSum, facet, glitter / scalar, fromCamera ? woRender : wiRender, fromCamera ? -wiRender : -woRender);
                }
            }
            if (hasSum)
            {
                bool fromCamera = mode == TransportMode.Radiance;
                Vector3f woRender = bsdf.LocalToRender(side * wo), wiRender = bsdf.LocalToRender(side * wi);
                Accumulate(ref sum, ref hasSum, Attenuation.Lambert(new SampledSpectrum(1f)), body, fromCamera ? woRender : wiRender, fromCamera ? -wiRender : -woRender);
                polarised = PolarisedFacet.Normalise(sum, value, new SampledSpectrum(1f), out matrix);
            }
            return value;
        }

        public override pstd.optional<BSDFSample> Sample_f(BSDF bsdf, Vector3f wo, Float uc, Point2f u, TransportMode mode, BxDFReflTransFlags sampleFlags,
                                                           out bool polarised, out Attenuation matrix)
        {
            polarised = false;
            matrix = default;
            pstd.optional<BSDFSample> s = Sample_f(wo, uc, u, mode, sampleFlags);
            if (!s.has_value() || sparkle <= 0)
            {
                return s;
            }
            f(bsdf, wo, s.value().wi, mode, out polarised, out matrix);
            return s;
        }

        static void Accumulate(ref Attenuation sum, ref bool hasSum, Attenuation matrix, SampledSpectrum contribution, Vector3f directionExit, Vector3f directionEnter)
        {
            matrix *= contribution;
            if (!matrix.WithFrames(directionExit, directionEnter) || matrix.HasNaNs())
            {
                return;
            }
            if (hasSum)
            {
                sum += matrix;
            }
            else
            {
                sum = matrix;
                hasSum = true;
            }
        }

        // The plane albedo the model has for the light from mu0, for the tests: the integral of the BRDF cos over the hemisphere (the body alone)
        public Float BodyAlbedo(Float mu0, int steps)
        {
            Float sinTheta0 = (Float)std.sqrt(std.max(0, 1 - mu0 * mu0));
            Vector3f wi = new Vector3f(sinTheta0, 0, mu0);
            double sum = 0;
            for (int i = 0; i < steps; ++i)
            {
                Float mu = (i + 0.5f) / steps;
                Float sinTheta = (Float)std.sqrt(1 - mu * mu);
                for (int j = 0; j < 2 * steps; ++j)
                {
                    Float phi = (j + 0.5f) * (Float)Math.PI / steps;
                    Vector3f wo = new Vector3f(sinTheta * (Float)std.cos(phi), sinTheta * (Float)std.sin(phi), mu);
                    sum += Body(wo, wi)[1] * mu;
                }
            }
            return (Float)(sum * (Math.PI / steps) * (1.0 / steps));
        }

        private SampledSpectrum y;
        private Float sparkle, eta, backWeight, backAsymmetry, forwardAsymmetry;
        private BxDF facets;
        private Float[] normalisation;
    }

    // SnowMaterial Definition
    public sealed unsafe class SnowMaterial : Material
    {
        public override BSDF GetBSDF(MaterialEvalContext ctx, ref SampledWavelengths lambda)
        {
            Float radius = std.max<Float>(1e-4f, grainRadius.Evaluate(ctx)) * 1e-3f;
            SampledSpectrum y = default;
            for (int i = 0; i < NSpectrumSamples; ++i)
            {
                Float coAlbedo = IceAbsorption.CoAlbedo(lambda[i], radius, shapeFactor);
                y[i] = 4 * (Float)std.sqrt(coAlbedo / (3 * (1 - asymmetry)));
            }
            Float alpha = roughness.Evaluate(ctx);
            alpha = TrowbridgeReitzDistribution.RoughnessToAlpha(alpha);
            MicrofacetDistribution distribution = GlintParams.Apply(new TrowbridgeReitzDistribution(alpha, alpha), glint, ctx);
            BxDF facets = new DielectricBxDF(iceIndex, distribution);
            SnowBxDF bxdf = new SnowBxDF(y, asymmetry, backWeight, backAsymmetry, facets, sparkle, iceIndex, normalisation);
            return new BSDF(ctx.n, ctx.ns, ctx.dpdus, bxdf);
        }

        public override FloatTexture GetDisplacement()
        {
            return displacement;
        }

        public override Image GetNormalMap()
        {
            return normalMap;
        }

        public override bool HasSubsurfaceScattering()
        {
            return false;
        }

        public override BSSRDF GetBSSRDF(MaterialEvalContext ctx, ref SampledWavelengths lambda)
        {
            return null;
        }

        public override string ToString()
        {
            return "[ SnowMaterial ]";
        }

        public static SnowMaterial Create(TextureParameterDictionary parameters, Image normalMap, FileLoc loc)
        {
            SnowMaterial m = new SnowMaterial();
            m.grainRadius = parameters.GetFloatTexture("grainradius", 0.1f);
            m.roughness = parameters.GetFloatTexture("roughness", 0.35f);
            m.asymmetry = parameters.GetOneFloat("asymmetry", 0.89f);
            m.backWeight = parameters.GetOneFloat("backweight", 0.05f);
            m.backAsymmetry = parameters.GetOneFloat("backasymmetry", -0.4f);
            m.shapeFactor = parameters.GetOneFloat("shapefactor", 1.6f);
            m.sparkle = parameters.GetOneFloat("sparkle", 0.3f);
            m.iceIndex = parameters.GetOneFloat("eta", 1.31f);
            if (m.asymmetry < 0.5f || m.asymmetry > 0.97f || m.sparkle < 0 || m.sparkle > 1 || m.backWeight < 0 || m.backWeight > 0.3f)
            {
                ErrorExit(loc, "\"snow\": \"asymmetry\" is 0.5 to 0.97, \"sparkle\" 0 to 1 and \"backweight\" 0 to 0.3.");
            }
            if ((m.asymmetry - m.backWeight * m.backAsymmetry) / (1 - m.backWeight) > 0.99f)
            {
                ErrorExit(loc, "\"snow\": with this \"backweight\" and \"backasymmetry\" the forward lobe has to have an asymmetry above 0.99: lower \"asymmetry\" or raise \"backweight\".");
            }
            m.normalisation = SnowBxDF.Normalisation(m.asymmetry, m.backWeight, m.backAsymmetry);
            m.glint = GlintParams.Create(parameters);
            if (m.sparkle > 0 && m.glint == null)
            {
                // the facets of a snow cover: a million to the unit square, unless the scene says otherwise
                m.glint = new GlintParams();
                m.glint.density = 1000000;
                m.glint.microRoughness = parameters.GetOneFloat("glintroughness", 0.02f);
            }
            m.displacement = parameters.GetFloatTextureOrNull("displacement");
            m.normalMap = normalMap;
            return m;
        }

        // computed once for the material (the phase function is the same everywhere)
        private Float[] normalisation;
        private FloatTexture grainRadius, roughness, displacement;
        private Float asymmetry, backWeight, backAsymmetry, shapeFactor, sparkle, iceIndex;
        private Image normalMap;
    }
}  // namespace pbrt
