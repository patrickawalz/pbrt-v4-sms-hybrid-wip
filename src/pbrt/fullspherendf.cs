// (not in pbrt-v4) fullspherendf.cs: the distributions of normals of a Gaussian process implicit surface under the
// local-conditioning approximation.
//
// Cui, Xu, d'Eon and Jarosz, "Gaussian Process Implicit Surfaces as Participating Media: Realization-Free Rendering from
// Level-Crossing Statistics" (arXiv:2609.14695, 2026), sections 4.5, 4.7, 4.8 and 6.2. At a point, the gradient of the field
// given that the field is zero there is a Gaussian with the mean mu and the covariance Sigma (their equation 5). The normals
// that a ray meets are those of the gradients, weighted by how fast the ray crosses them (Kac and Rice):
//
//   full-sphere Beckmann   D(n) = integral of r^3 N(r n; mu, Sigma) dr                                      (equations 22 and 27)
//   full-sphere GGX        the same with Sigma / tau for tau exponential of rate 1, a heavy tail             (equation 35)
//   projected area         the integral of <w, n> D(n) over the sphere, in closed form                        (equations 30b and 36)
//
// The normals are over the whole sphere (an overhang has normals that point down), and D(n) is not D(-n) unless mu is 0, where
// the Beckmann one is SGGX. With a Sigma that is flat along mu (no variance of the gradient along the mean gradient) they are
// the Beckmann and the GGX distributions of a height field.
//
// The directions are those of NormalDistribution (macrofacet.cs): w points away from the point, toward where the ray came from,
// and sees the normals with <w, n> > 0. The ray of the paper travels along -w: its a_-(omega) is ProjectedArea(-omega).
// There is no frame: mu and Sigma are in the space that w is given in.
//
// D is evaluated in the plane across n, which has no cancellation where Sigma is nearly flat: with s, t the plane across n,
// A = n^T Sigma^-1 n = det(Sigma_st) / det(Sigma), the mean of the gradient on the line of n is mu_n - Sigma_n,st Sigma_st^-1 mu_st,
// and C - B^2 / A = mu_st^T Sigma_st^-1 mu_st.
//
// The normals are drawn exactly from the normals that w sees (their Algorithms 1, 2 and 3): the derivative of the field along the
// ray first, then the gradient across the ray given it. Algorithm 2 rejects, and a phase function is given two numbers: the
// others are from a generator that the two and the direction seed, as the layered BxDF of pbrt-v4 has them.

using System;

namespace pbrt
{
    // FullSphereNormalDistribution Definition
    public abstract unsafe class FullSphereNormalDistribution : NormalDistribution
    {
        // FullSphereNormalDistribution Public Methods
        // mean: mu; the covariance Sigma is symmetric, by its six entries
        protected FullSphereNormalDistribution(Vector3f mean, Float xx, Float xy, Float xz, Float yy, Float yz, Float zz)
        {
            this.mean = mean;
            this.xx = xx;
            this.xy = xy;
            this.xz = xz;
            this.yy = yy;
            this.yz = yz;
            this.zz = zz;
            determinant = pbrt.InnerProduct(xx, pbrt.DifferenceOfProducts(yy, zz, yz, yz), -xy, pbrt.DifferenceOfProducts(xy, zz, yz, xz), xz,
                                            pbrt.DifferenceOfProducts(xy, yz, yy, xz));
            if (!(determinant > 0) || !(xx > 0) || !(yy > 0) || !(zz > 0))
            {
                throw new ArgumentException("The covariance of the gradient of a full-sphere distribution of normals is positive definite.");
            }
        }

        public Vector3f Mean() { return mean; }

        // The largest variance of the gradient along a direction is below this (the trace of Sigma)
        public Float VarianceBound() { return xx + yy + zz; }

        public override Float VisibleD(Vector3f w, Vector3f wm)
        {
            Float cosine = pbrt.Dot(w, wm);
            if (!(cosine > 0))
            {
                return 0;
            }
            Float area = ProjectedArea(w);
            return area > 0 ? cosine * D(wm) / area : 0;
        }

        // (the normals are drawn from the ones that w sees, exactly)
        public override Float SamplingDensity(Vector3f w, Vector3f wm)
        {
            return VisibleD(w, wm);
        }

