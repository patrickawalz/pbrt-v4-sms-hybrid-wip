// (not in pbrt-v4) gpissurface.cs: the surface scattering of a Gaussian process implicit surface.
//
// Cui, Xu, d'Eon and Jarosz, "Gaussian Process Implicit Surfaces as Participating Media" (arXiv:2609.14695, 2026), sections 5
// and 6.3. Over a flat patch, a process whose mean is the height above the patch and whose statistics do not change along it
// (a "BRDF-compatible" process) is a surface with a BRDF: the medium of gpismedium.cs, with the heights integrated out. The
// mean of the gradient is the normal of the patch (of length 1) and its covariance Sigma is the roughness:
//
//        Sigma = [ ax^2 / 2, . , tx ; . , ay^2 / 2, ty ; tx, ty, az^2 / 2 ]       (the frame of the patch, z its normal)
//
// ax and ay are the alphas of a Beckmann or a GGX height field, which the surface is when az is 0; az is the spread of the gradient
// along the normal (overhangs, pores: normals below the horizon), and tx, ty tie the gradient along the normal to the one across
// it (an anisotropy out of the plane), given as correlations.
//
//   single scattering   f = D(h) G12 / (4 cos_i cos_o),  G12 = 1 / (1 + Lambda_i + Lambda_o),  Lambda(w) = a(-w) / cos     (equations 41, 42)
//   the other orders    the walk of Heitz et al. 2016 in the height log Phi(z / sigma), where the medium is homogeneous with the
//                       extinction a(w) and the surface is left at the height 0                                                   (Algorithm 4)
//
// The facets are mirrors of a conductor. f has its single scattering in closed form and the other orders from one walk (an
// estimate, unbiased, the same for the same pair of directions); Sample_f follows one walk, whose weight is the product of the
// reflectances; PDF estimates the density of the walk of a mirror surface, as MultiScatterConductorBxDF does (bxdfs.cs). The
// other face of the surface is the same surface, mirrored.
//
//   Material "gpissurface" "float roughness" 0.3 (or "uroughness", "vroughness": ax, ay), "float depth" 0.3 (az),
//        "float tiltx" 0 "float tilty" 0 (between -1 and 1), "string ndf" "beckmann" or "ggx",
//        "spectrum eta" "spectrum k" or "spectrum reflectance" (as "conductor"), "integer scatterdepth" 32

using System;
using Attenuation = pbrt.PolarisedLightSystem.Attenuation;

namespace pbrt
{
    // GpisSurfaceBxDF Definition
    public sealed unsafe class GpisSurfaceBxDF : BxDF
    {
        // GpisSurfaceBxDF Public Methods
        public GpisSurfaceBxDF(FullSphereNormalDistribution distribution, SampledSpectrum eta, SampledSpectrum k, int maxOrder)
        {
            this.distribution = distribution;
            this.eta = eta;
            this.k = k;
            this.maxOrder = maxOrder;
        }

        public override BxDFFlags Flags()
        {
            return BxDFFlags.GlossyReflection;
        }

        public override SampledSpectrum f(Vector3f wo, Vector3f wi, TransportMode mode)
        {
            if (!SameHemisphere(wo, wi) || wo.z == 0 || wi.z == 0)
            {
                return new SampledSpectrum(0f);
            }
            if (wo.z < 0)
            {
                wo = -wo;
                wi = -wi;
            }
            RNG rng = new RNG(Hash(wo), Hash(wi));
            SampledSpectrum sum;
            Float density;
            Walk(wo, wi, ref rng, out sum, out density);
            return sum / wi.z;
        }

        public override pstd.optional<BSDFSample> Sample_f(Vector3f wo, Float uc, Point2f u, TransportMode mode, BxDFReflTransFlags sampleFlags)
        {
            return Sample(default, wo, uc, u, mode, sampleFlags, false, out bool _, out Attenuation _);
        }

        public override pstd.optional<BSDFSample> Sample_f(BSDF bsdf, Vector3f wo, Float uc, Point2f u, TransportMode mode,
                                                           BxDFReflTransFlags sampleFlags, out bool polarised, out Attenuation matrix)
        {
            return Sample(bsdf, wo, uc, u, mode, sampleFlags, true, out polarised, out matrix);
        }

