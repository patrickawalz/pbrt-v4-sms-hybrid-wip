// (not in pbrt-v4) microfacetdistributions.cs
//
// What the microfacet distributions share (base/microfacetdistribution.cs has their interface): the making of one by its name,
// the two sided functions of pbrt-v4 (G1, G, D(w, wm)) from Lambda, the single sided density of the visible normals, and the
// V-cavity masking with its sampling, written with the slopes of the unit distribution so that they hold for every distribution.

using System;

namespace pbrt
{

    // MicrofacetDistribution Method Definitions
    public abstract unsafe partial class MicrofacetDistribution
    {
        // "ggx" (or "trowbridgereitz"), "beckmann", "studentt", "charlie"
        public static MicrofacetDistributionType ParseType(string name, FileLoc loc)
        {
            if (name == "ggx" || name == "trowbridgereitz")
            {
                return MicrofacetDistributionType.TrowbridgeReitz;
            }
            if (name == "beckmann")
            {
                return MicrofacetDistributionType.Beckmann;
            }
            if (name == "studentt")
            {
                return MicrofacetDistributionType.StudentT;
            }
            if (name == "charlie")
            {
                return MicrofacetDistributionType.Charlie;
            }
            ErrorExit(loc, StringPrintf("%s: microfacet distribution unknown (\"ggx\", \"beckmann\", \"studentt\" and \"charlie\" are known).", name));
            return MicrofacetDistributionType.TrowbridgeReitz;
        }

        // gamma is the shape of the Student's t distribution, and is not used by the others. The Charlie distribution has one
        // roughness (the mean of the two), which is not the alpha of the others: it is meant without "remaproughness".
        public static MicrofacetDistribution Create(MicrofacetDistributionType type, Float ax, Float ay, Float gamma)
        {
            switch (type)
            {
            case MicrofacetDistributionType.Charlie:
                return new CharlieDistribution(std.sqrt(ax * ay));
            case MicrofacetDistributionType.Beckmann:
                return new BeckmannDistribution(ax, ay);
            case MicrofacetDistributionType.StudentT:
                return new StudentTDistribution(ax, ay, gamma);
            default:
                return new TrowbridgeReitzDistribution(ax, ay);
            }
        }

        // MicrofacetDistribution Public Methods
        public Float G1(Vector3f w)
        {
            return 1 / (1 + Lambda(w));
        }

        public Float G(Vector3f wo, Vector3f wi)
        {
            return 1 / (1 + Lambda(wo) + Lambda(wi));
        }

        public Float D(Vector3f w, Vector3f wm)
        {
            return G1(w) / AbsCosTheta(w) * D(wm) * AbsDot(w, wm);
        }

        public Float PDF_SingleSided(Vector3f w, Vector3f wm)
        {
            Float sigma = Sigma(w);
            if (!(sigma > 0) || !(wm.z > 0))
            {
                return 0;
            }
            return std.max<Float>(Dot(w, wm), 0) * D(wm) / sigma;
        }

        // MicrofacetDistribution V-Cavity Methods
        // The V-cavity masking of Torrance and Sparrow, for the same distributions, with the single sided normalisation of
        // Tokuyoshi 2021 (supplementary document, section 2) for a direction below the horizon. The masking of a microfacet is
        //     G(w, wm) = min(2 (wm . n) |w . n| / (w . wm), 1) for w . wm > 0,
        // the probability that a ray along w meets the microsurface is H(w) (1 above the horizon), and the density of the
        // visible normals is G(w, wm) D(wm) (w . wm) / (H(w) |w . n|). Below the horizon it has two forms, on either side of the
        // slope 3 cot(theta) along the direction: H and the sampling are written with the slopes of the unit distribution, so
        // that they hold for every distribution (the document gives them for GGX and Beckmann).
        public Float G_VCavity(Vector3f w, Vector3f wm)
        {
            Float cosine = Dot(w, wm);
            if (!(cosine > 0) || !(wm.z > 0))
            {
                return 0;
            }
            return std.min<Float>(1, 2 * wm.z * std.abs(w.z) / cosine);
        }

        public Float HitProbability_VCavity(Vector3f w)
        {
            if (w.z >= 0)
            {
                return 1;
            }
            double length, sinTheta, cosTheta, cosPhi, sinPhi;
            Stretch(w, out length, out sinTheta, out cosTheta, out cosPhi, out sinPhi);
            if (sinTheta < 1e-9)
            {
                return 0;
            }
            double cot = cosTheta / sinTheta;
            double boundary = 3 * cot;
            double h = 2 * UnitSlopeCdf(boundary) +
                       length * (UnitVisibleSlopeCdf(sinTheta, cosTheta, cot) - UnitVisibleSlopeCdf(sinTheta, cosTheta, boundary)) / -w.z;
            return (Float)std.max(h, 0.0);
        }

        public Float PDF_VCavity(Vector3f w, Vector3f wm)
        {
            Float h = HitProbability_VCavity(w);
            if (!(h > 0) || w.z == 0)
            {
                return 0;
            }
            return G_VCavity(w, wm) * D(wm) * Dot(w, wm) / (h * std.abs(w.z));
        }

