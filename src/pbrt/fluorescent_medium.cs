// (not in pbrt-v4) fluorescent_medium.cs
//
// Fluorescent media: tonic water, a solution of chlorophyll or fluorescein, a fluorescent plastic, and (inside a dielectric boundary) uranium glass.
// The vector light transport of Jarabo and Arellano 2017 (fluorescent.cs) in a volume instead of at a surface.
//
//   MakeNamedMedium "name" "string type" "homogeneous"
//       "string fluorophore" "quinine"      "chlorophyll", "fluorescein", "rhodamine6g", "rhodamineb", "brightener", "daylightorange", the
//                                           highlighters, "hivisyellow", "quinine" (tonic water), "amber" (fossil resin), "uranyl" (uranium glass); "none": the spectra below
//       "spectrum fluorabsorption"          the shape of the absorption of the fluorophore (peak around 1), by wavelength
//       "spectrum emission"                 the shape of the emission (any scale)
//       "float quantumyield"                the photons emitted over the photons absorbed (0 to 1)
//       "float concentration" 1              the extinction of the fluorophore at the peak of its absorption, per unit length
//       "spectrum sigma_a", "sigma_s", "scale", "g" as the homogeneous medium: the absorption that does not fluoresce and the elastic scattering,
//                                            both 0 where a fluorophore is given and they are not
//
// The vector transport. The light is a vector of the three live wavelengths of a path, and a scattering at a point of the medium is a matrix
// M[i][j]  =  sigma_s(lambda_i) delta_ij  +  e(lambda_i) B(bin(j)),         B(bin) = yield / lambda_e  mean over the bin of  (extinction l),
// the light that bin j absorbs and the lane i re-radiates (the surface of fluorescent.cs has the same matrix, with the absorbed share in place of
// the extinction). The fluorophore absorbs from the bin its wavelength is in, as the paper's three bins do: its extinction at a wavelength is the
// mean of its extinction over that bin, so that the sampled extinction and the matrix agree. The re-radiation is isotropic and unpolarised, and so
// is the elastic scattering of this medium (a fluorophore in solution has no phase function of its own to speak of; "g" is not used here).
//
// The collisions. A collision of the medium is chosen by the coefficients that the medium reports: the absorption that does not fluoresce
// (terminates the path), and as scattering coefficient  c(lambda_i) = sigma_s(lambda_i) + the extinction of the fluorophore at that lane.
// The sum is the extinction of the medium, so the transmittance (the shadow rays) is what it should be, and a path that has the wavelength that
// the fluorophore absorbs among its three has a scattering collision with a probability that is not zero (the spectral MIS of the hero
// wavelength divides by the mean of the collision densities of the three). The weight of a scattering is not the c over the density of the first
// wavelength of the usual media but 1 over the density: the matrix M carries sigma_s and the extinction itself, so that a lane whose own
// coefficient is zero (the green of uranium glass, which the glass does not absorb) can still be where the light goes.
//
// The integrators "volpath", "integralvolpath", "bdpt", "integralbdpt" carry the matrices at the vertices of a medium as at those of a surface.

using System;
using static pbrt.pbrt;

namespace pbrt
{

    // FluorescentMediumData Definition: what a homogeneous medium that fluoresces holds
    public sealed class FluorescentMediumData
    {
        public Fluorophore fluorophore;

        public FluorescentMediumData(Fluorophore fluorophore)
        {
            this.fluorophore = fluorophore;
        }

        // The extinction of the fluorophore at the three wavelengths: that of the bin of each
        public SampledSpectrum Extinction(SampledWavelengths lambda)
        {
            SampledSpectrum e = new SampledSpectrum(0f);
            for (int i = 0; i < 3; ++i)
            {
                e[i] = fluorophore.binExtinction[FluorescenceBins.BinOf(lambda[i])];
            }
            return e;
        }

        // The largest extinction of the fluorophore (for the majorant of a medium that is not homogeneous)
        public Float MaxExtinction()
        {
            return Math.Max(fluorophore.binExtinction[0], Math.Max(fluorophore.binExtinction[1], fluorophore.binExtinction[2]));
        }

        // The matrix of a scattering at the wavelengths of a path, for the elastic scattering coefficient sigma_s
        public SpectralMatrix Matrix(SampledSpectrum sigma_s, SampledWavelengths lambda)
        {
            SpectralMatrix m = default;
            Float e0 = fluorophore.Emission(lambda[0]), e1 = fluorophore.Emission(lambda[1]), e2 = fluorophore.Emission(lambda[2]);
            Float b0 = fluorophore.binEnergy[FluorescenceBins.BinOf(lambda[0])];
            Float b1 = fluorophore.binEnergy[FluorescenceBins.BinOf(lambda[1])];
            Float b2 = fluorophore.binEnergy[FluorescenceBins.BinOf(lambda[2])];
            m.m00 = sigma_s[0] + e0 * b0; m.m01 = e0 * b1; m.m02 = e0 * b2;
            m.m10 = e1 * b0; m.m11 = sigma_s[1] + e1 * b1; m.m12 = e1 * b2;
            m.m20 = e2 * b0; m.m21 = e2 * b1; m.m22 = e2 * b2 + sigma_s[2];
            return m;
        }
    }

