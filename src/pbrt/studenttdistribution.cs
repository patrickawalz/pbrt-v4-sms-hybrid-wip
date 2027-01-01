// (not in pbrt-v4) studenttdistribution.cs
//
// The Student's t microfacet distribution (the interface is in base/microfacetdistribution.cs).

using System;
using System.Runtime.CompilerServices;

namespace pbrt
{

    // StudentTDistribution Definition
    // (not in pbrt-v4) The Student's t distribution of slopes (STD) of Ribardiere, Bringier, Meneveaux and Simonot, "STD:
    // Student's t-Distribution of Slopes for Microfacet Based BSDFs" (Computer Graphics Forum 36(2), 2017), in the
    // parametrisation of the authors' Mitsuba plugin:
    //     D(wm) = 1 / (pi alpha_x alpha_y cos^4(theta) (1 + e / (gamma - 1))^gamma),   e = tan^2(theta) (cos^2(phi) / alpha_x^2 + sin^2(phi) / alpha_y^2).
    // gamma = 2 is the Trowbridge-Reitz (GGX) distribution, and gamma to infinity the Beckmann one; gamma is above 3/2 (the
    // cross section is infinite at 3/2).
    //
    // The plugin has the Smith Lambda by a hypergeometric function, and samples the visible normals of GGX or of Beckmann in
    // its place. Here both come from one function, the cross section of the unit distribution (alpha = 1), so that they are
    // exact, consistent with each other, and hold below the horizon. With the direction in the xz plane at the angle theta,
    // the slope x along it has the marginal P2(x) = c (1 + x^2 / (gamma - 1))^(1/2 - gamma), a Student's t distribution, and
    //     S(x) = cos(theta) F(x) + sin(theta) c (gamma - 1) / (2 gamma - 3) (1 + x^2 / (gamma - 1))^(3/2 - gamma)
    // is the integral of (cos(theta) - s sin(theta)) P2(s) over the slopes s below x (F is the cumulative distribution of P2,
    // an incomplete beta function). S(cot(theta)) is the cross section. The visible slopes are sampled exactly by a
    // rejection that needs neither S nor an inversion (Sample_wm_SingleSided).
    public sealed unsafe class StudentTDistribution : MicrofacetDistribution
    {
        // StudentTDistribution Public Methods
        public StudentTDistribution(Float ax, Float ay, Float gamma)
        {
            alpha_x = ax;
            alpha_y = ay;
            if (!EffectivelySmooth())
            {
                alpha_x = std.max<Float>(alpha_x, 1e-4f);
                alpha_y = std.max<Float>(alpha_y, 1e-4f);
            }
            this.gamma = std.max((double)gamma, 1.51);
            // c: the marginal integrates to 1. The integral of (1 + x^2 / (gamma - 1))^(1/2 - gamma) is
            // sqrt(gamma - 1) sqrt(pi) Gamma(gamma - 1) / Gamma(gamma - 1/2)
            marginal = std.exp(LogGamma(this.gamma - 0.5) - LogGamma(this.gamma - 1)) / std.sqrt(Math.PI * (this.gamma - 1));
            // The logarithm of the beta function B(gamma - 1, 1/2), for the incomplete beta function of the cross section
            logBeta = LogGamma(this.gamma - 1) + LogGamma(0.5) - LogGamma(this.gamma - 0.5);
            // The slope across: the density proportional to (1 + t^2)^(-gamma) integrates to sqrt(pi) Gamma(gamma - 1/2) / Gamma(gamma)
            across = std.exp(LogGamma(this.gamma) - LogGamma(this.gamma - 0.5)) / std.sqrt(Math.PI);
        }

