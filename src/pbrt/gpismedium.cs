// (not in pbrt-v4) gpismedium.cs: a Gaussian process implicit surface as a participating medium, with no realization of it.
//
// Cui, Xu, d'Eon and Jarosz, "Gaussian Process Implicit Surfaces as Participating Media: Realization-Free Rendering from
// Level-Crossing Statistics" (arXiv:2609.14695, 2026), sections 3, 4 and 6.1. A ray that is in empty space meets the surface where
// the field crosses zero downward along it. The rate of those crossings, given only that the point of the ray is in empty space
// (the local-conditioning approximation: what the ray has met before is forgotten), is the extinction of an ordinary medium,
//
//   chi(x, w) = phi(mu / sigma) / (sigma Phi(mu / sigma))  a(x, w)                                                (their equation 18)
//
// with mu and sigma the mean and the deviation of the field at x and a the projected area of the normals of the surface there
// (fullspherendf.cs), and the scattering is the reflection by a facet of those normals (equation 29). The medium scatters all
// that it stops. It is an approximation of the transport of the surfaces of the process, which the shapes "gpis" and "scgpis"
// render from realizations: exact for the first crossing rate of a ray that starts in empty space, not for what follows.
//
//   MakeNamedMedium "name" "string type" "gpis"
//        the process, as the shape "scgpis" has it (scgpis.cs): "string gpkernel" "se" or "matern25" (its "kernel"; that name is the transport kernel of a medium), "float sigma", "float lengthscale",
//        "vector3 aniso", "string mean" with its parameters, "point3 boxmin" "point3 boxmax", and the fields of the length scale and
//        of the amplitude ("lengthscalefield", "amplitudefield").
//   or the statistics themselves, in the place of a process (section 8):
//        "string statistics" "sggx"      an SGGX medium: "float sggx" [ xx xy xz yy yz zz ] (its shape matrix S), "float density",
//                                        "float voidlevel" 1 (which of the processes that are this medium: the deviation follows)
//        "string statistics" "explicit"  normals of a given mean and covariance everywhere: "vector3 meangradient",
//                                        "float covariance" [ xx xy xz yy yz zz ], "float sigma", "float voidlevel" (at the origin)
//        with "point3 boxmin" "point3 boxmax" (-1 and 1)
//        "string ndf" "beckmann"     the normals of the Gaussian gradient, or "ggx": the heavy-tailed family of section 4.8
//        "spectrum albedo" 1, "spectrum flakek"   the facets, as those of the macrofacet media (macrofacetmedium.cs)
//        "integer majorantgrid" 32   the cells along each axis of the grid of the bounds of the extinction
//
// The statistics of the gradient given a zero of the field (their equation 5) are mu_g = sigma grad(mu / sigma) and
// Sigma_g = (sigma / s)^2 g M^T M (M the map of the space to that of the kernel, g the variance of the gradient of the kernel, s the
// factor of the length scale), taken to render space by the transform of the medium, where the directions are. With an amplitude
// that varies this is exact (the term of its gradient in the covariance of the gradient is the one that the conditioning on a zero
// takes away). With a length scale that varies it is the covariance of the stationary kernel of the length scale of the point: the
// terms of the gradient of the length scale, which depend on how the noise of the shape is blended between its levels, are left
// out, so there the medium is the process only as far as the length scale changes slowly over itself.
//
// The extinction is one-sided, as that of the macrofacet media: it is of the way the light travels (MacrofacetOrientation).
// The bound of a cell of the grid is the occupancy at the lowest mean that the cell can have times a bound of the projected area over
// the directions there (GpMean.LowestIn and SteepestIn: from the Lipschitz constant of the mean, or from the mean itself where it
// knows better); the tracking is null-collision tracking under it, with no step size.

using System;

namespace pbrt
{
    // GpisMedium Definition
    public sealed unsafe class GpisMedium : Medium
    {
        // GpisMedium Public Methods
        // The process of the shape "scgpis"
        public GpisMedium(Transform renderFromMedium, Spectrum albedo, ScGpisModel model, bool heavyTailed, int resolution)
            : this(renderFromMedium, albedo, model.process.mean, model.process.covariance.sigma, model.process.covariance.amplitudeField,
                   model.process.covariance.lengthScaleField, model.process.covariance.multiResolutionBase, UnitCovariance(model.process.covariance), model.boxMin, model.boxMax,
                   heavyTailed, resolution)
        {
        }