        public override bool SampleNormal(Vector3f w, Point2f u, out Vector3f wm, out Float pdf)
        {
            wm = default;
            pdf = 0;
            // The ray travels along -w; the frame (s, t, ray) and the statistics of the gradient in it
            Vector3f ray = -w;
            Vector3f s, t;
            pbrt.CoordinateSystem(ray, &s, &t);
            Float variance = Quadratic(ray, ray);
            if (!(variance > 0))
            {
                return false;
            }
            Float alongMean = pbrt.Dot(ray, mean);
            RNG rng = new RNG(pbrt.Hash(w), pbrt.Hash(u));
            Float spread;
            Float along = SampleDerivative(alongMean, std.sqrt(variance), u.x, ref rng, out spread);
            // The gradient across the ray given the derivative along it: a Gaussian of the plane
            Float covarianceS = Quadratic(s, ray), covarianceT = Quadratic(t, ray);
            Float shift = (along - alongMean) / variance;
            Float meanS = pbrt.Dot(s, mean) + covarianceS * shift, meanT = pbrt.Dot(t, mean) + covarianceT * shift;
            Float ss = pbrt.DifferenceOfProducts(Quadratic(s, s), variance, covarianceS, covarianceS) / variance;
            Float st = pbrt.DifferenceOfProducts(Quadratic(s, t), variance, covarianceS, covarianceT) / variance;
            Float tt = pbrt.DifferenceOfProducts(Quadratic(t, t), variance, covarianceT, covarianceT) / variance;
            Float l11 = pbrt.SafeSqrt(ss);
            Float l21 = l11 > 0 ? st / l11 : 0;
            Float l22 = pbrt.SafeSqrt(tt - l21 * l21);
            Float radius = spread * Radius(u.y);
            Float angle = 2 * Pi * rng.Uniform<Float>();
            Float z1 = radius * std.cos(angle), z2 = radius * std.sin(angle);
            Vector3f gradient = along * ray + (meanS + l11 * z1) * s + (meanT + l21 * z1 + l22 * z2) * t;
            Float length2 = pbrt.LengthSquared(gradient);
            if (!(length2 > 0))
            {
                return false;
            }
            wm = gradient / std.sqrt(length2);
            pdf = VisibleD(w, wm);
            return pdf > 0;
        }

        // FullSphereNormalDistribution Protected Methods
        // The derivative of the field along the ray at a crossing (below 0), of the mean and the deviation that the gradient has along the
        // ray; spread: the factor of the deviations of the gradient across the ray that go with it
        protected abstract Float SampleDerivative(Float alongMean, Float deviation, Float u, ref RNG rng, out Float spread);

        // The length of the pair of unit normals of the gradient across the ray, from a uniform number
        protected abstract Float Radius(Float u);

        // a^T Sigma b
        protected Float Quadratic(Vector3f a, Vector3f b)
        {
            return pbrt.InnerProduct(a.x, pbrt.InnerProduct(xx, b.x, xy, b.y, xz, b.z), a.y, pbrt.InnerProduct(xy, b.x, yy, b.y, yz, b.z), a.z,
                                     pbrt.InnerProduct(xz, b.x, yz, b.y, zz, b.z));
        }

        // For a normal n: A = n^T Sigma^-1 n, the mean of the gradient on the line of n (B / A), and C - B^2 / A
        protected void Line(Vector3f n, out Float a, out Float lineMean, out Float distance)
        {
            Vector3f s, t;
            pbrt.CoordinateSystem(n, &s, &t);
            Float ss = Quadratic(s, s), st = Quadratic(s, t), tt = Quadratic(t, t);
            Float ns = Quadratic(n, s), nt = Quadratic(n, t);
            Float planar = pbrt.DifferenceOfProducts(ss, tt, st, st);
            Float meanS = pbrt.Dot(s, mean), meanT = pbrt.Dot(t, mean);
            // Sigma_st^-1 mu_st
            Float solvedS = pbrt.DifferenceOfProducts(tt, meanS, st, meanT) / planar;
            Float solvedT = pbrt.DifferenceOfProducts(ss, meanT, st, meanS) / planar;
            a = planar / determinant;
            lineMean = pbrt.Dot(n, mean) - (ns * solvedS + nt * solvedT);
            distance = std.max<Float>(meanS * solvedS + meanT * solvedT, 0);
        }

        // FullSphereNormalDistribution Protected Members
        protected Vector3f mean;
        protected Float xx, xy, xz, yy, yz, zz, determinant;
    }

    // FullSphereBeckmannDistribution Definition
    public sealed unsafe class FullSphereBeckmannDistribution : FullSphereNormalDistribution
    {
        public FullSphereBeckmannDistribution(Vector3f mean, Float xx, Float xy, Float xz, Float yy, Float yz, Float zz) : base(mean, xx, xy, xz, yy, yz, zz)
        {
        }

        // Equation 27
        public override Float D(Vector3f wm)
        {
            Float a, lineMean, distance;
            Line(wm, out a, out lineMean, out distance);
            // (b^2 + 2) phi(b) + b (b^2 + 3) Phi(b), the third moment of a unit Gaussian about -b over the positive half line: its two
            // terms cancel for a b far below 0, so it is summed in double
            double b = (double)lineMean * Math.Sqrt(a);
            double density = Math.Exp(-0.5 * b * b) / Math.Sqrt(2 * Math.PI), below = 0.5 * pbrt.Erfc(-b / Math.Sqrt(2.0));
            double moment = Math.Max((b * b + 2) * density + b * (b * b + 3) * below, 0.0);
            return (Float)(Math.Exp(-0.5 * distance) * moment / (2 * Math.PI * Math.Sqrt(determinant) * (double)a * a));
        }