    // FluorescentPhaseFunction Definition: the isotropic scattering of a fluorescent medium. Its value is 1 / 4 pi for every wavelength: the matrix over
    // the wavelengths (Matrix) is the path's to apply, as that of a surface with FluorescentBxDF.transfer.
    public sealed unsafe class FluorescentPhaseFunction : PhaseFunction
    {
        public FluorescentPhaseFunction(FluorescentMediumData data, SampledWavelengths lambda, SampledSpectrum sigma_s)
        {
            this.data = data;
            this.lambda = lambda;
            this.sigma_s = sigma_s;
        }

        // The matrix of a scattering here, made when the path asks
        public SpectralMatrix Matrix
        {
            get
            {
                if (!haveMatrix)
                {
                    matrix = data.Matrix(sigma_s, lambda);
                    haveMatrix = true;
                }
                return matrix;
            }
        }

        // The phase function of the fluorescent medium of a path vertex, or null
        public static FluorescentPhaseFunction Of(PhaseFunction phase)
        {
            return phase as FluorescentPhaseFunction;
        }

        public override Float p(Vector3f wo, Vector3f wi)
        {
            return Inv4Pi;
        }

        public override pstd.optional<PhaseFunctionSample> Sample_p(Vector3f wo, Point2f u)
        {
            PhaseFunctionSample s = new PhaseFunctionSample();
            s.wi = SampleUniformSphere(u);
            s.p = Inv4Pi;
            s.pdf = Inv4Pi;
            return s;
        }

        public override Float PDF(Vector3f wo, Vector3f wi)
        {
            return Inv4Pi;
        }

        public override string ToString()
        {
            return "[ FluorescentPhaseFunction ]";
        }

        private readonly FluorescentMediumData data;
        private readonly SampledWavelengths lambda;
        private readonly SampledSpectrum sigma_s;
        private SpectralMatrix matrix;
        private bool haveMatrix;
    }

    // Fluorescent media: the vertices of a path that scatter by a matrix
    public static class FluorescentVertices
    {
        // The matrix of the scattering at a medium vertex, if it is a fluorescent one
        public static bool Of(PhaseFunction phase, out SpectralMatrix matrix)
        {
            FluorescentPhaseFunction fluorescent = phase as FluorescentPhaseFunction;
            if (fluorescent != null)
            {
                matrix = fluorescent.Matrix;
                return true;
            }
            matrix = default;
            return false;
        }

        // The parameters of a homogeneous medium that fluoresces, or null where it does not. The spectra that a medium without a fluorophore would take
        // by default (sigma_a, sigma_s of 1) are 0 here
        public static FluorescentMediumData Create(ParameterDictionary parameters, FileLoc loc)
        {
            string name = parameters.GetOneString("fluorophore", "");
            Spectrum absorption = parameters.GetOneSpectrum("fluorabsorption", null, SpectrumType.Unbounded);
            Spectrum emission = parameters.GetOneSpectrum("emission", null, SpectrumType.Unbounded);
            if (name == "" && absorption == null && emission == null)
            {
                return null;
            }
            Float yield = parameters.GetOneFloat("quantumyield", -1f);
            Float concentration = parameters.GetOneFloat("concentration", 1f);
            if (name != "" && name != "none")
            {
                if (!Fluorophore.Preset(name, out Spectrum presetAbsorption, out Spectrum presetEmission, out Float presetYield))
                {
                    ErrorExit(loc, StringPrintf("Medium: the fluorophore \"%s\" is unknown (see fluorescent_medium.cs).", name));
                }
                if (absorption == null)
                {
                    absorption = presetAbsorption;
                }
                if (emission == null)
                {
                    emission = presetEmission;
                }
                if (yield < 0)
                {
                    yield = presetYield;
                }
            }
            if (absorption == null || emission == null)
            {
                ErrorExit(loc, "Medium: give a \"fluorophore\" or both \"fluorabsorption\" and \"emission\".");
            }
            if (yield < 0)
            {
                yield = 1;
            }
            if (yield > 1)
            {
                ErrorExit(loc, "Medium: \"quantumyield\" is at most 1 (photons emitted over photons absorbed).");
            }
            Fluorescence.nonPhosphor++;
            Fluorescence.Enable();
            return new FluorescentMediumData(new Fluorophore(absorption, emission, yield, concentration));
        }
    }

}  // namespace pbrt
