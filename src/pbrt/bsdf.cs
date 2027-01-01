// pbrt is Copyright(c) 1998-2020 Matt Pharr, Wenzel Jakob, and Greg Humphreys.
// The pbrt source code is licensed under the Apache License, Version 2.0.
// SPDX: Apache-2.0
// bsdf.h, bsdf.cpp

using System;
using System.Collections.Generic;
using static pbrt.pbrt;

namespace pbrt
{

    // BSDF Definition
    public unsafe struct BSDF
    {
        // BSDF Public Methods
        public BSDF(Normal3f ns, Vector3f dpdus, BxDF bxdf)
        {
            this.bxdf = bxdf;
            this.shadingFrame = Frame.FromXZ(pbrt.Normalize(dpdus), (Vector3f)ns);
            this.ng = ns;
        }

        // (not in pbrt-v4) The same with the geometric normal of the surface (render space, on the side of ns as
        // SurfaceInteraction.SetShadingGeometry() leaves it): pbrt's BSDF knows the shading frame only, and what an
        // interpolated or mapped shading normal does to the light (directions on the two sides of the true surface that
        // the shading frame takes for the same side, and the other way round) cannot be told without it.
        public BSDF(Normal3f ng, Normal3f ns, Vector3f dpdus, BxDF bxdf)
        {
            this.bxdf = bxdf;
            this.shadingFrame = Frame.FromXZ(pbrt.Normalize(dpdus), (Vector3f)ns);
            this.ng = ng;
        }

        // (not in pbrt-v4) The BSDF of a scattering event in a medium: the phase function in the place of the BxDF and no shading
        // frame, so the directions are not tested against a surface (a direction in the plane of a frame is not special in a medium).
        public BSDF(PhaseFunction phase)
        {
            this.bxdf = new PhaseBxDF(phase);
            this.shadingFrame = Frame.FromXZ(new Vector3f(1, 0, 0), new Vector3f(0, 0, 1));
            this.isVolume = true;
            this.ng = new Normal3f(0, 0, 1);
        }

        public static implicit operator bool(BSDF b)
        {
            return b.bxdf != null;
        }

        public BxDFFlags Flags()
        {
            return bxdf.Flags();
        }

        // (not in pbrt-v4) For the polarised integrator
        public BxDF GetBxDF()
        {
            return bxdf;
        }

        // (not in pbrt-v4) The same frame around another BxDF: a BxDF that wraps another asks for the matrices of the one inside
        public BSDF WithBxDF(BxDF other)
        {
            BSDF copy = this;
            copy.bxdf = other;
            copy.guide = null;
            copy.volumeGuide = null;
            return copy;
        }

        // (not in pbrt-v4) The geometric normal in render space, and in the shading frame (where the shading normal is +z)
        public Normal3f GeometricNormal()
        {
            return ng;
        }

        public Vector3f LocalGeometricNormal()
        {
            return shadingFrame.ToLocal((Vector3f)ng);
        }

        public Vector3f RenderToLocal(Vector3f v)
        {
            return shadingFrame.ToLocal(v);
        }

        public Vector3f LocalToRender(Vector3f v)
        {
            return shadingFrame.FromLocal(v);
        }

        // (not in pbrt-v4) The same BSDF with its frame turned over (every axis negated), for a BxDF that is evaluated from the
        // other side of the surface: LocalToRender(v) of the result is LocalToRender(-v) of this
        // (not in pbrt-v4) The same frame around another BxDF: a lobe that this one holds
        public BSDF With(BxDF other)
        {
            BSDF copy = this;
            copy.bxdf = other;
            copy.guide = null;
            copy.volumeGuide = null;
            return copy;
        }

        // (not in pbrt-v4) The same BSDF with its frame mirrored in the surface (the normal negated), for a BxDF that is evaluated
        // with its directions mirrored: LocalToRender(x, y, z) of the result is LocalToRender(x, y, -z) of this
        public BSDF Mirrored()
        {
            BSDF mirrored = this;
            mirrored.shadingFrame = new Frame(shadingFrame.x, shadingFrame.y, -shadingFrame.z);
            mirrored.guide = null;
            mirrored.volumeGuide = null;
            return mirrored;
        }

        public BSDF TurnedOver()
        {
            BSDF turned = this;
            turned.shadingFrame = new Frame(-shadingFrame.x, -shadingFrame.y, -shadingFrame.z);
            turned.guide = null;
            turned.volumeGuide = null;
            return turned;
        }

