// (not in pbrt-v4) directtransmittance.cs
//
// Unbiased estimators of the transmittance of a Gaussian process implicit surface along one ray, from Seyb, "Unbiased Direct
// Transmittance Estimation for Gaussian Process Implicit Surfaces" (arXiv:2612.37980, 2026). A port of
// src/core/math/DirectTransmittance.hpp and .cpp of the paper's code (gpis-light-transport), function by function and in the
// order of the source.
//
// This file knows nothing about the renderer. The field along the ray is X(t) = mean(t) + G(t), divided by its standard
// deviation. G is stationary with unit variance. Distances are measured in the kernel's own unit, in which its correlation is
//     Matern52            r(t) = (1 + t + t^2/3) exp(-t)
//     SquaredExponential  r(t) = exp(-t^2/2).
//
// The source is in double (and long double inside Transition and AngleDefect) and so is the port: the estimators draw their
// level and their cell from 64 bit integers and factor covariances of cells as narrow as the ray over 2^40. Where the source
// has its own SplitMix64 generator, the port draws from pbrt's RNG (64 bit integers, doubles and normals by the polar method,
// as the source makes them).

using System;
using System.Collections.Generic;

namespace pbrt
{

    // DirectTransmittanceKernel Definition
    public enum DirectTransmittanceKernel
    {
        Matern52,
        SquaredExponential
    }

    // DirectTransmittanceRandom Definition
    public struct DirectTransmittanceRandom
    {
        public DirectTransmittanceRandom(ulong seed)
        {
            rng = new RNG(seed);
            spare = 0;
            hasSpare = false;
        }

        public ulong Bits()
        {
            return rng.Uniform<ulong>();
        }

        public double Uniform()
        {
            return (double)(Bits() >> 11) * (1.0 / 9007199254740992.0);
        }

        public double Normal()
        {
            if (hasSpare)
            {
                hasSpare = false;
                return spare;
            }
            double x, y, r;
            do
            {
                x = 2.0 * Uniform() - 1.0;
                y = 2.0 * Uniform() - 1.0;
                r = x * x + y * y;
            } while (r >= 1.0 || r == 0.0);
            double z = Math.Sqrt(-2.0 * Math.Log(r) / r);
            spare = y * z;
            hasSpare = true;
            return x * z;
        }

        private RNG rng;
        private double spare;
        private bool hasSpare;
    }

    // DirectTransmittanceRayField Definition
    public sealed class DirectTransmittanceRayField
    {
        public DirectTransmittanceKernel kernel;
        // Length of the ray in kernel units
        public double length;
        // Mean divided by the standard deviation. null means zero
        public Func<double, double> mean;
        // Its derivative at t = 0. Only FromVertex() uses it
        public double meanSlope = 0.0;
        // Longest step of the starting grids that are sampled. Affects variance and cost, not the expected value
        public double step = 0.5;
    }

    // DirectTransmittance Definition
    public static class DirectTransmittance
    {
        private const double InvSqrt2 = 0.70710678118654752440;
        private const double InvSqrt3 = 0.57735026918962576450914878;
        // sqrt(8)/3
        private const double CurvatureSd = 0.94280904158206336587;

        // P[N(0,1) > x]
        private static double Survival(double x)
        {
            return 0.5 * pbrt.Erfc(x * InvSqrt2);
        }

        // Survival(a) - Survival(b) for a <= b
        private static double SurvivalDifference(double a, double b)
        {
            if (b <= 0.0)
            {
                return 0.5 * (pbrt.Erfc(-b * InvSqrt2) - pbrt.Erfc(-a * InvSqrt2));
            }
            if (a >= 0.0)
            {
                return 0.5 * (pbrt.Erfc(a * InvSqrt2) - pbrt.Erfc(b * InvSqrt2));
            }
            return 0.5 * (pbrt.Erf(b * InvSqrt2) - pbrt.Erf(a * InvSqrt2));
        }

        // exp(x) - 1 without the cancellation at small x (std::expm1 of the source)
        private static double Expm1(double x)
        {
            double u = Math.Exp(x);
            if (u == 1.0)
            {
                return x;
            }
            double um1 = u - 1.0;
            if (um1 == -1.0)
            {
                return -1.0;
            }
            return um1 * x / Math.Log(u);
        }

