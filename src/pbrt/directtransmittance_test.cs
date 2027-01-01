// (not in pbrt-v4) Tests of directtransmittance.cs: the known values and the comparisons of knownValues() in
// src/tungsten-test/direct-transmittance-test.cpp of the paper's code, the transmittances the paper quotes, and a ray with a
// varying mean against joint samples of the field on a grid.
//
// Every statistical check prints z, the difference in standard errors, and fails if |z| exceeds 4.5.

using System;
using testing;

namespace pbrt
{
    public static unsafe class DirectTransmittanceTests
    {
        private struct Estimate
        {
            public double mean, error, variance;
        }

        private delegate double Draw(ref DirectTransmittanceRandom rng);

        // Batches have their own random numbers, and are added in order
        private static Estimate Average(int count, ulong seed, Draw draw)
        {
            const int Batches = 32;
            double[] sum = new double[Batches], square = new double[Batches];
            System.Threading.Tasks.Parallel.For(0, Batches, (int b) =>
            {
                DirectTransmittanceRandom rng = new DirectTransmittanceRandom(seed * 1000 + (ulong)b);
                for (int i = 0; i < count / Batches; ++i)
                {
                    double x = draw(ref rng);
                    sum[b] += x;
                    square[b] += x * x;
                }
            });
            double n = (double)(count / Batches) * Batches, m = 0, s = 0;
            for (int b = 0; b < Batches; ++b)
            {
                m += sum[b] / n;
                s += square[b] / n;
            }
            double variance = Math.Max(s - m * m, 0.0);
            return new Estimate { mean = m, error = Math.Sqrt(variance / n), variance = variance };
        }

        private static void Compare(string name, Estimate a, double reference, double referenceError)
        {
            double z = (a.mean - reference) / Math.Sqrt(a.error * a.error + referenceError * referenceError + 1e-24);
            Console.WriteLine("{0,-62} {1:F6} +- {2:F6}  reference {3:F6} +- {4:F6}  z {5,5:F2}  variance {6:E2}", name, a.mean, a.error,
                              reference, referenceError, z, a.variance);
            EXPECT_LT(Math.Abs(z), 4.5, name);
        }

        private static DirectTransmittanceRayField Field(DirectTransmittanceKernel kernel, double length)
        {
            DirectTransmittanceRayField field = new DirectTransmittanceRayField();
            field.kernel = kernel;
            field.length = length;
            return field;
        }

        [TEST("DirectTransmittance", "KnownValues")]
        public static void KnownValues()
        {
            double v = 1 / Math.Sqrt(3.0);
            DirectTransmittanceRayField field = Field(DirectTransmittanceKernel.Matern52, 2.0);
            // References: the table in the paper's appendix "Direct visibility at a surface vertex". Their standard errors are
            // at most 0.0003.
            Compare("Matern 5/2, zero with slope v/2, L = 2 (paper)", Average(800000, 1, (ref DirectTransmittanceRandom r) =>
            {
                return DirectTransmittance.FromVertex(field, 0, true, v / 2, ref r);
            }), 0.59135, 0.0003);
            Compare("Matern 5/2, zero with unit normal, c = 0.6, L = 2 (paper)", Average(800000, 2, (ref DirectTransmittanceRandom r) =>
            {
                double x = r.Normal(), y = r.Normal(), z = r.Normal();
                return DirectTransmittance.FromVertex(field, 0, true, 0.6 * v * Math.Sqrt(x * x + y * y + z * z), ref r);
            }), 0.71991, 0.0003);

            foreach (DirectTransmittanceKernel kernel in new DirectTransmittanceKernel[] { DirectTransmittanceKernel.Matern52,
                                                                                           DirectTransmittanceKernel.SquaredExponential })
            {
                foreach (double length in new double[] { 0.5, 2.0, 5.0, 10.0 })
                {
                    DirectTransmittanceRayField ray = Field(kernel, length);
                    Estimate forced = Average(800000, 3, (ref DirectTransmittanceRandom r) =>
                    {
                        return DirectTransmittance.FreeSpace(ray, ref r);
                    });
                    Estimate pivot = Average(800000, 4, (ref DirectTransmittanceRandom r) =>
                    {
                        return DirectTransmittance.Pivot(ray, ref r);
                    });
                    Compare((kernel == DirectTransmittanceKernel.Matern52 ? "Matern 5/2" : "Squared exp.") + ", L = " +
                            length.ToString("F1") + ": pivot against forced crossing", pivot, forced.mean, forced.error);
                }
            }
        }