        public Vector3f Sample_wm_VCavity(Vector3f w, Float uc, Point2f u)
        {
            if (w.z >= 0)
            {
                // Heitz and d'Eon 2014: a normal of the distribution, or its mirror image across the groove, by the area
                // each shows to the direction
                Vector3f normal1 = Sample_wm_SingleSided(new Vector3f(0, 0, 1), u);
                Vector3f normal2 = new Vector3f(-normal1.x, -normal1.y, normal1.z);
                Float a1 = std.max<Float>(Dot(w, normal1), 0), a2 = std.max<Float>(Dot(w, normal2), 0);
                if (!(a1 + a2 > 0))
                {
                    return normal1;
                }
                return uc * (a1 + a2) < a1 ? normal1 : normal2;
            }
            double length, sinTheta, cosTheta, cosPhi, sinPhi;
            Stretch(w, out length, out sinTheta, out cosTheta, out cosPhi, out sinPhi);
            if (sinTheta < 1e-9)
            {
                return new Vector3f(0, 0, 1);
            }
            double cot = cosTheta / sinTheta;
            double boundary = 3 * cot;
            double below = UnitSlopeCdf(boundary);
            double visibleLow = UnitVisibleSlopeCdf(sinTheta, cosTheta, boundary), visibleHigh = UnitVisibleSlopeCdf(sinTheta, cosTheta, cot);
            double masked = 2 * below, unmasked = length * (visibleHigh - visibleLow) / -w.z;
            if (!(masked + unmasked > 0))
            {
                return new Vector3f(0, 0, 1);
            }
            double slopeX;
            if (uc * (masked + unmasked) < masked)
            {
                // The density proportional to D(wm) (wm . n), over the slopes below the boundary
                slopeX = InvertUnitSlopeCdf(u[0] * below, boundary);
            }
            else
            {
                // The density proportional to D(wm) (w . wm), over the slopes from the boundary to cot(theta)
                slopeX = InvertUnitVisibleSlopeCdf(sinTheta, cosTheta, visibleLow + u[0] * (visibleHigh - visibleLow), boundary, cot);
            }
            double slopeY = SampleUnitSlopeAcross(slopeX, Clamp(u[1], 1e-7f, OneMinusEpsilon));
            double x = cosPhi * slopeX - sinPhi * slopeY;
            double y = sinPhi * slopeX + cosPhi * slopeY;
            return Normalize(new Vector3f((Float)(-AlphaX() * x), (Float)(-AlphaY() * y), 1));
        }

        // The integral of (cos(theta) - s sin(theta)) P2(s) over the slopes s below x
        public double UnitVisibleSlopeCdf(double sinTheta, double cosTheta, double x)
        {
            return cosTheta * UnitSlopeCdf(x) + sinTheta * UnitSlopeMoment(x);
        }

        // The direction stretched by the roughness: its length, its polar angle and its azimuth
        private void Stretch(Vector3f w, out double length, out double sinTheta, out double cosTheta, out double cosPhi, out double sinPhi)
        {
            double dx = (double)AlphaX() * w.x, dy = (double)AlphaY() * w.y, dz = w.z;
            length = std.sqrt(dx * dx + dy * dy + dz * dz);
            double planar = std.sqrt(dx * dx + dy * dy);
            sinTheta = planar / length;
            cosTheta = dz / length;
            cosPhi = planar > 0 ? dx / planar : 1;
            sinPhi = planar > 0 ? dy / planar : 0;
        }

        // The slope below `high` at which UnitSlopeCdf is `target`. The slope is tan(psi), and psi is found in its finite
        // interval by a Newton iteration kept inside a bracket.
        private double InvertUnitSlopeCdf(double target, double high)
        {
            double low = -0.5 * Math.PI, top = std.atan(high);
            double psi = 0.5 * (low + top);
            for (int i = 0; i < 80; ++i)
            {
                double x = std.tan(psi);
                double value = UnitSlopeCdf(x) - target;
                if (value > 0)
                {
                    top = psi;
                }
                else
                {
                    low = psi;
                }
                if (top - low < 1e-11)
                {
                    break;
                }
                double cosPsi = std.cos(psi);
                double derivative = UnitSlopeDensity(x) / (cosPsi * cosPsi);
                double next = derivative > 0 ? psi - value / derivative : low - 1;
                if (next > low && next < top)
                {
                    // Newton has arrived when it no longer moves (the bracket closes from one side only)
                    bool arrived = std.abs(next - psi) < 1e-9 * (1 + std.abs(psi));
                    psi = next;
                    if (arrived)
                    {
                        break;
                    }
                }
                else
                {
                    psi = 0.5 * (low + top);
                }
            }
            return std.tan(psi);
        }

        // The slope between `from` and `to` at which UnitVisibleSlopeCdf is `target`
        private double InvertUnitVisibleSlopeCdf(double sinTheta, double cosTheta, double target, double from, double to)
        {
            double low = std.atan(from), top = std.atan(to);
            double psi = 0.5 * (low + top);
            for (int i = 0; i < 80; ++i)
            {
                double x = std.tan(psi);
                double value = UnitVisibleSlopeCdf(sinTheta, cosTheta, x) - target;
                if (value > 0)
                {
                    top = psi;
                }
                else
                {
                    low = psi;
                }
                if (top - low < 1e-11)
                {
                    break;
                }
                double cosPsi = std.cos(psi);
                double derivative = (cosTheta - x * sinTheta) * UnitSlopeDensity(x) / (cosPsi * cosPsi);
                double next = derivative > 0 ? psi - value / derivative : low - 1;
                if (next > low && next < top)
                {
                    // Newton has arrived when it no longer moves (the bracket closes from one side only)
                    bool arrived = std.abs(next - psi) < 1e-9 * (1 + std.abs(psi));
                    psi = next;
                    if (arrived)
                    {
                        break;
                    }
                }
                else
                {
                    psi = 0.5 * (low + top);
                }
            }
            return std.tan(psi);
        }
    }

}  // namespace pbrt
