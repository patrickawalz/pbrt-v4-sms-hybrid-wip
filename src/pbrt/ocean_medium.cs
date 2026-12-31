// (not in pbrt-v4) ocean_medium.cs
//
// Natural water: a homogeneous medium with the inherent optical properties of sea, lake and river water, polarised.
//
//   MakeNamedMedium "sea" "string type" "homogeneous" "string phase" "ocean" "float chlorophyll" 0.5 "float cdom" 0.02 "float detritus" 0.01 "float sediment" 0
//
//   chlorophyll  the concentration of chlorophyll of the phytoplankton in mg/m^3 (0.5; 0.03 is the clear blue open ocean, 5 and more a green bloom)
//   cdom         the absorption of the dissolved organic matter ("gelbstoff", yellow substance) at 440 nm in 1/m (0.02; a brown river has 1 and more)
//   detritus     the absorption of the non-living organic particles at 440 nm in 1/m (0.01)
//   sediment     the mineral particles in g/m^3 (0; a muddy estuary has 10 to 100)
//   relativeindex, junge  the refractive index of the particles over that of the water (1.06; mineral grains are 1.15 and over) and the slope of the
//                  Junge size distribution (4: the number of particles of radius r goes as r^-4 between 0.05 and 30 micrometres)
//   scale, wavelengthstep  the coefficients are per metre, so the scene unit is one metre or "scale" is the number of metres in a unit; 20 nm
//
// The coefficients at the wavelength lambda (1/m):
//   absorption   a = a_w + a_phi + a_g + a_d + a_s
//     a_w    pure water, from the imaginary part of its index (water_data.cs): 4 pi k / lambda (0.056 at 550 nm; it is what makes the sea blue, and
//            what takes the red out of the first metres)
//     a_phi  phytoplankton, a_phi(440) = 0.04 C^0.65 (after Bricaud et al. 1998) times a shape with the Soret band at 440 nm, the carotenoid
//            shoulder, the green valley and the red band at 675 nm: a model of the shape of the measured spectra, not their table
//     a_g    dissolved organics, a_g(440) exp (-0.014 (lambda - 440))
//     a_d    detritus, a_d(440) exp (-0.011 (lambda - 440))
//     a_s    mineral particles, 0.04 S exp (-0.011 (lambda - 440))
//   scattering   b = b_w + b_p
//     b_w    pure water, 0.00288 (lambda / 500)^-4.32 (Morel 1974), with the Rayleigh phase function of the depolarisation ratio 0.09
//     b_p    the particles, b_p(550) = 0.3 C^0.62 + 0.5 S (Gordon and Morel 1983 for the first), and the spectral shape and the phase matrix of the
//            Mie solution of the hydrosol of the Junge distribution (mie.cs), non-absorbing (the absorption of the particles is in a_phi, a_d, a_s)
// The light is polarised (Mie matrix of the particles, Rayleigh of the water), in every integrator. Not in the model: Raman scattering of the water
// and the fluorescence of chlorophyll and CDOM (the fluorescence transport of fluorescent.cs has an isotropic, unpolarised phase function).

using System;

namespace pbrt
{
    public static class OceanWater
    {
        // The absorption of pure water at the wavelength (1/m), from the imaginary part of the index
        public static double PureWaterAbsorption(double lambdaNm)
        {
            double k = Interpolate(WaterData.Wavelength, WaterData.Imaginary, lambdaNm);
            return 4.0 * Math.PI * k / (lambdaNm * 1e-9);
        }

        // The scattering of pure water (1/m), Morel 1974
        public static double PureWaterScattering(double lambdaNm)
        {
            return 0.00288 * Math.Pow(lambdaNm / 500.0, -4.32);
        }

        // The shape of the absorption of phytoplankton, 1 at 440 nm
        public static double PhytoplanktonShape(double lambdaNm)
        {
            double value = 0.12;
            value += Band(lambdaNm, 440, 14, 0.88) + Band(lambdaNm, 465, 14, 0.5) + Band(lambdaNm, 490, 18, 0.3) + Band(lambdaNm, 675, 9, 0.45) + Band(lambdaNm, 625, 20, 0.05);
            // the Soret band's blue wing and nothing in the near infrared
            if (lambdaNm > 700)
            {
                value *= Math.Exp(-0.5 * (lambdaNm - 700) * (lambdaNm - 700) / 400.0);
            }
            return value;
        }

        public static double Band(double lambdaNm, double centre, double width, double height)
        {
            double x = (lambdaNm - centre) / width;
            return height * Math.Exp(-0.5 * x * x);
        }

        // The absorption of the constituents (1/m)
        public static double Absorption(double lambdaNm, double chlorophyll, double cdom, double detritus, double sediment)
        {
            return PureWaterAbsorption(lambdaNm) + 0.04 * Math.Pow(chlorophyll, 0.65) * PhytoplanktonShape(lambdaNm) + cdom * Math.Exp(-0.014 * (lambdaNm - 440)) +
                   detritus * Math.Exp(-0.011 * (lambdaNm - 440)) + 0.04 * sediment * Math.Exp(-0.011 * (lambdaNm - 440));
        }

        // The scattering of the particles at 550 nm (1/m)
        public static double ParticleScattering550(double chlorophyll, double sediment)
        {
            return 0.3 * Math.Pow(chlorophyll, 0.62) + 0.5 * sediment;
        }

        static double Interpolate(double[] x, double[] y, double v)
        {
            if (v <= x[0])
            {
                return y[0];
            }
            for (int i = 1; i < x.Length; ++i)
            {
                if (v <= x[i])
                {
                    double t = (v - x[i - 1]) / (x[i] - x[i - 1]);
                    return y[i - 1] + t * (y[i] - y[i - 1]);
                }
            }
            return y[y.Length - 1];
        }

        // The depolarised share of the Rayleigh phase function of water, for the depolarisation ratio 0.09 (the King factor as in atmosphere.cs)
        public static double DepolarisedShare()
        {
            double rho = 0.09;
            double gamma = rho / (2.0 - rho);
            return 3.0 * gamma / (1.0 + 2.0 * gamma);
        }
    }
}
