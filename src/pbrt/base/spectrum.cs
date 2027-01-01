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

        // (not in pbrt-v4) The integral of the spectrum over [lambdaMin, lambdaMax] (nm), 0 if lambdaMax <= lambdaMin. The spectra that
        // have a closed form override it with that. Unless overridden, it is as in Mitsuba (ContinuousSpectrum::average): adaptive
        // Gauss-Lobatto quadrature over regions of about 50 nm
        public virtual double Integral(Float lambdaMin, Float lambdaMax)
        {
            if (lambdaMax <= lambdaMin)
            {
                return 0;
            }
            double a = lambdaMin, b = lambdaMax;
            int steps = std.max(1, (int)std.ceil((b - a) / 50));
            double stepSize = (b - a) / steps;
            double position = a;
            double integral = 0;
            for (int i = 0; i < steps; ++i)
            {
                integral += GaussLobattoIntegrator.Integrate((double lambda) => Evaluate((Float)lambda), position, position + stepSize);
                position += stepSize;
            }
            return integral;
        }
    }

}  // namespace pbrt
