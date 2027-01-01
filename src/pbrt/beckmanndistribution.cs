// (not in pbrt-v4) beckmanndistribution.cs
//
// The Beckmann microfacet distribution (the interface is in base/microfacetdistribution.cs).

using System;
using System.Runtime.CompilerServices;

namespace pbrt
{

    // BeckmannDistribution Definition
    // (not in pbrt-v4) The Beckmann distribution of pbrt-v3, with two changes that the single sided normalisation asks for. Its
    // Lambda is the exact one (pbrt-v3 has a rational approximation, with which the visible normals do not integrate to 1), and
    // its visible slopes are sampled exactly for any direction, below the horizon too, by a rejection that needs neither the
    // error function nor an inversion (Sample_wm_SingleSided). In double precision: below the horizon the cross section is the
    // difference of two nearly equal terms.
    public sealed unsafe class BeckmannDistribution : MicrofacetDistribution
    {
        // BeckmannDistribution Public Methods
        public BeckmannDistribution(Float ax, Float ay)
        {
            alpha_x = ax;
            alpha_y = ay;
            if (!EffectivelySmooth())
            {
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
            return std.exp(-e) / (Pi * alpha_x * alpha_y * cos4Theta);
        }

        public override bool EffectivelySmooth()
        {
            return std.max(alpha_x, alpha_y) < 1e-3f;
        }

        // (erf(a) - 1) / 2 + exp(-a^2) / (2 a sqrt(pi)), a = 1 / (alpha |tan(theta)|)
        public override Float Lambda(Vector3f w)
        {
            Float tan2Theta = Tan2Theta(w);
            if (IsInf(tan2Theta))
                return 0;
            double alpha = std.sqrt((double)(Sqr(CosPhi(w) * alpha_x) + Sqr(SinPhi(w) * alpha_y)));
            double a = 1 / (alpha * std.sqrt((double)tan2Theta));
            if (!(a < 1e8))
                return 0;
            return (Float)(-0.5 * Erfc(a) + std.exp(-a * a) / (2 * a * std.sqrt(Math.PI)));
        }

        // (w.z erfc(-w.z / sqrt(B)) + sqrt(B / pi) exp(-w.z^2 / B)) / 2, B = alpha_x^2 w.x^2 + alpha_y^2 w.y^2 (Tokuyoshi 2021,
        // supplementary document, section 1)
        public override Float Sigma(Vector3f w)
        {
            double b = Sqr((double)alpha_x * w.x) + Sqr((double)alpha_y * w.y);
            if (b == 0)
            {
                return std.max<Float>(w.z, 0);
            }
            double rootB = std.sqrt(b);
            double z = w.z / rootB;
            return (Float)((w.z * Erfc(-z) + rootB / std.sqrt(Math.PI) * std.exp(-z * z)) / 2);
        }

        // The visible slopes, exactly and without an inversion. With the direction stretched to the unit distribution, at the
        // angle theta, the slope x along it has the density (cos(theta) - x sin(theta)) P2(x) where that is positive
        // (P2(x) = exp(-x^2) / sqrt(pi)). Above the horizon that is cos(theta) P2(x) + sin(theta) |x| P2(x) for the slopes
        // below 0, and less than cos(theta) P2(x) above 0: a slope is taken from P2 (a Gaussian variate) or from |x| P2 below 0
        // (-sqrt(-log(u))), in the proportion of the two terms, and one above 0 is kept with the probability
        // 1 - x tan(theta). Below the horizon only the slopes below cot(theta) are visible, with a density under
        // sin(theta) |x| P2(x): one is taken from that, and kept with the probability 1 - cot(theta) / x.
        public override Vector3f Sample_wm_SingleSided(Vector3f w, Point2f u)
        {
            // Stretch the direction: the slopes are then those of the distribution with alpha = 1
            double dx = (double)alpha_x * w.x, dy = (double)alpha_y * w.y, dz = w.z;
            double length = std.sqrt(dx * dx + dy * dy + dz * dz);
            dx /= length;
            dy /= length;
            dz /= length;
            double sinTheta = std.sqrt(dx * dx + dy * dy), cosTheta = dz;
            if (cosTheta < 0 && sinTheta < 1e-9)
            {
                // Straight from below nothing is visible
                return new Vector3f(0, 0, 1);
            }

            // The first proposal uses the number given; the others come from a generator started from the two
            RNG rng = new RNG(Hash(u[0], u[1]));
            double xi = u[0], slopeX = 0;
            if (cosTheta >= 0)
            {
                // The integral of |x| P2(x) over the slopes below 0 is 1 / (2 sqrt(pi))
                double second = sinTheta / (2 * std.sqrt(Math.PI));
                double chooseFirst = cosTheta / (cosTheta + second);
                for (int attempt = 0; attempt < MaxAttempts; ++attempt)
                {
                    if (xi < chooseFirst)
                    {
                        slopeX = std.sqrt(-std.log(std.max(1e-300, 1 - xi / chooseFirst))) * std.cos(2 * Math.PI * rng.Uniform<Float>());
                        if (slopeX <= 0 || rng.Uniform<Float>() * cosTheta < cosTheta - slopeX * sinTheta)
                        {
                            break;
                        }
                    }
                    else
                    {
                        slopeX = -std.sqrt(-std.log(std.max(1e-300, (xi - chooseFirst) / (1 - chooseFirst))));
                        break;
                    }
                    xi = rng.Uniform<Float>();
                }
            }
            else
            {
                double limit = cosTheta / sinTheta;
                for (int attempt = 0; attempt < MaxAttempts; ++attempt)
                {
                    slopeX = -std.sqrt(limit * limit - std.log(std.max(1e-300, xi)));
                    // Kept with the probability 1 - limit / slopeX (both are negative)
                    if (rng.Uniform<Float>() * slopeX > slopeX - limit)
                    {
                        break;
                    }
                    xi = rng.Uniform<Float>();
                }
            }
            // The slope across is Gaussian (Box and Muller)
            double slopeY = std.sqrt(-std.log(std.max(1e-300, 1.0 - rng.Uniform<Float>()))) * std.cos(2 * Math.PI * u[1]);

            // Rotate to the azimuth of the direction, unstretch, and take the normal of the slope
            double cosPhi = sinTheta > 0 ? dx / sinTheta : 1, sinPhi = sinTheta > 0 ? dy / sinTheta : 0;
            double x = cosPhi * slopeX - sinPhi * slopeY;
            double y = sinPhi * slopeX + cosPhi * slopeY;
            return Normalize(new Vector3f((Float)(-alpha_x * x), (Float)(-alpha_y * y), 1));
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
            return new BeckmannDistribution(ax, ay);
        }

        public override string ToString()
        {
            return $"[ BeckmannDistribution alpha_x: {alpha_x} alpha_y: {alpha_y} ]";
        }

        // BeckmannDistribution V-Cavity Methods
        // The slopes of the unit distribution: P2(x) = exp(-x^2) / sqrt(pi)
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
            return 0.5 * Erfc(-x);
        }

        public override double UnitSlopeDensity(double x)
        {
            return std.exp(-x * x) / std.sqrt(Math.PI);
        }

        public override double UnitSlopeMoment(double x)
        {
            return std.exp(-x * x) / (2 * std.sqrt(Math.PI));
        }

        // The two slopes are independent
        public override double SampleUnitSlopeAcross(double x, double u)
        {
            return ErfInv((Float)(2 * u - 1));
        }

        // BeckmannDistribution Private Members
        private const int MaxAttempts = 256;
        private Float alpha_x, alpha_y;
    }

}  // namespace pbrt