        // (not in pbrt-v4) Path guiding (pathguiding.cs; Open PGL, src/ext/openpgl). A guided BSDF draws its direction, for the transport of
        // radiance, from the mixture of its own sampling and the guiding distribution of the point (the learned incident radiance, in render
        // space): with the probability guideProbability from the guide and else from the BxDF, and PDF() is the density of the mixture, so
        // everything that asks this BSDF for the density of a direction (next event estimation, the weights of the path) has the density the
        // direction was drawn with. Unbiased: each strategy is weighed by its share of the mixture density, shares that sum to one whatever
        // the densities are. That holds for a BxDF whose own density is only known approximately too (pdfIsProportional): its sample keeps its
        // own ratio f / pdf, times its share by the approximate density.
        public BSDF Guided(openpgl.ISurfaceSamplingDistribution guide, Float probability)
        {
            BSDF copy = this;
            copy.guide = guide;
            copy.guideProbability = probability;
            return copy;
        }

        // The same with the resampled importance sampling of Cycles ("guiding_directional_sampling_type" RIS,
        // surface_shader_bsdf_guided_sample_closure_ris): two candidates, one from the BxDF and one from the guide, each with the weight
        // target / (half the sum of the two densities), where the target is the mean of f cos times a mixture of the uniform density and
        // the incident radiance of the field; one is kept with the probability of its weight, and its estimate is f cos over
        // target times 2 over the sum of the weights. Unbiased: that factor is the contribution weight of resampling with the balance
        // heuristic over the two sources, for any integrand. The kept direction has no density in closed form, so the sample says so
        // (pdfIsProportional) and PDF() is half the sum of the two densities, a function of the direction that both next event estimation
        // and the light that the path finds are weighed with (weights that sum to one whatever that function is). The bidirectional
        // integrators take the same function for the density of the vertex in the weights of their strategies, on both subpaths: the
        // weights of the strategies of a path sum to one for any function that every strategy takes alike.
        // u2 and u: the numbers of the candidate of the guide and of the choice between the two.
        public BSDF GuidedRis(openpgl.ISurfaceSamplingDistribution guide, Float probability, Point2f u2, Float u)
        {
            BSDF copy = this;
            copy.guide = guide;
            copy.guideProbability = probability;
            copy.guideRis = true;
            copy.risU2 = u2;
            copy.risU = u;
            return copy;
        }

        private pstd.optional<BSDFSample> RisSample(Vector3f wo, Float u, Point2f u2, TransportMode mode, bool wantMatrix, bool* polarised,
                                                    PolarisedLightSystem.Attenuation* matrix)
        {
            *polarised = false;
            *matrix = default;
            // The candidate of the BxDF
            bool polarised0 = false;
            PolarisedLightSystem.Attenuation matrix0 = default;
            pstd.optional<BSDFSample> bs = wantMatrix ? bxdf.Sample_f(this, wo, u, u2, mode, BxDFReflTransFlags.All, out polarised0, out matrix0)
                                                      : bxdf.Sample_f(wo, u, u2, mode, BxDFReflTransFlags.All);
            Float weight0 = 0, target0 = 0;
            BSDFSample s0 = default;
            Vector3f wi0Render = default;
            if (bs && (bool)bs.value().f && bs.value().pdf > 0 && bs.value().wi.z != 0)
            {
                s0 = bs.value();
                if (s0.IsSpecular() || s0.pdfIsProportional)
                {
                    ErrorExit(StringPrintf("Path guiding with resampling: %s says that its samples are in closed form and returned one that is not.", bxdf));
                }
                wi0Render = LocalToRender(s0.wi);
                Float guidePdf0 = GuidePdf(wi0Render);
                Float average0 = s0.f.Average() * AbsCosTheta(s0.wi);
                if (average0 > 0 && s0.pdf + guidePdf0 > 0 && !Float.IsInfinity(s0.pdf))
                {
                    target0 = average0 * ((1 - guideProbability) * (1 / (2 * Pi)) + guideProbability * GuidePdfLi(wi0Render));
                    weight0 = target0 / (0.5f * (s0.pdf + guidePdf0));
                }
            }
            // The candidate of the guide
            openpgl.Vector3 d = guide.sample(new openpgl.Vector2(risU2.x, risU2.y));
            Vector3f wi1Render = new Vector3f(d.x, d.y, d.z);
            Vector3f wi1 = RenderToLocal(wi1Render);
            Float weight1 = 0, target1 = 0;
            SampledSpectrum f1 = default;
            if (wi1.z != 0)
            {
                f1 = bxdf.f(wo, wi1, mode);
                Float guidePdf1 = GuidePdf(wi1Render);
                Float own1 = bxdf.PDF(wo, wi1, mode, BxDFReflTransFlags.All);
                Float average1 = f1.Average() * AbsCosTheta(wi1);
                if (average1 > 0 && own1 + guidePdf1 > 0 && !Float.IsInfinity(guidePdf1))
                {
                    target1 = average1 * ((1 - guideProbability) * (1 / (2 * Pi)) + guideProbability * GuidePdfLi(wi1Render));
                    weight1 = target1 / (0.5f * (own1 + guidePdf1));
                }
            }
            Float sum = weight0 + weight1;
            if (!(sum > 0) || Float.IsInfinity(sum))
            {
                return default;
            }
            if (risU * sum <= weight0 && weight0 > 0)
            {
                Float pdf = target0 * (2 / sum);
                if (!(pdf > 0))
                {
                    return default;
                }
                *polarised = polarised0;
                *matrix = matrix0;
                return new BSDFSample(s0.f, wi0Render, pdf, s0.flags, s0.eta, true);
            }
            if (!(weight1 > 0))
            {
                return default;
            }
            Float pdf1 = target1 * (2 / sum);
            if (!(pdf1 > 0))
            {
                return default;
            }
            if (wantMatrix)
            {
                // (the matrix of the scattering for the pair of directions, as next event estimation asks for it)
                f1 = bxdf.f(this, wo, wi1, mode, out *polarised, out *matrix);
            }
            BxDFFlags all = bxdf.Flags();
            BxDFFlags flags = (wo.z * wi1.z > 0 ? BxDFFlags.Reflection : BxDFFlags.Transmission) | (IsDiffuse(all) ? BxDFFlags.Diffuse : BxDFFlags.Glossy);
            return new BSDFSample(f1, wi1Render, pdf1, flags, 1, true);
        }

