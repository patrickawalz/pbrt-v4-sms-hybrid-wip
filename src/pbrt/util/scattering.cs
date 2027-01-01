// pbrt is Copyright(c) 1998-2020 Matt Pharr, Wenzel Jakob, and Greg Humphreys.
// The pbrt source code is licensed under the Apache License, Version 2.0.
// SPDX: Apache-2.0

using System;
using System.Runtime.CompilerServices;

namespace pbrt
{
    public static unsafe partial class pbrt
    {
        // Scattering Inline Functions
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector3f Reflect(Vector3f wo, Vector3f n)
        {
            return -wo + 2 * Dot(wo, n) * n;
        }

        public static bool Refract(Vector3f wi, Normal3f n, Float eta, Float* etap, Vector3f* wt)
        {
            Float cosTheta_i = Dot(n, wi);
            // Potentially flip interface orientation for Snell's law
            if (cosTheta_i < 0)
            {
                eta = 1 / eta;
                cosTheta_i = -cosTheta_i;
                n = -n;
            }

            // Compute $\cos\,\theta_\roman{t}$ using Snell's law
            Float sin2Theta_i = std.max<Float>(0, 1 - Sqr(cosTheta_i));
            Float sin2Theta_t = sin2Theta_i / Sqr(eta);
            // Handle total internal reflection case
            if (sin2Theta_t >= 1)
                return false;

            Float cosTheta_t = std.sqrt(1 - sin2Theta_t);

            *wt = -wi / eta + (cosTheta_i / eta - cosTheta_t) * (Vector3f)n;
            // Provide relative IOR along ray to caller
            if (etap != null)
                *etap = eta;

            return true;
        }

        public static Float HenyeyGreenstein(Float cosTheta, Float g)
        {
            // The Henyey-Greenstein phase function isn't suitable for |g| \approx
            // 1 so we clamp it before it becomes numerically instable. (It's an
            // analogous situation to BSDFs: if the BSDF is perfectly specular, one
            // should use one based on a Dirac delta distribution rather than a
            // very smooth microfacet distribution...)
            g = Clamp(g, (Float)(-.99), (Float).99);
            Float denom = 1 + Sqr(g) + 2 * g * cosTheta;
            return Inv4Pi * (1 - Sqr(g)) / (denom * SafeSqrt(denom));
        }

        // Fresnel Inline Functions
        public static Float FrDielectric(Float cosTheta_i, Float eta)
        {
            cosTheta_i = Clamp(cosTheta_i, -1, 1);
            // Potentially flip interface orientation for Fresnel equations
            if (cosTheta_i < 0)
            {
                eta = 1 / eta;
                cosTheta_i = -cosTheta_i;
            }

            // Compute $\cos\,\theta_\roman{t}$ for Fresnel equations using Snell's law
            Float sin2Theta_i = 1 - Sqr(cosTheta_i);
            Float sin2Theta_t = sin2Theta_i / Sqr(eta);
            if (sin2Theta_t >= 1)
                return 1.0f;
            Float cosTheta_t = SafeSqrt(1 - sin2Theta_t);

            Float r_parl = (eta * cosTheta_i - cosTheta_t) / (eta * cosTheta_i + cosTheta_t);
            Float r_perp = (cosTheta_i - eta * cosTheta_t) / (cosTheta_i + eta * cosTheta_t);
            return (Sqr(r_parl) + Sqr(r_perp)) / 2;
        }

        public static Float FrComplex(Float cosTheta_i, pstd.complex eta)
        {
            cosTheta_i = Clamp(cosTheta_i, 0, 1);
            // Compute complex $\cos\,\theta_\roman{t}$ for Fresnel equations using Snell's law
            Float sin2Theta_i = 1 - Sqr(cosTheta_i);
            pstd.complex sin2Theta_t = sin2Theta_i / Sqr(eta);
            pstd.complex cosTheta_t = pstd.sqrt(1 - sin2Theta_t);

            pstd.complex r_parl = (eta * cosTheta_i - cosTheta_t) / (eta * cosTheta_i + cosTheta_t);
            pstd.complex r_perp = (cosTheta_i - eta * cosTheta_t) / (cosTheta_i + eta * cosTheta_t);
            return (pstd.norm(r_parl) + pstd.norm(r_perp)) / 2;
        }

