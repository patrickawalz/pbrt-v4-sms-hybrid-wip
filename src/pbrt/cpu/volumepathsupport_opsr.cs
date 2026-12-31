// Optimised Path Space Regularisation (opsr.cs) for the path integrators over the production volumes ("volpath", "integralvolpath"):
// the scattering function that the vertex roughens by the roughness of its path, and the light that the sample of that function
// finds, weighed against next event estimation (path_opsr_learnt.cpp of the reference implementation).

using System;
using System.Collections.Generic;
using PAttenuation = pbrt.PolarisedLightSystem.Attenuation;

namespace pbrt
{
    public abstract unsafe partial class VolumePathSupport : RayIntegrator
    {
        // The vertex of a surface that scattered: its roughness joins the path, and the roughened scattering function for next event
        // estimation and for the light that the sample of the regularised function finds is made. Returns false (and the function as
        // it is) where the roughness of the path is that of the vertex (the sample of the vertex then does for both: the direct
        // illumination, a diffuse vertex), or where there is no roughness to set (a delta lobe, a BxDF without a microfacet distribution).
        // With "opsrall" the roughened function is the one that the vertex scatters with, for next event estimation and the path.
        protected bool OpsrAtVertex(OpsrPath path, ref BSDF bsdf, out BSDF regularised)
        {
            regularised = bsdf;
            BxDF bxdf = bsdf.GetBxDF();
            Vector2f first = bxdf.OpsrRoughness(0);
            path.Append(first);
            if (bsdf.Flags() == BxDFFlags.Unset || !IsNonSpecular(bsdf.Flags()))
            {
                return false;
            }
            Vector2f accumulatedFirst = Opsr.Consistent(path.Accumulated(), first);
            Vector2f second = default, accumulatedSecond = default;
            bool layered = bxdf.OpsrLayers() == 2;
            if (layered)
            {
                // The roughness of the path is accumulated for each layer on its own (the supplement, "Multi-layered Materials")
                second = bxdf.OpsrRoughness(1);
                path.SetLast(second);
                accumulatedSecond = Opsr.Consistent(path.Accumulated(), second);
                path.SetLast(first);
            }
            bool sameRoughness = accumulatedFirst.x == first.x && accumulatedFirst.y == first.y &&
                                 (!layered || (accumulatedSecond.x == second.x && accumulatedSecond.y == second.y));
            if (sameRoughness)
            {
                return false;
            }
            BxDF roughened = bxdf.OpsrRoughened(accumulatedFirst, accumulatedSecond);
            if (ReferenceEquals(roughened, bxdf))
            {
                return false;
            }
            regularised = bsdf.WithBxDF(roughened);
            if (Opsr.settings.regulariseAll)
            {
                // The regularised function for the whole vertex
                bsdf = regularised;
                return false;
            }
            return true;
        }

        // The matrix of the polarisation of a scattering, over its first element, as the path takes it
        protected void OpsrScatterMatrix(BSDF bsdf, SurfaceInteraction isect, Vector3f wo, BSDFSample bs, bool pathPolarised, PAttenuation pathMatrix,
                                         ref PAttenuation relative)
        {
            PAttenuation scattered;
            if (pathPolarised)
            {
                relative *= pathMatrix;
            }
            else if (PolarisedPathIntegrator.SpecularAttenuation(bsdf, isect, wo, bs, TransportMode.Radiance, out scattered))
            {
                relative *= scattered * SafeDiv(new SampledSpectrum(1f), scattered.GetIntensity());
            }
            else if (PolarisedPathIntegrator.RoughAttenuation(bsdf, isect, wo, bs.wi, new SampledSpectrum(1f), TransportMode.Radiance, out scattered))
            {
                relative *= scattered;
            }
            else
            {
                relative *= PAttenuation.Lambert(new SampledSpectrum(1f));
            }
        }

