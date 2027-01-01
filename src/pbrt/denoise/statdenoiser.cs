// (not in pbrt-v4) denoise/statdenoiser.cs
//
// The statistical denoisers of Sakai et al., ported from the CUDA kernels of the code that the authors released (the CPU code below follows the kernels
// line by line, in single precision, including the order of the sums):
//
//   StatMC (2024) "Statistical Monte Carlo denoising": StatMCDenoiser.Denoise.
//   StatER (2025) "Statistical error estimation for denoising Monte Carlo renderings", the configuration of the authors' default (two transforms, the
//   identity and a Box-Cox transform with lambda 0.25; cascaded denoising mode 2; LEVC; Welch's test with the Student-t quantile of the sample counts;
//   the average weighted by the sample counts; adaptive sampling mode 2 with 8 iterations): StatERDenoiser.Denoise and StatERDenoiser.TargetSamples.
//
// The input is the film (the mean of the samples of every pixel, as the film writes it), the moments of the samples (statmoments.cs) and, as the guides of
// the weights, the albedo and the normal of the first visible surface (the mean over the samples of the pixel, as the "albedo" and "normal" layers of the
// film are). There is nothing to train: the tests of the papers decide which pixels of the window have the same mean (and variance) as the pixel.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace pbrt
{
    public sealed class StatDenoiserSettings
    {
        // The half width of the window and the standard deviation (in pixels) of the spatial weights
        public int Radius = 20;
        public float SpatialSigma = 10.0f;

        // The standard deviations of the weights of the guides: a neighbour with another albedo or normal is a different surface. The papers take 0.02 and
        // 0.1, for guides that are almost free of noise. The albedo and normal layers of a Magi render are means of a few samples, and noisy (at 16 samples the
        // albedo differs by about 0.1 between pixels of one surface): with the papers' values the pixels hardly have neighbours, so the default is looser
        public float AlbedoSigma = 0.1f;
        public float NormalSigma = 0.3f;

        // The standard deviation of the weight of the colour guide (an already denoised image, for example the output of Open Image Denoise), compared as the
        // logarithm of one plus the colour: 0.1 is about 10 % of difference
        public float ColourGuideSigma = 0.1f;

        // The significance level of the tests of the variance (Bonett) and of the mean (Welch), 0.005 as in the papers
        public double Alpha = 0.005;
    }

    // The progress of a denoiser that works row by row on several threads: the fraction from..to of the whole work, reported about a hundred times
    internal sealed class RowProgress
    {
        private readonly Func<double, bool> progress;
        private readonly int total;
        private readonly double from;
        private readonly double to;
        private readonly int step;
        private int done;
        private int reported;

        public RowProgress(Func<double, bool> progress, int total, double from, double to)
        {
            this.progress = progress;
            this.total = total;
            this.from = from;
            this.to = to;
            step = std.max(1, total / 100);
        }

        public void RowDone()
        {
            if (progress == null)
            {
                return;
            }
            int rows = System.Threading.Interlocked.Increment(ref done);
            if (rows % step == 0 || rows == total)
            {
                // (two threads can get here in either order: the fraction that is reported never goes back)
                lock (this)
                {
                    if (rows > reported)
                    {
                        reported = rows;
                        progress(from + (to - from) * rows / total);
                    }
                }
            }
        }
    }

    internal static class StatDenoiserCommon
    {
        public const float FloatEpsilon = 1.1920929e-7f;

        public static float SafeDivide(float numerator, float denominator)
        {
            float mask = denominator != 0.0f ? 1.0f : 0.0f;
            return mask * numerator / (denominator + (1.0f - mask));
        }

        // The squared distance of the guides, weighted: the exponent that is added to the spatial one
        public static float GuideExponent(List<float[]> guides, List<float> factors, int centre, int neighbour)
        {
            float sum = 0.0f;
            for (int i = 0; i < guides.Count; ++i)
            {
                float[] guide = guides[i];
                float d0 = guide[3 * centre] - guide[3 * neighbour];
                float d1 = guide[3 * centre + 1] - guide[3 * neighbour + 1];
                float d2 = guide[3 * centre + 2] - guide[3 * neighbour + 2];
                sum += (d0 * d0 + d1 * d1 + d2 * d2) * factors[i];
            }
            return sum;
        }

        public static void BuildGuides(StatDenoiserSettings settings, float[] albedo, float[] normal, float[] colourGuide, List<float[]> guides, List<float> factors)
        {
            if (colourGuide != null)
            {
                float[] compressed = new float[colourGuide.Length];
                for (int i = 0; i < compressed.Length; ++i)
                {
                    compressed[i] = std.log(1.0f + std.max(colourGuide[i], 0.0f));
                }
                guides.Add(compressed);
                factors.Add(-0.5f / (settings.ColourGuideSigma * settings.ColourGuideSigma));
            }
            if (albedo != null)
            {
                guides.Add(albedo);
                factors.Add(-0.5f / (settings.AlbedoSigma * settings.AlbedoSigma));
            }
            if (normal != null)
            {
                guides.Add(normal);
                factors.Add(-0.5f / (settings.NormalSigma * settings.NormalSigma));
            }
        }

        public static int Clamp(int value, int low, int high)
        {
            return std.max(std.min(value, high), low);
        }

        // The entry of the table of the quantiles for the degrees of freedom index + 1; the last one for the larger counts
        public static float TableEntry(float[] table, int index)
        {
            if (index < 0)
            {
                index = 0;
            }
            return index < StudentT.TableSize ? table[index] : table[StudentT.MaximumIndex];
        }
    }

    // StatMC (2024)
    public static class StatMCDenoiser
    {
        // film: the mean of the samples of every pixel (RGB, 3 floats per pixel). transformIndex: the Box-Cox transform of the moments to test on (the paper
        // takes lambda 0.5, which is the one the film has to be asked for). The result is the filtered film
        public static float[] Denoise(StatMomentBuffer moments, float[] film, float[] albedo, float[] normal, StatDenoiserSettings settings, int transformIndex, float[] colourGuide = null, Func<double, bool> progress = null)
        {
            int width = moments.Width;
            int height = moments.Height;
            int pixelCount = width * height;
            float[] mean = moments.Mean[transformIndex];
            float[] m2 = moments.M2[transformIndex];
            float[] m3 = moments.M3[transformIndex];
            float[] table = StudentT.Table(settings.Alpha);

            // The mean with the correction for the skewness of Johnson and the discriminators
            float[] meanCorrected = new float[pixelCount * 3];
            float[] discriminator = new float[pixelCount * 3];
            for (int pixel = 0; pixel < pixelCount; ++pixel)
            {
                int count = moments.SampleCounts[pixel];
                float n = count;
                float t = StatDenoiserCommon.TableEntry(table, 2 * count - 3);
                for (int channel = 0; channel < 3; ++channel)
                {
                    int index = 3 * pixel + channel;
                    float s2 = m2[index] / (n - 1.0f);
                    float correction = s2 > StatDenoiserCommon.FloatEpsilon ? (m3[index] / n) / (6.0f * s2 * n) : 0.0f;
                    meanCorrected[index] = mean[index] + correction;
                    discriminator[index] = mean[index] * mean[index] - t * t * m2[index] / (n * (n - 1.0f));
                }
            }

            List<float[]> guides = new List<float[]>();
            List<float> factors = new List<float>();
            StatDenoiserCommon.BuildGuides(settings, albedo, normal, colourGuide, guides, factors);
            float spatialFactor = -0.5f / (settings.SpatialSigma * settings.SpatialSigma);
            int radius = settings.Radius;
            int radiusSquared = radius * radius;

            float[] result = new float[pixelCount * 3];
            RowProgress rows = new RowProgress(progress, height, 0.0, 1.0);
            Parallel.For(0, height, delegate (int centreY)
            {
                for (int centreX = 0; centreX < width; ++centreX)
                {
                    int centre = width * centreY + centreX;
                    float numerator0 = 0.0f;
                    float numerator1 = 0.0f;
                    float numerator2 = 0.0f;
                    float denominator = 0.0f;
                    for (int iY = centreY - radius; iY < centreY + radius; ++iY)
                    {
                        for (int iX = centreX - radius; iX < centreX + radius; ++iX)
                        {
                            int squaredDistance = (centreY - iY) * (centreY - iY) + (centreX - iX) * (centreX - iX);
                            if (squaredDistance > radiusSquared)
                            {
                                continue;
                            }
                            int y = StatDenoiserCommon.Clamp(iY, 0, height - 1);
                            int x = StatDenoiserCommon.Clamp(iX, 0, width - 1);
                            int neighbour = width * y + x;
                            if (iX == centreX && iY == centreY)
                            {
                                numerator0 += film[3 * neighbour];
                                numerator1 += film[3 * neighbour + 1];
                                numerator2 += film[3 * neighbour + 2];
                                denominator += 1.0f;
                            }
                            else
                            {
                                bool notDiscriminated = true;
                                for (int channel = 0; channel < 3; ++channel)
                                {
                                    float meanC = meanCorrected[3 * centre + channel];
                                    float meanI = meanCorrected[3 * neighbour + channel];
                                    if (!(discriminator[3 * centre + channel] + discriminator[3 * neighbour + channel] <= 2.0f * meanC * meanI))
                                    {
                                        notDiscriminated = false;
                                        break;
                                    }
                                }
                                if (notDiscriminated)
                                {
                                    float weight = std.exp(squaredDistance * spatialFactor + StatDenoiserCommon.GuideExponent(guides, factors, centre, neighbour));
                                    numerator0 += weight * film[3 * neighbour];
                                    numerator1 += weight * film[3 * neighbour + 1];
                                    numerator2 += weight * film[3 * neighbour + 2];
                                    denominator += weight;
                                }
                            }
                        }
                    }
                    result[3 * centre] = numerator0 / denominator;
                    result[3 * centre + 1] = numerator1 / denominator;
                    result[3 * centre + 2] = numerator2 / denominator;
                }
                rows.RowDone();
            });
            return result;
        }
    }

    // The result of the denoising of StatER: the denoised film, and the denoised variance of the mean of the samples (what the adaptive sampling takes)
    public sealed class StatERResult
    {
        public float[] Film;
        public float[] VarianceOfSamples;
        // The variance of the mean that the denoised film is: the weights squared times the variance of the mean of each pixel that went into it, over the sum of the weights squared
        public float[] VarianceOfMean;
    }

    // StatER (2025)
    public static class StatERDenoiser
    {
        private struct VarianceStatistics
        {
            public float JarqueBera;
            public float LogVariance0;
            public float LogVariance1;
            public float LogVariance2;
            public float ErrorVariance0;
            public float ErrorVariance1;
            public float ErrorVariance2;
        }

        // The correction of the variance of Pashchenko's LEVC kind (the variance of the samples that comes from the change of the mean over the pixel is taken out)
        private static float LevcVariance(float n, float m2, float c2X, float c2Y, float m1)
        {
            return m2 > 0.0f
                ? std.max(m2 - 4.0f * (std.abs(c2X * m1) + std.abs(c2Y * m1)) / n, StatDenoiserCommon.FloatEpsilon)
                : 0.0f;
        }

        private static float JarqueBera(float n, float eB2, float varB1, float varB2, float[] m2, float[] m3, float[] m4, int index)
        {
            float sum = 0.0f;
            for (int channel = 0; channel < 3; ++channel)
            {
                float centralMoment2 = m2[index + channel] / n;
                float centralMoment3 = m3[index + channel] / n;
                float centralMoment4 = m4[index + channel] / n;
                float skewness = StatDenoiserCommon.SafeDivide(centralMoment3, std.pow(centralMoment2, 1.5f));
                float kurtosis = StatDenoiserCommon.SafeDivide(centralMoment4, centralMoment2 * centralMoment2) - eB2;
                sum += skewness * skewness / varB1 + kurtosis * kurtosis / varB2;
            }
            return sum;
        }

        // Bonett's discriminators of the variance: the logarithm of the variance and the variance of that logarithm
        private static unsafe void BonettDiscriminators(float n, float nMinusOne, float nZ, float m2, float m4, float* logVariance, float* errorVariance)
        {
            *logVariance = std.log(n * m2 / (nZ * nMinusOne));
            *errorVariance = (n * n) / (nZ * nZ)
                * std.max((n * StatDenoiserCommon.SafeDivide(m4, m2 * m2) + 2.0f) / nMinusOne - 3.0f / n, 0.0f);
        }

        private static bool BonettTest(float z, VarianceStatistics centre, VarianceStatistics neighbour)
        {
            return std.abs(centre.LogVariance0 - neighbour.LogVariance0) > z * std.sqrt(centre.ErrorVariance0 + neighbour.ErrorVariance0)
                || std.abs(centre.LogVariance1 - neighbour.LogVariance1) > z * std.sqrt(centre.ErrorVariance1 + neighbour.ErrorVariance1)
                || std.abs(centre.LogVariance2 - neighbour.LogVariance2) > z * std.sqrt(centre.ErrorVariance2 + neighbour.ErrorVariance2);
        }

        // film: the mean of the samples of every pixel (the film as it was rendered). The moments need transform 0 (the samples as they are) and transform 1
        // (the Box-Cox transform with lambda 0.25 of the authors; further transforms are used the same way: the test of the variance is made on the one with the
        // lowest Jarque-Bera statistic of the pixel and its neighbour, and the test of the mean has to pass for all)
        public static unsafe StatERResult Denoise(StatMomentBuffer moments, float[] film, float[] albedo, float[] normal, StatDenoiserSettings settings, float[] colourGuide = null, Func<double, bool> progress = null)
        {
            int width = moments.Width;
            int height = moments.Height;
            int pixelCount = width * height;
            int transformCount = moments.TransformCount;
            if (transformCount < 2)
            {
                throw new ArgumentException("StatER needs the moments of a second, Box-Cox transform.");
            }
            float zVariance = (float)StudentT.NormalQuantile(settings.Alpha);
            float[] table = StudentT.Table(settings.Alpha);
            float[] squaredTable = new float[StudentT.TableSize];
            for (int i = 0; i < StudentT.TableSize; ++i)
            {
                squaredTable[i] = table[i] * table[i];
            }

            // The statistics of the pixels
            VarianceStatistics[][] statistics = new VarianceStatistics[transformCount][];
            float[][] levcVariance = new float[transformCount][];
            for (int transform = 0; transform < transformCount; ++transform)
            {
                statistics[transform] = new VarianceStatistics[pixelCount];
                levcVariance[transform] = new float[pixelCount * 3];
            }
            Parallel.For(0, pixelCount, delegate (int pixel)
            {
                float n = moments.SampleCounts[pixel];
                float nMinusOne = n - 1.0f;
                float nMinusTwo = n - 2.0f;
                float nMinusThree = n - 3.0f;
                float nPlusOne = n + 1.0f;
                float nPlusThree = n + 3.0f;
                float nPlusFive = n + 5.0f;
                float nZ = std.max(n - zVariance, 0.0f);
                // The corrections of Urzua of the expectation and variance of the skewness and kurtosis of a normal distribution
                float eB2 = 3.0f * nMinusOne / nPlusOne;
                float varB1 = 6.0f * nMinusTwo / (nPlusOne * nPlusThree);
                float varB2 = 24.0f * n * nMinusTwo * nMinusThree / (nPlusOne * nPlusOne * nPlusThree * nPlusFive);
                for (int transform = 0; transform < transformCount; ++transform)
                {
                    VarianceStatistics value = new VarianceStatistics();
                    value.JarqueBera = JarqueBera(n, eB2, varB1, varB2, moments.M2[transform], moments.M3[transform], moments.M4[transform], 3 * pixel);
                    BonettDiscriminators(n, nMinusOne, nZ, moments.M2[transform][3 * pixel], moments.M4[transform][3 * pixel], &value.LogVariance0, &value.ErrorVariance0);
                    BonettDiscriminators(n, nMinusOne, nZ, moments.M2[transform][3 * pixel + 1], moments.M4[transform][3 * pixel + 1], &value.LogVariance1, &value.ErrorVariance1);
                    BonettDiscriminators(n, nMinusOne, nZ, moments.M2[transform][3 * pixel + 2], moments.M4[transform][3 * pixel + 2], &value.LogVariance2, &value.ErrorVariance2);
                    statistics[transform][pixel] = value;
                    for (int channel = 0; channel < 3; ++channel)
                    {
                        int index = 3 * pixel + channel;
                        levcVariance[transform][index] = LevcVariance(n, moments.M2[transform][index], moments.C2X[transform][index], moments.C2Y[transform][index], moments.M1[transform][index]);
                    }
                }
            });

            List<float[]> guides = new List<float[]>();
            List<float> factors = new List<float>();
            StatDenoiserCommon.BuildGuides(settings, albedo, normal, colourGuide, guides, factors);
            float spatialFactor = -0.5f / (settings.SpatialSigma * settings.SpatialSigma);
            int radius = settings.Radius;
            int radiusSquared = radius * radius;

            // The denoising of the variances (the variance of the samples of every transform, and the one of the LEVC correction)
            float[][] varianceDenoised = new float[transformCount][];
            float[][] levcVarianceDenoised = new float[transformCount][];
            for (int transform = 0; transform < transformCount; ++transform)
            {
                varianceDenoised[transform] = new float[pixelCount * 3];
                levcVarianceDenoised[transform] = new float[pixelCount * 3];
            }
            RowProgress rows = new RowProgress(progress, height, 0.0, 0.5);
            Parallel.For(0, height, delegate (int centreY)
            {
                float[] numerator = new float[transformCount * 3];
                float[] levcNumerator = new float[transformCount * 3];
                for (int centreX = 0; centreX < width; ++centreX)
                {
                    int centre = width * centreY + centreX;
                    Array.Clear(numerator, 0, numerator.Length);
                    Array.Clear(levcNumerator, 0, levcNumerator.Length);
                    float denominator = 0.0f;
                    for (int iY = centreY - radius; iY < centreY + radius; ++iY)
                    {
                        for (int iX = centreX - radius; iX < centreX + radius; ++iX)
                        {
                            int squaredDistance = (centreY - iY) * (centreY - iY) + (centreX - iX) * (centreX - iX);
                            if (squaredDistance > radiusSquared)
                            {
                                continue;
                            }
                            int y = StatDenoiserCommon.Clamp(iY, 0, height - 1);
                            int x = StatDenoiserCommon.Clamp(iX, 0, width - 1);
                            int neighbour = width * y + x;
                            bool isCentre = iX == centreX && iY == centreY;
                            bool include = false;
                            if (!isCentre)
                            {
                                // The transform that is the most normal for both pixels is the one that is tested (the one with the lowest sum of the statistics of Jarque and Bera, the
                                // identity for a tie)
                                int best = 0;
                                float bestJarqueBera = statistics[0][centre].JarqueBera + statistics[0][neighbour].JarqueBera;
                                for (int transform = 1; transform < transformCount; ++transform)
                                {
                                    float jarqueBera = statistics[transform][centre].JarqueBera + statistics[transform][neighbour].JarqueBera;
                                    if (bestJarqueBera > jarqueBera)
                                    {
                                        best = transform;
                                        bestJarqueBera = jarqueBera;
                                    }
                                }
                                include = !BonettTest(zVariance, statistics[best][centre], statistics[best][neighbour]);
                            }
                            if (isCentre || include)
                            {
                                float weight = std.exp(squaredDistance * spatialFactor + StatDenoiserCommon.GuideExponent(guides, factors, centre, neighbour));
                                for (int transform = 0; transform < transformCount; ++transform)
                                {
                                    for (int channel = 0; channel < 3; ++channel)
                                    {
                                        numerator[3 * transform + channel] += weight * moments.M2[transform][3 * neighbour + channel];
                                        levcNumerator[3 * transform + channel] += weight * levcVariance[transform][3 * neighbour + channel];
                                    }
                                }
                                denominator += weight * (moments.SampleCounts[neighbour] - 1.0f);
                            }
                        }
                    }
                    for (int transform = 0; transform < transformCount; ++transform)
                    {
                        for (int channel = 0; channel < 3; ++channel)
                        {
                            varianceDenoised[transform][3 * centre + channel] = numerator[3 * transform + channel] / denominator;
                            levcVarianceDenoised[transform][3 * centre + channel] = levcNumerator[3 * transform + channel] / denominator;
                        }
                    }
                }
                rows.RowDone();
            });

            // The discriminators of the means: the variance of the mean of the pixel, from the denoised variance of the LEVC correction (cascaded: the variance of the
            // pixel itself when any channel of it is larger)
            float[][] discriminatorMean = new float[transformCount][];
            float[][] discriminator = new float[transformCount][];
            for (int transform = 0; transform < transformCount; ++transform)
            {
                discriminatorMean[transform] = transform == 0 ? film : moments.Mean[transform];
                discriminator[transform] = new float[pixelCount * 3];
            }
            Parallel.For(0, pixelCount, delegate (int pixel)
            {
                float n = moments.SampleCounts[pixel];
                for (int transform = 0; transform < transformCount; ++transform)
                {
                    float noisy0 = levcVariance[transform][3 * pixel] / (n - 1.0f);
                    float noisy1 = levcVariance[transform][3 * pixel + 1] / (n - 1.0f);
                    float noisy2 = levcVariance[transform][3 * pixel + 2] / (n - 1.0f);
                    float variance0 = levcVarianceDenoised[transform][3 * pixel];
                    float variance1 = levcVarianceDenoised[transform][3 * pixel + 1];
                    float variance2 = levcVarianceDenoised[transform][3 * pixel + 2];
                    if (noisy0 > variance0 || noisy1 > variance1 || noisy2 > variance2)
                    {
                        variance0 = noisy0;
                        variance1 = noisy1;
                        variance2 = noisy2;
                    }
                    discriminator[transform][3 * pixel] = variance0 / n;
                    discriminator[transform][3 * pixel + 1] = variance1 / n;
                    discriminator[transform][3 * pixel + 2] = variance2 / n;
                }
            });

            // The denoising of the film
            float[] result = new float[pixelCount * 3];
            float[] varianceOfMean = new float[pixelCount * 3];
            RowProgress filmRows = new RowProgress(progress, height, 0.5, 1.0);
            Parallel.For(0, height, delegate (int centreY)
            {
                for (int centreX = 0; centreX < width; ++centreX)
                {
                    int centre = width * centreY + centreX;
                    int centreCount = moments.SampleCounts[centre];
                    float numerator0 = 0.0f;
                    float numerator1 = 0.0f;
                    float numerator2 = 0.0f;
                    float denominator = 0.0f;
                    float varianceSum0 = 0.0f;
                    float varianceSum1 = 0.0f;
                    float varianceSum2 = 0.0f;
                    for (int iY = centreY - radius; iY < centreY + radius; ++iY)
                    {
                        for (int iX = centreX - radius; iX < centreX + radius; ++iX)
                        {
                            int squaredDistance = (centreY - iY) * (centreY - iY) + (centreX - iX) * (centreX - iX);
                            if (squaredDistance > radiusSquared)
                            {
                                continue;
                            }
                            int y = StatDenoiserCommon.Clamp(iY, 0, height - 1);
                            int x = StatDenoiserCommon.Clamp(iX, 0, width - 1);
                            int neighbour = width * y + x;
                            int neighbourCount = moments.SampleCounts[neighbour];
                            bool isCentre = iX == centreX && iY == centreY;
                            if (!isCentre)
                            {
                                float t2 = StatDenoiserCommon.TableEntry(squaredTable, centreCount + neighbourCount - 3);
                                bool different = false;
                                for (int transform = 0; transform < transformCount && !different; ++transform)
                                {
                                    for (int channel = 0; channel < 3; ++channel)
                                    {
                                        float meanC = discriminatorMean[transform][3 * centre + channel];
                                        float meanI = discriminatorMean[transform][3 * neighbour + channel];
                                        float discriminatorC = discriminator[transform][3 * centre + channel];
                                        float discriminatorI = discriminator[transform][3 * neighbour + channel];
                                        if (meanC * meanC - t2 * discriminatorC + meanI * meanI - t2 * discriminatorI - 2.0f * meanC * meanI > StatDenoiserCommon.FloatEpsilon)
                                        {
                                            different = true;
                                            break;
                                        }
                                    }
                                }
                                if (different)
                                {
                                    continue;
                                }
                            }
                            float weight = (isCentre ? 1.0f : std.exp(squaredDistance * spatialFactor + StatDenoiserCommon.GuideExponent(guides, factors, centre, neighbour)))
                                * std.min(centreCount, neighbourCount);
                            numerator0 += weight * film[3 * neighbour];
                            numerator1 += weight * film[3 * neighbour + 1];
                            numerator2 += weight * film[3 * neighbour + 2];
                            denominator += weight;
                            varianceSum0 += weight * weight * discriminator[0][3 * neighbour];
                            varianceSum1 += weight * weight * discriminator[0][3 * neighbour + 1];
                            varianceSum2 += weight * weight * discriminator[0][3 * neighbour + 2];
                        }
                    }
                    result[3 * centre] = numerator0 / denominator;
                    result[3 * centre + 1] = numerator1 / denominator;
                    result[3 * centre + 2] = numerator2 / denominator;
                    varianceOfMean[3 * centre] = varianceSum0 / (denominator * denominator);
                    varianceOfMean[3 * centre + 1] = varianceSum1 / (denominator * denominator);
                    varianceOfMean[3 * centre + 2] = varianceSum2 / (denominator * denominator);
                }
                filmRows.RowDone();
            });

            StatERResult output = new StatERResult();
            output.Film = result;
            output.VarianceOfSamples = varianceDenoised[0];
            output.VarianceOfMean = varianceOfMean;
            return output;
        }

        // The numbers of samples to add to every pixel to spend samplesPerPixel * (the number of pixels) more samples where they lower the error the most
        // (adaptive sampling by the Neyman allocation, with the denoised variance, as the code of the authors does it: 8 iterations of the allocation, in which the
        // pixels that would get fewer than 4 samples get 4 and the others share what is left)
        public static int[] TargetSamples(StatMomentBuffer moments, float[] varianceOfSamples, int samplesPerPixel)
        {
            int pixelCount = moments.Width * moments.Height;
            float[] error = new float[pixelCount];
            double totalError = 0.0;
            double totalCount = 0.0;
            for (int pixel = 0; pixel < pixelCount; ++pixel)
            {
                float n = moments.SampleCounts[pixel];
                float sum = 0.0f;
                for (int channel = 0; channel < 3; ++channel)
                {
                    sum += std.sqrt(std.max(moments.M2[0][3 * pixel + channel] / (n - 1.0f), varianceOfSamples[3 * pixel + channel]));
                }
                error[pixel] = sum;
                totalError += sum;
                totalCount += moments.SampleCounts[pixel];
            }
            double totalAvailable = totalCount + (double)pixelCount * samplesPerPixel;

            float[] targetFloat = new float[pixelCount];
            int[] target = new int[pixelCount];
            for (int iteration = 0; iteration < 8; ++iteration)
            {
                double sumFloat = 0.0;
                double sumInteger = 0.0;
                for (int pixel = 0; pixel < pixelCount; ++pixel)
                {
                    sumFloat += targetFloat[pixel];
                    sumInteger += target[pixel];
                }
                // (the target of a pixel can be negative, it has more samples than it should: that lowers what is available)
                double available = totalAvailable + sumFloat - sumInteger;
                for (int pixel = 0; pixel < pixelCount; ++pixel)
                {
                    targetFloat[pixel] = (float)(error[pixel] / totalError * available - moments.SampleCounts[pixel]);
                    target[pixel] = float.IsFinite(targetFloat[pixel]) ? std.max((int)std.rint(targetFloat[pixel]), 4) : 4;
                }
            }
            return target;
        }
    }
}
