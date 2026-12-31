// (not in pbrt-v4) mie_medium.cs
//
// Water droplets of any size as a homogeneous medium: fog, cloud and rain, with the polarised Mie phase function of their size distribution.
//
//   MakeNamedMedium "rain" "string type" "homogeneous" "string phase" "mie" "float reff" 300 "float veff" 0.02 "float extinction" 0.002
//
// The coefficients (the extinction at 550 nm, `extinction` per scene unit, and the Mie spectrum of the extinction and of the albedo) and the Mueller matrix
// phase function (AtmospherePhase, as for the clouds and the aerosols of the atmosphere) come from the Mie solution of mie.cs for the drops, so what the sun does in the
// drops is in the image where they are: the rainbow (primary, secondary, the supernumerary arcs and the dark band of Alexander between them) for the drops
// of a tenth of a millimetre to millimetres, the fogbow for tens of micrometres, the glory for ten, and the polarisation of all three.
//
// Parameters: "float reff" (effective radius, micrometres, 10), "float veff" (effective variance of the gamma distribution of Hansen and Travis, 0.1), or "string distribution" "lognormal"
// with "float rmode" and "float sigma" (the geometric deviation), "float extinction" (1 per scene unit, at 550 nm), "integer radii" (300: the drops of the integral; a narrow
// distribution of large drops has supernumerary arcs that finer radii resolve), "float wavelengthstep" (nm, 10 for reff above 50 and 20 below), "string angles" ("fine": with
// the tables fine about the rainbows and the glory, "default"; fine above reff 50 and below 4).
//
// The tables are cached in the temporary directory.
//
// What it leaves out: drops that are not spheres (a large raindrop is flattened by the air; the bow of drops over 1 mm moves toward the sun and its
// supernumerary arcs fade), and a mixture of sizes beyond one distribution.

using System;

namespace pbrt
{
    public sealed class MieMediumData
    {
        public MieSpecies species;
        public IceHalo.OrientedTable oriented;
        public Spectrum sigmaA, sigmaS;
        // (the ocean) The share of the scattering that is the water's own, with its depolarised part
        public Spectrum rayleighShare;
        public double depolarisedShare;

