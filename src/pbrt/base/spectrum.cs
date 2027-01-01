// pbrt is Copyright(c) 1998-2020 Matt Pharr, Wenzel Jakob, and Greg Humphreys.
// The pbrt source code is licensed under the Apache License, Version 2.0.
// SPDX: Apache-2.0
// util/spectrum.h
//
// (not in pbrt-v4 as a file) pbrt-v4 has the Spectrum interface in util/spectrum.h with the spectra it is a TaggedPointer of.
// It is here with the other base types because the spectra are extended in many files; the spectra of pbrt-v4 and the
// methods that all spectra share are in util/spectrum.cs.

using System;

namespace pbrt
{

    // Spectrum Definition (TaggedPointer<ConstantSpectrum, DenselySampledSpectrum, PiecewiseLinearSpectrum,
    // RGBAlbedoSpectrum, RGBUnboundedSpectrum, RGBIlluminantSpectrum, BlackbodySpectrum>)
    public abstract partial class Spectrum
    {
        // Spectrum Interface
        public abstract Float Evaluate(Float lambda);
        public abstract Float MaxValue();
        public abstract SampledSpectrum Sample(SampledWavelengths lambda);
        public abstract override string ToString();

        // (not in pbrt-v4) The integral of the spectrum over [lambdaMin, lambdaMax] (nm), 0 if lambdaMax <= lambdaMin. The spectra
        // that have a closed form override it with that. Unless overridden, it is as in Mitsuba (ContinuousSpectrum::average,
        // with its Epsilon of 1e-4): adaptive Gauss-Lobatto quadrature (util/quad.cs) over regions of about 50 nm
        public virtual double Integral(Float lambdaMin, Float lambdaMax)
        {
            if (lambdaMax <= lambdaMin)
            {
                return 0;
            }
            GaussLobattoIntegrator integrator = new GaussLobattoIntegrator(10000, 1e-4f, 1e-4f, false, false);
            int nSteps = std.max(1, (int)std.ceil((lambdaMax - lambdaMin) / 50));
            Float stepSize = (lambdaMax - lambdaMin) / nSteps, pos = lambdaMin;
            Float sum = 0;
            for (int i = 0; i < nSteps; ++i)
            {
                sum += integrator.integrate(Evaluate, pos, pos + stepSize);
                pos += stepSize;
            }
            return sum;
        }
    }

}  // namespace pbrt