        // The statistics themselves: the mean, the deviation sigma amplitude(x) of the field, and the covariance of the gradient given a
        // zero of the field, (sigma amplitude(x) / lengthScale(x))^2 times `unit` (its six entries xx, xy, xz, yy, yz, zz in the space of
        // the medium) where the length scale is constant. A length scale that varies is that of the noise of the shape (ScProcess.Noise):
        // two independent noises whose scales are the powers of `multiResolutionBase` on either side of the length scale of the point,
        // blended with weights of unit sum of squares, and the covariance of its gradient is that of this blend (LevelTerms).
        public GpisMedium(Transform renderFromMedium, Spectrum albedo, GpMean mean, double sigma, ScField amplitude, ScField lengthScale, double multiResolutionBase,
                          double[] unit,
                          Vector3<double> boxMin, Vector3<double> boxMax, bool heavyTailed, int resolution)
        {
            this.renderFromMedium = renderFromMedium;
            this.heavyTailed = heavyTailed;
            this.mean = mean;
            this.sigma = sigma;
            this.amplitude = amplitude;
            this.lengthScale = lengthScale;
            varyingLengthScale = !(lengthScale is ScConstantField);
            logBase = Math.Log(multiResolutionBase);
            albedoSpectrum = new DenselySampledSpectrum(albedo);
            // m^T Sigma m with m the linear part of the map of render space to the space of the medium (the gradient of a function of
            // the render space is m^T times that of the medium's)
            SquareMatrix4 inverse = renderFromMedium.GetInverseMatrix();
            Vector3<double>[] columns = new Vector3<double>[3];
            double frobenius = 0;
            for (int j = 0; j < 3; ++j)
            {
                columns[j] = new Vector3<double>(inverse[0][j], inverse[1][j], inverse[2][j]);
                frobenius += LengthSquared(columns[j]);
            }
            double[,] render = new double[3, 3];
            for (int j = 0; j < 3; ++j)
            {
                Vector3<double> c = columns[j];
                Vector3<double> along = new Vector3<double>(unit[0] * c.x + unit[1] * c.y + unit[2] * c.z, unit[1] * c.x + unit[3] * c.y + unit[4] * c.z,
                                                            unit[2] * c.x + unit[4] * c.y + unit[5] * c.z);
                for (int i = 0; i < 3; ++i)
                {
                    render[i, j] = Dot(columns[i], along);
                }
            }
            xx = (Float)render[0, 0];
            xy = (Float)render[0, 1];
            xz = (Float)render[0, 2];
            yy = (Float)render[1, 1];
            yz = (Float)render[1, 2];
            zz = (Float)render[2, 2];
            gradientFromMedium0 = new Vector3f((Float)inverse[0][0], (Float)inverse[1][0], (Float)inverse[2][0]);
            gradientFromMedium1 = new Vector3f((Float)inverse[0][1], (Float)inverse[1][1], (Float)inverse[2][1]);
            gradientFromMedium2 = new Vector3f((Float)inverse[0][2], (Float)inverse[1][2], (Float)inverse[2][2]);
            bounds = new Bounds3f(new Point3f((Float)boxMin.x, (Float)boxMin.y, (Float)boxMin.z), new Point3f((Float)boxMax.x, (Float)boxMax.y, (Float)boxMax.z));
            // The bound of a cell: the occupancy at the lowest mean of the cell over the smallest deviation, times a bound of the
            // projected area there, which is not above the deviation of the gradient along the direction times phi(0) (1 / sqrt 2 for
            // the heavy tail) plus the mean of the gradient along it. The deviation and the length scale are bounded over the cell.
            double sigmaSlope = sigma * amplitude.Lipschitz();
            double deviationFactor = heavyTailed ? Math.Sqrt(0.5) : Math.Sqrt(0.5 / Math.PI);
            double trace = render[0, 0] + render[1, 1] + render[2, 2];
            // (a length scale that varies: the largest factor of the blend of the two levels over 1 / lengthScale^2, and the largest factor
            // of the term of the gradient of the blend, over the position f of the length scale between the two levels)
            double blendMaximum = 1, slopeMaximum = 0;
            if (varyingLengthScale)
            {
                for (int i = 0; i <= 4096; ++i)
                {
                    double f = i / 4096.0, low, high, lowSlope, highSlope;
                    BlendWeights(f, out low, out high, out lowSlope, out highSlope);
                    blendMaximum = Math.Max(blendMaximum, low * low * Math.Pow(multiResolutionBase, 2 * f) + high * high * Math.Pow(multiResolutionBase, 2 * f - 2));
                    slopeMaximum = Math.Max(slopeMaximum, lowSlope * lowSlope + highSlope * highSlope);
                }
                blendMaximum *= 1 + 1e-6;
                slopeMaximum *= 1 + 1e-6;
            }
            double scaleSlope = varyingLengthScale ? lengthScale.Lipschitz() / logBase : 0;
            majorantGrid = new MajorantGrid(bounds, new Point3i(resolution, resolution, resolution));
            for (int z = 0; z < resolution; ++z)
            {
                for (int y = 0; y < resolution; ++y)
                {
                    for (int x = 0; x < resolution; ++x)
                    {
                        Point3f low = bounds.Lerp(new Point3f((Float)x / resolution, (Float)y / resolution, (Float)z / resolution));
                        Point3f high = bounds.Lerp(new Point3f((Float)(x + 1) / resolution, (Float)(y + 1) / resolution, (Float)(z + 1) / resolution));
                        Vector3<double> lower = new Vector3<double>(low.x, low.y, low.z), upper = new Vector3<double>(high.x, high.y, high.z);
                        double lowestSigma = sigma * amplitude.LowestIn(lower, upper), highestSigma = sigma * amplitude.HighestIn(lower, upper);
                        double lowest = mean.LowestIn(lower, upper), steepest = mean.SteepestIn(lower, upper);
                        double level = lowest >= 0 ? lowest / highestSigma : lowest / lowestSigma;
                        double gradient = steepest;
                        if (sigmaSlope > 0)
                        {
                            // (the mean of the gradient is grad mu - (mu / sigma) grad sigma: the size of mu over the cell from its
                            // value at the centre and its steepest slope)
                            double size = Math.Abs(mean.Value(0.5 * (lower + upper))) + steepest * 0.5 * Length(upper - lower);
                            gradient += size / lowestSigma * sigmaSlope;
                        }
                        double shortest = lengthScale.LowestIn(lower, upper);
                        double variance = trace * blendMaximum / (shortest * shortest) + slopeMaximum * frobenius * (scaleSlope / shortest) * (scaleSlope / shortest);
                        double area = deviationFactor * highestSigma * Math.Sqrt(variance) + gradient * Math.Sqrt(frobenius);
                        majorantGrid.Set(x, y, z, (Float)(Ratio(level) / lowestSigma * area * (1 + 1e-4)));
                    }
                }
            }
        }