        // ---------------------------------------------------------------------------
        // Matern 5/2. The state (X, (D+1)X, (D+1)^2 X) is Markov.
        // ---------------------------------------------------------------------------

        private struct State
        {
            public State(double x, double v, double w)
            {
                this.x = x;
                this.v = v;
                this.w = w;
            }

            public double x, v, w;
        }

        private struct Transition
        {
            public Transition(double d)
            {
                h = d;
                decay = Math.Exp(-d);
                // Normalized moments I_p = int_0^1 x^p exp(-2hx) dx. The power of h is divided out before the Cholesky
                // factorization.
                double u = 2.0 * d;
                double i0, i1, i2, i3, i4;
                if (u < 1)
                {
                    i0 = Moment(0, u);
                    i1 = Moment(1, u);
                    i2 = Moment(2, u);
                    i3 = Moment(3, u);
                    i4 = Moment(4, u);
                }
                else
                {
                    double e = Math.Exp(-u);
                    i0 = -Expm1(-u) / u;
                    i1 = (1 * i0 - e) / u;
                    i2 = (2 * i1 - e) / u;
                    i3 = (3 * i2 - e) / u;
                    i4 = (4 * i3 - e) / u;
                }
                double l00 = Math.Sqrt(i4), l10 = i3 / l00, l20 = i2 / l00;
                double l11 = Math.Sqrt(i2 - l10 * l10), l21 = (i1 - l10 * l20) / l11;
                double l22 = Math.Sqrt(i0 - l20 * l20 - l21 * l21);
                double s = Math.Sqrt(16.0 * d / 3);
                q00 = s * d * d / 2 * l00;
                q10 = s * d * l10;
                q11 = s * d * l11;
                q20 = s * l20;
                q21 = s * l21;
                q22 = s * l22;
            }

            private static double Moment(int k, double u)
            {
                double sum = 1.0 / (k + 1), term = 1;
                for (int j = 1; j <= 26; ++j)
                {
                    term *= -u / j;
                    sum += term / (k + j + 1);
                }
                return sum;
            }

            public double h, decay, q00, q10, q11, q20, q21, q22;
        }

        private static void Step(ref State s, in Transition tr, ref DirectTransmittanceRandom rng)
        {
            double x = rng.Normal(), v = rng.Normal(), w = rng.Normal();
            s = new State(tr.decay * (s.x + tr.h * (s.v + 0.5 * tr.h * s.w)) + tr.q00 * x,
                          tr.decay * (s.v + tr.h * s.w) + tr.q10 * x + tr.q11 * v,
                          tr.decay * s.w + tr.q20 * x + tr.q21 * v + tr.q22 * w);
        }

        // ---------------------------------------------------------------------------
        // Squared exponential. Around any center,
        //     G(t) = sum_k w_k(t) Z_k,   w_k(t) = exp(-t^2/2) t^k / sqrt(k!),
        // for independent standard normals Z_k, since the products of the weights sum to exp(-(s-t)^2/2). Z_0, Z_1 and Z_2 fix
        // value, slope and curvature at the center, so conditioning on them needs no matrix factorization. We drop terms once the
        // variance they carry is below 1e-30.
        // ---------------------------------------------------------------------------

        private sealed class Series
        {
            public List<double> z = new List<double>();

            // Sum over the terms with k >= first
            public double Evaluate(double t, int first, ref DirectTransmittanceRandom rng)
            {
                double lambda = t * t;
                double sum = 0.0;
                if (lambda < 900.0)
                {
                    double weight = Math.Exp(-0.5 * lambda);
                    for (int k = 0; ; ++k)
                    {
                        if (k > 0)
                        {
                            weight *= t / Math.Sqrt((double)k);
                        }
                        if (k >= first)
                        {
                            sum += weight * Coefficient(k, ref rng);
                        }
                        if (k > lambda && k >= first && weight * weight < 1e-32)
                        {
                            return sum;
                        }
                    }
                }
                // The squared weights are Poisson probabilities with mean t^2. Start at the largest one, because the first ones
                // underflow.
                int peak = (int)lambda;
                double top = Math.Exp(0.5 * (peak * Math.Log(lambda) - lambda - std.lgamma(peak + 1.0)));
                if (t < 0.0 && (peak & 1) != 0)
                {
                    top = -top;
                }
                double w = top;
                for (int k = peak; k >= first && w * w >= 1e-32; --k)
                {
                    sum += w * Coefficient(k, ref rng);
                    w *= Math.Sqrt((double)k) / t;
                }
                w = top;
                for (int k = peak + 1; ; ++k)
                {
                    w *= t / Math.Sqrt((double)k);
                    if (w * w < 1e-32)
                    {
                        return sum;
                    }
                    sum += w * Coefficient(k, ref rng);
                }
            }

