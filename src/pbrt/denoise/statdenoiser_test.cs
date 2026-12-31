// (not in pbrt-v4) denoise/statdenoiser_test.cs: the Student-t quantiles, the online moments and the statistical denoisers (StatMC, StatER).

using System;
using testing;

namespace pbrt
{
    using static pbrt;

    public static class StatDenoiserTests
    {
        [TEST("StatDenoiser", "StudentTQuantiles")]
        public static void StudentTQuantiles()
        {
            // The values of scipy.stats.t.ppf(1 - 0.005 / 2, dof) and scipy.stats.norm.ppf(1 - 0.005 / 2)
            EXPECT_NEAR(StudentT.Quantile(1.0, 0.005), 127.3213, 1e-2);
            EXPECT_NEAR(StudentT.Quantile(10.0, 0.005), 3.5814, 1e-3);
            EXPECT_NEAR(StudentT.NormalQuantile(0.005), 2.80703, 1e-4);
            float[] table = StudentT.Table(0.005);
            EXPECT_NEAR(table[0], 127.3213, 1e-1);
            EXPECT_NEAR(table[9], 3.5814, 1e-3);
            EXPECT_TRUE(table[StudentT.MaximumIndex] > 2.80703f && table[StudentT.MaximumIndex] < 2.82f);
        }

        [TEST("StatDenoiser", "OnlineMomentsMatchDirectMoments")]
        public static void OnlineMomentsMatchDirectMoments()
        {
            StatMomentBuffer buffer = new StatMomentBuffer(1, 1, new float[] { 1.0f, 0.25f });
            Random random = new Random(3);
            int count = 400;
            double[] values = new double[count];
            for (int i = 0; i < count; ++i)
            {
                float value = (float)Math.Pow(-Math.Log(1.0 - random.NextDouble()), 1.7);
                values[i] = value;
                buffer.AddSample(0, 0, value, value, value, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f);
            }
            EXPECT_EQ(buffer.SampleCounts[0], count);
            double mean = 0.0;
            for (int i = 0; i < count; ++i)
            {
                mean += values[i] / count;
            }
            double m2 = 0.0;
            double m3 = 0.0;
            double m4 = 0.0;
            for (int i = 0; i < count; ++i)
            {
                double d = values[i] - mean;
                m2 += d * d;
                m3 += d * d * d;
                m4 += d * d * d * d;
            }
            EXPECT_NEAR(buffer.Mean[0][0], mean, 1e-4 * Math.Abs(mean));
            EXPECT_NEAR(buffer.M2[0][0], m2, 1e-4 * m2);
            EXPECT_NEAR(buffer.M3[0][1], m3, 1e-3 * Math.Abs(m3));
            EXPECT_NEAR(buffer.M4[0][2], m4, 1e-3 * m4);

            // The transform with lambda 0.25
            double transformedMean = 0.0;
            for (int i = 0; i < count; ++i)
            {
                transformedMean += StatMomentBuffer.Transform((float)values[i], 0.25f) / (double)count;
            }
            EXPECT_NEAR(buffer.Mean[1][0], transformedMean, 1e-4 * Math.Abs(transformedMean));
        }

        // A film of two flat regions (a step) rendered with the noisy samples of an exponential distribution
        private static void RenderStep(int size, int samples, out StatMomentBuffer moments, out float[] film, out float[] truth, out float[] albedo)
        {
            moments = new StatMomentBuffer(size, size, new float[] { 1.0f, 0.25f });
            film = new float[size * size * 3];
            truth = new float[size * size * 3];
            albedo = new float[size * size * 3];
            Random random = new Random(11);
            for (int y = 0; y < size; ++y)
            {
                for (int x = 0; x < size; ++x)
                {
                    float expected = x < size / 2 ? 1.0f : 3.0f;
                    for (int c = 0; c < 3; ++c)
                    {
                        truth[3 * (size * y + x) + c] = expected;
                        albedo[3 * (size * y + x) + c] = x < size / 2 ? 0.2f : 0.8f;
                    }
                    for (int s = 0; s < samples; ++s)
                    {
                        float value = expected * (float)-Math.Log(1.0 - random.NextDouble());
                        moments.AddSample(x, y, value, value, value, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f);
                    }
                    for (int c = 0; c < 3; ++c)
                    {
                        film[3 * (size * y + x) + c] = moments.Mean[0][3 * (size * y + x) + c];
                    }
                }
            }
        }

        private static double MeanSquaredError(float[] image, float[] truth)
        {
            double sum = 0.0;
            for (int i = 0; i < image.Length; ++i)
            {
                double d = image[i] - truth[i];
                sum += d * d;
            }
            return sum / image.Length;
        }

        [TEST("StatDenoiser", "StatERLowersTheErrorAndKeepsTheEdge")]
        public static void StatERLowersTheErrorAndKeepsTheEdge()
        {
            int size = 32;
            RenderStep(size, 32, out StatMomentBuffer moments, out float[] film, out float[] truth, out float[] albedo);
            StatDenoiserSettings settings = new StatDenoiserSettings();
            settings.Radius = 12;
            StatERResult result = StatERDenoiser.Denoise(moments, film, null, null, settings);
            double noisy = MeanSquaredError(film, truth);
            double denoised = MeanSquaredError(result.Film, truth);
            EXPECT_TRUE(denoised < 0.25 * noisy);
            // The columns on both sides of the step keep their level (a blur would carry the other side into them)
            for (int y = 4; y < size - 4; ++y)
            {
                EXPECT_TRUE(Math.Abs(result.Film[3 * (size * y + size / 2 - 1)] - 1.0f) < 0.5f);
                EXPECT_TRUE(Math.Abs(result.Film[3 * (size * y + size / 2)] - 3.0f) < 1.0f);
            }
            // The denoised variance of the samples of the flat parts is that of the distribution (variance expected^2)
            EXPECT_NEAR(result.VarianceOfSamples[3 * (size * 16 + 4)], 1.0, 0.4);
            // The variance of the mean of the denoised film is far below the one of a pixel's own mean (variance 1 over 32 samples), as many pixels went into it
            EXPECT_TRUE(result.VarianceOfMean[3 * (size * 16 + 4)] < 0.25 * (1.0 / 32.0));
            EXPECT_TRUE(result.VarianceOfMean[3 * (size * 16 + 4)] > 0.0f);
        }