        public static SampledSpectrum FrComplex(Float cosTheta_i, SampledSpectrum eta, SampledSpectrum k)
        {
            SampledSpectrum result = new SampledSpectrum();
            for (int i = 0; i < NSpectrumSamples; ++i)
                result[i] = FrComplex(cosTheta_i, new pstd.complex(eta[i], k[i]));
            return result;
        }

        // BSSRDF Utility Functions
        public static Float FresnelMoment1(Float eta)
        {
            Float eta2 = eta * eta, eta3 = eta2 * eta, eta4 = eta3 * eta, eta5 = eta4 * eta;
            if (eta < 1)
                return 0.45966f - 1.73965f * eta + 3.37668f * eta2 - (Float)3.904945 * eta3 +
                       2.49277f * eta4 - 0.68441f * eta5;
            else
                return -4.61686f + 11.1136f * eta - 10.4646f * eta2 + 5.11455f * eta3 -
                       1.27198f * eta4 + 0.12746f * eta5;
        }

        public static Float FresnelMoment2(Float eta)
        {
            Float eta2 = eta * eta, eta3 = eta2 * eta, eta4 = eta3 * eta, eta5 = eta4 * eta;
            if (eta < 1)
            {
                return 0.27614f - 0.87350f * eta + 1.12077f * eta2 - 0.65095f * eta3 +
                       0.07883f * eta4 + 0.04860f * eta5;
            }
            else
            {
                Float r_eta = 1 / eta, r_eta2 = r_eta * r_eta, r_eta3 = r_eta2 * r_eta;
                return -547.033f + 45.3087f * r_eta3 - 218.725f * r_eta2 + 458.843f * r_eta +
                       404.557f * eta - 189.519f * eta2 + 54.9327f * eta3 - 9.00603f * eta4 +
                       0.63942f * eta5;
            }
        }
    }

    // TrowbridgeReitzDistribution Definition
    public sealed unsafe class TrowbridgeReitzDistribution : MicrofacetDistribution
    {
        // TrowbridgeReitzDistribution Public Methods
        public TrowbridgeReitzDistribution(Float ax, Float ay)
        {
            alpha_x = ax;
            alpha_y = ay;
            if (!EffectivelySmooth())
            {
                // If one direction has some roughness, then the other can't
                // have zero (or very low) roughness; the computation of |e| in
                // D() blows up in that case.
                alpha_x = std.max<Float>(alpha_x, 1e-4f);
                alpha_y = std.max<Float>(alpha_y, 1e-4f);
            }
        }

        public override Float D(Vector3f wm)
        {
            Float tan2Theta = Tan2Theta(wm);
            if (IsInf(tan2Theta))
                return 0;
            Float cos4Theta = Sqr(Cos2Theta(wm));
            if (cos4Theta < 1e-16f)
                return 0;
            Float e = tan2Theta * (Sqr(CosPhi(wm) / alpha_x) + Sqr(SinPhi(wm) / alpha_y));
            return 1 / (Pi * alpha_x * alpha_y * cos4Theta * Sqr(1 + e));
        }

        public override bool EffectivelySmooth()
        {
            return std.max(alpha_x, alpha_y) < 1e-3f;
        }

        public override Float Lambda(Vector3f w)
        {
            Float tan2Theta = Tan2Theta(w);
            if (IsInf(tan2Theta))
                return 0;
            Float alpha2 = Sqr(CosPhi(w) * alpha_x) + Sqr(SinPhi(w) * alpha_y);
            return (std.sqrt(1 + alpha2 * tan2Theta) - 1) / 2;
        }

        // (w.z + sqrt(alpha_x^2 w.x^2 + alpha_y^2 w.y^2 + w.z^2)) / 2 (Tokuyoshi 2021, supplementary document, section 1). Below
        // the horizon the sum cancels, and its product with the conjugate is used.
        public override Float Sigma(Vector3f w)
        {
            Float len2 = Sqr(alpha_x * w.x) + Sqr(alpha_y * w.y);
            Float t = std.sqrt(len2 + Sqr(w.z));
            if (w.z >= 0)
            {
                return (t + w.z) / 2;
            }
            return len2 / (2 * (t - w.z));
        }