            public double Coefficient(int k, ref DirectTransmittanceRandom rng)
            {
                while (z.Count <= k)
                {
                    z.Add(rng.Normal());
                }
                return z[k];
            }
        }

        // ---------------------------------------------------------------------------
        // Quantities of the two correlations
        // ---------------------------------------------------------------------------

        // sqrt(-r''(0))
        private static double Rate(DirectTransmittanceKernel kernel)
        {
            return kernel == DirectTransmittanceKernel.Matern52 ? InvSqrt3 : 1.0;
        }

        private static double Correlation(DirectTransmittanceKernel kernel, double t)
        {
            return kernel == DirectTransmittanceKernel.Matern52 ? (1 + t + t * t / 3) * Math.Exp(-t) : Math.Exp(-0.5 * t * t);
        }

        // 1 - r(t), without cancellation at small t
        private static double Decorrelation(DirectTransmittanceKernel kernel, double t)
        {
            if (kernel == DirectTransmittanceKernel.SquaredExponential)
            {
                return -Expm1(-0.5 * t * t);
            }
            if (t < 0.02)
            {
                return t * t * (1.0 / 6 + t * t * (-1.0 / 24 + t * (1.0 / 45 + t * (-1.0 / 144 + t * (1.0 / 630 - t / 3456)))));
            }
            return 1 - Correlation(kernel, t);
        }

        private static readonly double[] MaternDefect = { 1.0 / 9, -1.0 / 15, 1.0 / 30, -1.0 / 63, 71.0 / 9450, -1.0 / 270,
                                                          2011.0 / 1020600, -1781.0 / 1559250, 2063.0 / 2910600 };
        private static readonly double[] SquaredExponentialDefect = { 1.0 / 12, -1.0 / 480, -1.0 / 2688, 1.0 / 92160, 19.0 / 4055040,
                                                                      -79.0 / 805109760, -11.0 / 148635648 };

        // rate*h - arccos r(h). This is O(h^3), hence the series at small h.
        private static double AngleDefect(DirectTransmittanceKernel kernel, double h)
        {
            if (kernel == DirectTransmittanceKernel.Matern52)
            {
                if (h < 0.03)
                {
                    double v = MaternDefect[8];
                    for (int i = 7; i >= 0; --i)
                    {
                        v = MaternDefect[i] + h * v;
                    }
                    return InvSqrt3 * h * h * h * v;
                }
                double corr = (1 + h + h * h / 3) * Math.Exp(-h);
                return h / Math.Sqrt(3.0) - Math.Acos(corr);
            }
            if (h < 0.3)
            {
                double v = SquaredExponentialDefect[6];
                for (int i = 5; i >= 0; --i)
                {
                    v = SquaredExponentialDefect[i] + h * h * v;
                }
                return h * h * h * v;
            }
            return h - 2 * Math.Asin(Math.Sqrt(-0.5 * Expm1(-0.5 * h * h)));
        }

        private static double Angle(DirectTransmittanceKernel kernel, double h)
        {
            return h * Rate(kernel) - AngleDefect(kernel, h);
        }

        // ---------------------------------------------------------------------------
        // Forced crossing on a centered ray
        // ---------------------------------------------------------------------------

