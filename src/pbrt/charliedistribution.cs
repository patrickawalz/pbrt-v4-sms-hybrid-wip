// (not in pbrt-v4) charliedistribution.cs
//
// The Charlie (sheen) microfacet distribution (the interface is in base/microfacetdistribution.cs).

using System;
using System.Runtime.CompilerServices;

namespace pbrt
{

    // CharlieDistribution Definition
    // (not in pbrt-v4) The sheen distribution of Estevez and Kulla 2017 ("Production friendly microfacet sheen BRDF"): an
    // inverted Gaussian, with most of its normals near the horizon,
    //     D(wm) = (2 + 1 / alpha) sin(theta_m)^(1 / alpha) / (2 pi),      alpha in (0, 1].
    // The paper gives it a fitted shadowing term. Here it is a distribution like the others, with the exact Smith functions,
    // so that the multiple scattering walks can use it. The cross section Sigma has no closed form in general and is
    // tabulated (by quadrature, once for a roughness). The visible normals are sampled exactly, by rejection in two steps: the
    // polar angle from a density that lies just above its marginal and is cheap to sample (accepted at least 3 times in 4
    // above the horizon), then the azimuth within the arc that the direction sees.
    public sealed unsafe class CharlieDistribution : MicrofacetDistribution
    {
        // CharlieDistribution Public Methods
        public CharlieDistribution(Float alpha)
        {
            // The tables are kept by roughness, in steps of 1 / 512
            int key = std.clamp((int)Math.Round(alpha * RoughnessSteps), RoughnessSteps / 20, RoughnessSteps);
            this.alpha = (Float)key / RoughnessSteps;
            power = 1.0 / this.alpha;
            table = tables.GetOrAdd(key, BuildTable);
        }

        public override Float D(Vector3f wm)
        {
            double sin2Theta = std.max(0.0, 1 - (double)wm.z * wm.z);
            return (Float)((2 + power) * std.pow(sin2Theta, 0.5 * power) / (2 * Math.PI));
        }

        // It has no smooth limit: a small roughness puts every normal at the horizon
        public override bool EffectivelySmooth()
        {
            return false;
        }

        public override void Regularize()
        {
        }

        public override Float Lambda(Vector3f w)
        {
            Float cosine = std.abs(w.z);
            if (cosine < 1e-6f)
            {
                return Float.PositiveInfinity;
            }
            return std.max<Float>(0, (Float)(UpperSigma(cosine) / cosine - 1));
        }

        // The area that the microsurface shows to w. Below the horizon it is that of the opposite direction less its cosine
        // (the two differ by the area of the plane)
        public override Float Sigma(Vector3f w)
        {
            double upper = UpperSigma(std.abs(w.z));
            return (Float)(w.z >= 0 ? upper : std.max(0.0, upper + w.z));
        }

