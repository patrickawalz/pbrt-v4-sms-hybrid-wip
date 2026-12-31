// (not in pbrt-v4) denoise/statmoments.cs
//
// The per-pixel statistics that the statistical denoisers (statdenoiser.cs) work from: StatMC (Sakai et al. 2024) and StatER (Sakai et al. 2025, "Statistical
// error estimation for denoising and adaptive sampling"). For every pixel the film keeps, online and with no samples stored, the number of samples and, of
// the samples as they are and of the samples after a Box-Cox transform (x^lambda - 1) / lambda of each lambda asked for, the mean and the central moments
// m2, m3 and m4 (sums of the powers of the deviation from the mean), the sums c2X and c2Y of the deviation times the offset of the sample inside the
// pixel (the correlation of the samples with their place, for the variance of StatER's LEVC correction) and m1 (the sum of the absolute deviations).
// The update is the one of the code of the authors (Welford's, in the form of Meng, for the higher moments).

using System;

namespace pbrt
{
    public sealed class StatMomentBuffer
    {
        public const int StatisticCount = 7;

        // The place of the last camera sample of the thread inside its pixel, relative to the pixel centre (set where the sample of the filter is taken,
        // pbrt.GetCameraSample, and read where the film adds the sample)
        [ThreadStatic] public static float OffsetX;
        [ThreadStatic] public static float OffsetY;

        public readonly int Width;
        public readonly int Height;

        // The lambdas of the transforms. Transform 0 is the samples as they are (lambda = 1) for the denoisers; the next ones are Box-Cox transforms (StatER
        // takes transform 1 with lambda = 0.25, StatMC takes one with lambda = 0.5)
        public readonly float[] Lambdas;

        // The number of samples of every pixel
        public readonly int[] SampleCounts;

        // [transform][3 * pixel + channel] (pixel = Width * y + x, the channels are red, green and blue)
        public readonly float[][] Mean;
        public readonly float[][] M2;
        public readonly float[][] M3;
        public readonly float[][] M4;
        public readonly float[][] C2X;
        public readonly float[][] C2Y;
        public readonly float[][] M1;

        public StatMomentBuffer(int width, int height, float[] lambdas)
        {
            if (lambdas == null || lambdas.Length < 1 || lambdas[0] != 1.0f)
            {
                throw new ArgumentException("StatMomentBuffer: the first transform has to be the identity (lambda 1).");
            }
            Width = width;
            Height = height;
            Lambdas = (float[])lambdas.Clone();
            SampleCounts = new int[width * height];
            int count = lambdas.Length;
            Mean = AllocateStatistic(count, width * height * 3);
            M2 = AllocateStatistic(count, width * height * 3);
            M3 = AllocateStatistic(count, width * height * 3);
            M4 = AllocateStatistic(count, width * height * 3);
            C2X = AllocateStatistic(count, width * height * 3);
            C2Y = AllocateStatistic(count, width * height * 3);
            M1 = AllocateStatistic(count, width * height * 3);
        }

        // The buffer that has only the transforms with the given indices (sharing the data: the first has to be the identity)
        public StatMomentBuffer Select(int[] indices)
        {
            float[] lambdas = new float[indices.Length];
            for (int i = 0; i < indices.Length; ++i)
            {
                lambdas[i] = Lambdas[indices[i]];
            }
            StatMomentBuffer result = new StatMomentBuffer(this, indices, lambdas);
            return result;
        }

        private StatMomentBuffer(StatMomentBuffer source, int[] indices, float[] lambdas)
        {
            Width = source.Width;
            Height = source.Height;
            Lambdas = lambdas;
            SampleCounts = source.SampleCounts;
            Mean = Pick(source.Mean, indices);
            M2 = Pick(source.M2, indices);
            M3 = Pick(source.M3, indices);
            M4 = Pick(source.M4, indices);
            C2X = Pick(source.C2X, indices);
            C2Y = Pick(source.C2Y, indices);
            M1 = Pick(source.M1, indices);
        }

        private static float[][] Pick(float[][] source, int[] indices)
        {
            float[][] result = new float[indices.Length][];
            for (int i = 0; i < indices.Length; ++i)
            {
                result[i] = source[indices[i]];
            }
            return result;
        }

        // The index of the transform whose lambda is the nearest to the given one
        public int NearestTransform(float lambda)
        {
            int best = 0;
            for (int i = 1; i < Lambdas.Length; ++i)
            {
                if (Math.Abs(Lambdas[i] - lambda) < Math.Abs(Lambdas[best] - lambda))
                {
                    best = i;
                }
            }
            return best;
        }