        // The visible normals by spherical caps (Dupuy and Benyoub, "Sampling Visible GGX Normals with Spherical Caps", 2023),
        // with the height of the cap that of the single sided cross section, so that it holds for a direction below the horizon
        public override Vector3f Sample_wm_SingleSided(Vector3f w, Point2f u)
        {
            Float len2 = Sqr(alpha_x * w.x) + Sqr(alpha_y * w.y);
            Float t = std.sqrt(len2 + Sqr(w.z));
            Float invT = 1 / t;
            Float sx = alpha_x * w.x * invT, sy = alpha_y * w.y * invT;
            // 1 + z of the stretched direction; below the horizon the cancellation-free 2 Sigma / t
            Float capHeight = (w.z >= 0 ? t + w.z : len2 / (t - w.z)) * invT;
            Float phi = 2 * Pi * u[0];
            Float cap = u[1] * capHeight;
            Float sinTheta = std.sqrt(std.max<Float>(0, cap * (2 - cap)));
            Float hz = (1 - u[1]) * capHeight;
            Float hx = sx + sinTheta * std.cos(phi);
            Float hy = sy + sinTheta * std.sin(phi);
            Float px = alpha_x * hx, py = alpha_y * hy;
            Float scale = std.max(std.abs(px), std.max(std.abs(py), hz));
            if (!(scale > 0))
            {
                return new Vector3f(0, 0, 1);
            }
            Float inv = 1 / scale;
            return Normalize(new Vector3f(px * inv, py * inv, hz * inv));
        }

        // Note that this should probably instead be "return Sqr(roughness)" to
        // be more perceptually uniform, though this wasn't noticed until some
        // time after pbrt-v4 shipped: https://github.com/mmp/pbrt-v4/issues/479.
        // therefore, we will leave it as is so that the rendered results with
        // existing pbrt-v4 scenes doesn't change unexpectedly.
        public static Float RoughnessToAlpha(Float roughness)
        {
            return std.sqrt(roughness);
        }

        public override void Regularize()
        {
            if (alpha_x < 0.3f)
                alpha_x = Clamp(2 * alpha_x, 0.1f, 0.3f);
            if (alpha_y < 0.3f)
                alpha_y = Clamp(2 * alpha_y, 0.1f, 0.3f);
        }

        public override MicrofacetDistribution OpsrRoughened(Float ax, Float ay)
        {
            return new TrowbridgeReitzDistribution(ax, ay);
        }

        public override string ToString()
        {
            return $"[ TrowbridgeReitzDistribution alpha_x: {alpha_x} alpha_y: {alpha_y} ]";
        }

        // The slopes of the unit distribution: P2(x) = (1 + x^2)^(-3/2) / 2
        public override Float AlphaX()
        {
            return alpha_x;
        }

        public override Float AlphaY()
        {
            return alpha_y;
        }

        public override double UnitSlopeCdf(double x)
        {
            // (1 + x / sqrt(1 + x^2)) / 2, without the cancellation of a large negative slope
            double root = std.sqrt(1 + x * x);
            return x < 0 ? 0.5 / (root * (root - x)) : 0.5 * (1 + x / root);
        }

        public override double UnitSlopeDensity(double x)
        {
            return 0.5 / ((1 + x * x) * std.sqrt(1 + x * x));
        }

        public override double UnitSlopeMoment(double x)
        {
            return 0.5 / std.sqrt(1 + x * x);
        }

        // The slope across is sqrt(1 + x^2) tan(psi), with psi of density (2 / pi) cos^2(psi)
        public override double SampleUnitSlopeAcross(double x, double u)
        {
            double low = -0.5 * Math.PI, high = 0.5 * Math.PI;
            double psi = Math.PI * (u - 0.5);
            for (int i = 0; i < 60; ++i)
            {
                double value = 0.5 + (psi + std.sin(psi) * std.cos(psi)) / Math.PI - u;
                if (value > 0)
                {
                    high = psi;
                }
                else
                {
                    low = psi;
                }
                if (high - low < 1e-11)
                {
                    break;
                }
                double cosPsi = std.cos(psi);
                double derivative = 2 * cosPsi * cosPsi / Math.PI;
                double next = derivative > 0 ? psi - value / derivative : low - 1;
                if (next > low && next < high)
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
                    psi = 0.5 * (low + high);
                }
            }
            return std.sqrt(1 + x * x) * std.tan(psi);
        }