        // Equation 30b
        public override Float ProjectedArea(Vector3f w)
        {
            Float along = pbrt.Dot(w, mean), deviation = pbrt.SafeSqrt(Quadratic(w, w));
            if (!(deviation > 0))
            {
                return std.max<Float>(along, 0);
            }
            double x = along / deviation;
            return (Float)(deviation * Math.Exp(-0.5 * x * x) / Math.Sqrt(2 * Math.PI) + along * 0.5 * pbrt.Erfc(-x / Math.Sqrt(2.0)));
        }

        // Algorithm 2: u = -g has the density u N(u; -mu, sigma^2) over u > 0
        protected override Float SampleDerivative(Float alongMean, Float deviation, Float u, ref RNG rng, out Float spread)
        {
            spread = 1;
            Float a = -alongMean / deviation;
            Float r;
            if (std.abs(a) < 1e-4f)
            {
                // Rayleigh
                r = std.sqrt(-2 * std.log((1 - u)));
            }
            else if (a > 0)
            {
                // A Gaussian about a of the variance 2
                Float peak = 0.5f * (a + std.sqrt(a * a + 8)), offset = peak - a;
                while (true)
                {
                    Float radius = std.sqrt(-2 * std.log((1 - rng.Uniform<Float>())));
                    r = a + std.sqrt(2f) * radius * std.cos(2 * Pi * rng.Uniform<Float>());
                    if (r > 0 && rng.Uniform<Float>() < r / peak * std.exp(-0.25f * ((r - a) * (r - a) - offset * offset)))
                    {
                        break;
                    }
                }
            }
            else if (a >= -1)
            {
                // Rayleigh, kept with exp(-b r)
                while (true)
                {
                    r = std.sqrt(-2 * std.log((1 - rng.Uniform<Float>())));
                    if (rng.Uniform<Float>() < std.exp(a * r))
                    {
                        break;
                    }
                }
            }
            else
            {
                // Gamma of the shape 2 and the rate b, kept with exp(-r^2 / 2)
                while (true)
                {
                    r = (std.log((1 - rng.Uniform<Float>())) +
                         std.log((1 - rng.Uniform<Float>()))) / a;
                    if (rng.Uniform<Float>() < std.exp(-0.5f * r * r))
                    {
                        break;
                    }
                }
            }
            return -deviation * r;
        }

        // (a uniform number is below 1: the logarithms are finite)
        // (the length of a pair of unit normals: Rayleigh)
        protected override Float Radius(Float u)
        {
            return std.sqrt(-2 * std.log((1 - u)));
        }
    }

    // FullSphereGGXDistribution Definition
    public sealed unsafe class FullSphereGGXDistribution : FullSphereNormalDistribution
    {
        public FullSphereGGXDistribution(Vector3f mean, Float xx, Float xy, Float xz, Float yy, Float yz, Float zz) : base(mean, xx, xy, xz, yy, yz, zz)
        {
        }

        // Equation 35
        public override Float D(Vector3f wm)
        {
            Float a, lineMean, distance;
            Line(wm, out a, out lineMean, out distance);
            // S = sqrt((C + 2) / A), of which (C + 2) / A = (C - B^2 / A + 2) / A + (B / A)^2
            Float tail = (distance + 2) / a;
            Float s = std.sqrt(tail + lineMean * lineMean);
            // (S - B / A without the cancellation of a large mean along n)
            Float difference = lineMean > 0 ? tail / (s + lineMean) : s - lineMean;
            return (2 * s - lineMean) / (2 * Pi * std.sqrt(determinant) * a * a * std.sqrt(a) * difference * difference);
        }

        // Equation 36 (a_+ of the direction w)
        public override Float ProjectedArea(Vector3f w)
        {
            Float along = pbrt.Dot(w, mean), variance = std.max<Float>(Quadratic(w, w), 0);
            Float root = std.sqrt(along * along + 2 * variance);
            return along > 0 ? 0.5f * (root + along) : variance / (root - along);
        }

        // Algorithm 3, lines 1 to 6 and 8: the derivative by the inversion of its distribution function
        protected override Float SampleDerivative(Float alongMean, Float deviation, Float u, ref RNG rng, out Float spread)
        {
            Float c = -alongMean, alpha = std.sqrt(2f) * deviation;
            Float R = std.sqrt(c * c + alpha * alpha);
            Float h = u * (c + R) - R;
            Float s = pbrt.SafeSqrt(R * R - h * h);
            Float q = alpha * (alpha * s + c * h) / (c * s - alpha * h);
            spread = std.sqrt(1 + q * q / (2 * deviation * deviation));
            return -(c + q);
        }

        // Line 9: rho = sqrt(2 beta ((1 - u)^(-2/3) - 1)), of which sqrt(beta) is the spread of the derivative
        protected override Float Radius(Float u)
        {
            return std.sqrt(2 * (std.pow((1 - u), -2f / 3f) - 1));
        }
    }
}