        // (volumescatterguiding.cs) The volume scattering probability that the guiding field has for a direction from this point, or -1
        // where the point is not guided
        public Float GuideVolumeScatterProbability(Vector3f wiRender)
        {
            openpgl.Vector3 direction = new openpgl.Vector3(wiRender.x, wiRender.y, wiRender.z);
            Float probability = guide != null ? guide.volumeScatterProbability(direction) : (volumeGuide != null ? volumeGuide.volumeScatterProbability(direction) : -1);
            return Float.IsNaN(probability) ? -1 : probability;
        }

        // (pathguiding.cs, "guidingrr") The light that the guiding field has leave this point in a direction, or -1 where the point is not
        // guided
        public Float GuideOutgoingRadiance(Vector3f woRender)
        {
            openpgl.Vector3 direction = new openpgl.Vector3(woRender.x, woRender.y, woRender.z);
            Float radiance = guide != null ? guide.outgoingRadiance(direction).x : (volumeGuide != null ? volumeGuide.outgoingRadiance(direction).x : -1);
            return Float.IsNaN(radiance) ? -1 : radiance;
        }

        private Float GuidePdfLi(Vector3f wiRender)
        {
            return guide.pdfLi(new openpgl.Vector3(wiRender.x, wiRender.y, wiRender.z));
        }

        // The same for the point of a medium, whose BxDF is its phase function
        public BSDF Guided(openpgl.IVolumeSamplingDistribution guide, Float probability)
        {
            BSDF copy = this;
            copy.guide = null;
            copy.volumeGuide = guide;
            copy.guideProbability = probability;
            return copy;
        }

        public bool IsGuided()
        {
            return guide != null || volumeGuide != null;
        }

        // The same BSDF without the guide
        public BSDF Unguided()
        {
            BSDF copy = this;
            copy.guide = null;
            copy.volumeGuide = null;
            return copy;
        }

        private Float GuidePdf(Vector3f wiRender)
        {
            openpgl.Vector3 direction = new openpgl.Vector3(wiRender.x, wiRender.y, wiRender.z);
            return guide != null ? guide.pdf(direction) : volumeGuide.pdf(direction);
        }

        private bool GuideApplies(TransportMode mode, BxDFReflTransFlags sampleFlags)
        {
            return (guide != null || volumeGuide != null) && mode == TransportMode.Radiance && sampleFlags == BxDFReflTransFlags.All;
        }