        // The density of the visible normals over the polar angle t of the normal and its azimuth phi from that of w is
        //     sin(t)^(p + 1) max(0, a cos(phi) + b),      a = sin(theta) sin(t),  b = cos(theta) cos(t),  p = 1 / alpha,
        // to a constant. Over the azimuth it integrates to I(t) = 2 pi b where b >= a, and 2 (b phi0 + a sin(phi0)) with
        // cos(phi0) = -b / a elsewhere (nothing where b <= -a). I(t) lies below an envelope that is cheap to sample:
        //   above the horizon   2 pi b + 2 a: the mixture of the densities sin^(p+1) cos (inverted in closed form) and
        //                       sin^(p+2) (inverted by its table);
        //   below the horizon   2 a: the density sin^(p+2).
        // A polar angle of the envelope is accepted with the probability I / envelope; the azimuth is then taken evenly in
        // [-phi0, phi0] and accepted with the probability (a cos(phi) + b) / (a + b). Only the sine of the polar angle is
        // ever needed, so a proposal costs a power or a table and an arc cosine.
        public override Vector3f Sample_wm_SingleSided(Vector3f w, Point2f u)
        {
            double cosTheta = std.clamp((double)w.z, -1.0, 1.0);
            double sinTheta = std.sqrt(std.max(0.0, 1 - cosTheta * cosTheta));
            if (cosTheta < 0 && sinTheta < 1e-7)
            {
                // Straight from below nothing is visible
                return new Vector3f(0, 0, 1);
            }
            // The first proposals use the numbers given; the next ones come from a generator started from them
            RNG rng = new RNG(Hash(u[0], u[1]));
            double xi = std.min((double)u[0], 0.99999994);
            double first = cosTheta > 0 ? 2 * Math.PI * cosTheta / (power + 2) : 0, second = 2 * sinTheta * table.total;
            double chooseFirst = first / (first + second);
            double envelopeCosine = cosTheta > 0 ? 2 * Math.PI * cosTheta : 0;
            double sinNormal = 0, cosNormal = 1, a = 0, b = 0, phi0 = Math.PI;
            for (int attempt = 0; attempt < MaxAttempts; ++attempt)
            {
                if (xi < chooseFirst)
                {
                    sinNormal = std.pow(xi / chooseFirst, 1 / (power + 2));
                }
                else
                {
                    double position = std.min((xi - chooseFirst) / (1 - chooseFirst), 0.99999994) * ThetaSteps;
                    int index = (int)position;
                    sinNormal = table.sine[index] + (position - index) * (table.sine[index + 1] - table.sine[index]);
                }
                cosNormal = std.sqrt(std.max(0.0, 1 - sinNormal * sinNormal));
                a = sinTheta * sinNormal;
                b = cosTheta * cosNormal;
                double integral;
                if (b >= a)
                {
                    phi0 = Math.PI;
                    integral = 2 * Math.PI * b;
                }
                else if (b <= -a)
                {
                    integral = 0;
                }
                else
                {
                    double ratio = -b / a;
                    phi0 = std.acos(ratio);
                    integral = 2 * (b * phi0 + a * std.sqrt(std.max(0.0, 1 - ratio * ratio)));
                }
                if (rng.Uniform<Float>() * (envelopeCosine * cosNormal + 2 * a) < integral)
                {
                    break;
                }
                xi = rng.Uniform<Float>();
            }

            // The azimuth from that of w
            double v = u[1], cosPhi = 1, phi = 0;
            for (int attempt = 0; attempt < MaxAttempts; ++attempt)
            {
                phi = (2 * v - 1) * phi0;
                cosPhi = std.cos(phi);
                if (rng.Uniform<Float>() * (a + b) <= a * cosPhi + b)
                {
                    break;
                }
                v = rng.Uniform<Float>();
            }
            double sinPhi = std.sin(phi);
            double cx = sinTheta > 1e-9 ? w.x / sinTheta : 1, cy = sinTheta > 1e-9 ? w.y / sinTheta : 0;
            return new Vector3f((Float)(sinNormal * (cosPhi * cx - sinPhi * cy)), (Float)(sinNormal * (sinPhi * cx + cosPhi * cy)), (Float)cosNormal);
        }

        public override string ToString()
        {
            return $"[ CharlieDistribution alpha: {alpha} ]";
        }

        // It is not a distribution of slopes stretched by a roughness: the V-cavity functions of the base class do not apply
        public override double UnitSlopeCdf(double x)
        {
            throw new NotSupportedException("CharlieDistribution has no V-cavity form.");
        }

        public override double UnitSlopeDensity(double x)
        {
            throw new NotSupportedException("CharlieDistribution has no V-cavity form.");
        }

        public override double UnitSlopeMoment(double x)
        {
            throw new NotSupportedException("CharlieDistribution has no V-cavity form.");
        }

        public override double SampleUnitSlopeAcross(double x, double u)
        {
            throw new NotSupportedException("CharlieDistribution has no V-cavity form.");
        }

        public override Float AlphaX()
        {
            return alpha;
        }

        public override Float AlphaY()
        {
            return alpha;
        }