        // g M^T M: the covariance of the gradient of a stationary kernel of unit deviation and unit length scale factor
        private static double[] UnitCovariance(ScCovariance covariance)
        {
            double g = covariance.kernel.GradientVariance();
            Vector3<double> x = g * covariance.worldToKernel.MultiplyTranspose(covariance.worldToKernel.Multiply(new Vector3<double>(1, 0, 0)));
            Vector3<double> y = g * covariance.worldToKernel.MultiplyTranspose(covariance.worldToKernel.Multiply(new Vector3<double>(0, 1, 0)));
            Vector3<double> z = g * covariance.worldToKernel.MultiplyTranspose(covariance.worldToKernel.Multiply(new Vector3<double>(0, 0, 1)));
            return new double[] { x.x, x.y, x.z, y.y, y.z, z.z };
        }

        public static GpisMedium Create(ParameterDictionary parameters, Transform renderFromMedium, FileLoc loc)
        {
            string ndf = parameters.GetOneString("ndf", "beckmann");
            if (ndf != "beckmann" && ndf != "ggx")
            {
                pbrt.ErrorExit(loc, "\"gpis\" medium: \"ndf\" is \"beckmann\" or \"ggx\".");
            }
            int resolution = parameters.GetOneInt("majorantgrid", 32);
            if (resolution < 1)
            {
                pbrt.ErrorExit(loc, "\"gpis\" medium: \"majorantgrid\" is at least 1.");
            }
            Spectrum albedo = parameters.GetOneSpectrum("albedo", null, SpectrumType.Albedo);
            if (albedo == null)
            {
                albedo = new ConstantSpectrum(1f);
            }
            string statistics = parameters.GetOneString("statistics", "process");
            if (statistics == "process")
            {
                ScGpisModel model = ScGpis.CreateModel(parameters, loc, true);
                if (model == null)
                {
                    return null;
                }
                double variance = model.process.covariance.kernel.GradientVariance();
                if (double.IsNaN(variance) || double.IsInfinity(variance))
                {
                    pbrt.ErrorExit(loc, "\"gpis\" medium: the kernel has a gradient of finite variance (\"se\", \"matern25\", the Gabor kernels).");
                }
                return new GpisMedium(renderFromMedium, albedo, model, ndf == "ggx", resolution);
            }
            if (statistics != "sggx" && statistics != "explicit")
            {
                pbrt.ErrorExit(loc, "\"gpis\" medium: \"statistics\" is \"process\", \"sggx\" or \"explicit\".");
            }
            Point3f low = parameters.GetOnePoint3f("boxmin", new Point3f(-1, -1, -1)), high = parameters.GetOnePoint3f("boxmax", new Point3f(1, 1, 1));
            Vector3<double> boxMin = new Vector3<double>(low.x, low.y, low.z), boxMax = new Vector3<double>(high.x, high.y, high.z);
            double level = parameters.GetOneFloat("voidlevel", 1f);
            Float[] entries = parameters.GetFloatArray(statistics == "sggx" ? "sggx" : "covariance").ToArray();
            if (entries.Length != 6)
            {
                pbrt.ErrorExit(loc, "\"gpis\" medium: the matrix has the six entries xx xy xz yy yz zz.");
            }
            if (statistics == "sggx")
            {
                double density = parameters.GetOneFloat("density", 1f);
                if (!(density > 0))
                {
                    pbrt.ErrorExit(loc, "\"gpis\" medium: \"density\" is positive.");
                }
                return Sggx(renderFromMedium, albedo, entries, density, level, boxMin, boxMax, ndf == "ggx", resolution);
            }
            double sigma = parameters.GetOneFloat("sigma", 0.05f);
            if (!(sigma > 0))
            {
                pbrt.ErrorExit(loc, "\"gpis\" medium: \"sigma\" is positive.");
            }
            Vector3f c = parameters.GetOneVector3f("meangradient", new Vector3f(0, 0, 0));
            return Explicit(renderFromMedium, albedo, new Vector3<double>(c.x, c.y, c.z), entries, sigma, level, boxMin, boxMax, ndf == "ggx", resolution);
        }