        // The sample of the regularised function that finds the light (Algorithm 1 of the paper, "regularised BSDF sampling"): the
        // direction that the sample gives is followed to the first surface that is not a boundary of volumes, or to the sky; a light that it
        // reaches is weighed against next event estimation by the density of the regularised function and of the light. The light that the
        // path itself finds after the vertex is not counted: this has all of it. Returns the throughput and the matrices of the path
        // through the sample in `beta` and `relative` for the caller to gather with, and the light found (zero where none).
        protected SampledSpectrum OpsrSampleLight(Services rs, VolumeContext ctx, SurfaceInteraction isect, BSDF regularised, Sampler sampler,
                                                  ref SampledSpectrum beta, ref PAttenuation relative, out bool found)
        {
            found = false;
            Vector3f wo = isect.wo;
            Float u = sampler.Get1D();
            Point2f u2 = sampler.Get2D();
            bool pathPolarised = false;
            PAttenuation pathMatrix = default;
            pstd.optional<BSDFSample> bs = polarised
                ? regularised.Sample_f(wo, u, u2, TransportMode.Radiance, BxDFReflTransFlags.All, out pathPolarised, out pathMatrix)
                : regularised.Sample_f(wo, u, u2);
            if (!bs || !(bool)bs.value().f || bs.value().pdf == 0)
            {
                return new SampledSpectrum(0f);
            }
            Vector3f wi = bs.value().wi;
            beta *= bs.value().f * AbsDot(wi, isect.shading.n) / bs.value().pdf;
            if (polarised)
            {
                OpsrScatterMatrix(regularised, isect, wo, bs.value(), pathPolarised, pathMatrix, ref relative);
            }
            Float scatterPdf = bs.value().pdfIsProportional ? regularised.PDF(wo, wi) : bs.value().pdf;
            bool specular = bs.value().IsSpecular();
            // The first surface that stops a shadow ray along the direction
            Ray cast = new Ray(isect.SpawnRay(wi));
            SurfaceInteraction blocker = null;
            while (true)
            {
                pstd.optional<ShapeIntersection> si = Intersect(cast, Infinity);
                if (!si)
                {
                    break;
                }
                if (ThinCoatMaterial.Blocks(si.value().intr, cast.d))
                {
                    blocker = si.value().intr;
                    break;
                }
                cast = new Ray(si.value().intr.SpawnRay(cast.d));
            }
            LightSampleContext origin = new LightSampleContext(isect);
            SampledSpectrum total = new SampledSpectrum(0f);
            if (blocker != null)
            {
                Light areaLight = blocker.areaLight;
                if (areaLight == null)
                {
                    return total;
                }
                SampledSpectrum Le = blocker.Le(-cast.d, ctx.lambda);
                if (!(bool)Le)
                {
                    return total;
                }
                SampledSpectrum beamR;
                SampledSpectrum T = ShadowTransmittance(rs, ctx, isect, blocker, rs.stack, out beamR);
                SampledSpectrum r = ctx.r * beamR;
                if (!T || !r)
                {
                    return total;
                }
                Float p_l = pointLightSampler.PMF(origin, areaLight) * areaLight.PDF_Li(origin, wi, true);
                Float weight = specular ? 1 : HitWeight(scatterPdf, p_l);
                SampledSpectrum seen = weight * Le * T / r.Average();
                rs.NoteLayer(areaLight.layer, seen);
                if (polarised)
                {
                    ctx.polar.Add(seen, PolarisedEmission.AtHit(blocker, -cast.d, ctx.lambda, seen));
                }
                found = (bool)seen;
                return seen;
            }
            // The sky: the lights at infinity are reached through the volumes that the ray leaves the scene through
            if (infiniteLights.Count == 0)
            {
                return total;
            }
            Float far = OpsrFarDistance();
            Interaction sky = new Interaction(isect.p() + wi * far, isect.time, (Medium)null);
            SampledSpectrum skyBeamR;
            SampledSpectrum skyT = ShadowTransmittance(rs, ctx, isect, sky, rs.stack, out skyBeamR);
            SampledSpectrum skyR = ctx.r * skyBeamR;
            if (!skyT || !skyR)
            {
                return total;
            }
            foreach (Light light in infiniteLights)
            {
                SampledSpectrum Le0 = light.Le(cast, ctx.lambda);
                if (!(bool)Le0)
                {
                    continue;
                }
                Float p_l = pointLightSampler.PMF(origin, light) * light.PDF_Li(origin, wi, true);
                Float weight = specular ? 1 : HitWeight(scatterPdf, p_l);
                SampledSpectrum seen = weight * Le0 * skyT / skyR.Average();
                rs.NoteLayer(light.layer, seen);
                if (polarised)
                {
                    ctx.polar.Add(seen, PolarisedEmission.AtInfinity(light, -cast.d, ctx.lambda, seen));
                }
                total += seen;
            }
            found = (bool)total;
            return total;
        }

        // Twice the radius of the scene: how far a ray that leaves it is followed for the volumes it passes
        private Float OpsrFarDistance()
        {
            if (opsrFar == 0)
            {
                Bounds3f bounds = aggregate.Bounds();
                Point3f centre;
                Float radius;
                bounds.BoundingSphere(&centre, &radius);
                opsrFar = 2 * std.max<Float>(radius, 1e-3f);
            }
            return opsrFar;
        }

        private Float opsrFar;
    }
}