        // Without the cutoff near the horizon that the Trowbridge-Reitz D of pbrt has: below gamma = 2 the distribution grows
        // without bound there (as cos(theta)^(2 gamma - 4)), and what a cutoff removes is a part of the cross section
        public override Float D(Vector3f wm)
        {
            // As for the other distributions, the normal may be given on either side (the BxDFs of pbrt pass wo + wi as it is)
            if (wm.z == 0 || IsNaN(wm.z))
                return 0;
            double cos2Theta = (double)wm.z * wm.z;
            double e = (Sqr((double)wm.x / alpha_x) + Sqr((double)wm.y / alpha_y)) / cos2Theta;
            return (Float)(std.pow(1 + e / (gamma - 1), -gamma) / (Math.PI * alpha_x * alpha_y * cos2Theta * cos2Theta));
        }

        public override bool EffectivelySmooth()
        {
            return std.max(alpha_x, alpha_y) < 1e-3f;
        }

        public override Float Lambda(Vector3f w)
        {
            Float cosTheta = AbsCosTheta(w);
            if (cosTheta == 0)
                return 0;
            return std.max<Float>(0, Sigma(new Vector3f(w.x, w.y, cosTheta)) / cosTheta - 1);
        }

        public override Float Sigma(Vector3f w)
        {
            double dx = (double)alpha_x * w.x, dy = (double)alpha_y * w.y, dz = w.z;
            double length = std.sqrt(dx * dx + dy * dy + dz * dz);
            double sinTheta = std.sqrt(dx * dx + dy * dy) / length, cosTheta = dz / length;
            if (sinTheta < 1e-9)
            {
                return std.max<Float>(w.z, 0);
            }
            return (Float)(length * VisibleSlopeCdf(sinTheta, cosTheta, cosTheta / sinTheta));
        }

        public override Vector3f Sample_wm_SingleSided(Vector3f w, Point2f u)
        {
            // Stretch the direction: the slopes are then those of the distribution with alpha = 1
            double dx = (double)alpha_x * w.x, dy = (double)alpha_y * w.y, dz = w.z;
            double length = std.sqrt(dx * dx + dy * dy + dz * dz);
            dx /= length;
            dy /= length;
            dz /= length;
            double sinTheta = std.sqrt(dx * dx + dy * dy);

            // The slope along the direction, exactly and without an inversion, as for the Beckmann distribution: with
            // P2(x) = c (1 + x^2 / (gamma - 1))^(1/2 - gamma), a slope is taken from P2 (a Student's t variate, by the polar
            // method of Bailey 1994, the Box-Muller method of that distribution) or from |x| P2 below 0, whose cumulative
            // distribution K (1 + x^2 / (gamma - 1))^(3/2 - gamma) is inverted in closed form. Below the horizon the second
            // only, below cot(theta).
            double cosTheta = dz;
            if (cosTheta < 0 && sinTheta < 1e-9)
            {
                return new Vector3f(0, 0, 1);
            }
            RNG rng = new RNG(Hash(u[0], u[1]));
            double xi = u[0], slopeX = 0;
            double degrees = 2 * gamma - 2, tail = 1 / (gamma - 1.5);
            if (cosTheta >= 0)
            {
                double second = sinTheta * marginal * (gamma - 1) / (2 * gamma - 3);
                double chooseFirst = cosTheta / (cosTheta + second);
                for (int attempt = 0; attempt < MaxAttempts; ++attempt)
                {
                    if (xi < chooseFirst)
                    {
                        double radius = std.max(1e-300, 1 - xi / chooseFirst);
                        slopeX = std.sqrt((gamma - 1) * std.max(0.0, std.pow(radius, -2 / degrees) - 1)) * std.cos(2 * Math.PI * rng.Uniform<Float>());
                        if (slopeX <= 0 || rng.Uniform<Float>() * cosTheta < cosTheta - slopeX * sinTheta)
                        {
                            break;
                        }
                    }
                    else
                    {
                        double fraction = std.max(1e-300, (xi - chooseFirst) / (1 - chooseFirst));
                        slopeX = -std.sqrt((gamma - 1) * std.max(0.0, std.pow(fraction, -tail) - 1));
                        break;
                    }
                    xi = rng.Uniform<Float>();
                }
            }
            else
            {
                double limit = cosTheta / sinTheta;
                double atLimit = 1 + limit * limit / (gamma - 1);
                for (int attempt = 0; attempt < MaxAttempts; ++attempt)
                {
                    slopeX = -std.sqrt((gamma - 1) * std.max(0.0, atLimit * std.pow(std.max(1e-300, xi), -tail) - 1));
                    // Kept with the probability 1 - limit / slopeX (both are negative)
                    if (rng.Uniform<Float>() * slopeX > slopeX - limit)
                    {
                        break;
                    }
                    xi = rng.Uniform<Float>();
                }
            }
            // The slope across is a Student's t variate again: sqrt(U^(-2 / nu) - 1) cos(2 pi V) has the density proportional
            // to (1 + t^2)^(-(nu + 1) / 2), here with nu = 2 gamma - 1
            double radial = std.max(1e-300, 1.0 - rng.Uniform<Float>());
            double across = std.sqrt(std.max(0.0, std.pow(radial, -2 / (2 * gamma - 1)) - 1)) * std.cos(2 * Math.PI * u[1]);
            double slopeY = std.sqrt((gamma - 1) + slopeX * slopeX) * across;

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
            return new StudentTDistribution(ax, ay, (Float)gamma);
        }

