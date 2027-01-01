// (not in pbrt-v4) Tests of gpismedium.cs: the extinction against the rate at which a ray that starts in empty space first meets the
// surfaces of the process, and the grid of its bounds.

using System;
using testing;

namespace pbrt
{
    public static unsafe class GpisMediumTests
    {
        private static ScGpisModel Model(ScKernel kernel, GpMean mean, Float sigma)
        {
            ScGpisModel model = new ScGpisModel();
            model.lengthScale = 0.28;
            model.boxMin = new Vector3<double>(-1.5, -1.5, -1.5);
            model.boxMax = new Vector3<double>(1.5, 1.5, 1.5);
            ScCovariance covariance = new ScCovariance(kernel, sigma, ScMatrix3.Diagonal(5, 4, 6), kernel is ScSquaredExponentialKernel ? 4 : 3);
            model.process = new ScProcess(mean, covariance, 8, ScWeights.Bernoulli);
            return model;
        }

        // The local-conditioning approximation keeps the rate of the first crossing of a ray that starts in empty space: 1 - T(L) over L
        // for a short L, with T by the estimator of the transmittance of the Gaussian process itself (directtransmittance.cs)
        [TEST("GpisMedium", "InitialCrossingRate")]
        public static void InitialCrossingRate()
        {
            Float sigma = 0.06f;
            foreach (bool matern in new bool[] { false, true })
            {
                ScKernel kernel = matern ? new ScMaternKernel(2.5, 1.0) : new ScSquaredExponentialKernel();
                foreach (double level in new double[] { 0.0, 0.05, 0.12 })
                {
                    ScGpisModel model = Model(kernel, new GpConstantMean(level), sigma);
                    GpisMedium medium = new GpisMedium(new Transform(), new ConstantSpectrum(1f), model, false, 4);
                    Vector3f[] directions = new Vector3f[] { new Vector3f(1, 0, 0), pbrt.Normalize(new Vector3f(0.3f, 0.5f, 1f)) };
                    foreach (Vector3f direction in directions)
                    {
                        Float occupancy;
                        FullSphereNormalDistribution distribution;
                        medium.Statistics(new Point3f(0.1f, 0.2f, -0.1f), out occupancy, out distribution);
                        double extinction = occupancy * distribution.ProjectedArea(-direction);
                        Vector3<double> d = new Vector3<double>(direction.x, direction.y, direction.z);
                        DirectTransmittanceKernel kind;
                        double rate;
                        ScDirectShadow.Kernel(model.process, new Vector3<double>(0, 0, 0), d, out kind, out rate);
                        DirectTransmittanceRayField field = new DirectTransmittanceRayField();
                        field.kernel = kind;
                        field.length = 0.04;
                        field.mean = (double t) => level / sigma;
                        DirectTransmittanceRandom rng = new DirectTransmittanceRandom(11);
                        double sum = 0, sumSquared = 0;
                        int samples = 40000;
                        for (int i = 0; i < samples; ++i)
                        {
                            double stopped = 1 - DirectTransmittance.FreeSpace(field, ref rng);
                            sum += stopped;
                            sumSquared += stopped * stopped;
                        }
                        double length = field.length / rate;
                        double measured = sum / samples / length;
                        double error = Math.Sqrt(Math.Max(sumSquared / samples - sum / samples * (sum / samples), 0) / samples) / length;
                        Console.WriteLine("MEASURE {0} mean {1} sigma, direction {2}: extinction {3:F4}, first crossings of the process {4:F4} +- {5:F4}",
                                          matern ? "matern25" : "se", level / sigma, direction, extinction, measured, error);
                        // (over a length that is not 0 the rate of the process is a little below its rate at the start)
                        EXPECT_LT(Math.Abs(measured - extinction), 0.05 * extinction + 4 * error);
                    }
                }
            }
        }

        // The extinction is below the bound of its cell of the grid, and the ray of the medium has the bound along it
        [TEST("GpisMedium", "Majorant")]
        public static void Majorant()
        {
            foreach (bool heavyTailed in new bool[] { false, true })
            {
                ScGpisModel model = Model(new ScSquaredExponentialKernel(), new GpSphereMean(new Vector3<double>(0, 0, 0), 0.8), 0.07f);
                Transform renderFromMedium = pbrt.Translate(new Vector3f(0.3f, -0.2f, 0.1f)) * pbrt.Scale(1.3f, 0.8f, 1.1f) * pbrt.RotateZ(25);
                GpisMedium medium = new GpisMedium(renderFromMedium, new ConstantSpectrum(1f), model, heavyTailed, 24);
                RNG rng = new RNG(3);
                SampledWavelengths lambda = SampledWavelengths.SampleUniform(0.5f);
                int violations = 0, checkedPoints = 0;
                double tightest = 0;
                for (int trial = 0; trial < 4000; ++trial)
                {
                    Point3f origin = new Point3f(-3 + 6 * rng.Uniform<Float>(), -3 + 6 * rng.Uniform<Float>(), -3 + 6 * rng.Uniform<Float>());
                    Vector3f direction = pbrt.SampleUniformSphere(new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()));
                    Ray ray = new Ray(origin, direction);
                    RayMajorantIterator iterator = medium.SampleRay(ray, 6, lambda);
                    while (true)
                    {
                        pstd.optional<RayMajorantSegment> segment = iterator.Next();
                        if (!(bool)segment)
                        {
                            break;
                        }
                        for (int k = 0; k < 4; ++k)
                        {
                            Float t = pbrt.Lerp(rng.Uniform<Float>(), segment.value().tMin, segment.value().tMax);
                            MediumProperties properties = medium.SamplePoint(ray.Apply(t), direction, lambda, 0);
                            ++checkedPoints;
                            double extinction = properties.sigma_s[0], bound = segment.value().sigma_maj[0];
                            if (double.IsNaN(extinction) || extinction > 1.0001 * bound)
                            {
                                ++violations;
                            }
                            if (bound > 0)
                            {
                                tightest = Math.Max(tightest, extinction / bound);
                            }
                        }
                    }
                }
                Console.WriteLine("MEASURE {0}: {1} points, extinction over its bound at most {2:F3}, above it {3}", heavyTailed ? "ggx" : "beckmann", checkedPoints,
                                  tightest, violations);
                EXPECT_EQ(0, violations);
                EXPECT_GT(checkedPoints, 10000);
            }
        }