        public static MieMediumData Create(ParameterDictionary parameters, FileLoc loc)
        {
            if (parameters.GetOneString("phase", "") == "ice")
            {
                double aspect = parameters.GetOneFloat("aspect", 1f);
                double diffraction = parameters.GetOneFloat("diffraction", 0.3f);
                int orientations = parameters.GetOneInt("orientations", 1000000);
                double step = parameters.GetOneFloat("wavelengthstep", 20f);
                double iceExtinction = parameters.GetOneFloat("extinction", 1f);
                if (!(aspect > 0.02) || !(diffraction >= 0.05) || orientations < 1000 || !(step >= 2) || !(iceExtinction >= 0))
                {
                    ErrorExit(loc, "\"ice\": \"aspect\" is above 0.02, \"diffraction\" 0.05 degrees or more, \"orientations\" 1000 or more, \"wavelengthstep\" 2 nm or more and \"extinction\" not negative.");
                }
                MieSpecies ice = MieSpecies.Cached("ice v1 " + aspect + " " + diffraction + " " + orientations + " " + step, () => IceHalo.Build(aspect, diffraction, orientations, step));
                string orientation = parameters.GetOneString("orientation", "random");
                if (orientation != "random" && orientation != "plate" && orientation != "column" && orientation != "parry")
                {
                    ErrorExit(loc, "\"ice\": \"orientation\" is \"random\", \"plate\", \"column\" or \"parry\".");
                }
                MieMediumData iceData = new MieMediumData();
                if (orientation != "random")
                {
                    Vector3f sun = parameters.GetOneVector3f("sun", new Vector3f(0, 0, 0));
                    if (sun.x == 0 && sun.y == 0 && Math.Abs(sun.z) > 0)
                    {
                        ErrorExit(loc, "\"ice\": the sun straight above the crystals has no azimuth: give \"sun\" a horizontal part.");
                    }
                    if (sun.x == 0 && sun.y == 0 && sun.z == 0)
                    {
                        ErrorExit(loc, "\"ice\": the oriented crystals want the direction of the sun, \"vector3 sun\" [x y z] (toward the sun, z up).");
                    }
                    double tilt = parameters.GetOneFloat("tilt", orientation == "plate" ? 1f : 3f);
                    int orientedCount = parameters.GetOneInt("orientedorientations", 2000000);
                    double orientedStep = parameters.GetOneFloat("orientedstep", 40f);
                    double orientedDiffraction = parameters.GetOneFloat("orienteddiffraction", 0.5f);
                    IceHalo.OrientedSetup setup = new IceHalo.OrientedSetup(sun.x, sun.y, sun.z, orientation, tilt);
                    iceData.oriented = IceHalo.OrientedTable.Cached("oriented v1 " + orientation + " " + sun.x + " " + sun.y + " " + sun.z + " " + tilt + " " + aspect + " " + orientedDiffraction + " " + orientedCount + " " + orientedStep,
                                                                    () => IceHalo.OrientedTable.Build(setup, aspect, orientedDiffraction, orientedCount, orientedStep));
                }
                iceData.species = ice;
                iceData.sigmaS = new ConstantSpectrum((Float)iceExtinction);
                iceData.sigmaA = new ConstantSpectrum(0f);
                return iceData;
            }
            if (parameters.GetOneString("phase", "") == "ocean")
            {
                return CreateOcean(parameters, loc);
            }
            if (parameters.GetOneString("phase", "") == "mie" && (parameters.GetOneString("preset", "") != "" || parameters.GetOneFloat("particle_n", 0f) != 0f))
            {
                return CreateColloid(parameters, loc);
            }
            if (parameters.GetOneString("phase", "") != "mie")
            {
                return null;
            }
            string distribution = parameters.GetOneString("distribution", "gamma");
            double reff = parameters.GetOneFloat("reff", 10f);
            double veff = parameters.GetOneFloat("veff", 0.1f);
            double rmode = parameters.GetOneFloat("rmode", 10f);
            double sigma = parameters.GetOneFloat("sigma", 1.4f);
            int radiusCount = parameters.GetOneInt("radii", 300);
            double extinction = parameters.GetOneFloat("extinction", 1f);
            double characteristic = distribution == "gamma" ? reff : rmode;
            double wavelengthStep = parameters.GetOneFloat("wavelengthstep", characteristic > 50 ? 10f : 20f);
            string angleMode = parameters.GetOneString("angles", characteristic > 50 || characteristic < 4 ? "fine" : "default");
            if (distribution != "gamma" && distribution != "lognormal")
            {
                ErrorExit(loc, StringPrintf("\"mie\": the distribution \"%s\" is unknown (\"gamma\", \"lognormal\").", distribution));
            }
            if (angleMode != "fine" && angleMode != "default")
            {
                ErrorExit(loc, "\"mie\": \"angles\" is \"fine\" or \"default\".");
            }
            if (!(characteristic > 0.05) || radiusCount < 8 || !(wavelengthStep >= 2) || !(extinction >= 0))
            {
                ErrorExit(loc, "\"mie\": the radius is above 0.05 micrometres, there are at least 8 \"radii\", the \"wavelengthstep\" is 2 nm or more and \"extinction\" is not negative.");
            }
            double radiusMinimum, radiusMaximum;
            if (distribution == "gamma")
            {
                double deviation = Math.Sqrt(veff);
                radiusMinimum = reff * Math.Max(0.15, 1 - 5 * deviation);
                radiusMaximum = reff * Math.Min(6.0, 1 + 7 * deviation);
            }
            else
            {
                double spread = Math.Log(sigma);
                radiusMinimum = rmode * Math.Exp(-4 * spread);
                radiusMaximum = rmode * Math.Exp(4 * spread);
            }
            int wavelengthCount = (int)Math.Round((830.0 - 360.0) / wavelengthStep) + 1;
            double[] angles = angleMode == "fine" ? MieSpecies.FineAngles() : null;
            string key = "v1 " + distribution + " " + reff + " " + veff + " " + rmode + " " + sigma + " " + radiusCount + " " + wavelengthStep + " " + angleMode;
            MieSpecies species = MieSpecies.Cached(key, () =>
            {
                double[] radii = MieSpecies.LogarithmicRadii(radiusMinimum, radiusMaximum, radiusCount);
                double[] weights = distribution == "gamma" ? MieSpecies.GammaWeights(radiusMinimum, radiusMaximum, reff, veff, radiusCount)
                                                           : MieSpecies.LogNormalWeights(radiusMinimum, radiusMaximum, rmode, sigma, radiusCount);
                return new MieSpecies(WaterData.Wavelength, WaterData.Real, WaterData.Imaginary, radii, weights, 1.0, 360.0, wavelengthStep, wavelengthCount, angles);
            });
            // the spectrum of the extinction, 1 at 550 nm
            double reference = species.At(species.MassExtinction, 550);
            Float[] lambdas = new Float[wavelengthCount], absorption = new Float[wavelengthCount], scattering = new Float[wavelengthCount];
            for (int i = 0; i < wavelengthCount; ++i)
            {
                double lambda = 360.0 + i * wavelengthStep;
                double e = extinction * species.MassExtinction[i] / reference;
                lambdas[i] = (Float)lambda;
                scattering[i] = (Float)(e * species.Albedo[i]);
                absorption[i] = (Float)(e * (1 - species.Albedo[i]));
            }
            MieMediumData data = new MieMediumData();
            data.species = species;
            data.sigmaS = new PiecewiseLinearSpectrum(lambdas, scattering);
            data.sigmaA = new PiecewiseLinearSpectrum(lambdas, absorption);
            return data;
        }