        // Section 8.2: an SGGX medium of the density rho and the shape S (its six entries). Sigma = 2 pi S, no mean of the gradient, and
        // the deviation that gives the density at the void level that was chosen (equation 58)
        public static GpisMedium Sggx(Transform renderFromMedium, Spectrum albedo, Float[] shape, double density, double level, Vector3<double> boxMin,
                                      Vector3<double> boxMax, bool heavyTailed, int resolution)
        {
            double sigma = Ratio(level) / density;
            double[] unit = new double[6];
            for (int i = 0; i < 6; ++i)
            {
                unit[i] = 2 * Math.PI * shape[i] / (sigma * sigma);
            }
            return new GpisMedium(renderFromMedium, albedo, new GpConstantMean(sigma * level), sigma, new ScConstantField(1), new ScConstantField(1), 2.5, unit, boxMin,
                                  boxMax, heavyTailed, resolution);
        }

        // Section 8.3: the normals of a given mean c and covariance of the gradient, everywhere. The mean of the field is linear,
        // sigma v + c . x (v the void level at the origin of the medium). The field over |c| is the same surface (a positive factor of
        // the field changes nothing of it), with a mean of unit slope.
        public static GpisMedium Explicit(Transform renderFromMedium, Spectrum albedo, Vector3<double> c, Float[] covariance, double sigma, double level,
                                          Vector3<double> boxMin, Vector3<double> boxMax, bool heavyTailed, int resolution)
        {
            double[] unit = new double[6];
            for (int i = 0; i < 6; ++i)
            {
                unit[i] = covariance[i] / (sigma * sigma);
            }
            double slope = Length(c);
            GpMean mean;
            if (slope > 0)
            {
                mean = new GpLinearMean(c / slope, sigma * level / slope);
                sigma /= slope;
            }
            else
            {
                mean = new GpConstantMean(sigma * level);
            }
            return new GpisMedium(renderFromMedium, albedo, mean, sigma, new ScConstantField(1), new ScConstantField(1), 2.5, unit, boxMin, boxMax, heavyTailed, resolution);
        }