        // The process of a grid of extinctions (gpisinverse.cs) has those extinctions where the grid does not change, in every direction
        [TEST("GpisMedium", "InverseOfADensity")]
        public static void InverseOfADensity()
        {
            Float sigma = 0.05f;
            double worst = 0;
            foreach (Float extinction in new Float[] { 0.01f, 0.5f, 4f, 60f })
            {
                foreach (double lengthScale in new double[] { 0.3, 0.03 })
                {
                    ScSquaredExponentialKernel kernel = new ScSquaredExponentialKernel();
                    double stretch = Math.Sqrt(2.0) / lengthScale;
                    ScCovariance covariance = new ScCovariance(kernel, sigma, ScMatrix3.Diagonal(stretch, stretch, stretch), 4);
                    Float[] density = new Float[27];
                    for (int i = 0; i < density.Length; ++i)
                    {
                        density[i] = extinction;
                    }
                    GpDensityMean mean = new GpDensityMean(density, 3, 3, 3, new Vector3<double>(-1, -1, -1), new Vector3<double>(1, 1, 1), 1, sigma,
                                                           Math.Sqrt(kernel.GradientVariance()) * stretch);
                    ScGpisModel model = new ScGpisModel();
                    model.lengthScale = lengthScale;
                    model.boxMin = new Vector3<double>(-1, -1, -1);
                    model.boxMax = new Vector3<double>(1, 1, 1);
                    model.process = new ScProcess(mean, covariance, 8, ScWeights.Bernoulli);
                    GpisMedium medium = new GpisMedium(new Transform(), new ConstantSpectrum(1f), model, false, 4);
                    Float occupancy;
                    FullSphereNormalDistribution distribution;
                    medium.Statistics(new Point3f(0.1f, -0.05f, 0.2f), out occupancy, out distribution);
                    foreach (Vector3f direction in new Vector3f[] { new Vector3f(0, 0, 1), pbrt.Normalize(new Vector3f(1, -2, 0.5f)) })
                    {
                        double found = occupancy * distribution.ProjectedArea(direction);
                        worst = Math.Max(worst, Math.Abs(found - extinction) / extinction);
                    }
                }
            }
            // The bounds that the mean of a grid gives of itself over a box: random grids, random boxes, random points in them
            RNG rng = new RNG(41);
            int below = 0, steeper = 0;
            for (int trial = 0; trial < 200; ++trial)
            {
                Float[] values = new Float[5 * 4 * 6];
                for (int i = 0; i < values.Length; ++i)
                {
                    values[i] = rng.Uniform<Float>() < 0.3f ? 0 : 20 * rng.Uniform<Float>();
                }
                GpDensityMean random = new GpDensityMean(values, 5, 4, 6, new Vector3<double>(-1, -1, -1), new Vector3<double>(1, 1, 1), 1, sigma, 5);
                Vector3<double> a = new Vector3<double>(-1.3 + 2.6 * rng.Uniform<Float>(), -1.3 + 2.6 * rng.Uniform<Float>(), -1.3 + 2.6 * rng.Uniform<Float>());
                Vector3<double> extent = new Vector3<double>(0.5 * rng.Uniform<Float>(), 0.5 * rng.Uniform<Float>(), 0.5 * rng.Uniform<Float>());
                double lowest = random.LowestIn(a, a + extent), steepest = random.SteepestIn(a, a + extent);
                for (int k = 0; k < 50; ++k)
                {
                    Vector3<double> p = a + new Vector3<double>(extent.x * rng.Uniform<Float>(), extent.y * rng.Uniform<Float>(), extent.z * rng.Uniform<Float>());
                    if (random.Value(p) < lowest - 1e-9)
                    {
                        ++below;
                    }
                    if (Length(random.Gradient(p)) > steepest * (1 + 1e-9) + 1e-9)
                    {
                        ++steeper;
                    }
                }
            }
            Console.WriteLine("MEASURE the mean of a random grid: below its lowest of a box {0}, steeper than its steepest {1}, of 10000 points", below, steeper);
            EXPECT_EQ(0, below);
            EXPECT_EQ(0, steeper);
            Console.WriteLine("MEASURE the extinction of the process of a uniform grid against the grid: worst relative difference {0:E2}", worst);
            EXPECT_LT(worst, 1e-4);
            // (the level of an extinction and back)
            EXPECT_LT(Math.Abs(GpDensityMean.VoidLevel(0.3989422804014327 / 0.5)), 1e-9);
        }
    }
}
