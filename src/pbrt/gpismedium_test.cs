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

        // A mean over a field: the process of the mean mu and the amplitude a is the surface of the process of the mean mu / a and the
        // amplitude 1 (a positive factor of the field changes nothing of its zeros)
        private sealed class DividedMean : GpMean
        {
            public DividedMean(GpMean mean, ScField field)
            {
                this.mean = mean;
                this.field = field;
            }

            public override double Value(Vector3<double> p)
            {
                return mean.Value(p) / field.At(p);
            }

            public override Vector3<double> Gradient(Vector3<double> p)
            {
                double a = field.At(p);
                return mean.Gradient(p) / a - (mean.Value(p) / (a * a)) * field.Gradient(p);
            }

            public override double Lipschitz()
            {
                return mean.Lipschitz() / field.Minimum() + 2 * field.Lipschitz() / (field.Minimum() * field.Minimum());
            }

            private readonly GpMean mean;
            private readonly ScField field;
        }

        private static double[] Unit()
        {
            return new double[] { 9, 1, -0.5, 6, 0.8, 12 };
        }

        // The statistics that are given: an SGGX medium has its density times the projected area of its flakes, the normals of a mean
        // and a covariance are those normals, and an amplitude that varies is the process that it is a factor of
        [TEST("GpisMedium", "GivenStatistics")]
        public static void GivenStatistics()
        {
            Vector3<double> boxMin = new Vector3<double>(-1, -1, -1), boxMax = new Vector3<double>(1, 1, 1);
            Vector3f[] directions = new Vector3f[] { new Vector3f(0, 0, 1), pbrt.Normalize(new Vector3f(1, -2, 0.5f)), pbrt.Normalize(new Vector3f(-0.3f, 0.2f, -1)) };
            // SGGX
            Float[] shape = new Float[] { 0.5f, 0.1f, -0.05f, 0.3f, 0.08f, 0.2f };
            double worstSggx = 0;
            foreach (double level in new double[] { -0.5, 1.0, 2.5 })
            {
                GpisMedium sggx = GpisMedium.Sggx(new Transform(), new ConstantSpectrum(1f), shape, 3.0, level, boxMin, boxMax, false, 2);
                Float occupancy;
                FullSphereNormalDistribution distribution;
                sggx.Statistics(new Point3f(0.2f, 0.1f, -0.3f), out occupancy, out distribution);
                foreach (Vector3f w in directions)
                {
                    double area = Math.Sqrt(shape[0] * w.x * w.x + shape[3] * w.y * w.y + shape[5] * w.z * w.z + 2 * (shape[1] * w.x * w.y + shape[2] * w.x * w.z + shape[4] * w.y * w.z));
                    worstSggx = Math.Max(worstSggx, Math.Abs(occupancy * distribution.ProjectedArea(w) - 3.0 * area) / (3.0 * area));
                }
            }
            // The normals of a mean and a covariance
            Float[] covariance = new Float[] { 0.4f, 0.05f, 0.02f, 0.3f, -0.04f, 0.1f };
            Vector3<double> c = new Vector3<double>(0.3, -0.2, 1.7);
            GpisMedium given = GpisMedium.Explicit(new Transform(), new ConstantSpectrum(1f), c, covariance, 0.2, 0.7, boxMin, boxMax, false, 2);
            FullSphereBeckmannDistribution asked = new FullSphereBeckmannDistribution(new Vector3f((Float)c.x, (Float)c.y, (Float)c.z), covariance[0], covariance[1],
                                                                                    covariance[2], covariance[3], covariance[4], covariance[5]);
            double worstNormals = 0, worstExtinction = 0;
            {
                Float occupancy;
                FullSphereNormalDistribution distribution;
                given.Statistics(new Point3f(0, 0, 0), out occupancy, out distribution);
                double ratio = Math.Exp(-0.5 * 0.7 * 0.7) / Math.Sqrt(2 * Math.PI) / (0.5 * pbrt.Erfc(-0.7 / Math.Sqrt(2.0)));
                foreach (Vector3f w in directions)
                {
                    foreach (Vector3f n in directions)
                    {
                        if (pbrt.Dot(w, n) > 0)
                        {
                            worstNormals = Math.Max(worstNormals, Math.Abs(distribution.VisibleD(w, n) - asked.VisibleD(w, n)) / Math.Max(asked.VisibleD(w, n), 1e-3f));
                        }
                    }
                    double expected = ratio / 0.2 * asked.ProjectedArea(w);
                    worstExtinction = Math.Max(worstExtinction, Math.Abs(occupancy * distribution.ProjectedArea(w) - expected) / expected);
                }
            }
            // An amplitude that varies against the mean divided by it
            ScRampField ramp = new ScRampField(0.6, 1.8, new Vector3<double>(-1, -0.5, 0), new Vector3<double>(1, 0.4, 0.2), 2.0);
            GpMean sphere = new GpSphereMean(new Vector3<double>(0, 0, 0), 0.6);
            GpisMedium varying = new GpisMedium(new Transform(), new ConstantSpectrum(1f), sphere, 0.07, ramp, new ScConstantField(1), 2.5, Unit(), boxMin, boxMax, false, 8);
            GpisMedium divided = new GpisMedium(new Transform(), new ConstantSpectrum(1f), new DividedMean(sphere, ramp), 0.07, new ScConstantField(1),
                                                new ScConstantField(1), 2.5, Unit(), boxMin, boxMax, false, 8);
            RNG rng = new RNG(8);
            double worstAmplitude = 0, worstAmplitudeNormals = 0;
            for (int i = 0; i < 400; ++i)
            {
                // (points near the surface, where the extinction is not 0)
                Vector3f onSphere = pbrt.SampleUniformSphere(new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()));
                Point3f p = (Point3f)((0.5f + 0.25f * rng.Uniform<Float>()) * onSphere);
                Vector3f w = pbrt.SampleUniformSphere(new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()));
                Vector3f n = pbrt.SampleUniformSphere(new Point2f(rng.Uniform<Float>(), rng.Uniform<Float>()));
                Float occupancyA, occupancyB;
                FullSphereNormalDistribution a, b;
                varying.Statistics(p, out occupancyA, out a);
                divided.Statistics(p, out occupancyB, out b);
                double first = occupancyA * a.ProjectedArea(w), second = occupancyB * b.ProjectedArea(w);
                worstAmplitude = Math.Max(worstAmplitude, Math.Abs(first - second) / Math.Max(second, 1e-3));
                if (pbrt.Dot(w, n) > 0)
                {
                    worstAmplitudeNormals = Math.Max(worstAmplitudeNormals, Math.Abs(a.VisibleD(w, n) - b.VisibleD(w, n)) / Math.Max(b.VisibleD(w, n), 1e-2f));
                }
            }
            Console.WriteLine("MEASURE given statistics: SGGX extinction {0:E2}; explicit normals {1:E2}, extinction {2:E2}; an amplitude against the divided mean, " +
                              "extinction {3:E2}, normals {4:E2}", worstSggx, worstNormals, worstExtinction, worstAmplitude, worstAmplitudeNormals);
            EXPECT_LT(worstSggx, 1e-4);
            EXPECT_LT(worstNormals, 1e-3);
            EXPECT_LT(worstExtinction, 1e-4);
            EXPECT_LT(worstAmplitude, 2e-3);
            EXPECT_LT(worstAmplitudeNormals, 2e-3);
        }

        // The bounds of the cells with an amplitude and a length scale that vary
        [TEST("GpisMedium", "MajorantOfVaryingFields")]
        public static void MajorantOfVaryingFields()
        {
            ScRampField amplitude = new ScRampField(0.6, 1.8, new Vector3<double>(-1, -0.5, 0), new Vector3<double>(1, 0.4, 0.2), 2.0);
            ScRampField lengthScale = new ScRampField(0.5, 2.0, new Vector3<double>(0, -1, 0), new Vector3<double>(0, 1, 0.3), 2.0);
            GpisMedium medium = new GpisMedium(pbrt.Translate(new Vector3f(0.1f, 0, -0.2f)) * pbrt.Scale(1.2f, 0.9f, 1f), new ConstantSpectrum(1f),
                                               new GpSphereMean(new Vector3<double>(0, 0, 0), 0.7), 0.07, amplitude, lengthScale, 2.5, Unit(), new Vector3<double>(-1.3, -1.3, -1.3),
                                               new Vector3<double>(1.3, 1.3, 1.3), false, 24);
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
            Console.WriteLine("MEASURE varying amplitude and length scale: {0} points, extinction over its bound at most {1:F3}, above it {2}", checkedPoints, tightest, violations);
            EXPECT_EQ(0, violations);
            EXPECT_GT(checkedPoints, 10000);
        }

        // A length scale that varies: the covariance of the gradient that the medium takes (GpisMedium.LevelTerms) is that of the noise of
        // the shape at the point over its realizations, whose value has unit variance and no correlation with its gradient
        [TEST("GpisMedium", "VaryingLengthScaleStatistics")]
        public static void VaryingLengthScaleStatistics()
        {
            ScKernel kernel = new ScSquaredExponentialKernel();
            ScGpisModel model = Model(kernel, new GpConstantMean(0), 1);
            ScCovariance covariance = model.process.covariance;
            covariance.lengthScaleField = new ScRampField(0.6, 2.2, new Vector3<double>(-1, 0, 0), new Vector3<double>(1, 0.2, 0), 2.0);
            model.process = new ScProcess(new GpConstantMean(0), covariance, 16, ScWeights.Bernoulli);
            GpisMedium medium = new GpisMedium(new Transform(), new ConstantSpectrum(1f), model, false, 4);
            double g = kernel.GradientVariance();
            double[] unit = new double[] { 25 * g, 16 * g, 36 * g };
            double worst = 0, worstValue = 0, worstCorrelation = 0;
            foreach (Vector3<double> p in new Vector3<double>[] { new Vector3<double>(-0.7, 0.1, 0.2), new Vector3<double>(-0.1, -0.3, 0.4), new Vector3<double>(0.55, 0.2, -0.1) })
            {
                const int N = 40000;
                double value2 = 0;
                double[] cross = new double[3], square = new double[3];
                double xy = 0;
                for (uint seed = 1; seed <= N; ++seed)
                {
                    Vector3<double> gradient;
                    double n = model.process.Noise(p, seed * 2654435761u + 17, out gradient);
                    value2 += n * n;
                    cross[0] += n * gradient.x;
                    cross[1] += n * gradient.y;
                    cross[2] += n * gradient.z;
                    square[0] += gradient.x * gradient.x;
                    square[1] += gradient.y * gradient.y;
                    square[2] += gradient.z * gradient.z;
                    xy += gradient.x * gradient.y;
                }
                Float k, slope;
                Vector3f e;
                medium.LevelTerms(p, 1, out k, out slope, out e);
                double[] expected = new double[] { k * unit[0] + slope * e.x * e.x, k * unit[1] + slope * e.y * e.y, k * unit[2] + slope * e.z * e.z };
                for (int i = 0; i < 3; ++i)
                {
                    worst = Math.Max(worst, Math.Abs(square[i] / N / expected[i] - 1));
                    worstCorrelation = Math.Max(worstCorrelation, Math.Abs(cross[i] / N) / Math.Sqrt(expected[i]));
                }
                // (the entry xy is of the term of the gradient of the blend alone: the unit covariance of this kernel is diagonal)
                worstCorrelation = Math.Max(worstCorrelation, Math.Abs(xy / N - slope * e.x * e.y) / Math.Sqrt(expected[0] * expected[1]));
                worstValue = Math.Max(worstValue, Math.Abs(value2 / N - 1));
                Console.WriteLine("MEASURE varying length scale at ({0}, {1}, {2}): k {3:E3}, slope term {4:E3} of {5:E3}", p.x, p.y, p.z, k, slope * e.x * e.x, expected[0]);
            }
            Console.WriteLine("MEASURE varying length scale: variance of the gradient off by at most {0:E2}, of the value {1:E2}, correlations {2:E2}", worst, worstValue,
                              worstCorrelation);
            EXPECT_LT(worst, 0.04);
            EXPECT_LT(worstValue, 0.04);
            EXPECT_LT(worstCorrelation, 0.03);
        }

        // The grid of a NanoVDB file is the grid of the mean "density"
        [TEST("GpisMedium", "NanoVdbDensity")]
        public static void NanoVdbDensity()
        {
            NanoVdbFloatGrid written = new NanoVdbFloatGrid("density", 0.25);
            RNG rng = new RNG(12);
            float[,,] values = new float[5, 4, 6];
            for (int z = 0; z < 6; ++z)
            {
                for (int y = 0; y < 4; ++y)
                {
                    for (int x = 0; x < 5; ++x)
                    {
                        values[x, y, z] = 0.5f + 3 * rng.Uniform<Float>();
                        written.Set(x - 2, y + 1, z - 3, values[x, y, z]);
                    }
                }
            }
            string filename = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gpis_density_test.nvdb");
            NanoVdbWriter.Write(filename, new System.Collections.Generic.List<NanoVdbFloatGrid> { written });
            int nx, ny, nz;
            Vector3<double> p0, p1;
            Float[] read = GpDensityMean.ReadNanoVdb(filename, "density", default, out nx, out ny, out nz, out p0, out p1);
            System.IO.File.Delete(filename);
            EXPECT_EQ(5, nx);
            EXPECT_EQ(4, ny);
            EXPECT_EQ(6, nz);
            double worst = 0;
            for (int z = 0; z < 6; ++z)
            {
                for (int y = 0; y < 4; ++y)
                {
                    for (int x = 0; x < 5; ++x)
                    {
                        worst = Math.Max(worst, Math.Abs(read[x + nx * (y + ny * z)] - values[x, y, z]));
                    }
                }
            }
            Console.WriteLine("MEASURE NanoVDB density: box {0} {1} {2} to {3} {4} {5}, worst difference of a voxel {6:E2}", p0.x, p0.y, p0.z, p1.x, p1.y, p1.z, worst);
            EXPECT_LT(worst, 1e-7);
            // (voxels of 0.25 with their centres at the index times 0.25: the box of the indices -2..2, 1..4, -3..2)
            EXPECT_LT(Math.Abs(p0.x + 0.625) + Math.Abs(p0.y - 0.125) + Math.Abs(p0.z + 0.875), 1e-6);
            EXPECT_LT(Math.Abs(p1.x - 0.625) + Math.Abs(p1.y - 1.125) + Math.Abs(p1.z - 0.625), 1e-6);
        }
    }
}