        [TEST("StatDenoiser", "ProgressReachesOne")]
        public static void ProgressReachesOne()
        {
            int size = 16;
            RenderStep(size, 16, out StatMomentBuffer moments, out float[] film, out float[] truth, out float[] albedo);
            StatDenoiserSettings settings = new StatDenoiserSettings();
            settings.Radius = 4;
            double last = 0.0;
            bool backwards = false;
            object guard = new object();
            Func<double, bool> progress = delegate (double fraction)
            {
                lock (guard)
                {
                    backwards |= fraction < last - 1e-9;
                    last = Math.Max(last, fraction);
                }
                return true;
            };
            StatERDenoiser.Denoise(moments, film, null, null, settings, null, progress);
            EXPECT_NEAR(last, 1.0, 1e-6);
            EXPECT_TRUE(!backwards);
        }

        [TEST("StatDenoiser", "StatMCLowersTheError")]
        public static void StatMCLowersTheError()
        {
            int size = 32;
            RenderStep(size, 32, out StatMomentBuffer moments, out float[] film, out float[] truth, out float[] albedo);
            StatDenoiserSettings settings = new StatDenoiserSettings();
            settings.Radius = 12;
            float[] denoised = StatMCDenoiser.Denoise(moments, film, albedo, null, settings, 1);
            EXPECT_TRUE(MeanSquaredError(denoised, truth) < 0.5 * MeanSquaredError(film, truth));
        }

        [TEST("StatDenoiser", "FilmWritesTheMoments")]
        public static void FilmWritesTheMoments()
        {
            Point2i resolution = new Point2i(4, 4);
            FilmBaseParameters p = new FilmBaseParameters(resolution, new Bounds2i(new Point2i(0, 0), resolution), new BoxFilter(), 35,
                                                          PixelSensor.CreateDefault(), "statmoments_test.exr");
            RGBFilm film = new RGBFilm(p, RGBColorSpace.sRGB, Infinity, true);
            film.StatMoments = new StatMomentBuffer(4, 4, new float[] { 1.0f, 0.25f });
            for (int pass = 0; pass < 6; ++pass)
            {
                foreach (Point2i pixel in film.PixelBounds())
                {
                    RNG rng = new RNG((ulong)(pixel.x + 100 * pixel.y), (ulong)pass);
                    SampledWavelengths lambda = SampledWavelengths.SampleVisible(rng.Uniform<Float>());
                    SampledSpectrum L = new SampledSpectrum(1f + 3 * rng.Uniform<Float>());
                    StatMomentBuffer.OffsetX = rng.Uniform<Float>() - 0.5f;
                    StatMomentBuffer.OffsetY = rng.Uniform<Float>() - 0.5f;
                    film.AddSample(pixel, L, lambda, null, 1f);
                }
            }
            Image image = film.GetImage(new ImageMetadata(), 1f, LightLayers.Scene);
            ImageChannelDesc count = image.GetChannelDesc(new string[] { "statmoments.n.N" });
            EXPECT_TRUE((bool)count);
            ImageChannelDesc mean = image.GetChannelDesc(new string[] { "statmoments.l1.mean.R", "statmoments.l1.mean.G", "statmoments.l1.mean.B" });
            EXPECT_TRUE((bool)mean);
            ImageChannelDesc m2 = image.GetChannelDesc(new string[] { "statmoments.l0_25.m2.R" });
            EXPECT_TRUE((bool)m2);
            // (the number of the samples, and the mean of the samples is the pixel of the film)
            EXPECT_NEAR(image.GetChannel(new Point2i(1, 2), count.offset[0]), 6.0, 1e-6);
            EXPECT_NEAR(image.GetChannel(new Point2i(1, 2), mean.offset[1]), image.GetChannel(new Point2i(1, 2), 1), 1e-3);
        }

        [TEST("StatDenoiser", "TargetSamplesFollowTheError")]
        public static void TargetSamplesFollowTheError()
        {
            int size = 32;
            RenderStep(size, 16, out StatMomentBuffer moments, out float[] film, out float[] truth, out float[] albedo);
            StatDenoiserSettings settings = new StatDenoiserSettings();
            settings.Radius = 12;
            StatERResult result = StatERDenoiser.Denoise(moments, film, null, null, settings);
            int[] target = StatERDenoiser.TargetSamples(moments, result.VarianceOfSamples, 16);
            long sumLeft = 0;
            long sumRight = 0;
            for (int y = 0; y < size; ++y)
            {
                for (int x = 0; x < size; ++x)
                {
                    if (x < size / 2)
                    {
                        sumLeft += target[size * y + x];
                    }
                    else
                    {
                        sumRight += target[size * y + x];
                    }
                }
            }
            // The bright half has three times the standard deviation: it gets the larger part of the new samples, and the sum is the budget
            EXPECT_TRUE(sumRight > 2 * sumLeft);
            EXPECT_NEAR((double)(sumLeft + sumRight), 16.0 * size * size, 0.05 * 16.0 * size * size);
        }
    }
}