        // The sample of a guided BSDF: `fromBxDF` is the sample of the BxDF (in the shading frame) for the part of u beyond guideProbability.
        // Returns false if the direction comes from the guide (then `guided` is that direction in the shading frame and uRemapped is unused).
        private bool GuideChoice(Float* u, Point2f u2, Vector3f* wiRender, Vector3f* wi)
        {
            if (*u < guideProbability)
            {
                openpgl.Vector2 square = new openpgl.Vector2(u2.x, u2.y);
                openpgl.Vector3 d = guide != null ? guide.sample(square) : volumeGuide.sample(square);
                *wiRender = new Vector3f(d.x, d.y, d.z);
                *wi = RenderToLocal(*wiRender);
                return true;
            }
            *u = std.min((*u - guideProbability) / (1 - guideProbability), OneMinusEpsilon);
            *wiRender = default;
            *wi = default;
            return false;
        }

        // The sample of a direction drawn from the guide: value f, the density of the mixture
        private pstd.optional<BSDFSample> GuideSample(Vector3f wo, Vector3f wi, Vector3f wiRender, SampledSpectrum value, TransportMode mode)
        {
            if (!(bool)value || (wi.z == 0 && !isVolume))
            {
                return default;
            }
            Float own = bxdf.PDF(wo, wi, mode, BxDFReflTransFlags.All);
            Float pdf = guideProbability * GuidePdf(wiRender) + (1 - guideProbability) * own;
            if (!(pdf > 0) || Float.IsInfinity(pdf))
            {
                return default;
            }
            BxDFFlags all = bxdf.Flags();
            BxDFFlags flags = isVolume ? all : ((wo.z * wi.z > 0 ? BxDFFlags.Reflection : BxDFFlags.Transmission) | (IsDiffuse(all) ? BxDFFlags.Diffuse : BxDFFlags.Glossy));
            // (the density of the mixture is exact where the BxDF's is; where it is not, the integrators ask PDF() for the density of the
            // direction, as they do for the samples of such a BxDF)
            BSDFSample s = new BSDFSample(value, wiRender, pdf, flags, 1, false);
            return s;
        }

        // The sample of the BxDF of a guided BSDF (direction still in the shading frame), with the density of the mixture
        private pstd.optional<BSDFSample> MixSample(Vector3f wo, pstd.optional<BSDFSample> bs, TransportMode mode)
        {
            if (!bs || !(bool)bs.value().f || bs.value().pdf == 0 || (bs.value().wi.z == 0 && !isVolume))
            {
                return default;
            }
            BSDFSample s = bs.value();
            Vector3f wiRender = LocalToRender(s.wi);
            if (s.IsSpecular())
            {
                // (a delta direction: the guide has no density for it)
                s.pdf *= 1 - guideProbability;
            }
            else
            {
                // (the density of the BxDF for the direction: the sample's, or the approximate one where the sample has only the ratio f / pdf)
                Float own = s.pdfIsProportional ? bxdf.PDF(wo, s.wi, mode, BxDFReflTransFlags.All) : s.pdf;
                Float pdf = guideProbability * GuidePdf(wiRender) + (1 - guideProbability) * own;
                if (!(pdf > 0) || Float.IsInfinity(pdf) || !(own > 0))
                {
                    return default;
                }
                // f / pdf of the result is the sample's ratio times its share of the mixture: (f / s.pdf) own / pdf
                s.f = s.f * (own / s.pdf);
                s.pdf = pdf;
            }
            s.wi = wiRender;
            return s;
        }

        public SampledSpectrum f(Vector3f woRender, Vector3f wiRender, TransportMode mode)
        {
            Vector3f wi = RenderToLocal(wiRender), wo = RenderToLocal(woRender);
            if (wo.z == 0 && !isVolume)
                return default;
            return bxdf.f(wo, wi, mode);
        }
        public SampledSpectrum f(Vector3f woRender, Vector3f wiRender)
        {
            return f(woRender, wiRender, TransportMode.Radiance);
        }

        // (not in pbrt-v4) The value of f for the pair of directions as the parts of its lobes that have a label, each divided into
        // its diffuse part and the rest (glossy): for the light path AOVs
        public void LobeParts(Vector3f woRender, Vector3f wiRender, TransportMode mode, List<LobePart> parts)
        {
            Vector3f wi = RenderToLocal(wiRender), wo = RenderToLocal(woRender);
            if (wo.z == 0 && !isVolume)
            {
                return;
            }
            SampledSpectrum value = bxdf.f(wo, wi, mode);
            bxdf.LobeParts(wo, wi, mode, value, parts);
        }