        public override Float PDF(Vector3f wo, Vector3f wi, TransportMode mode, BxDFReflTransFlags sampleFlags)
        {
            if ((sampleFlags & BxDFReflTransFlags.Reflection) == 0 || !SameHemisphere(wo, wi) || wo.z == 0 || wi.z == 0)
            {
                return 0;
            }
            if (wo.z < 0)
            {
                wo = -wo;
                wi = -wi;
            }
            RNG rng = new RNG(Hash(wi, 0x5044464d53UL), Hash(wo));
            SampledSpectrum sum;
            Float density;
            Walk(wo, wi, ref rng, out sum, out density);
            // Strictly positive: the integrator divides by it
            return std.max<Float>(density, 1e-6f);
        }

        // The walk of f with the Mueller matrix of every facet kept (as MultiScatterConductorBxDF has it)
        public override SampledSpectrum f(BSDF bsdf, Vector3f wo, Vector3f wi, TransportMode mode, out bool polarised, out Attenuation matrix)
        {
            polarised = false;
            matrix = default;
            if (!SameHemisphere(wo, wi) || wo.z == 0 || wi.z == 0)
            {
                return new SampledSpectrum(0f);
            }
            Float side = 1;
            if (wo.z < 0)
            {
                wo = -wo;
                wi = -wi;
                side = -1;
            }
            bool fromCamera = mode == TransportMode.Radiance;
            RNG rng = new RNG(Hash(wo), Hash(wi));
            SampledSpectrum scalar = new SampledSpectrum(0f);
            Attenuation sum = default, chain = default;
            bool hasSum = false, hasChain = false;
            Float lambdaI = Lambda(wi);
            // The single scattering, in closed form
            Vector3f half = Normalize(wo + wi);
            Float single = SingleScattering(wo, wi, half, lambdaI);
            if (single > 0)
            {
                scalar += Reflectance(Dot(wo, half)) * single;
                sum = PolarisedFacet.Conductor(bsdf, side, wo, wi, half, eta, k, fromCamera) * new SampledSpectrum(single);
                hasSum = true;
            }
            Vector3f wr = -wo;
            Float height = 0;
            SampledSpectrum energy = new SampledSpectrum(1f);
            for (int order = 0; order < maxOrder; ++order)
            {
                if (!Flight(&wr, &height, rng.Uniform<Float>()))
                {
                    break;
                }
                Vector3f incoming = -wr;
                if (order > 0)
                {
                    Vector3f wh = Normalize(incoming + wi);
                    Float cosine = Dot(incoming, wh);
                    Float term = cosine > 0 ? distribution.VisibleD(incoming, wh) / (4 * cosine) * std.exp(height * lambdaI) : 0;
                    if (!IsNaN(term) && !IsInf(term) && term > 0)
                    {
                        scalar += energy * Reflectance(cosine) * term;
                        Attenuation contribution = PolarisedFacet.Compose(chain, hasChain, PolarisedFacet.Conductor(bsdf, side, incoming, wi, wh, eta, k, fromCamera),
                                                                          fromCamera) * new SampledSpectrum(term);
                        if (hasSum)
                        {
                            sum += contribution;
                        }
                        else
                        {
                            sum = contribution;
                            hasSum = true;
                        }
                    }
                }
                Vector3f wm;
                Float pdf;
                if (!distribution.SampleNormal(incoming, new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()), out wm, out pdf))
                {
                    break;
                }
                energy *= Reflectance(AbsDot(incoming, wm));
                wr = Reflect(incoming, wm);
                chain = PolarisedFacet.Compose(chain, hasChain, PolarisedFacet.Conductor(bsdf, side, incoming, wr, wm, eta, k, fromCamera), fromCamera);
                hasChain = true;
            }
            if (hasSum)
            {
                polarised = PolarisedFacet.Normalise(sum, scalar, new SampledSpectrum(1f), out matrix);
            }
            return scalar / wi.z;
        }

