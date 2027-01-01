// (not in pbrt-v4) util/quad.cs
//
// The adaptive Gauss-Lobatto quadrature of Mitsuba 0.5 (include/mitsuba/core/quad.h, src/libcore/quad.cpp), in the precision of
// Float as it is there. Of quad.h only GaussLobattoIntegrator is ported: nothing here uses the rest.
//
// Computes the integral of a one-dimensional function using adaptive Gauss-Lobatto quadrature. Given a target error, the
// integral of a function f between a and b is calculated by means of the Gauss-Lobatto formula.
//
// References: this algorithm is an implementation of the algorithm outlined in
//
//   W. Gander and W. Gautschi, Adaptive Quadrature - Revisited. BIT, 40(1):84-101, March 2000. CS technical report:
//   ftp.inf.ethz.ch/pub/publications/tech-reports/3xx/306.ps.gz
//
// The original MATLAB version can be downloaded here: http://www.inf.ethz.ch/personal/gander/adaptlob.m
//
// Mitsuba's implementation is based on code in QuantLib, under this notice:
//
//   Copyright (C) 2008 Klaus Spanderen
//
//   This code is based on code in QuantLib, a free-software/open-source library for financial quantitative analysts and
//   developers - http://quantlib.org/
//
//   QuantLib is free software: you can redistribute it and/or modify it under the terms of the QuantLib license. You should
//   have received a copy of the license along with this program; if not, please email <quantlib-dev@lists.sf.net>. The license
//   is also available online at <http://quantlib.org/license.shtml>.
//
//   This program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty
//   of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the license for more details.

using System;

namespace pbrt
{

    // (include/mitsuba/core/quad.h, then src/libcore/quad.cpp: the members in the order of the class in the header, each with
    // the body that quad.cpp gives it)
    //
    // Computes the integral of a one-dimensional function using adaptive Gauss-Lobatto quadrature.
    //
    // Given a target error epsilon, the integral of a function f between a and b is calculated by means of the Gauss-Lobatto
    // formula.
    public sealed class GaussLobattoIntegrator
    {
        public delegate Float Integrand(Float x);

        // Initialize a Gauss-Lobatto integration scheme
        //
        // maxEvals: Maximum number of function evaluations. The integrator will print a warning when this limit is exceeded. It
        //     will then stop the recursion, but a few further evaluations may still take place. Hence the limit is not a strict
        //     one.
        //
        // absError: Absolute error requirement (0 to disable)
        // relError: Relative error requirement (0 to disable)
        //
        // useConvergenceEstimate: Estimate the convergence behavior of the GL-quadrature by comparing the 4, 7 and 13-point
        //     variants and increase the absolute tolerance accordingly.
        //
        // warn: Should the integrator warn when the number of function evaluations is exceeded?
        public GaussLobattoIntegrator(size_t maxEvals, Float absError = 0, Float relError = 0, bool useConvergenceEstimate = true, bool warn = true)
        {
            m_absError = absError;
            m_relError = relError;
            m_maxEvals = maxEvals;
            m_useConvergenceEstimate = useConvergenceEstimate;
            m_warn = warn;
            if (m_absError == 0 && m_relError == 0)
            {
                ErrorExit("GaussLobattoIntegrator:: Absolute and relative error requirements can't both be zero!");
            }
        }

        // Integrate the function f from a to b.
        //
        // Also returns the total number of evaluations if requested
        public Float integrate(Integrand f, Float a, Float b)
        {
            return integrate(f, a, b, out size_t _);
        }

        public Float integrate(Integrand f, Float a, Float b, out size_t _evals)
        {
            Float factor = 1;
            size_t evals = 0;
            _evals = 0;
            if (a == b)
            {
                return 0;
            }
            else if (b < a)
            {
                pstd.swap(ref a, ref b);
                factor = -1;
            }
            Float absTolerance = calculateAbsTolerance(f, a, b, ref evals);
            evals += 2;
            Float result = factor * adaptiveGaussLobattoStep(f, a, b, f(a), f(b), absTolerance, ref evals);
            if (evals >= m_maxEvals && m_warn)
            {
                Warning("GaussLobattoIntegrator: Maximum number of evaluations reached!");
            }
            _evals = evals;
            return result;
        }

