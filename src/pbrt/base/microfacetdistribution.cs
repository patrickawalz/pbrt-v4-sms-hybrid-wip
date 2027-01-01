// (not in pbrt-v4, which has TrowbridgeReitzDistribution alone) base/microfacetdistribution.cs
//
// The interface of the microfacet distributions: what a distribution gives (the abstract members) and what it may replace (the
// virtual ones). What they all share, and Create, are in microfacetdistributions.cs; TrowbridgeReitzDistribution is in
// util/scattering.cs, where pbrt-v4 has it, and each of the others is in a file of its own.

using System;

namespace pbrt
{

    // MicrofacetDistributionType Definition
    // (not in pbrt-v4) The distributions that a material can ask for by name ("string distribution")
    public enum MicrofacetDistributionType
    {
        TrowbridgeReitz,
        Beckmann,
        StudentT,
        Charlie
    }

    // MicrofacetDistribution Definition
    // (not in pbrt-v4, which has TrowbridgeReitzDistribution alone) The interface of the microfacet distributions, as the
    // MicrofacetDistribution of pbrt-v3 was, with the names of pbrt-v4. The normals of the microfacets are in the upper
    // hemisphere (wm.z > 0).
    //
    // A direction below the horizon (w.z < 0) is met in two ways, and the interface has both.
    //   Two sided       G1, G, D(w, wm), PDF, Sample_wm: the convention of pbrt-v4. The direction is seen as one above the
    //                   other face of the surface, and everything is mirrored. What the BxDFs of pbrt-v4 call.
    //   Single sided    Sigma, PDF_SingleSided, Sample_wm_SingleSided: the microfacets face upwards only, and a direction below
    //                   the horizon sees those that are turned towards it. This is the case of a shading normal that faces away
    //                   from a direction above the true surface, and the normalisation is that of Tokuyoshi, "Unbiased VNDF
    //                   Sampling for Backfacing Shading Normals" (SIGGRAPH 2021 Talks): the density of the visible normals is
    //                   D(wm) max(0, w . wm) / Sigma(w), with Sigma(w) the integral of D(wm) max(0, w . wm) over the normals.
    // The two agree for a direction above the horizon, where Sigma(w) = cos(theta) (1 + Lambda(w)).
    public abstract unsafe partial class MicrofacetDistribution
    {
        // MicrofacetDistribution Interface
        public abstract Float D(Vector3f wm);
        public abstract Float Lambda(Vector3f w);
        public abstract Float Sigma(Vector3f w);
        public abstract Vector3f Sample_wm_SingleSided(Vector3f w, Point2f u);
        public abstract bool EffectivelySmooth();
        public abstract void Regularize();

        // (not in pbrt-v4, "opsr") The same distribution with the roughness alpha_x, alpha_y (Optimised Path Space Regularisation, Weier et
        // al. 2021): the distribution as it is where the shape has no roughness of its own to set. This one is not changed.
        public virtual MicrofacetDistribution OpsrRoughened(Float ax, Float ay)
        {
            return this;
        }

        // (not in pbrt-v4) PDF, Sample_wm and DG are what a microfacet BxDF asks of its distribution, and a distribution whose
        // normals depend on the height overrides them (LayeredDistribution)
        public virtual Float PDF(Vector3f w, Vector3f wm)
        {
            return D(w, wm);
        }

        // D times the masking and shadowing of one scattering from wo to wi (on the same side or through the surface)
        public virtual Float DG(Vector3f wo, Vector3f wi, Vector3f wm)
        {
            return D(wm) * G(wo, wi);
        }

        public virtual Vector3f Sample_wm(Vector3f w, Point2f u)
        {
            return Sample_wm_SingleSided(w.z < 0 ? -w : w, u);
        }

        // MicrofacetDistribution V-Cavity Interface
        // The slopes of the unit distribution (alpha = 1), which is what a distribution is once the directions are stretched by
        // its roughness. P2 is the marginal density of the slope along one axis.
        //   UnitSlopeCdf(x)       the integral of P2 below x
        //   UnitSlopeMoment(x)    minus the integral of s P2(s) below x (positive)
        //   SampleUnitSlopeAcross the slope along the other axis, given the slope x along the first
        public abstract double UnitSlopeCdf(double x);
        public abstract double UnitSlopeDensity(double x);
        public abstract double UnitSlopeMoment(double x);
        public abstract double SampleUnitSlopeAcross(double x, double u);
        public abstract Float AlphaX();
        public abstract Float AlphaY();
    }

}  // namespace pbrt