        public static string Name()
        {
            return "GpisSurfaceBxDF";
        }

        public override bool HasMuellerMatrix()
        {
            return true;
        }

        public override void Regularize()
        {
        }

        public override string ToString()
        {
            return StringPrintf("[ GpisSurfaceBxDF eta: %s k: %s maxOrder: %d ]", eta, k, maxOrder);
        }

        // GpisSurfaceBxDF Private Methods
        private SampledSpectrum Reflectance(Float cosine)
        {
            return FrComplex(cosine, eta, k);
        }

        // Lambda(w) = a(-w) / cos: the projected area of the normals that face away from w, over its cosine
        private Float Lambda(Vector3f w)
        {
            return distribution.ProjectedArea(-w) / w.z;
        }

        // f cos_i of the single scattering without the reflectance: D(h) G12 / (4 cos_o)
        private Float SingleScattering(Vector3f wo, Vector3f wi, Vector3f half, Float lambdaI)
        {
            Float value = distribution.D(half) / (4 * wo.z * (1 + Lambda(wo) + lambdaI));
            return IsNaN(value) || IsInf(value) ? 0 : value;
        }

        // A free flight along wr from the height (log of the share of empty space, 0 at the top and below it inside): false where the
        // flight leaves the surface
        private bool Flight(Vector3f* wr, Float* height, Float u)
        {
            Float rate = distribution.ProjectedArea(-*wr);
            if (!(rate > 0))
            {
                return !(wr->z > 0);
            }
            *height += -std.log(1 - u) / rate * wr->z;
            return *height < 0;
        }