        // Particles of any refractive index in a host medium: "string preset" milk, smoke, dust, steam, tyndall, or "float particle_n", "particle_k", "host", "rmode", "sigma"
        // (a log-normal size distribution; "float rmode2", "sigma2", "fraction2" add a second mode by number). Constant indices over the visible range; the host
        // medium enters as the relative index and the size parameter in the host (the radii are scaled by the host index), and "extinction" is the extinction at 550 nm
        private static MieMediumData CreateColloid(ParameterDictionary parameters, FileLoc loc)
        {
            string preset = parameters.GetOneString("preset", "");
            double n = 1.5, k = 0, host = 1, rmode = 0.5, sigma = 1.4, rmode2 = 0, sigma2 = 1.4, fraction2 = 0;
            if (preset == "milk")
            {
                // casein micelles with the fat globules (whole milk: the fat globules are about 4e-4 of the number of particles), in water
                n = 1.46; k = 0; host = 1.333; rmode = 0.075; sigma = 1.3; rmode2 = 1.2; sigma2 = 1.5; fraction2 = 4e-4;
            }
            else if (preset == "smoke")
            {
                // soot particles (primary particles, no aggregate structure) in air
                n = 1.75; k = 0.45; host = 1; rmode = 0.08; sigma = 1.35;
            }
            else if (preset == "dust")
            {
                // mineral dust in air
                n = 1.53; k = 0.008; host = 1; rmode = 0.8; sigma = 1.8;
            }
            else if (preset == "steam")
            {
                // small water droplets in air
                n = 1.333; k = 1e-9; host = 1; rmode = 2.5; sigma = 1.4;
            }
            else if (preset == "tyndall")
            {
                // silica spheres in water, small enough for the blue of the Tyndall effect
                n = 1.45; k = 0; host = 1.333; rmode = 0.06; sigma = 1.15;
            }
            else if (preset != "")
            {
                ErrorExit(loc, StringPrintf("\"mie\": the preset \"%s\" is unknown (\"milk\", \"smoke\", \"dust\", \"steam\", \"tyndall\").", preset));
            }
            n = parameters.GetOneFloat("particle_n", (Float)n);
            k = parameters.GetOneFloat("particle_k", (Float)k);
            host = parameters.GetOneFloat("host", (Float)host);
            rmode = parameters.GetOneFloat("rmode", (Float)rmode);
            sigma = parameters.GetOneFloat("sigma", (Float)sigma);
            rmode2 = parameters.GetOneFloat("rmode2", (Float)rmode2);
            sigma2 = parameters.GetOneFloat("sigma2", (Float)sigma2);
            fraction2 = parameters.GetOneFloat("fraction2", (Float)fraction2);
            double extinction = parameters.GetOneFloat("extinction", 1f);
            int radiusCount = parameters.GetOneInt("radii", 300);
            double wavelengthStep = parameters.GetOneFloat("wavelengthstep", 20f);
            if (!(n > 0) || k < 0 || !(host > 0) || !(rmode > 0.005) || !(sigma > 1) || radiusCount < 8 || !(wavelengthStep >= 2) || !(extinction >= 0) || fraction2 < 0 || (fraction2 > 0 && (!(rmode2 > 0.005) || !(sigma2 > 1))))
            {
                ErrorExit(loc, "\"mie\": the colloid needs a positive index and host index, a radius above 0.005 micrometres, a sigma above 1, 8 or more \"radii\", a \"wavelengthstep\" of 2 nm or more and a non-negative \"extinction\".");
            }
            bool second = fraction2 > 0;
            double radiusMinimum = rmode * Math.Exp(-4 * Math.Log(sigma)), radiusMaximum = rmode * Math.Exp(4 * Math.Log(sigma));
            if (second)
            {
                radiusMinimum = Math.Min(radiusMinimum, rmode2 * Math.Exp(-4 * Math.Log(sigma2)));
                radiusMaximum = Math.Max(radiusMaximum, rmode2 * Math.Exp(4 * Math.Log(sigma2)));
            }
            int wavelengthCount = (int)Math.Round((830.0 - 360.0) / wavelengthStep) + 1;
            string angleMode = radiusMaximum > 3 ? "fine" : "default";
            double[] angles = angleMode == "fine" ? MieSpecies.FineAngles() : null;
            string key = "v1 colloid " + n + " " + k + " " + host + " " + rmode + " " + sigma + " " + rmode2 + " " + sigma2 + " " + fraction2 + " " + radiusCount + " " + wavelengthStep + " " + angleMode;
            MieSpecies species = MieSpecies.Cached(key, () =>
            {
                double[] radii = MieSpecies.LogarithmicRadii(radiusMinimum, radiusMaximum, radiusCount);
                double[] weights = new double[radiusCount];
                for (int i = 0; i < radiusCount; ++i)
                {
                    double z = (Math.Log(radii[i]) - Math.Log(rmode)) / Math.Log(sigma);
                    weights[i] = Math.Exp(-0.5 * z * z) / Math.Log(sigma);
                    if (second)
                    {
                        double z2 = (Math.Log(radii[i]) - Math.Log(rmode2)) / Math.Log(sigma2);
                        weights[i] += fraction2 * Math.Exp(-0.5 * z2 * z2) / Math.Log(sigma2);
                    }
                    // (the size parameter in the host: the radius times the host index; the extinction is normalised below)
                    radii[i] *= host;
                }
                double[] wavelengths = { 300.0, 900.0 };
                double[] real = { n / host, n / host }, imaginary = { k / host, k / host };
                return new MieSpecies(wavelengths, real, imaginary, radii, weights, 1.0, 360.0, wavelengthStep, wavelengthCount, angles);
            });
            double reference = species.At(species.MassExtinction, 550);
            Float[] lambdas = new Float[wavelengthCount], absorption = new Float[wavelengthCount], scattering = new Float[wavelengthCount];
            for (int i = 0; i < wavelengthCount; ++i)
            {
                double e = extinction * species.MassExtinction[i] / reference;
                lambdas[i] = (Float)(360.0 + i * wavelengthStep);
                scattering[i] = (Float)(e * species.Albedo[i]);
                absorption[i] = (Float)(e * (1 - species.Albedo[i]));
            }
            MieMediumData data = new MieMediumData();
            data.species = species;
            data.sigmaS = new PiecewiseLinearSpectrum(lambdas, scattering);
            data.sigmaA = new PiecewiseLinearSpectrum(lambdas, absorption);
            return data;
        }