        // (not in pbrt-v4) The value with the Mueller matrix of the scattering (see BxDF)
        public SampledSpectrum f(Vector3f woRender, Vector3f wiRender, TransportMode mode, out bool polarised,
                                 out PolarisedLightSystem.Attenuation matrix)
        {
            polarised = false;
            matrix = default;
            Vector3f wi = RenderToLocal(wiRender), wo = RenderToLocal(woRender);
            if (wo.z == 0 && !isVolume)
                return default;
            return bxdf.f(this, wo, wi, mode, out polarised, out matrix);
        }

        public pstd.optional<BSDFSample> Sample_f(Vector3f woRender, Float u, Point2f u2, TransportMode mode,
                                                  BxDFReflTransFlags sampleFlags)
        {
            Vector3f wo = RenderToLocal(woRender);
            if ((wo.z == 0 && !isVolume) || (bxdf.Flags() & sampleFlags) == 0)
                return default;
            if (GuideApplies(mode, sampleFlags))
            {
                if (guideRis)
                {
                    PolarisedLightSystem.Attenuation unusedMatrix;
                    bool unusedPolarised;
                    return RisSample(wo, u, u2, mode, false, &unusedPolarised, &unusedMatrix);
                }
                Vector3f guided;
                Vector3f guidedRender;
                if (GuideChoice(&u, u2, &guidedRender, &guided))
                {
                    return GuideSample(wo, guided, guidedRender, bxdf.f(wo, guided, mode), mode);
                }
                return MixSample(wo, bxdf.Sample_f(wo, u, u2, mode, sampleFlags), mode);
            }
            // Sample _bxdf_ and return _BSDFSample_
            pstd.optional<BSDFSample> bs = bxdf.Sample_f(wo, u, u2, mode, sampleFlags);
            if (bs)
                pbrt.DCHECK_GE(bs.value().pdf, 0f);
            if (!bs || !(bool)bs.value().f || bs.value().pdf == 0 || (bs.value().wi.z == 0 && !isVolume))
                return default;
            BSDFSample s = bs.value();
            s.wi = LocalToRender(s.wi);
            return s;
        }
        public pstd.optional<BSDFSample> Sample_f(Vector3f woRender, Float u, Point2f u2)
        {
            return Sample_f(woRender, u, u2, TransportMode.Radiance, BxDFReflTransFlags.All);
        }

        // (not in pbrt-v4) The sample with the Mueller matrix of the path that was sampled (see BxDF)
        public pstd.optional<BSDFSample> Sample_f(Vector3f woRender, Float u, Point2f u2, TransportMode mode,
                                                  BxDFReflTransFlags sampleFlags, bool* polarised,
                                                  PolarisedLightSystem.Attenuation* matrix)
        {
            *polarised = false;
            *matrix = default;
            Vector3f wo = RenderToLocal(woRender);
            if ((wo.z == 0 && !isVolume) || (bxdf.Flags() & sampleFlags) == 0)
                return default;
            if (GuideApplies(mode, sampleFlags))
            {
                if (guideRis)
                {
                    return RisSample(wo, u, u2, mode, true, polarised, matrix);
                }
                Vector3f guided;
                Vector3f guidedRender;
                if (GuideChoice(&u, u2, &guidedRender, &guided))
                {
                    // (the matrix of the scattering for the pair of directions, as next event estimation asks for it)
                    SampledSpectrum value = bxdf.f(this, wo, guided, mode, out *polarised, out *matrix);
                    pstd.optional<BSDFSample> fromGuide = GuideSample(wo, guided, guidedRender, value, mode);
                    if (!fromGuide)
                    {
                        *polarised = false;
                    }
                    return fromGuide;
                }
                pstd.optional<BSDFSample> mixed = MixSample(wo, bxdf.Sample_f(this, wo, u, u2, mode, sampleFlags, out *polarised, out *matrix), mode);
                if (!mixed)
                {
                    *polarised = false;
                }
                return mixed;
            }
            pstd.optional<BSDFSample> bs = bxdf.Sample_f(this, wo, u, u2, mode, sampleFlags, out *polarised, out *matrix);
            if (!bs || !(bool)bs.value().f || bs.value().pdf == 0 || (bs.value().wi.z == 0 && !isVolume))
            {
                *polarised = false;
                return default;
            }
            BSDFSample s = bs.value();
            s.wi = LocalToRender(s.wi);
            return s;
        }

