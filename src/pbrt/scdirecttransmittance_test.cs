// (not in pbrt-v4) Tests of scdirecttransmittance.cs: the estimate of the transmittance of a shadow ray of the "scgpis" shape against
// the share of the realizations whose march finds no zero on the same ray.

using System;
using System.Diagnostics;
using testing;

namespace pbrt
{
    public static unsafe class ScDirectTransmittanceTests
    {
        private static ScGpisModel Model(ScKernel kernel, ScMatrix3 map, int impulses, double kernelScale)
        {
            ScGpisModel model = new ScGpisModel();
            model.lengthScale = 0.28;
            model.rootTolerance = 1e-4;
            model.step = 0.125;
            model.block = 0.28;
            model.maxSteps = 20000;
            model.rigorous = true;
            model.memory = ScMemory.RenewalPlus;
            ScCovariance covariance = new ScCovariance(kernel, 0.06, map, kernelScale);
            model.process = new ScProcess(new GpSphereMean(new Vector3<double>(0, 0, 0), 0.6), covariance, impulses, ScWeights.Bernoulli);
            return model;
        }

        // The two answers for one ray: z is their difference over its standard error
        private static double Compare(string name, ScGpisModel model, Vector3<double> origin, Vector3<double> direction, double length, bool fromVertex,
                                      Vector3<double> gradient, int marches, int estimates, out double difference)
        {
            int clear = 0;
            Stopwatch marchTime = Stopwatch.StartNew();
            for (int i = 0; i < marches; ++i)
            {
                uint seed = (uint)(1 + i * 7919);
                ScConditioning conditioning = fromVertex ? ScConditioning.Create(model.process, seed, origin, gradient) : null;
                if (!ScRayMarcher.March(model, seed, origin, direction, 0, length, false, conditioning).hit)
                {
                    ++clear;
                }
            }
            marchTime.Stop();
            double marched = (double)clear / marches, marchedError = Math.Sqrt(marched * (1 - marched) / marches);
            DirectTransmittanceRandom rng = new DirectTransmittanceRandom(99);
            double sum = 0, sumSquared = 0, lowest = double.PositiveInfinity, highest = double.NegativeInfinity;
            Stopwatch estimateTime = Stopwatch.StartNew();
            for (int i = 0; i < estimates; ++i)
            {
                double estimate = ScDirectShadow.Estimate(model, origin, direction, 0, length, fromVertex, gradient, ref rng);
                sum += estimate;
                sumSquared += estimate * estimate;
                lowest = Math.Min(lowest, estimate);
                highest = Math.Max(highest, estimate);
            }
            estimateTime.Stop();
            double mean = sum / estimates, deviation = Math.Sqrt(Math.Max(0, sumSquared / estimates - mean * mean));
            double error = deviation / Math.Sqrt(estimates);
            difference = mean - marched;
            double z = difference / Math.Sqrt(error * error + marchedError * marchedError);
            Console.WriteLine("MEASURE {0}: march {1:F4} +- {2:F4} ({3:F1} us each), direct {4:F4} +- {5:F4} ({6:F1} us each, deviation of one {7:F3} against {8:F3}, " +
                              "range {9:F2} to {10:F2}), z {11:F2}", name, marched, marchedError, marchTime.Elapsed.TotalMilliseconds * 1000 / marches, mean, error,
                              estimateTime.Elapsed.TotalMilliseconds * 1000 / estimates, deviation, Math.Sqrt(marched * (1 - marched)), lowest, highest, z);
            return z;
        }