        // Natural water (ocean_medium.cs)
        private static MieMediumData CreateOcean(ParameterDictionary parameters, FileLoc loc)
        {
            double chlorophyll = parameters.GetOneFloat("chlorophyll", 0.5f), cdom = parameters.GetOneFloat("cdom", 0.02f), detritus = parameters.GetOneFloat("detritus", 0.01f),
                   sediment = parameters.GetOneFloat("sediment", 0f), relativeIndex = parameters.GetOneFloat("relativeindex", 1.06f), junge = parameters.GetOneFloat("junge", 4f);
            int radiusCount = parameters.GetOneInt("radii", 300);
            double wavelengthStep = parameters.GetOneFloat("wavelengthstep", 20f);
            if (chlorophyll < 0 || cdom < 0 || detritus < 0 || sediment < 0 || !(relativeIndex > 1) || !(junge > 2) || radiusCount < 8 || !(wavelengthStep >= 2))
            {
                ErrorExit(loc, "\"ocean\": the concentrations are not negative, \"relativeindex\" is above 1, \"junge\" above 2, there are 8 or more \"radii\" and the \"wavelengthstep\" is 2 nm or more.");
            }
            int wavelengthCount = (int)Math.Round((830.0 - 360.0) / wavelengthStep) + 1;
            const double host = 1.333, radiusMinimum = 0.05, radiusMaximum = 30.0;
            string key = "v1 ocean " + relativeIndex + " " + junge + " " + radiusCount + " " + wavelengthStep;
            MieSpecies species = MieSpecies.Cached(key, () =>
            {
                double[] radii = MieSpecies.LogarithmicRadii(radiusMinimum, radiusMaximum, radiusCount);
                double[] weights = new double[radiusCount];
                for (int i = 0; i < radiusCount; ++i)
                {
                    // the number per unit of the logarithm of the radius of a Junge distribution, r^-junge per unit radius
                    weights[i] = Math.Pow(radii[i], 1.0 - junge);
                    radii[i] *= host;
                }
                double[] wavelengths = { 300.0, 900.0 };
                double[] real = { relativeIndex, relativeIndex }, imaginary = { 0.0, 0.0 };
                return new MieSpecies(wavelengths, real, imaginary, radii, weights, 1.0, 360.0, wavelengthStep, wavelengthCount, MieSpecies.FineAngles());
            });
            double reference = species.At(species.MassExtinction, 550);
            double particles550 = OceanWater.ParticleScattering550(chlorophyll, sediment);
            Float[] lambdas = new Float[wavelengthCount], absorption = new Float[wavelengthCount], scattering = new Float[wavelengthCount], share = new Float[wavelengthCount];
            for (int i = 0; i < wavelengthCount; ++i)
            {
                double lambda = 360.0 + i * wavelengthStep;
                double water = OceanWater.PureWaterScattering(lambda);
                double particles = particles550 * species.MassExtinction[i] / reference;
                lambdas[i] = (Float)lambda;
                absorption[i] = (Float)OceanWater.Absorption(lambda, chlorophyll, cdom, detritus, sediment);
                scattering[i] = (Float)(water + particles);
                share[i] = (Float)(water / (water + particles));
            }
            MieMediumData data = new MieMediumData();
            data.species = species;
            data.sigmaA = new PiecewiseLinearSpectrum(lambdas, absorption);
            data.sigmaS = new PiecewiseLinearSpectrum(lambdas, scattering);
            data.rayleighShare = new PiecewiseLinearSpectrum(lambdas, share);
            data.depolarisedShare = OceanWater.DepolarisedShare();
            return data;
        }

        public PhaseFunction Phase(SampledWavelengths lambda)
        {
            if (rayleighShare != null)
            {
                SampledSpectrum shares = rayleighShare.Sample(lambda);
                return new AtmospherePhase(new MieSpecies[] { species }, lambda, shares, new SampledSpectrum((Float)depolarisedShare), new SampledSpectrum[] { new SampledSpectrum(1f) });
            }
            if (oriented != null)
            {
                return new OrientedCrystalPhase(new AtmospherePhase(new MieSpecies[] { species }, lambda, new SampledSpectrum(0f), new SampledSpectrum(0f), new SampledSpectrum[] { new SampledSpectrum(1f) }), oriented, lambda);
            }
            return new AtmospherePhase(new MieSpecies[] { species }, lambda, new SampledSpectrum(0f), new SampledSpectrum(0f), new SampledSpectrum[] { new SampledSpectrum(1f) });
        }
    }
}  // namespace pbrt