        // Cells of half width h. With independent standard normals M, E, O, the field is M at the midpoint and
        // rho*M + evenSd*E -+ oddSd*O at the two ends.
        private struct Level
        {
            public Level(DirectTransmittanceKernel kernel, double h)
            {
                this.h = h;
                if (kernel == DirectTransmittanceKernel.Matern52)
                {
                    Transition one = new Transition(h);
                    rho = one.decay * (1 + h + h * h / 3);
                    evenSd = std.hypot(one.decay * h * h * Math.Sqrt(2.0) / 3, one.q00 / Math.Sqrt(2.0));
                    oddSd = std.hypot(one.decay * h * (1 + h) * InvSqrt3, one.q00 / Math.Sqrt(2.0));
                }
                else
                {
                    // Sums of w_k(h)^2 over even k >= 2 and over odd k
                    rho = Math.Exp(-0.5 * h * h);
                    evenSd = -InvSqrt2 * Expm1(-h * h);
                    oddSd = Math.Sqrt(-0.5 * Expm1(-2 * h * h));
                }
            }

            public double h, rho, evenSd, oddSd;
        }

        // (M, E, O) conditional on the signs +, -, + at the left end, midpoint and right end.
        private static State AlternatingTriple(in Level level, ref DirectTransmittanceRandom rng)
        {
            double a = level.rho / level.evenSd, b = level.oddSd / level.evenSd;
            double floor = Math.Min(a, b);
            double envelope = floor >= 1 ? Math.Min(3.0, 0.5 * Math.Pow(1 + Math.Sqrt(2.0) / floor, 2)) : 3.0;
            double c, s, g, z;
            do
            {
                double u = rng.Uniform();
                double px = (1 + b) * (1 - u), py = (1 + a) * u;
                double norm = std.hypot(px, py);
                c = px / norm;
                s = py / norm;
                g = a * c + b * s;
                z = std.hypot(1.0, g);
                double t = (g + c + s) / z;
                if (rng.Uniform() * envelope < t * t * z / (z + g))
                {
                    break;
                }
            } while (true);
            double delta = rng.Uniform() / z / (z + g);
            double side = Math.Sqrt(delta * (2 - delta));
            double x = rng.Normal(), y = rng.Normal(), w = rng.Normal();
            double radius = Math.Sqrt(x * x + y * y + w * w);
            return new State(-radius * side * c, radius * (1 - delta), ((rng.Bits() & 1) != 0 ? 1 : -1) * radius * side * s);
        }

        // Forces a crossing in a uniformly chosen cell and tests its prefix. sites is the number of half cells on the ray; the
        // fields at even multiples of h are the ends of the cells, those at odd multiples their midpoints.
        private static bool OwnsCrossing(DirectTransmittanceKernel kernel, in Level level, ulong sites, ref DirectTransmittanceRandom rng)
        {
            double h = level.h;
            State z = AlternatingTriple(level, ref rng);

            if (kernel == DirectTransmittanceKernel.Matern52)
            {
                Transition t = new Transition(h), two = new Transition(2 * h);
                double evenCoeff = t.decay * h * h * Math.Sqrt(2.0) / 3, oddCoeff = t.decay * h * (1 + h) * InvSqrt3;
                double W = rng.Normal(), V = rng.Normal(), left0 = rng.Normal(), right0 = rng.Normal();
                double ce = evenCoeff / level.evenSd, co = oddCoeff / level.oddSd;
                double qe = 0.5 * t.q00 / level.evenSd, qo = 0.5 * t.q00 / level.oddSd;
                double de = z.v - (ce * W + qe * (left0 + right0));
                double od = z.w - (co * V + qo * (right0 - left0));
                W += ce * de;
                V += co * od;
                left0 += qe * de - qo * od;
                right0 += qe * de + qo * od;
                double center = level.rho * z.x + level.evenSd * z.v;
                ulong middle = 2 * (rng.Bits() & (sites / 2 - 1)) + 1;
                for (int side = -1; side <= 1; side += 2)
                {
                    double mid1 = z.x + side * InvSqrt3 * V;
                    double mid2 = 2 * z.x / 3 + side * 2 * InvSqrt3 * V + (Math.Sqrt(8.0) / 3) * W;
                    double n0 = side < 0 ? left0 : right0, n1 = rng.Normal(), n2 = rng.Normal();
                    State st = new State(center + side * level.oddSd * z.w,
                                         t.decay * (mid1 + t.h * mid2) + t.q10 * n0 + t.q11 * n1,
                                         t.decay * mid2 + t.q20 * n0 + t.q21 * n1 + t.q22 * n2);
                    // Left of the cell, all sites precede it. Right of it, only the cell ends do.
                    ulong count = side < 0 ? middle - 1 : (sites - middle - 1) / 2;
                    for (ulong j = 0; j < count; ++j)
                    {
                        if (side < 0)
                        {
                            Step(ref st, t, ref rng);
                        }
                        else
                        {
                            Step(ref st, two, ref rng);
                        }
                        if (st.x <= 0)
                        {
                            return false;
                        }
                    }
                }
                return true;
            }

            // Project the coefficients around the midpoint onto the sampled triple.
            Series series = new Series();
            series.Coefficient(1, ref rng);
            series.z[0] = z.x;
            for (int parity = 0; parity < 2; ++parity)
            {
                double sd = parity != 0 ? level.oddSd : level.evenSd, target = parity != 0 ? z.w : z.v;
                List<double> weights = new List<double>();
                double w = Math.Exp(-0.5 * h * h), dot = 0.0;
                for (int k = 1; ; ++k)
                {
                    w *= h / Math.Sqrt((double)k);
                    if ((k & 1) != parity)
                    {
                        continue;
                    }
                    weights.Add(w / sd);
                    dot += weights[weights.Count - 1] * series.Coefficient(k, ref rng);
                    if (k > h * h && weights[weights.Count - 1] * weights[weights.Count - 1] < 1e-34)
                    {
                        break;
                    }
                }
                for (int i = 0; i < weights.Count; ++i)
                {
                    series.z[2 * i + (parity != 0 ? 1 : 2)] += weights[i] * (target - dot);
                }
            }
            ulong middleCell = 2 * (rng.Bits() & (sites / 2 - 1)) + 1;
            for (ulong j = 2; j <= middleCell; ++j)
            {
                if (series.Evaluate(-h * (double)j, 0, ref rng) <= 0)
                {
                    return false;
                }
            }
            for (ulong j = 3; j <= sites - middleCell; j += 2)
            {
                if (series.Evaluate(h * (double)j, 0, ref rng) <= 0)
                {
                    return false;
                }
            }
            return true;
        }