        // "spectrum flakek" (polarisation only): the extinction coefficient of the conductor that the facets are mirrors of
        public void SetFlakeK(Spectrum flakeK)
        {
            flakeKSpectrum = flakeK != null ? new DenselySampledSpectrum(flakeK) : null;
        }

        // The statistics of the process at a point of render space: the occupancy phi(mu / sigma) / (sigma Phi(mu / sigma)) and the
        // distribution of the normals, of the mean sigma grad(mu / sigma) and the covariance of the gradient given a zero of the field
        // (their equation 5)
        public void Statistics(Point3f p, out Float occupancy, out FullSphereNormalDistribution distribution)
        {
            Point3f pMedium = renderFromMedium.ApplyInverse(p);
            Vector3<double> position = new Vector3<double>(pMedium.x, pMedium.y, pMedium.z);
            double deviation = sigma * amplitude.At(position);
            double fieldMean = mean.Value(position);
            occupancy = (Float)(Ratio(fieldMean / deviation) / deviation);
            Vector3<double> gradient = mean.Gradient(position) - (fieldMean / deviation * sigma) * amplitude.Gradient(position);
            Vector3f g = new Vector3f((Float)gradient.x, (Float)gradient.y, (Float)gradient.z);
            Vector3f meanGradient = new Vector3f(pbrt.Dot(gradientFromMedium0, g), pbrt.Dot(gradientFromMedium1, g), pbrt.Dot(gradientFromMedium2, g));
            Float k, slope;
            Vector3f e;
            LevelTerms(position, deviation, out k, out slope, out e);
            Float cxx = k * xx + slope * e.x * e.x, cxy = k * xy + slope * e.x * e.y, cxz = k * xz + slope * e.x * e.z;
            Float cyy = k * yy + slope * e.y * e.y, cyz = k * yz + slope * e.y * e.z, czz = k * zz + slope * e.z * e.z;
            if (heavyTailed)
            {
                distribution = new FullSphereGGXDistribution(meanGradient, cxx, cxy, cxz, cyy, cyz, czz);
            }
            else
            {
                distribution = new FullSphereBeckmannDistribution(meanGradient, cxx, cxy, cxz, cyy, cyz, czz);
            }
        }

        // The covariance of the gradient of the field at the position is k times that of the unit kernel plus slope e e^T (render space).
        // A constant length scale: k = (deviation / lengthScale)^2 and no second term. A length scale that varies: the noise is
        // low(f) n0(x / s0) + high(f) n1(x / s1), s0 <= lengthScale(x) < s1 = base s0 and f = log_base(lengthScale(x) / s0), with
        // low^2 + high^2 = 1, so its value has unit variance and no correlation with its gradient, whose covariance is
        // (low^2 / s0^2 + high^2 / s1^2) times the unit one plus (low'^2 + high'^2) grad f grad f^T.
        public void LevelTerms(Vector3<double> position, double deviation, out Float k, out Float slope, out Vector3f e)
        {
            double local = lengthScale.At(position);
            if (!varyingLengthScale)
            {
                k = (Float)(deviation * deviation / (local * local));
                slope = 0;
                e = new Vector3f(0, 0, 0);
                return;
            }
            double level = Math.Log(local) / logBase;
            double floor = Math.Floor(level);
            double low, high, lowSlope, highSlope;
            BlendWeights(level - floor, out low, out high, out lowSlope, out highSlope);
            double scaleLow = Math.Exp(floor * logBase), scaleHigh = Math.Exp((floor + 1) * logBase);
            k = (Float)(deviation * deviation * (low * low / (scaleLow * scaleLow) + high * high / (scaleHigh * scaleHigh)));
            slope = (Float)(deviation * deviation * (lowSlope * lowSlope + highSlope * highSlope));
            Vector3<double> fGradient = lengthScale.Gradient(position) / (local * logBase);
            Vector3f g = new Vector3f((Float)fGradient.x, (Float)fGradient.y, (Float)fGradient.z);
            e = new Vector3f(pbrt.Dot(gradientFromMedium0, g), pbrt.Dot(gradientFromMedium1, g), pbrt.Dot(gradientFromMedium2, g));
        }