        // The share of the realizations of the Gaussian process of the shape itself (drawn jointly at `sites` points of the ray, with the Cholesky
        // factor of their covariance; conditioned on the value 0 and the slope of the gradient at the origin for a ray from a vertex) that have no
        // zero between the sites
        private static double JointSampling(ScGpisModel model, Vector3<double> origin, Vector3<double> direction, double length, bool fromVertex,
                                            Vector3<double> gradient, int sites, int samples, out double error)
        {
            ScCovariance covariance = model.process.covariance;
            ScKernel kernel = covariance.kernel;
            double sigma = covariance.AmplitudeAt(origin);
            double stretch = Length(covariance.worldToKernel.Multiply(direction));
            int first = fromVertex ? 1 : 0, count = sites + 1 - first;
            double[] position = new double[count], mean = new double[count], shift = new double[count];
            double[,] factor = new double[count, count];
            double slopeVariance = -stretch * stretch * kernel.CovarianceSecondDerivative(0);
            double value0 = -model.process.mean.Value(origin) / sigma;
            double slope0 = Dot(gradient - model.process.mean.Gradient(origin), direction) / sigma;
            for (int i = 0; i < count; ++i)
            {
                position[i] = length * (i + first) / sites;
                mean[i] = model.process.mean.Value(origin + position[i] * direction) / sigma;
                if (fromVertex)
                {
                    // (the covariance of the site with the value and with the slope at the origin: C(a s) and -a C'(a s))
                    shift[i] = kernel.Covariance(stretch * position[i]) * value0 -
                               stretch * kernel.CovarianceDerivative(stretch * position[i]) * slope0 / slopeVariance;
                }
            }
            for (int i = 0; i < count; ++i)
            {
                for (int j = 0; j <= i; ++j)
                {
                    double c = kernel.Covariance(stretch * Math.Abs(position[i] - position[j]));
                    if (fromVertex)
                    {
                        c -= kernel.Covariance(stretch * position[i]) * kernel.Covariance(stretch * position[j]) +
                             stretch * stretch * kernel.CovarianceDerivative(stretch * position[i]) * kernel.CovarianceDerivative(stretch * position[j]) / slopeVariance;
                    }
                    factor[i, j] = c + (i == j ? 1e-9 : 0);
                }
            }
            for (int j = 0; j < count; ++j)
            {
                for (int k = 0; k < j; ++k)
                {
                    factor[j, j] -= factor[j, k] * factor[j, k];
                }
                factor[j, j] = Math.Sqrt(Math.Max(factor[j, j], 1e-14));
                for (int i = j + 1; i < count; ++i)
                {
                    for (int k = 0; k < j; ++k)
                    {
                        factor[i, j] -= factor[i, k] * factor[j, k];
                    }
                    factor[i, j] /= factor[j, j];
                }
            }
            DirectTransmittanceRandom rng = new DirectTransmittanceRandom(2027);
            double[] normal = new double[count];
            double side = fromVertex ? Math.Sign(Dot(gradient, direction)) : 0;
            int clear = 0;
            for (int sample = 0; sample < samples; ++sample)
            {
                for (int i = 0; i < count; ++i)
                {
                    normal[i] = rng.Normal();
                }
                bool crossed = false;
                double sign = side;
                for (int i = 0; i < count && !crossed; ++i)
                {
                    double x = mean[i] + shift[i];
                    for (int k = 0; k <= i; ++k)
                    {
                        x += factor[i, k] * normal[k];
                    }
                    if (sign == 0)
                    {
                        sign = Math.Sign(x);
                    }
                    crossed = x * sign <= 0;
                }
                if (!crossed)
                {
                    ++clear;
                }
            }
            double share = (double)clear / samples;
            error = Math.Sqrt(share * (1 - share) / samples);
            return share;
        }

        // The estimate with the units of the shape (the rate of the kernel along the ray, the slope, the mean) against the Gaussian process itself
        [TEST("ScDirectTransmittance", "AgainstTheProcess")]
        public static void AgainstTheProcess()
        {
            foreach (bool matern in new bool[] { false, true })
            {
                ScKernel kernel = matern ? new ScMaternKernel(2.5, 1.0) : new ScSquaredExponentialKernel();
                ScGpisModel model = Model(kernel, ScMatrix3.Diagonal(5, 4, 6), 8, matern ? 3 : 4);
                Vector3<double> vertex = new Vector3<double>(0.6, 0, 0);
                Vector3<double>[] origins = new Vector3<double>[] { new Vector3<double>(-0.7, 0.62, 0), new Vector3<double>(0.1, 0, 0), vertex, vertex, vertex };
                Vector3<double>[] directions = new Vector3<double>[] { new Vector3<double>(1, 0, 0), new Vector3<double>(1, 0, 0), Normalize(new Vector3<double>(0.1, 1, 0)),
                                                                       Normalize(new Vector3<double>(0.25, 1, 0.1)), Normalize(new Vector3<double>(-1, 0.6, 0)) };
                Vector3<double>[] gradients = new Vector3<double>[] { default, default, new Vector3<double>(1, 0, 0), new Vector3<double>(0.9, 0.5, -0.2),
                                                                     new Vector3<double>(0.9, 0.5, -0.2) };
                double[] lengths = new double[] { 1.4, 0.42, 0.9, 0.9, 0.25 };
                string[] names = new string[] { "grazing ray", "ray inside", "from a vertex along the surface", "from a vertex outward", "from a vertex inward" };
                for (int c = 0; c < names.Length; ++c)
                {
                    bool fromVertex = c >= 2;
                    double jointError;
                    double joint = JointSampling(model, origins[c], directions[c], lengths[c], fromVertex, gradients[c], 160, 40000, out jointError);
                    DirectTransmittanceRandom rng = new DirectTransmittanceRandom(7);
                    double sum = 0, sumSquared = 0;
                    int estimates = 40000;
                    for (int i = 0; i < estimates; ++i)
                    {
                        double estimate = ScDirectShadow.Estimate(model, origins[c], directions[c], 0, lengths[c], fromVertex, gradients[c], ref rng);
                        sum += estimate;
                        sumSquared += estimate * estimate;
                    }
                    double mean = sum / estimates, error = Math.Sqrt(Math.Max(0, sumSquared / estimates - mean * mean) / estimates);
                    double z = (mean - joint) / Math.Sqrt(error * error + jointError * jointError + 1e-12);
                    Console.WriteLine("MEASURE {0}, {1}: the process {2:F4} +- {3:F4}, direct {4:F4} +- {5:F4}, z {6:F2}", matern ? "matern25" : "se", names[c], joint,
                                      jointError, mean, error, z);
                    // (the sites miss the pairs of zeros between two of them: a little above the probability)
                    EXPECT_LT(Math.Abs(mean - joint), 4 * Math.Sqrt(error * error + jointError * jointError) + 0.004);
                }
            }
        }