        private pstd.optional<BSDFSample> Sample(BSDF bsdf, Vector3f wo, Float uc, Point2f u, TransportMode mode, BxDFReflTransFlags sampleFlags,
                                                 bool keep, out bool polarised, out Attenuation matrix)
        {
            polarised = false;
            matrix = default;
            if ((sampleFlags & BxDFReflTransFlags.Reflection) == 0 || wo.z == 0)
            {
                return default;
            }
            bool fromCamera = mode == TransportMode.Radiance;
            Attenuation chain = default;
            bool hasChain = false;
            bool flip = wo.z < 0;
            Vector3f start = flip ? -wo : wo;
            RNG rng = new RNG(Hash(wo), Hash(uc, u));
            Vector3f wr = -start;
            Float height = 0;
            SampledSpectrum energy = new SampledSpectrum(1f);
            for (int order = 0; order <= maxOrder; ++order)
            {
                if (!Flight(&wr, &height, rng.Uniform<Float>()))
                {
                    if (order == 0 || !(wr.z > 0))
                    {
                        return default;
                    }
                    Vector3f wi = flip ? -wr : wr;
                    polarised = keep && hasChain;
                    matrix = chain;
                    return new BSDFSample(energy / AbsCosTheta(wi), wi, 1, BxDFFlags.GlossyReflection, 1, true);
                }
                if (order == maxOrder)
                {
                    break;
                }
                Vector3f incoming = -wr;
                Vector3f wm;
                Float pdf;
                if (!distribution.SampleNormal(incoming, new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()), out wm, out pdf))
                {
                    return default;
                }
                SampledSpectrum reflectance = Reflectance(AbsDot(incoming, wm));
                energy *= reflectance;
                wr = Reflect(incoming, wm);
                if (keep)
                {
                    Attenuation facet = PolarisedFacet.Conductor(bsdf, flip ? -1 : 1, incoming, wr, wm, eta, k, fromCamera) * PolarisedFacet.Reciprocal(reflectance);
                    chain = PolarisedFacet.Compose(chain, hasChain, facet, fromCamera);
                    hasChain = true;
                }
            }
            return default;
        }

        // One walk from wo (both directions above the surface). sum estimates f(wo, wi) cos(theta_i); density estimates the density of
        // wi among the directions in which the walk of a mirror surface leaves. The single scattering of both is in closed form.
        private void Walk(Vector3f wo, Vector3f wi, ref RNG rng, out SampledSpectrum sum, out Float density)
        {
            Float lambdaI = Lambda(wi);
            Vector3f half = Normalize(wo + wi);
            Float single = SingleScattering(wo, wi, half, lambdaI);
            density = single;
            sum = Reflectance(Dot(wo, half)) * single;
            Vector3f wr = -wo;
            Float height = 0;
            SampledSpectrum energy = new SampledSpectrum(1f);
            for (int order = 0; order < maxOrder; ++order)
            {
                if (!Flight(&wr, &height, rng.Uniform<Float>()))
                {
                    return;
                }
                Vector3f incoming = -wr;
                if (order > 0)
                {
                    // Next event estimation: the reflection of this facet towards wi, and its way out
                    Vector3f wh = Normalize(incoming + wi);
                    Float cosine = Dot(incoming, wh);
                    Float term = cosine > 0 ? distribution.VisibleD(incoming, wh) / (4 * cosine) * std.exp(height * lambdaI) : 0;
                    if (!IsNaN(term) && !IsInf(term) && term > 0)
                    {
                        density += term;
                        sum += energy * Reflectance(cosine) * term;
                    }
                }
                Vector3f wm;
                Float pdf;
                if (!distribution.SampleNormal(incoming, new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()), out wm, out pdf))
                {
                    return;
                }
                energy *= Reflectance(AbsDot(incoming, wm));
                wr = Reflect(incoming, wm);
            }
        }

        // GpisSurfaceBxDF Private Members
        private FullSphereNormalDistribution distribution;
        private SampledSpectrum eta, k;
        private int maxOrder;
    }

    // GpisSurfaceMaterial Definition
    public sealed unsafe class GpisSurfaceMaterial : Material
    {
        // GpisSurfaceMaterial Public Methods
        public GpisSurfaceMaterial(SpectrumTexture eta, SpectrumTexture k, SpectrumTexture reflectance, FloatTexture uRoughness, FloatTexture vRoughness,
                                   FloatTexture depth, Float tiltX, Float tiltY, bool heavyTailed, int maxOrder, FloatTexture displacement, Image normalMap)
        {
            this.eta = eta;
            this.k = k;
            this.reflectance = reflectance;
            this.uRoughness = uRoughness;
            this.vRoughness = vRoughness;
            this.depth = depth;
            this.tiltX = tiltX;
            this.tiltY = tiltY;
            this.heavyTailed = heavyTailed;
            this.maxOrder = maxOrder;
            this.displacement = displacement;
            this.normalMap = normalMap;
        }

        public static GpisSurfaceMaterial Create(TextureParameterDictionary parameters, Image normalMap, FileLoc loc)
        {
            SpectrumTexture eta = parameters.GetSpectrumTextureOrNull("eta", SpectrumType.Unbounded);
            SpectrumTexture k = parameters.GetSpectrumTextureOrNull("k", SpectrumType.Unbounded);
            SpectrumTexture reflectance = parameters.GetSpectrumTextureOrNull("reflectance", SpectrumType.Albedo);
            if (reflectance != null && (eta != null || k != null))
            {
                pbrt.ErrorExit(loc, "\"gpissurface\": \"reflectance\" is given in the place of \"eta\" and \"k\".");
            }
            if (reflectance == null)
            {
                if (eta == null)
                {
                    eta = new SpectrumConstantTexture(pbrt.GetNamedSpectrum("metal-Cu-eta"));
                }
                if (k == null)
                {
                    k = new SpectrumConstantTexture(pbrt.GetNamedSpectrum("metal-Cu-k"));
                }
            }
            FloatTexture uRoughness = parameters.GetFloatTextureOrNull("uroughness");
            FloatTexture vRoughness = parameters.GetFloatTextureOrNull("vroughness");
            if (uRoughness == null)
            {
                uRoughness = parameters.GetFloatTexture("roughness", 0.3f);
            }
            if (vRoughness == null)
            {
                vRoughness = parameters.GetFloatTexture("roughness", 0.3f);
            }
            FloatTexture depth = parameters.GetFloatTexture("depth", 0.3f);
            Float tiltX = parameters.GetOneFloat("tiltx", 0f), tiltY = parameters.GetOneFloat("tilty", 0f);
            if (!(tiltX * tiltX + tiltY * tiltY < 1))
            {
                pbrt.ErrorExit(loc, "\"gpissurface\": \"tiltx\" and \"tilty\" are correlations: the sum of their squares is below 1.");
            }
            string ndf = parameters.GetOneString("ndf", "beckmann");
            if (ndf != "beckmann" && ndf != "ggx")
            {
                pbrt.ErrorExit(loc, "\"gpissurface\": \"ndf\" is \"beckmann\" or \"ggx\".");
            }
            int maxOrder = parameters.GetOneInt("scatterdepth", 32);
            if (maxOrder < 1)
            {
                pbrt.ErrorExit(loc, "\"gpissurface\": \"scatterdepth\" is at least 1.");
            }
            return new GpisSurfaceMaterial(eta, k, reflectance, uRoughness, vRoughness, depth, tiltX, tiltY, ndf == "ggx", maxOrder,
                                           parameters.GetFloatTextureOrNull("displacement"), normalMap);
        }

        // The distribution of the normals of a surface of the alphas ax, ay across and az along its normal, with the correlations of
        // the gradient along the normal with the gradient across it
        public static FullSphereNormalDistribution Distribution(Float alphaX, Float alphaY, Float alphaZ, Float tiltX, Float tiltY, bool heavyTailed)
        {
            // (an alpha of 0 is a flat covariance, which has no inverse: the smallest is 1e-4, as the macrofacet media have it)
            alphaX = std.max<Float>(alphaX, 1e-4f);
            alphaY = std.max<Float>(alphaY, 1e-4f);
            alphaZ = std.max<Float>(alphaZ, 1e-4f);
            Float xx = 0.5f * alphaX * alphaX, yy = 0.5f * alphaY * alphaY, zz = 0.5f * alphaZ * alphaZ;
            Float xz = tiltX * std.sqrt(xx * zz), yz = tiltY * std.sqrt(yy * zz);
            Vector3f normal = new Vector3f(0, 0, 1);
            if (heavyTailed)
            {
                return new FullSphereGGXDistribution(normal, xx, 0, xz, yy, yz, zz);
            }
            return new FullSphereBeckmannDistribution(normal, xx, 0, xz, yy, yz, zz);
        }

        public override BSDF GetBSDF(MaterialEvalContext ctx, ref SampledWavelengths lambda)
        {
            SampledSpectrum etas, ks;
            if (eta != null)
            {
                etas = eta.Evaluate(ctx, lambda);
                ks = k.Evaluate(ctx, lambda);
            }
            else
            {
                SampledSpectrum r = pbrt.Clamp(reflectance.Evaluate(ctx, lambda), 0, .9999f);
                etas = new SampledSpectrum(1f);
                ks = 2 * pbrt.Sqrt(r) / pbrt.Sqrt(pbrt.ClampZero(new SampledSpectrum(1f) - r));
            }
            FullSphereNormalDistribution distribution = Distribution(uRoughness.Evaluate(ctx), vRoughness.Evaluate(ctx), depth.Evaluate(ctx), tiltX, tiltY, heavyTailed);
            return new BSDF(ctx.n, ctx.ns, ctx.dpdus, new GpisSurfaceBxDF(distribution, etas, ks, maxOrder));
        }

        public override BSSRDF GetBSSRDF(MaterialEvalContext ctx, ref SampledWavelengths lambda)
        {
            return null;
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

        public override string ToString()
        {
            return pbrt.StringPrintf("[ GpisSurfaceMaterial uRoughness: %s vRoughness: %s depth: %s ndf: %s ]", uRoughness, vRoughness, depth,
                                     heavyTailed ? "ggx" : "beckmann");
        }

        // GpisSurfaceMaterial Private Members
        private SpectrumTexture eta, k, reflectance;
        private FloatTexture uRoughness, vRoughness, depth, displacement;
        private Float tiltX, tiltY;
        private bool heavyTailed;
        private int maxOrder;
        private Image normalMap;
    }
}
