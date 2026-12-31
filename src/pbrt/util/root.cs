// (not in pbrt-v4) util/root.cs
//
// The root finders that the shapes, the displacement and the samplers share (pbrt-v4 has Quadratic and NewtonBisection in
// util/math.h; these are for what they do not cover): the real roots of a quadratic and of a cubic in closed form, and the real
// roots of a polynomial of any degree in an interval.
//
// SolveQuadratic, SolveCubic:
//
// The non-iterative cubic solver of Appendix A of Reshetov, "Ray/Ribbon Intersections" (2022): the cubic is solved either directly or for the reciprocal
// of its roots (the branch with the smaller Cauchy bound, after a shift that moves the solution away from zero), the single most distinct root is found with
// the trigonometric solver, the cubic is deflated by it and the remaining quadratic is solved with a stable solver. A Newton step tunes every root
// when it reduces the value of the polynomial.
//
// PolynomialRoots, EvaluatePolynomial:
//
// The real roots of a polynomial in an interval, after
//
//   Cem Yuksel. 2022. High-Performance Polynomial Root Finding for Graphics. Proc. ACM Comput. Graph. Interact. Tech. 5, 3,
//   Article 7.
//
// and its implementation cyPolynomial.h of cyCodeBase, which is under this notice:
//
//   Copyright (c) 2022, Cem Yuksel <cem@cemyuksel.com>
//   All rights reserved.
//
//   Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation
//   files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy,
//   modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the
//   Software is furnished to do so, subject to the following conditions:
//
//   The above copyright notice and this permission notice shall be included in all copies or substantial portions of the
//   Software.
//
//   THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE
//   WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
//   COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE,
//   ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
//
// The polynomial is cut at the roots of its derivative (found the same way, down to the quadratic) into parts in which it
// rises or falls only; a part whose ends have different signs holds one root, found by Newton's steps kept inside the part,
// with a step to the middle whenever one leaves it.
//
// The arithmetic is that of pbrt-v4's own solvers: the values by Horner's rule with fused multiply-adds, and the quadratic
// with the discriminant as a difference of products. (The values with the rounding errors of Horner's rule added back, as
// CompensatedFloat does for inner products, were tried for the polynomial of degree 10 of the swept disks: the roots were
// no nearer, at 1.4 times the time; what loses digits there is where the ray starts, which the shapes see to.)

using System;

namespace pbrt
{
    public static unsafe partial class pbrt
    {
        // Closed Form Root Finding Functions
        // The real roots of a u^3 + b u^2 + c u + d = 0 in ascending order; roots must have room for three values
        public static int SolveCubic(double a, double b, double c, double d, double* roots)
        {
            double scale = std.max(std.max(std.abs(a), std.abs(b)), std.max(std.abs(c), std.abs(d)));
            if (!(scale > 0) || double.IsNaN(scale) || double.IsInfinity(scale))
            {
                return 0;
            }
            double inverseScale = 1 / scale;
            double na = a * inverseScale, nb = b * inverseScale, nc = c * inverseScale, nd = d * inverseScale;
            int count;
            if (std.abs(na) < CubicEpsilon && std.abs(nb) < CubicEpsilon)
            {
                count = 0;
                if (std.abs(nc) > 0)
                {
                    roots[count++] = TuneCubicRoot(na, nb, nc, nd, -nd / nc);
                }
            }
            else if (std.abs(na) < CubicEpsilon)
            {
                count = SolveQuadratic(nb, nc, nd, roots);
                for (int i = 0; i < count; ++i)
                {
                    roots[i] = TuneCubicRoot(na, nb, nc, nd, roots[i]);
                }
            }
            else
            {
                count = SolveDepressedCubic(na, nb, nc, nd, roots);
            }
            SortRoots(roots, count);
            return count;
        }

        private const double CubicEpsilon = 1e-7;