        // The weights of the two levels at the position f between them, (1 - f) / N and f / N with N^2 = 1 - 2 f + 2 f^2, and their
        // derivatives in f (as ScProcess.Noise has them)
        private static void BlendWeights(double f, out double low, out double high, out double lowSlope, out double highSlope)
        {
            double norm = Math.Sqrt(1 - 2 * f + 2 * f * f);
            low = (1 - f) / norm;
            high = f / norm;
            lowSlope = -1 / norm - (1 - f) * (2 * f - 1) / (norm * norm * norm);
            highSlope = 1 / norm - f * (2 * f - 1) / (norm * norm * norm);
        }

        public override bool IsEmissive() { return false; }

        public override MediumProperties SamplePoint(Point3f p, SampledWavelengths lambda)
        {
            throw new InvalidOperationException(Undirected);
        }

        public override MediumProperties SamplePoint(Point3f p, SampledWavelengths lambda, Float time)
        {
            throw new InvalidOperationException(Undirected);
        }

        // sigma_t = occupancy a(w), sigma_s = sigma_t, the phase function of the reflection by the facets. The direction that the
        // projected area is taken for is that of the photon (MacrofacetOrientation).
        public override MediumProperties SamplePoint(Point3f p, Vector3f w, SampledWavelengths lambda, Float time)
        {
            Float occupancy;
            FullSphereNormalDistribution distribution;
            Statistics(p, out occupancy, out distribution);
            Float length2 = pbrt.LengthSquared(w);
            Float area = length2 > 0 ? distribution.ProjectedArea(MacrofacetOrientation.PhotonDirection(w / std.sqrt(length2))) : 0;
            MediumProperties properties = new MediumProperties();
            properties.sigma_s = new SampledSpectrum(occupancy * area);
            properties.sigma_a = new SampledSpectrum(0f);
            properties.Le = new SampledSpectrum(0f);
            properties.phase = new SpecularPhaseFunction(albedoSpectrum.Sample(lambda), distribution, new Frame(), MacrofacetOrientation.PhotonAlongRay,
                                                         flakeKSpectrum != null ? flakeKSpectrum.Sample(lambda) : new SampledSpectrum(SpecularPhaseFunction.PerfectMirrorK));
            return properties;
        }

        public override SampledSpectrum ControlExtinction(SampledWavelengths lambda)
        {
            // (no control: the extinction depends on the direction)
            return new SampledSpectrum(0f);
        }

        public override RayMajorantIterator SampleRay(Ray ray, Float raytMax, SampledWavelengths lambda)
        {
            ray = renderFromMedium.ApplyInverse(ray, &raytMax);
            Float tMin, tMax;
            if (!bounds.IntersectP(ray.o, ray.d, raytMax, &tMin, &tMax))
            {
                return new DDAMajorantIterator();
            }
            return new DDAMajorantIterator(ray, tMin, tMax, majorantGrid, new SampledSpectrum(1f));
        }

        public override string ToString()
        {
            return pbrt.StringPrintf("[ GpisMedium sigma: %f ndf: %s bounds: %s ]", (Float)sigma, heavyTailed ? "ggx" : "beckmann", bounds);
        }

        // GpisMedium Private Methods
        // phi(x) / Phi(x): it falls as x rises, and grows as -x far below 0
        private static double Ratio(double x)
        {
            if (x < -30)
            {
                // (Phi(x) is phi(x) / -x (1 - 1 / x^2 + ...) there)
                return -x - 1 / x;
            }
            return Math.Exp(-0.5 * x * x) / Math.Sqrt(2 * Math.PI) / (0.5 * pbrt.Erfc(-x / Math.Sqrt(2.0)));
        }

        // GpisMedium Private Members
        private const string Undirected =
            "A \"gpis\" medium was asked for its properties at a point without the direction of travel (Medium.SamplePoint(p, w, lambda, time) " +
            "has it): the technique that asked does not carry media whose extinction depends on the direction yet.";

        private Transform renderFromMedium;
        private GpMean mean;
        private ScField amplitude, lengthScale;
        private bool heavyTailed;
        private double sigma;
        // (the covariance of the gradient in render space, for a unit deviation and a unit factor of the length scale)
        private Float xx, xy, xz, yy, yz, zz;
        private bool varyingLengthScale;
        private double logBase;
        private Vector3f gradientFromMedium0, gradientFromMedium1, gradientFromMedium2;
        private Bounds3f bounds;
        private MajorantGrid majorantGrid;
        private DenselySampledSpectrum albedoSpectrum;
        private DenselySampledSpectrum flakeKSpectrum;
    }
}