        // Perform one step of the 4-point Gauss-Lobatto rule, then compute the same integral using a 7-point Kronrod extension
        // and compare. If the accuracy is deemed too low, recurse.
        //
        // f: Function to integrate
        // a: Lower integration limit
        // b: Upper integration limit
        // fa: Function evaluated at the lower limit
        // fb: Function evaluated at the upper limit
        // acc: Absolute tolerance in epsilons
        private Float adaptiveGaussLobattoStep(Integrand f, Float a, Float b, Float fa, Float fb, Float acc, ref size_t evals)
        {
            Float h = (b - a) / 2;
            Float m = (a + b) / 2;

            Float mll = m - m_alpha * h;
            Float ml = m - m_beta * h;
            Float mr = m + m_beta * h;
            Float mrr = m + m_alpha * h;

            Float fmll = f(mll);
            Float fml = f(ml);
            Float fm = f(m);
            Float fmr = f(mr);
            Float fmrr = f(mrr);

            Float integral2 = (h / 6) * (fa + fb + 5 * (fml + fmr));
            Float integral1 = (h / 1470) * (77 * (fa + fb) + 432 * (fmll + fmrr) + 625 * (fml + fmr) + 672 * fm);

            evals += 5;

            if (evals >= m_maxEvals)
            {
                return integral1;
            }

            Float dist = acc + (integral1 - integral2);
            if (dist == acc || mll <= a || b <= mrr)
            {
                return integral1;
            }
            else
            {
                return adaptiveGaussLobattoStep(f, a, mll, fa, fmll, acc, ref evals)
                     + adaptiveGaussLobattoStep(f, mll, ml, fmll, fml, acc, ref evals)
                     + adaptiveGaussLobattoStep(f, ml, m, fml, fm, acc, ref evals)
                     + adaptiveGaussLobattoStep(f, m, mr, fm, fmr, acc, ref evals)
                     + adaptiveGaussLobattoStep(f, mr, mrr, fmr, fmrr, acc, ref evals)
                     + adaptiveGaussLobattoStep(f, mrr, b, fmrr, fb, acc, ref evals);
            }
        }

        // Compute the absolute error tolerance using a 13-point Gauss-Lobatto rule.
        private Float calculateAbsTolerance(Integrand f, Float a, Float b, ref size_t evals)
        {
            Float m = (a + b) / 2;
            Float h = (b - a) / 2;
            Float y1 = f(a);
            Float y3 = f(m - m_alpha * h);
            Float y5 = f(m - m_beta * h);
            Float y7 = f(m);
            Float y9 = f(m + m_beta * h);
            Float y11 = f(m + m_alpha * h);
            Float y13 = f(b);

            Float acc = h * ((Float)0.0158271919734801831 * (y1 + y13)
                           + (Float)0.0942738402188500455 * (f(m - m_x1 * h) + f(m + m_x1 * h))
                           + (Float)0.1550719873365853963 * (y3 + y11)
                           + (Float)0.1888215739601824544 * (f(m - m_x2 * h) + f(m + m_x2 * h))
                           + (Float)0.1997734052268585268 * (y5 + y9)
                           + (Float)0.2249264653333395270 * (f(m - m_x3 * h) + f(m + m_x3 * h))
                           + (Float)0.2426110719014077338 * y7);
            evals += 13;

            Float r = 1;
            if (m_useConvergenceEstimate)
            {
                Float integral2 = (h / 6) * (y1 + y13 + 5 * (y5 + y9));
                Float integral1 = (h / 1470) * (77 * (y1 + y13) + 432 * (y3 + y11) + 625 * (y5 + y9) + 672 * y7);

                if (std.abs(integral2 - acc) != 0)
                {
                    r = std.abs(integral1 - acc) / std.abs(integral2 - acc);
                }
                if (r == 0 || r > 1)
                {
                    r = 1;
                }
            }
            Float result = Infinity;

            if (m_relError != 0 && acc != 0)
            {
                result = acc * std.max(m_relError, epsilon) / (r * epsilon);
            }

            if (m_absError != 0)
            {
                result = std.min(result, m_absError / (r * epsilon));
            }

            return result;
        }

        private Float m_absError, m_relError;
        private size_t m_maxEvals;
        private bool m_useConvergenceEstimate;
        private bool m_warn;
        private static readonly Float m_alpha = (Float)std.sqrt(2.0 / 3.0);
        private static readonly Float m_beta = (Float)(1.0 / std.sqrt(5.0));
        private const Float m_x1 = (Float)0.94288241569547971906;
        private const Float m_x2 = (Float)0.64185334234578130578;
        private const Float m_x3 = (Float)0.23638319966214988028;
        // std::numeric_limits<Float>::epsilon() (the MachineEpsilon of pbrt is half of it)
        private const Float epsilon = 2 * MachineEpsilon;
    }

}  // namespace pbrt