        private static int SolveDepressedCubic(double a, double b, double c, double d, double* roots)
        {
            // Move the solution away from zero: u = w + 0.5 when that increases the amplitude of the constant term
            double shift = 0;
            double sa = a, sb = b, sc = c, sd = d;
            double shiftedB = b + 1.5 * a, shiftedC = c + b + 0.75 * a, shiftedD = d + 0.5 * c + 0.25 * b + 0.125 * a;
            if (std.abs(shiftedD) > std.abs(d))
            {
                shift = 0.5;
                sb = shiftedB;
                sc = shiftedC;
                sd = shiftedD;
            }
            // The direct and the inverse equation, by the bounds of Cauchy on the roots (in the metric L1)
            double directCauchy = std.max(std.abs(sd), std.max(std.abs(sc), std.abs(sb))) * std.abs(sd);
            double inverseCauchy = std.max(std.abs(sa), std.max(std.abs(sc), std.abs(sb))) * std.abs(sa);
            bool inverse = directCauchy > inverseCauchy;
            double* local = stackalloc double[3];
            int count = 0;
            if (std.abs(sd) < 1e-300 && !inverse)
            {
                // zero is a root
                local[count++] = 0;
                int quadratic = SolveQuadratic(sa, sb, sc, local + 1);
                count += quadratic;
            }
            else
            {
                // The polynomial that is solved: the original, or the one of the reciprocals of the roots
                double qa = inverse ? sd : sa, qb = inverse ? sc : sb, qc = inverse ? sb : sc, qd = inverse ? sa : sd;
                double x0 = MostDistinctCubicRoot(qa, qb, qc, qd);
                if (double.IsNaN(x0))
                {
                    return 0;
                }
                x0 = TuneCubicRootNewton(qa, qb, qc, qd, x0);
                local[count++] = x0;
                // Deflate: q(x) = (x - x0) (a2 x^2 + b2 x + c2)
                double a2 = qa, b2 = qb + qa * x0, c2 = qc + b2 * x0;
                count += SolveQuadratic(a2, b2, c2, local + 1);
                if (inverse)
                {
                    int kept = 0;
                    for (int i = 0; i < count; ++i)
                    {
                        if (local[i] != 0)
                        {
                            local[kept++] = 1 / local[i];
                        }
                    }
                    count = kept;
                }
            }
            int result = 0;
            for (int i = 0; i < count; ++i)
            {
                double root = local[i] + shift;
                roots[result++] = TuneCubicRoot(a, b, c, d, root);
            }
            return result;
        }

        // The real roots of a x^2 + b x + c = 0 (a stable solver, after Blinn)
        public static int SolveQuadratic(double a, double b, double c, double* roots)
        {
            if (a == 0)
            {
                if (b == 0)
                {
                    return 0;
                }
                roots[0] = -c / b;
                return 1;
            }
            double discriminant = b * b - 4 * a * c;
            if (discriminant < 0)
            {
                // A tangent hit that the rounding turned into a miss
                if (discriminant > -1e-14 * std.max(b * b, std.abs(4 * a * c)))
                {
                    roots[0] = -b / (2 * a);
                    return 1;
                }
                return 0;
            }
            double root = std.sqrt(discriminant);
            double q = -0.5 * (b + (b >= 0 ? root : -root));
            double first = q / a;
            double second = q != 0 ? c / q : first;
            roots[0] = first;
            roots[1] = second;
            return 2;
        }

        // The root of the monic cubic that is the farthest from the other two (the most distinct one), by the trigonometric solver
        private static double MostDistinctCubicRoot(double a, double b, double c, double d)
        {
            double p = b / a, q = c / a, r = d / a;
            // x = t - p / 3: t^3 + P t + Q = 0
            double bigP = q - p * p / 3;
            double bigQ = 2 * p * p * p / 27 - p * q / 3 + r;
            double shift = -p / 3;
            double discriminant = bigQ * bigQ / 4 + bigP * bigP * bigP / 27;
            if (discriminant >= 0 || bigP >= 0)
            {
                // One real root (or a multiple one): Cardano
                double root = std.sqrt(std.max(discriminant, 0));
                double u = std.cbrt(-bigQ / 2 + root), v = std.cbrt(-bigQ / 2 - root);
                return u + v + shift;
            }
            double m = 2 * std.sqrt(-bigP / 3);
            double argument = 3 * bigQ / (bigP * m);
            argument = std.max(-1, std.min(1, argument));
            double theta = std.acos(argument) / 3;
            double t0 = m * std.cos(theta) + shift;
            double t1 = m * std.cos(theta - 2 * Math.PI / 3) + shift;
            double t2 = m * std.cos(theta - 4 * Math.PI / 3) + shift;
            double distance0 = std.min(std.abs(t0 - t1), std.abs(t0 - t2));
            double distance1 = std.min(std.abs(t1 - t0), std.abs(t1 - t2));
            double distance2 = std.min(std.abs(t2 - t0), std.abs(t2 - t1));
            if (distance0 >= distance1 && distance0 >= distance2)
            {
                return t0;
            }
            return distance1 >= distance2 ? t1 : t2;
        }

        // One Newton step on the polynomial, kept only when it reduces its value
        private static double TuneCubicRootNewton(double a, double b, double c, double d, double x)
        {
            double value = ((a * x + b) * x + c) * x + d;
            double slope = (3 * a * x + 2 * b) * x + c;
            if (slope == 0)
            {
                return x;
            }
            double next = x - value / slope;
            double nextValue = ((a * next + b) * next + c) * next + d;
            return std.abs(nextValue) < std.abs(value) ? next : x;
        }