        // (not in pbrt-v4) Sample_f that also gives the density of the opposite direction when pdfReverse is not null
        public pstd.optional<BSDFSample> Sample_f(Vector3f woRender, Float u, Point2f u2, TransportMode mode,
                                                  BxDFReflTransFlags sampleFlags, Float* pdfReverse)
        {
            Vector3f wo = RenderToLocal(woRender);
            if ((wo.z == 0 && !isVolume) || (bxdf.Flags() & sampleFlags) == 0)
                return default;
            if (GuideApplies(mode, sampleFlags))
            {
                if (guideRis)
                {
                    PolarisedLightSystem.Attenuation unusedMatrix;
                    bool unusedPolarised;
                    pstd.optional<BSDFSample> resampled = RisSample(wo, u, u2, mode, false, &unusedPolarised, &unusedMatrix);
                    if (resampled && pdfReverse != null)
                    {
                        // (the opposite direction is one of the other transport: the BxDF's own density)
                        *pdfReverse = bxdf.PDF(RenderToLocal(resampled.value().wi), wo, !mode, BxDFReflTransFlags.All);
                    }
                    return resampled;
                }
                Vector3f guided;
                Vector3f guidedRender;
                if (GuideChoice(&u, u2, &guidedRender, &guided))
                {
                    pstd.optional<BSDFSample> fromGuide = GuideSample(wo, guided, guidedRender, bxdf.f(wo, guided, mode), mode);
                    if (fromGuide && pdfReverse != null)
                    {
                        // (the opposite direction is one of the other transport: the BxDF's own density)
                        *pdfReverse = bxdf.PDF(guided, wo, !mode, BxDFReflTransFlags.All);
                    }
                    return fromGuide;
                }
                return MixSample(wo, bxdf.Sample_f(wo, u, u2, mode, sampleFlags, pdfReverse), mode);
            }
            pstd.optional<BSDFSample> bs = bxdf.Sample_f(wo, u, u2, mode, sampleFlags, pdfReverse);
            if (!bs || !(bool)bs.value().f || bs.value().pdf == 0 || (bs.value().wi.z == 0 && !isVolume))
                return default;
            BSDFSample s = bs.value();
            s.wi = LocalToRender(s.wi);
            return s;
        }

        public Float PDF(Vector3f woRender, Vector3f wiRender, TransportMode mode, BxDFReflTransFlags sampleFlags)
        {
            Vector3f wo = RenderToLocal(woRender), wi = RenderToLocal(wiRender);
            if (wo.z == 0 && !isVolume)
                return 0;
            if (GuideApplies(mode, sampleFlags))
            {
                if (guideRis)
                {
                    // (Cycles: the density that the weights of next event estimation and of the light found are made with)
                    return 0.5f * GuidePdf(wiRender) + 0.5f * bxdf.PDF(wo, wi, mode, sampleFlags);
                }
                return guideProbability * GuidePdf(wiRender) + (1 - guideProbability) * bxdf.PDF(wo, wi, mode, sampleFlags);
            }
            return bxdf.PDF(wo, wi, mode, sampleFlags);
        }
        public Float PDF(Vector3f woRender, Vector3f wiRender)
        {
            return PDF(woRender, wiRender, TransportMode.Radiance, BxDFReflTransFlags.All);
        }

        public SampledSpectrum rho(pstd.span<Point2f> u1, pstd.span<Float> uc, pstd.span<Point2f> u2)
        {
            return bxdf.rho(u1, uc, u2);
        }
        public SampledSpectrum rho(Vector3f woRender, pstd.span<Float> uc, pstd.span<Point2f> u)
        {
            Vector3f wo = RenderToLocal(woRender);
            return bxdf.rho(wo, uc, u);
        }

        public void Regularize()
        {
            bxdf.Regularize();
        }

        public override string ToString()
        {
            return pbrt.StringPrintf("[ BSDF bxdf: %s shadingFrame: %s ]", bxdf, shadingFrame);
        }

        // BSDF Private Members
        private BxDF bxdf;
        private Frame shadingFrame;
        private bool isVolume;
        private Normal3f ng;
        // (not in pbrt-v4) The guiding distribution of the point and the probability of drawing the direction from it (see Guided())
        private openpgl.ISurfaceSamplingDistribution guide;
        private openpgl.IVolumeSamplingDistribution volumeGuide;
        // (resampled importance sampling between the BxDF and the guide, with the numbers of the guide's candidate and of the choice)
        private bool guideRis;
        private Point2f risU2;
        private Float risU;
        private Float guideProbability;
    }

}  // namespace pbrt