        // CharlieDistribution Private Methods
        private sealed class Table
        {
            // sigma[i]: the cross section for the cosine i / SigmaSteps. sine[j]: the sine of the polar angle below which the
            // fraction j / ThetaSteps of the density sin(t)^(p + 2) lies, and total: the integral of that density.
            public double[] sigma = new double[SigmaSteps + 1];
            public double[] sine = new double[ThetaSteps + 1];
            public double total;
        }

        private double UpperSigma(double cosine)
        {
            double position = std.clamp(cosine, 0.0, 1.0) * SigmaSteps;
            int index = std.min((int)position, SigmaSteps - 1);
            return table.sigma[index] + (position - index) * (table.sigma[index + 1] - table.sigma[index]);
        }

        private static Table BuildTable(int key)
        {
            double power = (double)RoughnessSteps / key;
            Table result = new Table();

            // The cross section: the integral over the polar angle of the normal of D sin(theta_m) times the integral over its
            // azimuth of max(0, w . wm), which has a closed form. With a = sin(theta) sin(theta_m), b = cos(theta) cos(theta_m):
            // 2 pi b when b >= a, and 2 (b phi0 + a sin(phi0)) with cos(phi0) = -b / a otherwise.
            const int Quadrature = 2048;
            for (int i = 0; i <= SigmaSteps; ++i)
            {
                double cosTheta = (double)i / SigmaSteps, sinTheta = std.sqrt(std.max(0.0, 1 - cosTheta * cosTheta));
                double sum = 0;
                for (int j = 0; j < Quadrature; ++j)
                {
                    double thetaM = (j + 0.5) * 0.5 * Math.PI / Quadrature;
                    double sinM = std.sin(thetaM), cosM = std.cos(thetaM);
                    double a = sinTheta * sinM, b = cosTheta * cosM;
                    double azimuth;
                    if (b >= a)
                    {
                        azimuth = 2 * Math.PI * b;
                    }
                    else
                    {
                        double phi0 = std.acos(std.clamp(-b / a, -1.0, 1.0));
                        azimuth = 2 * (b * phi0 + a * std.sin(phi0));
                    }
                    sum += std.pow(sinM, power + 1) * azimuth;
                }
                result.sigma[i] = (2 + power) / (2 * Math.PI) * sum * 0.5 * Math.PI / Quadrature;
            }

            // The integral of sin(t)^(p + 2), by Simpson's rule on the steps of its table, and the angles at equal steps of it
            double stepWidth = 0.5 * Math.PI / CumulativeSteps;
            double[] cumulative = new double[CumulativeSteps + 1];
            for (int k = 0; k < CumulativeSteps; ++k)
            {
                double t0 = k * stepWidth, t1 = t0 + 0.5 * stepWidth, t2 = t0 + stepWidth;
                cumulative[k + 1] = cumulative[k] + stepWidth / 6 * (std.pow(std.sin(t0), power + 2) + 4 * std.pow(std.sin(t1), power + 2) +
                                                                                 std.pow(std.sin(t2), power + 2));
            }
            int cell = 0;
            for (int j = 0; j <= ThetaSteps; ++j)
            {
                double target = cumulative[CumulativeSteps] * j / ThetaSteps;
                while (cell < CumulativeSteps - 1 && cumulative[cell + 1] < target)
                {
                    ++cell;
                }
                double width = cumulative[cell + 1] - cumulative[cell];
                double fraction = width > 0 ? (target - cumulative[cell]) / width : 0;
                result.sine[j] = std.sin((cell + std.clamp(fraction, 0.0, 1.0)) * stepWidth);
            }
            result.total = cumulative[CumulativeSteps];
            return result;
        }

        // CharlieDistribution Private Members
        private const int RoughnessSteps = 512, SigmaSteps = 512, CumulativeSteps = 8192, ThetaSteps = 4096, MaxAttempts = 256;
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, Table> tables =
            new System.Collections.Concurrent.ConcurrentDictionary<int, Table>();
        private Float alpha;
        private double power;
        private Table table;
    }

}  // namespace pbrt
