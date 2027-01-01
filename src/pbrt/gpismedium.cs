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
//        "vector3 aniso", "string mean" with its parameters, "point3 boxmin" "point3 boxmax". The kernel is stationary: the
//        fields of the length scale and of the amplitude of the shape are not taken.
//        "string ndf" "beckmann"     the normals of the Gaussian gradient, or "ggx": the heavy-tailed family of section 4.8
//        "spectrum albedo" 1, "spectrum flakek"   the facets, as those of the macrofacet media (macrofacetmedium.cs)
//        "integer majorantgrid" 32   the cells along each axis of the grid of the bounds of the extinction
//
// The statistics of the gradient given a zero of the field are mu_g = grad mu and Sigma_g = sigma^2 g M^T M for a stationary kernel
// (M the map of the space to that of the kernel, g the variance of the gradient of the kernel), taken to render space by the
// transform of the medium, where the directions are.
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
        public GpisMedium(Transform renderFromMedium, Spectrum albedo, ScGpisModel model, bool heavyTailed, int resolution)
        {
            this.renderFromMedium = renderFromMedium;
            this.heavyTailed = heavyTailed;
            albedoSpectrum = new DenselySampledSpectrum(albedo);
            mean = model.process.mean;
            ScCovariance covariance = model.process.covariance;
            Vector3<double> centre = 0.5 * (model.boxMin + model.boxMax);
            sigma = (Float)covariance.AmplitudeAt(centre);
            // Sigma_g = sigma^2 g M^T M in the space of the medium, then m^T Sigma_g m with m the linear part of the map of render space
            // to the space of the medium (the gradient of a function of the render space is m^T times that of the medium's)
            ScMatrix3 map = covariance.worldToKernel.Scaled(1 / covariance.lengthScaleField.At(centre));
            double scale = (double)sigma * sigma * covariance.kernel.GradientVariance();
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
                Vector3<double> along = scale * map.MultiplyTranspose(map.Multiply(columns[j]));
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
            // The bound of a cell: the occupancy at the lowest mean of the cell, times a bound of the projected area there, which is not
            // above the deviation of the gradient along the direction times phi(0) (1 / sqrt 2 for the heavy tail) plus its mean along it
            Float deviationBound = std.sqrt(xx + yy + zz) * (heavyTailed ? std.sqrt(0.5f) : std.sqrt(Inv2Pi));
            bounds = new Bounds3f(new Point3f((Float)model.boxMin.x, (Float)model.boxMin.y, (Float)model.boxMin.z),
                                  new Point3f((Float)model.boxMax.x, (Float)model.boxMax.y, (Float)model.boxMax.z));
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
                        Float area = deviationBound + (Float)(mean.SteepestIn(lower, upper) * Math.Sqrt(frobenius));
                        majorantGrid.Set(x, y, z, Occupancy(mean.LowestIn(lower, upper)) * area * (1 + 1e-4f));
                    }
                }
            }
        }

        public static GpisMedium Create(ParameterDictionary parameters, Transform renderFromMedium, FileLoc loc)
        {
            ScGpisModel model = ScGpis.CreateModel(parameters, loc, true);
            if (model == null)
            {
                return null;
            }
            ScCovariance covariance = model.process.covariance;
            double variance = covariance.kernel.GradientVariance();
            if (!covariance.IsStationary || double.IsNaN(variance) || double.IsInfinity(variance))
            {
                pbrt.ErrorExit(loc, "\"gpis\" medium: the kernel is stationary with a gradient of finite variance (\"se\", \"matern25\", the Gabor kernels).");
            }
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
            return new GpisMedium(renderFromMedium, albedo, model, ndf == "ggx", resolution);
        }

        // "spectrum flakek" (polarisation only): the extinction coefficient of the conductor that the facets are mirrors of
        public void SetFlakeK(Spectrum flakeK)
        {
            flakeKSpectrum = flakeK != null ? new DenselySampledSpectrum(flakeK) : null;
        }

        // The statistics of the process at a point of render space: the occupancy phi(mu / sigma) / (sigma Phi(mu / sigma)) and the
        // distribution of the normals
        public void Statistics(Point3f p, out Float occupancy, out FullSphereNormalDistribution distribution)
        {
            Point3f pMedium = renderFromMedium.ApplyInverse(p);
            Vector3<double> position = new Vector3<double>(pMedium.x, pMedium.y, pMedium.z);
            occupancy = Occupancy(mean.Value(position));
            Vector3<double> gradient = mean.Gradient(position);
            Vector3f g = new Vector3f((Float)gradient.x, (Float)gradient.y, (Float)gradient.z);
            Vector3f meanGradient = new Vector3f(pbrt.Dot(gradientFromMedium0, g), pbrt.Dot(gradientFromMedium1, g), pbrt.Dot(gradientFromMedium2, g));
            if (heavyTailed)
            {
                distribution = new FullSphereGGXDistribution(meanGradient, xx, xy, xz, yy, yz, zz);
            }
            else
            {
                distribution = new FullSphereBeckmannDistribution(meanGradient, xx, xy, xz, yy, yz, zz);
            }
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
            return pbrt.StringPrintf("[ GpisMedium sigma: %f ndf: %s bounds: %s ]", sigma, heavyTailed ? "ggx" : "beckmann", bounds);
        }

        // GpisMedium Private Methods
        // phi(x) / (sigma Phi(x)) for x = mu / sigma: it falls as the mean rises, and grows as -x / sigma inside of the solid
        private Float Occupancy(double fieldMean)
        {
            double x = fieldMean / sigma;
            if (x < -30)
            {
                // (Phi(x) is phi(x) / -x (1 - 1 / x^2 + ...) there)
                return (Float)((-x - 1 / x) / sigma);
            }
            return (Float)(Math.Exp(-0.5 * x * x) / Math.Sqrt(2 * Math.PI) / (0.5 * pbrt.Erfc(-x / Math.Sqrt(2.0))) / sigma);
        }

        // GpisMedium Private Members
        private const string Undirected =
            "A \"gpis\" medium was asked for its properties at a point without the direction of travel (Medium.SamplePoint(p, w, lambda, time) " +
            "has it): the technique that asked does not carry media whose extinction depends on the direction yet.";

        private Transform renderFromMedium;
        private GpMean mean;
        private bool heavyTailed;
        private Float sigma, xx, xy, xz, yy, yz, zz;
        private Vector3f gradientFromMedium0, gradientFromMedium1, gradientFromMedium2;
        private Bounds3f bounds;
        private MajorantGrid majorantGrid;
        private DenselySampledSpectrum albedoSpectrum;
        private DenselySampledSpectrum flakeKSpectrum;
    }
}