        // Clearance on n cells, given positive entry, from one residual: integrates the midpoint value over the two tails that
        // make all sites positive or all negative.
        private static double CenteredGrid(DirectTransmittanceKernel kernel, double length, ulong n, ref DirectTransmittanceRandom rng)
        {
            double h = length / n;
            double hi = 0.0, lo = 0.0;
            if (kernel == DirectTransmittanceKernel.Matern52)
            {
                Transition tr = new Transition(h);
                double first = InvSqrt3 * rng.Normal(), second = CurvatureSd * rng.Normal();
                for (int side = -1; side <= 1; side += 2)
                {
                    State s = new State(0.0, side * first, second + side * 2 * first);
                    for (ulong i = 1; i <= n / 2; ++i)
                    {
                        Step(ref s, tr, ref rng);
                        double threshold = -s.x / Correlation(kernel, i * h);
                        hi = Math.Max(hi, threshold);
                        lo = Math.Min(lo, threshold);
                    }
                }
            }
            else
            {
                Series series = new Series();
                for (ulong i = 1; i <= n / 2; ++i)
                {
                    double ahead = -series.Evaluate(i * h, 1, ref rng) / Correlation(kernel, i * h);
                    hi = Math.Max(hi, ahead);
                    lo = Math.Min(lo, ahead);
                    double behind = -series.Evaluate(-(i * h), 1, ref rng) / Correlation(kernel, i * h);
                    hi = Math.Max(hi, behind);
                    lo = Math.Min(lo, behind);
                }
            }
            return Survival(hi) + Survival(-lo);
        }

        // 1 - (l v + angle(l)) / (2 pi): the parity bound of a ray of length l
        private static double ParityBound(DirectTransmittanceKernel kernel, double l)
        {
            return 1 - (l * Rate(kernel) + Angle(kernel, l)) / (2 * Math.PI);
        }