        private static double TuneCubicRoot(double a, double b, double c, double d, double x)
        {
            return TuneCubicRootNewton(a, b, c, d, x);
        }

        private static void SortRoots(double* values, int count)
        {
            for (int i = 1; i < count; ++i)
            {
                double value = values[i];
                int j = i;
                while (j > 0 && values[j - 1] > value)
                {
                    values[j] = values[j - 1];
                    --j;
                }
                values[j] = value;
            }
        }
    

        // Polynomial Root Finding Functions
        // The value of the polynomial of the coefficients coef[0..degree] (of rising powers) at x
        public static double EvaluatePolynomial(double* coef, int degree, double x)
        {
            double value = coef[degree];
            for (int i = degree - 1; i >= 0; --i)
            {
                value = std.fma(value, x, coef[i]);
            }
            return value;
        }

        // The roots in [x0, x1] of the polynomial of the coefficients coef[0..degree], in rising order, each to within xError
        // (the roots of even multiplicity, where the polynomial touches zero without crossing it, are not found). roots:
        // room for `degree` values. The number of the roots.
        public static int PolynomialRoots(double* coef, int degree, double x0, double x1, double xError, double* roots)
        {
            while (degree > 0 && coef[degree] == 0)
            {
                --degree;
            }
            if (degree == 0)
            {
                return 0;
            }
            if (degree == 1)
            {
                double root = -coef[0] / coef[1];
                roots[0] = root;
                return root >= x0 && root <= x1 ? 1 : 0;
            }
            if (degree == 2)
            {
                return QuadraticRootsInInterval(coef, x0, x1, roots);
            }
            // The parts between the roots of the derivative
            double* derivative = stackalloc double[degree];
            for (int i = 1; i <= degree; ++i)
            {
                derivative[i - 1] = i * coef[i];
            }
            double* turns = stackalloc double[degree - 1];
            int turnCount = PolynomialRoots(derivative, degree - 1, x0, x1, xError, turns);
            int count = 0;
            double xa = x0, ya = EvaluatePolynomial(coef, degree, x0);
            for (int i = 0; i <= turnCount; ++i)
            {
                double xb = i < turnCount ? turns[i] : x1;
                double yb = EvaluatePolynomial(coef, degree, xb);
                if ((ya < 0) != (yb < 0))
                {
                    roots[count++] = FindClosedRoot(coef, derivative, degree, xa, xb, ya, xError);
                }
                xa = xb;
                ya = yb;
            }
            return count;
        }

        // PolynomialRoots Private Methods

        // The roots of coef[0] + coef[1] x + coef[2] x^2 in [x0, x1]
        private static int QuadraticRootsInInterval(double* coef, double x0, double x1, double* roots)
        {
            double c = coef[0], b = coef[1], a = coef[2];
            double discriminant = pbrt.DifferenceOfProducts(b, b, 4 * a, c);
            if (discriminant < 0)
            {
                return 0;
            }
            if (discriminant == 0)
            {
                double root = -0.5 * b / a;
                roots[0] = root;
                return root >= x0 && root <= x1 ? 1 : 0;
            }
            double q = -0.5 * (b + std.copysign(std.sqrt(discriminant), b));
            double first = q / a, second = c / q;
            double low = std.min(first, second), high = std.max(first, second);
            int count = 0;
            if (low >= x0 && low <= x1)
            {
                roots[count++] = low;
            }
            if (high >= x0 && high <= x1)
            {
                roots[count++] = high;
            }
            return count;
        }

        // The one root in [x0, x1], where the polynomial rises or falls only, and y0 is its value at x0: Newton's steps from
        // the middle, the part cut at every value, and a step to the middle of what is left whenever Newton's leaves it.
        // `derivative`: the coefficients of the derivative. With xError 0 the root is found to the last place.
        public static double FindClosedRoot(double* coef, double* derivative, int degree, double x0, double x1, double y0, double xError)
        {
            double root = 0.5 * (x0 + x1);
            if (x1 - x0 <= 2 * xError)
            {
                return root;
            }
            double value = EvaluatePolynomial(coef, degree, root);
            double low = x0, high = x1;
            while (true)
            {
                if ((y0 < 0) != (value < 0))
                {
                    high = root;
                }
                else
                {
                    low = root;
                }
                double next = root - value / EvaluatePolynomial(derivative, degree - 1, root);
                if (next > low && next < high)
                {
                    double step = std.abs(root - next);
                    root = next;
                    if (!(step > xError))
                    {
                        break;
                    }
                }
                else
                {
                    root = 0.5 * (low + high);
                    if (root == low || root == high || high - low <= 2 * xError)
                    {
                        break;
                    }
                }
                value = EvaluatePolynomial(coef, degree, root);
            }
            return root;
        }
    }
}