        // What the paper quotes for the stationary Matern 5/2 ray: 0.909 at L = 0.5 (Sec. 5.3), [0.4332, 0.4341] at L = 4 and
        // 0.181 at L = 8 (Appendix A), and 0.7945 for a pinned ray of length one that leaves outward (Sec. F.4), of which the
        // exterior visibility of a zero whose slope is not known is half.
        [TEST("DirectTransmittance", "PaperTransmittances")]
        public static void PaperTransmittances()
        {
            double[] lengths = { 0.5, 4.0, 8.0 }, references = { 0.909, 0.43365, 0.181 }, errors = { 0.0003, 0.0002, 0.0003 };
            for (int i = 0; i < lengths.Length; ++i)
            {
                DirectTransmittanceRayField ray = Field(DirectTransmittanceKernel.Matern52, lengths[i]);
                Compare("Matern 5/2, free space, L = " + lengths[i].ToString("F1") + " (paper)", Average(800000, 5, (ref DirectTransmittanceRandom r) =>
                {
                    return DirectTransmittance.FreeSpace(ray, ref r);
                }), references[i], errors[i]);
            }
            DirectTransmittanceRayField pinned = Field(DirectTransmittanceKernel.Matern52, 1.0);
            Compare("Matern 5/2, zero of unknown slope, L = 1 (paper, halved)", Average(800000, 6, (ref DirectTransmittanceRandom r) =>
            {
                return DirectTransmittance.FromVertex(pinned, 0, false, 0, ref r);
            }), 0.5 * 0.7945, 0.0001);
        }

        // A ray whose mean varies, against joint samples of the field at 65 sites (a grid can only miss crossings, by less than
        // 1e-4 here: the sum of the weights of its cells)
        [TEST("DirectTransmittance", "VaryingMean")]
        public static void VaryingMean()
        {
            foreach (DirectTransmittanceKernel kernel in new DirectTransmittanceKernel[] { DirectTransmittanceKernel.Matern52,
                                                                                           DirectTransmittanceKernel.SquaredExponential })
            {
                const int Sites = 65;
                double length = 3.0;
                Func<double, double> mean = (double t) => 0.6 + 0.5 * Math.Sin(1.3 * t) - 0.25 * t;
                DirectTransmittanceRayField ray = Field(kernel, length);
                ray.mean = mean;
                Estimate direct = Average(400000, 7, (ref DirectTransmittanceRandom r) =>
                {
                    return DirectTransmittance.FreeSpace(ray, ref r);
                });

                // The Cholesky factor of the covariance of the sites (with a jitter of 1e-10 on the diagonal)
                double[,] factor = new double[Sites, Sites];
                for (int i = 0; i < Sites; ++i)
                {
                    for (int j = 0; j <= i; ++j)
                    {
                        double t = length * Math.Abs(i - j) / (Sites - 1);
                        double sum = (kernel == DirectTransmittanceKernel.Matern52 ? (1 + t + t * t / 3) * Math.Exp(-t) : Math.Exp(-0.5 * t * t)) +
                                     (i == j ? 1e-10 : 0);
                        for (int k = 0; k < j; ++k)
                        {
                            sum -= factor[i, k] * factor[j, k];
                        }
                        factor[i, j] = i == j ? Math.Sqrt(Math.Max(sum, 1e-300)) : sum / factor[j, j];
                    }
                }
                const int Batches = 32, PerBatch = 40000;
                long[] entered = new long[Batches], clear = new long[Batches];
                System.Threading.Tasks.Parallel.For(0, Batches, (int b) =>
                {
                    DirectTransmittanceRandom rng = new DirectTransmittanceRandom(900000 + (ulong)b);
                    double[] normals = new double[Sites];
                    for (int sample = 0; sample < PerBatch; ++sample)
                    {
                        bool positive = true, start = true;
                        for (int i = 0; i < Sites; ++i)
                        {
                            normals[i] = rng.Normal();
                        }
                        for (int i = 0; i < Sites && start; ++i)
                        {
                            double x = mean(length * i / (Sites - 1));
                            for (int k = 0; k <= i; ++k)
                            {
                                x += factor[i, k] * normals[k];
                            }
                            if (x <= 0)
                            {
                                positive = false;
                                start = i > 0;
                                break;
                            }
                        }
                        entered[b] += start ? 1 : 0;
                        clear[b] += start && positive ? 1 : 0;
                    }
                });
                double n = 0, m = 0;
                for (int b = 0; b < Batches; ++b)
                {
                    n += entered[b];
                    m += clear[b];
                }
                m /= n;
                Compare((kernel == DirectTransmittanceKernel.Matern52 ? "Matern 5/2" : "Squared exp.") + ", varying mean, L = 3: against 65 sites",
                        direct, m, Math.Sqrt(m * (1 - m) / n));
            }
        }
    }
}