        // Number of cells of the starting grid for which the variance is provably at most that of a binary test (Appendix
        // "Guaranteeing at most binary variance").
        private static ulong StartingCells(DirectTransmittanceKernel kernel, double length)
        {
            double v = Rate(kernel);
            if (ParityBound(kernel, length) >= 0)
            {
                return 2;
            }
            double m = Math.Ceiling(length * v / (5 * InvSqrt3));
            double u0 = 1 - (2 * Angle(kernel, length / 2) + Angle(kernel, length)) / (2 * Math.PI);
            double target = Math.Pow(2.0, 1 - m) * Math.Pow(ParityBound(kernel, length / m), m) * (1 - u0);
            for (ulong n = 4; ; n *= 2)
            {
                double b = n * AngleDefect(kernel, length / n) / (2 * Math.PI);
                if (b + b * b / 2 <= target)
                {
                    return n;
                }
            }
        }

        private static double ForcedCrossing(DirectTransmittanceKernel kernel, double length, ref DirectTransmittanceRandom rng)
        {
            ulong n = StartingCells(kernel, length);
            double baseValue;
            if (n == 2)
            {
                baseValue = 1 - (2 * Angle(kernel, length / 2) + Angle(kernel, length)) / (2 * Math.PI);
            }
            else
            {
                double first = CenteredGrid(kernel, length, n, ref rng);
                double second = CenteredGrid(kernel, length, n, ref rng);
                baseValue = 0.5 * (first + second);
            }
            double budget = n * AngleDefect(kernel, length / n) / (2 * Math.PI);
            if (baseValue - budget == baseValue)
            {
                return baseValue;
            }

            for (ulong sites = 2 * n; ; sites *= 2)
            {
                double h = length / sites;
                // Share of the remaining weight that lies on finer levels
                double skip = 2 * AngleDefect(kernel, h) / AngleDefect(kernel, 2 * h);
                if (rng.Uniform() >= skip)
                {
                    Level level = new Level(kernel, h);
                    return baseValue - (OwnsCrossing(kernel, level, sites, ref rng) ? budget : 0.0);
                }
                if (sites > (ulong.MaxValue >> 1))
                {
                    throw new OverflowException("Direct transmittance: refinement level exceeds a 64-bit cell index");
                }
            }
        }

        // Exponents s of the refinement below. The threshold's grid error is O(n^-2) for a smooth mean, which allows s < 4. A
        // crease in the mean, as in most distance functions, leaves O(n^-1), so the second moment of the decrement is O(n^-2)
        // and finite variance needs s < 2.
        private const double SmoothExponent = 2.5, CreasedExponent = 1.75;

        // Number of cells of a randomly refined grid, and the probability of drawing it. Continuing with probability 2^-s takes
        // finite expected work for s > 1.
        private static ulong Refine(ulong cells, double keep, out double probability, ref DirectTransmittanceRandom rng)
        {
            ulong fine = 2 * cells;
            probability = 1 - keep;
            while (rng.Uniform() < keep)
            {
                if (fine > ulong.MaxValue / 2)
                {
                    throw new OverflowException("Direct transmittance: refinement level exceeds a 64-bit cell index");
                }
                fine *= 2;
                probability *= keep;
            }
            return fine;
        }

        // P[X > 0 on [0, L] | X(0) > 0], for a ray that starts in free space. Zero mean: forced crossing (Alg. 1), started from a
        // finer grid on long rays (Appendix "Starting from a finer grid"). Otherwise: Pivot().
        public static double FreeSpace(DirectTransmittanceRayField field, ref DirectTransmittanceRandom rng)
        {
            if (field.length <= 0)
            {
                return 1.0;
            }
            // Beyond 24 Matern units the rule in StartingCells() asks for more than a thousand cells.
            if (field.mean == null && field.length * Rate(field.kernel) <= 24 * InvSqrt3)
            {
                return ForcedCrossing(field.kernel, field.length, ref rng);
            }
            return Pivot(field, ref rng);
        }