        public override string ToString()
        {
            return $"[ StudentTDistribution alpha_x: {alpha_x} alpha_y: {alpha_y} gamma: {gamma} ]";
        }

        // StudentTDistribution Private Methods
        // F(x): the part of the marginal P2 below x. With z = 1 / (1 + x^2 / (gamma - 1)), the tail beyond |x| is
        // I_z(gamma - 1, 1/2) / 2.
        private double MarginalCdf(double x)
        {
            double tail = 0.5 * IncompleteBeta(gamma - 1, 0.5, 1 / (1 + x * x / (gamma - 1)), logBeta);
            return x < 0 ? tail : 1 - tail;
        }

        // S(x) of the comment of the class
        private double VisibleSlopeCdf(double sinTheta, double cosTheta, double x)
        {
            double a = 1 + x * x / (gamma - 1);
            return cosTheta * MarginalCdf(x) + sinTheta * marginal * (gamma - 1) / (2 * gamma - 3) * std.pow(a, 1.5 - gamma);
        }

        // A value t with the density proportional to (1 + t^2)^(-gamma). With t = tan(psi) the tail beyond |t| is
        // I_(cos^2(psi))(gamma - 1/2, 1/2) / 2.
        private double SampleAcross(double u)
        {
            double low = -0.5 * Math.PI, high = 0.5 * Math.PI;
            double psi = Math.PI * (u - 0.5);
            for (int i = 0; i < 60; ++i)
            {
                double cosPsi = std.cos(psi);
                double tail = 0.5 * IncompleteBeta(gamma - 0.5, 0.5, cosPsi * cosPsi);
                double value = (psi < 0 ? tail : 1 - tail) - u;
                if (value > 0)
                {
                    high = psi;
                }
                else
                {
                    low = psi;
                }
                if (high - low < 1e-10)
                {
                    break;
                }
                double derivative = across * std.pow(cosPsi, 2 * gamma - 2);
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
            return std.tan(psi);
        }

        // The slopes of the unit distribution: P2(x) = c (1 + x^2 / (gamma - 1))^(1/2 - gamma)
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
            return MarginalCdf(x);
        }

        public override double UnitSlopeDensity(double x)
        {
            return marginal * std.pow(1 + x * x / (gamma - 1), 0.5 - gamma);
        }

        public override double UnitSlopeMoment(double x)
        {
            return marginal * (gamma - 1) / (2 * gamma - 3) * std.pow(1 + x * x / (gamma - 1), 1.5 - gamma);
        }

        public override double SampleUnitSlopeAcross(double x, double u)
        {
            return std.sqrt((gamma - 1) + x * x) * SampleAcross(u);
        }

        // StudentTDistribution Private Members
        private const int MaxAttempts = 256;
        private Float alpha_x, alpha_y;
        private double gamma;
        private double logBeta;
        // The constants of the marginal of the slope along the direction, and of the density of the slope across
        private double marginal, across;
    }

}  // namespace pbrt