        [TEST("ScDirectTransmittance", "AgainstTheMarch")]
        public static void AgainstTheMarch()
        {
            // The estimate is that of the Gaussian process (AgainstTheProcess). The march is of the noise, which is short of Gaussian with few
            // impulses, the Matern one (an exponential splat, a few near impulses carry it) more than the squared exponential one: a measure of
            // that distance, with bounds a little above what was measured.
            int[] impulseCounts = new int[] { 8, 64, 8, 64 };
            bool[] materns = new bool[] { false, false, true, true };
            double[] kernelScales = new double[] { 4, 4, 3, 3 };
            double[] bounds = new double[] { 0.03, 0.025, 0.07, 0.04 };
            for (int setup = 0; setup < impulseCounts.Length; ++setup)
            {
                {
                    int impulses = impulseCounts[setup];
                    bool matern = materns[setup];
                    bool close = setup == 1 || setup == 3;
                    ScKernel kernel = matern ? new ScMaternKernel(2.5, 1.0) : new ScSquaredExponentialKernel();
                    ScGpisModel model = Model(kernel, ScMatrix3.Diagonal(5, 4, 6), impulses, kernelScales[setup]);
                    string name = (matern ? "matern25" : "se") + " " + impulses + " impulses, kernelscale " + kernelScales[setup];
                    int marches = close ? 3000 : 20000;
                    double difference;
                    // A ray that passes the sphere a third of sigma above it, its realization not conditioned
                    double z = Compare(name + ", grazing ray", model, new Vector3<double>(-0.7, 0.62, 0), new Vector3<double>(1, 0, 0), 1.4, false, default, marches, 40000,
                                       out difference);
                    EXPECT_LT(Math.Abs(difference), bounds[setup]);
                    // A ray that starts inside the sphere, where nearly every realization is below zero, and ends before the surface
                    Compare(name + ", ray inside", model, new Vector3<double>(0.1, 0, 0), new Vector3<double>(1, 0, 0), 0.42, false, default, marches, 40000,
                            out difference);
                    EXPECT_LT(Math.Abs(difference), bounds[setup]);
                    // Rays that leave a vertex of the surface with a gradient: along the surface outward, and into the side below
                    Vector3<double> vertex = new Vector3<double>(0.6, 0, 0), gradient = new Vector3<double>(0.9, 0.5, -0.2);
                    Vector3<double> outward = Normalize(new Vector3<double>(0.25, 1, 0.1)), inward = Normalize(new Vector3<double>(-1, 0.6, 0));
                    // (along the surface: the slope is a tenth of the gradient, and the mean is within sigma of zero for a third of the ray)
                    Compare(name + ", from a vertex along the surface", model, vertex, Normalize(new Vector3<double>(0.1, 1, 0)), 0.9, true, new Vector3<double>(1, 0, 0),
                            marches, 40000, out difference);
                    EXPECT_LT(Math.Abs(difference), bounds[setup]);
                    Compare(name + ", from a vertex outward", model, vertex, outward, 0.9, true, gradient, marches, 40000, out difference);
                    EXPECT_LT(Math.Abs(difference), bounds[setup]);
                    Compare(name + ", from a vertex inward", model, vertex, inward, 0.25, true, gradient, marches, 40000, out difference);
                    EXPECT_LT(Math.Abs(difference), bounds[setup]);
                }
            }
        }
    }
}