        // The same quantity by integrating the field value at one site and removing the grid bias by random refinement (Appendix
        // "Integrating a field value for a noncentral ray"). Works for any continuous mean.
        public static double Pivot(DirectTransmittanceRayField field, ref DirectTransmittanceRandom rng)
        {
            double length = field.length;
            if (length <= 0)
            {
                return 1.0;
            }
            // An even number of cells, so that the ray's midpoint is a site.
            ulong cells = 2 * (ulong)Math.Max(1.0, Math.Ceiling(length / (2 * field.step)));
            double[] baseMean = new double[cells + 1];
            if (field.mean != null)
            {
                for (ulong i = 0; i <= cells; ++i)
                {
                    baseMean[i] = field.mean(length * (double)i / (double)cells);
                }
            }

            double entry = Survival(-baseMean[0]);
            if (entry == 0)
            {
                throw new ArgumentException("Direct transmittance: the ray starts where the mean is more than 37 " +
                                            "standard deviations inside the solid");
            }

            // Any site chosen from the mean alone is valid. Take the one that is most likely blocked if the ray surely starts
            // outside. Otherwise take the start (which bounds the estimate of the grid clearance by one), or the midpoint of a
            // short ray.
            ulong least = 0, most = 0;
            for (ulong i = 1; i <= cells; ++i)
            {
                if (baseMean[i] < baseMean[least])
                {
                    least = i;
                }
                if (baseMean[i] >= baseMean[most])
                {
                    most = i;
                }
            }
            ulong site;
            if (baseMean[least] == baseMean[most])
            {
                site = cells / 2;
            }
            else if (entry > 0.9)
            {
                site = least;
            }
            else
            {
                site = length < 4 ? cells / 2 : 0;
            }

            double keep = Math.Pow(2.0, -CreasedExponent);
            ulong fineCells = Refine(cells, keep, out double probability, ref rng);
            ulong perBase = fineCells / cells, center = site * perBase;
            double h = length / fineCells;

            double baseThreshold = -baseMean[site], coarse = baseThreshold, fine = baseThreshold;
            if (Survival(baseThreshold) == 0)
            {
                return 0.0;
            }
            Transition tr = new Transition(h);
            Series series = new Series();
            bool matern = field.kernel == DirectTransmittanceKernel.Matern52;
            double first = 0, second = 0;
            if (matern)
            {
                first = InvSqrt3 * rng.Normal();
                second = CurvatureSd * rng.Normal();
            }
            for (int side = -1; side <= 1; side += 2)
            {
                State s = new State(0.0, side * first, second + side * 2 * first);
                ulong count = side < 0 ? center : fineCells - center;
                for (ulong k = 1; k <= count; ++k)
                {
                    if (matern)
                    {
                        Step(ref s, tr, ref rng);
                    }
                    // Adds the bound that site i puts on the pivot value. The starting grid is blocked for every pivot value
                    // once the survival of its threshold is zero.
                    ulong i = side < 0 ? center - k : center + k;
                    double t = k * h;
                    double mean = i % perBase == 0 ? baseMean[i / perBase] : (field.mean != null ? field.mean(h * i) : 0.0);
                    // The field cannot reach zero here in double precision
                    if (mean > 40)
                    {
                        continue;
                    }
                    double r = Correlation(field.kernel, t);
                    double x = mean + (matern ? s.x : series.Evaluate(side * (k * h), 1, ref rng));
                    double threshold = r > 0 ? -x / r : (x > 0 ? double.NegativeInfinity : double.PositiveInfinity);
                    fine = Math.Max(fine, threshold);
                    if (i % 2 == 0)
                    {
                        coarse = Math.Max(coarse, threshold);
                    }
                    if (i % perBase == 0)
                    {
                        baseThreshold = Math.Max(baseThreshold, threshold);
                    }
                    if (!(Survival(baseThreshold) > 0))
                    {
                        return 0.0;
                    }
                }
            }
            return (Survival(baseThreshold) - SurvivalDifference(coarse, fine) / probability) / entry;
        }