        // TrowbridgeReitzDistribution Private Members
        private Float alpha_x, alpha_y;
    }

    // MicrosurfaceHeight Definition
    // (not in pbrt-v4) The distribution of the heights of the microsurface, for the random walk of Heitz, Hanika, d'Eon and
    // Dachsbacher, "Multiple-Scattering Microfacet BSDFs with the Smith Model" (SIGGRAPH 2016), as in the tutorial code of the
    // paper. The scattering of a Smith microsurface does not depend on it: the two are there to check that.
    public abstract class MicrosurfaceHeight
    {
        // The part of the heights below h, and its inverse
        public abstract Float C1(Float h);
        public abstract Float InvC1(Float u);
    }

    // Uniform in [-1, 1]
    public sealed class MicrosurfaceHeightUniform : MicrosurfaceHeight
    {
        public override Float C1(Float h)
        {
            return Clamp(0.5f * (h + 1), 0, 1);
        }

        public override Float InvC1(Float u)
        {
            return Clamp(2 * u - 1, -1, 1);
        }
    }

    // Gaussian, of mean 0 and variance 1
    public sealed class MicrosurfaceHeightGaussian : MicrosurfaceHeight
    {
        public override Float C1(Float h)
        {
            return (Float)(0.5 * Erfc(-h / std.sqrt(2.0)));
        }

        public override Float InvC1(Float u)
        {
            return Sqrt2 * ErfInv(2 * Clamp(u, 1e-7f, OneMinusEpsilon) - 1);
        }
    }

    // MicrosurfaceWalk Definition
    // (not in pbrt-v4) The steps of the random walk on a Smith microsurface that do not depend on what the microfacets are made
    // of (Heitz et al. 2016, section 4). A ray of the walk goes in any direction, and the distribution is asked for its single
    // sided cross section: the Lambda of a direction, of either sign of w.z, is Sigma(w) / w.z - 1.
    public static unsafe class MicrosurfaceWalk
    {
        public const Float Left = Float.MaxValue;

        public static Float Lambda(MicrofacetDistribution distribution, Vector3f w)
        {
            return distribution.Sigma(w) / w.z - 1;
        }

        // The height above which the walk starts
        public static Float StartHeight(MicrosurfaceHeight height)
        {
            return 1 + height.InvC1(0.999f);
        }

        // The probability that a ray leaving the height h upwards along w leaves the microsurface
        public static Float G1(MicrofacetDistribution distribution, MicrosurfaceHeight height, Vector3f w, Float h)
        {
            if (w.z > 0.9999f)
            {
                return 1;
            }
            if (w.z <= 0)
            {
                return 0;
            }
            return (Float)std.pow(height.C1(h), Lambda(distribution, w));
        }

        // The same with Lambda(distribution, w) given: the direction to which a walk connects at every step does not change,
        // and its Lambda (a cross section: an error function or an incomplete beta function) is found once
        public static Float G1(MicrosurfaceHeight height, Float lambda, Vector3f w, Float h)
        {
            if (w.z > 0.9999f)
            {
                return 1;
            }
            if (w.z <= 0)
            {
                return 0;
            }
            return (Float)std.pow(height.C1(h), lambda);
        }

        // The height of the next intersection of the ray from the height h along w, or Left
        public static Float SampleHeight(MicrofacetDistribution distribution, MicrosurfaceHeight height, Vector3f w, Float h, Float u)
        {
            if (w.z > 0.9999f)
            {
                return Left;
            }
            if (w.z < -0.9999f)
            {
                return height.InvC1(u * height.C1(h));
            }
            if (std.abs(w.z) < 0.0001f)
            {
                return h;
            }
            // One Lambda for the probability of leaving and for the height
            Float lambda = Lambda(distribution, w);
            Float c1 = height.C1(h);
            if (w.z > 0 && u > 1 - (Float)std.pow(c1, lambda))
            {
                return Left;
            }
            return height.InvC1((Float)(c1 / std.pow(1 - u, 1 / lambda)));
        }
    }
}