        // The statistics of a pixel are started again (a pixel that is rendered again)
        public void ResetPixel(int x, int y)
        {
            int pixel = Width * y + x;
            SampleCounts[pixel] = 0;
            for (int transform = 0; transform < Lambdas.Length; ++transform)
            {
                for (int channel = 0; channel < 3; ++channel)
                {
                    int index = 3 * pixel + channel;
                    Mean[transform][index] = 0.0f;
                    M2[transform][index] = 0.0f;
                    M3[transform][index] = 0.0f;
                    M4[transform][index] = 0.0f;
                    C2X[transform][index] = 0.0f;
                    C2Y[transform][index] = 0.0f;
                    M1[transform][index] = 0.0f;
                }
            }
        }

        // The names of the channels of the layers of the file (the names are the ones that the viewer finds them by) and their values for a pixel
        public static readonly string[] StatisticNames = new string[] { "mean", "m2", "m3", "m4", "c2x", "c2y", "m1" };

        public static string LambdaName(float lambda)
        {
            return "l" + lambda.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture).Replace('.', '_');
        }

        public void AddChannelNames(System.Collections.Generic.List<string> channels)
        {
            channels.Add("statmoments.n.N");
            for (int transform = 0; transform < Lambdas.Length; ++transform)
            {
                foreach (string statistic in StatisticNames)
                {
                    foreach (string channel in new string[] { "R", "G", "B" })
                    {
                        channels.Add("statmoments." + LambdaName(Lambdas[transform]) + "." + statistic + "." + channel);
                    }
                }
            }
        }

        public void WritePixel(int x, int y, float[] values, int offset)
        {
            int pixel = Width * y + x;
            int at = offset;
            values[at++] = SampleCounts[pixel];
            for (int transform = 0; transform < Lambdas.Length; ++transform)
            {
                float[][] statistics = new float[][] { Mean[transform], M2[transform], M3[transform], M4[transform], C2X[transform], C2Y[transform], M1[transform] };
                for (int statistic = 0; statistic < statistics.Length; ++statistic)
                {
                    for (int channel = 0; channel < 3; ++channel)
                    {
                        values[at++] = statistics[statistic][3 * pixel + channel];
                    }
                }
            }
        }

        private static float[][] AllocateStatistic(int count, int length)
        {
            float[][] result = new float[count][];
            for (int i = 0; i < count; ++i)
            {
                result[i] = new float[length];
            }
            return result;
        }

        public int TransformCount
        {
            get { return Lambdas.Length; }
        }

        // The Box-Cox transform of a (non-negative) sample value: the value itself for lambda 1
        public static float Transform(float value, float lambda)
        {
            if (lambda == 1.0f)
            {
                return value;
            }
            if (value < 0.0f)
            {
                value = 0.0f;
            }
            return (MathF.Pow(value, lambda) - 1.0f) / lambda;
        }

        // Adds one sample (the radiance as RGB) of the pixel (x, y). offsetX and offsetY are the place of the sample inside the pixel relative to the pixel centre
        // (between -0.5 and 0.5 for a box filter). Not thread safe for one pixel: the film adds the samples of a pixel from one thread at a time
        public void AddSample(int x, int y, float red, float green, float blue, float offsetX, float offsetY)
        {
            int pixel = Width * y + x;
            int count = ++SampleCounts[pixel];
            double n = count;
            for (int transform = 0; transform < Lambdas.Length; ++transform)
            {
                float lambda = Lambdas[transform];
                for (int channel = 0; channel < 3; ++channel)
                {
                    float value = channel == 0 ? red : (channel == 1 ? green : blue);
                    double sample = Transform(value, lambda);
                    int index = 3 * pixel + channel;

                    double mean = Mean[transform][index];
                    double m2 = M2[transform][index];
                    double m3 = M3[transform][index];
                    double m4 = M4[transform][index];

                    double d = sample - mean;
                    double dN = d / n;
                    double d2 = d * d;
                    double dN2 = dN * dN;
                    mean += dN;
                    m2 += d * (d - dN);
                    m3 += -3.0 * dN * m2 + d * (d2 - dN2);
                    m4 += -4.0 * dN * m3 - 6.0 * dN2 * m2 + d * (d * d2 - dN * dN2);

                    Mean[transform][index] = (float)mean;
                    M2[transform][index] = (float)m2;
                    M3[transform][index] = (float)m3;
                    M4[transform][index] = (float)m4;
                    C2X[transform][index] += (float)((sample - mean) * offsetX);
                    C2Y[transform][index] += (float)((sample - mean) * offsetY);
                    M1[transform][index] += (float)Math.Sqrt(Math.Max(d * (d - dN), 0.0));
                }
            }
        }
    }
}