        // P[X > 0 on (0, L]] for a ray that starts at a point where the field value is known: zero at a surface hit, positive for
        // the parts of a union that were not hit. If the slope along the ray is known as well (Renewal+), this integrates the
        // curvature, otherwise (Renewal) the slope (Appendix "Direct visibility at a surface vertex").
        public static double FromVertex(DirectTransmittanceRayField field, double value, bool slopeKnown, double slope,
                                        ref DirectTransmittanceRandom rng)
        {
            if (value < 0 || (value == 0 && slopeKnown && slope <= 0))
            {
                return 0.0;
            }
            double length = field.length;
            if (length <= 0)
            {
                return 1.0;
            }
            bool matern = field.kernel == DirectTransmittanceKernel.Matern52;
            double mean0 = field.mean != null ? field.mean(0) : 0.0, slope0 = field.mean != null ? field.meanSlope : 0.0;

            // mean(t) - mean(0) - mean'(0) t. We divide this by t^2 below, so near the vertex we use the parabola that meets the
            // mean at t = Near instead of subtracting nearly equal numbers.
            const double Near = 1e-2;
            double parabola = field.mean != null ? (field.mean(Near) - mean0 - slope0 * Near) / (Near * Near) : 0.0;

            // The grid t = split*u^p of the paper resolves the vertex on [0, split]. A uniform grid covers the rest of the ray,
            // where the threshold is smooth. Refinement bisects the cells of both parts.
            double keep = Math.Pow(2.0, field.mean != null ? -CreasedExponent : -SmoothExponent);
            double split = Math.Min(length, 1.0);
            int power = slopeKnown ? 6 : 2;
            ulong nearCells = (ulong)Math.Max(4.0, Math.Ceiling(power * split / field.step));
            ulong farCells = (ulong)Math.Ceiling((length - split) / field.step), cells = nearCells + farCells;
            ulong perBase = Refine(1, keep, out double probability, ref rng), fineCells = cells * perBase;

            // X(t) = known(t) + loading(t) C + residual(t) with a standard normal C, which is the curvature given value and
            // slope, or the slope given the value. The slope must be positive if the ray starts on the surface.
            double initial = !slopeKnown && value == 0 ? -slope0 / Rate(field.kernel) : double.NegativeInfinity;
            double baseThreshold = initial, coarse = initial, fine = initial, previousT = 0.0;
            ulong previous = 0;
            Transition uniform = new Transition(farCells > 0 ? (length - split) / (double)(farCells * perBase) : 1.0);
            State s = new State(0.0, 0.0, slopeKnown ? 0.0 : CurvatureSd * rng.Normal());
            Series series = new Series();
            for (ulong i = 1; i <= fineCells; ++i)
            {
                double t;
                if (i <= nearCells * perBase)
                {
                    double u = (double)i / (double)(nearCells * perBase);
                    t = split * (slopeKnown ? u * u * u * u * u * u : u * u);
                }
                else
                {
                    t = split + (length - split) * (double)(i - nearCells * perBase) / (double)(farCells * perBase);
                }
                double decay = matern ? Math.Exp(-t) : Math.Exp(-0.5 * t * t);
                double slopeLoading = matern ? t * (1 + t) * decay : t * decay;
                double meanRemainder = field.mean == null ? 0.0 : (t < Near ? parabola * t * t : field.mean(t) - mean0 - slope0 * t);
                double known = value + meanRemainder - Decorrelation(field.kernel, t) * (value - mean0);
                double loading, residual;
                if (slopeKnown)
                {
                    known += slope * slopeLoading + slope0 * (t - slopeLoading);
                    loading = matern ? 0.5 * CurvatureSd * t * t * decay : InvSqrt2 * t * t * decay;
                }
                else
                {
                    known += slope0 * t;
                    loading = Rate(field.kernel) * slopeLoading;
                }
                // The field cannot reach zero here in double precision
                if (known > 40)
                {
                    continue;
                }
                if (matern)
                {
                    // The uniform part of the grid needs only one transition, unless sites were skipped
                    if (i > nearCells * perBase + 1 && previous == i - 1)
                    {
                        Step(ref s, uniform, ref rng);
                    }
                    else
                    {
                        Transition single = new Transition(t - previousT);
                        Step(ref s, single, ref rng);
                    }
                    residual = s.x;
                    previous = i;
                    previousT = t;
                }
                else
                {
                    residual = series.Evaluate(t, slopeKnown ? 3 : 2, ref rng);
                }
                double x = known + residual;
                double threshold = loading > 0 ? -x / loading : (x > 0 ? double.NegativeInfinity : double.PositiveInfinity);
                fine = Math.Max(fine, threshold);
                if (i % 2 == 0)
                {
                    coarse = Math.Max(coarse, threshold);
                }
                if (i % perBase == 0)
                {
                    baseThreshold = Math.Max(baseThreshold, threshold);
                    if (Survival(baseThreshold) == 0)
                    {
                        return 0.0;
                    }
                }
            }
            return Survival(baseThreshold) - SurvivalDifference(coarse, fine) / probability;
        }
    }

}
