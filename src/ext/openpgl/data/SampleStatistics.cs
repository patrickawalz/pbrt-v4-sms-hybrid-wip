// Port of Intel Open Path Guiding Library (Open PGL), openpgl/data/SampleStatistics.h
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Globalization;
using System.IO;
using static openpgl.Common;

namespace openpgl
{
    public struct SampleStatistics
    {
        public Vector3 mean;
        public Vector3 variance;
        public float numSamples;
        public float numZeroValueSamples;
        public BBox sampleBounds;

        // (the default member initializers of the C++ struct)
        public static SampleStatistics Create()
        {
            SampleStatistics s = new SampleStatistics();
            s.clear();
            return s;
        }

        public void clear()
        {
            mean = new Vector3(0.0f);
            variance = new Vector3(0.0f);
            numSamples = 0.0f;
            numZeroValueSamples = 0.0f;
            sampleBounds.lower = new Vector3(float.MaxValue);
            sampleBounds.upper = new Vector3(-float.MaxValue);
        }

        public void addSample(Vector3 sample)
        {
            numSamples++;
            float incWeight = 1.0f / (float)numSamples;
            OPENPGL_ASSERT(numSamples > 0.0f);
            OPENPGL_ASSERT(isvalid(incWeight));
            OPENPGL_ASSERT(incWeight >= 0.0f);
            Vector3 oldMean = mean;
            mean += (sample - oldMean) * incWeight;
            variance += (((sample - oldMean) * (sample - mean)) - variance) * incWeight;
            sampleBounds.extend(sample);
            OPENPGL_ASSERT(isValid());
        }

        public Vector3 getMean()
        {
            return mean;
        }

        public Vector3 getVariance()
        {
            return variance;
        }

        public BBox getSampleBounds()
        {
            return sampleBounds;
        }

        public Vector3 getSampleBoundsExtend()
        {
            return sampleBounds.upper - sampleBounds.lower;
        }

        public bool hasValidBoundRange()
        {
            bool validBoundRange = false;
            Vector3 boundExtend = sampleBounds.upper - sampleBounds.lower;
            if (boundExtend.x + boundExtend.y + boundExtend.z > 0.0f)
            {
                validBoundRange = true;
            }
            return validBoundRange;
        }

        public void decay(float a)
        {
            OPENPGL_ASSERT(a >= 0.0f);
            numSamples *= a;
            numZeroValueSamples *= a;
        }

        public float getNumSamples()
        {
            return numSamples;
        }

        public void addNumZeroValueSamples(int numZeroValueSamples)
        {
            this.numZeroValueSamples += numZeroValueSamples;
        }

        public float getNumZeroValueSamples()
        {
            return numZeroValueSamples;
        }

        public void split(byte splitDim, float splitPos, float decay, bool splitLower)
        {
            OPENPGL_ASSERT(decay > 0.0f && decay <= 1.0f);
            if (numSamples > 0.0f)
            {
                float newVariance = variance[splitDim];
                float stdDerivation = newVariance > 0.0f ? MathF.Sqrt(newVariance) : 0.0f;
                newVariance = newVariance - newVariance / 4.0f;
                variance[splitDim] = newVariance;
                if (splitLower)
                {
                    sampleBounds.lower[splitDim] = MathF.Max(splitPos, sampleBounds.lower[splitDim]);
                    mean[splitDim] = MathF.Min(sampleBounds.upper[splitDim], mean[splitDim] + stdDerivation / 2.0f);
                    // TODO: there are rare ocasions where this can happen (boarder of the head scene)
                    // find a way to handle these
                    // OPENPGL_ASSERT(mean[splitDim] >= sampleBounds.lower[splitDim]);
                    // mean[splitDim] += stdDerivation / 2.0f;
                }
                else
                {
                    sampleBounds.upper[splitDim] = MathF.Min(splitPos, sampleBounds.upper[splitDim]);
                    mean[splitDim] = MathF.Max(sampleBounds.lower[splitDim], mean[splitDim] - stdDerivation / 2.0f);
                    // OPENPGL_ASSERT(mean[splitDim] <= sampleBounds.upper[splitDim]);
                    // mean[splitDim] -= stdDerivation / 2.0f;
                }
                numSamples *= decay;
                numZeroValueSamples *= decay;
            }
        }

        public void merge(in SampleStatistics b)
        {
            if (numSamples + b.numSamples == 0)
            {
                return;
            }
            Vector3 meanA = mean;
            Vector3 meanB = b.mean;
            Vector3 varianceA = variance;
            Vector3 varianceB = b.variance;
            float numSamplesA = numSamples;
            float numSamplesB = b.numSamples;

            float weightA = numSamplesA / (numSamplesA + numSamplesB);
            float weightB = 1.0f - weightA;

            mean = meanA * weightA + meanB * weightB;
            numSamples += numSamplesB;
            // Simple version to calculate the variance of two merged distributions
            // variance = (weightA * (varianceA + meanA * meanA) + weightB * (varianceB + meanB * meanB)) - (mean * mean);
            // Numerical more stable version to calculate the variance of two merged distributions
            Vector3 meanDiffA = meanA - mean;
            Vector3 meanDiffB = meanB - mean;
            variance = (weightA * varianceA + weightB * varianceB) + (weightA * (meanDiffA * meanDiffA) + weightB * (meanDiffB * meanDiffB));
            variance.x = variance.x >= 0.0f ? variance.x : 0.0f;
            variance.y = variance.y >= 0.0f ? variance.y : 0.0f;
            variance.z = variance.z >= 0.0f ? variance.z : 0.0f;

            sampleBounds.extend(b.sampleBounds);
            numZeroValueSamples += b.numZeroValueSamples;
            OPENPGL_ASSERT(isValid());
        }

        public bool isValid()
        {
            bool valid = true;
            valid = valid && numSamples >= 0.0f;
            valid = valid && numZeroValueSamples >= 0.0f;
            OPENPGL_ASSERT(valid);
            valid = valid && isvalid(mean.x);
            valid = valid && isvalid(mean.y);
            valid = valid && isvalid(mean.z);
            OPENPGL_ASSERT(valid);
            valid = valid && float.IsFinite(variance.x);
            valid = valid && float.IsFinite(variance.y);
            valid = valid && float.IsFinite(variance.z);
            OPENPGL_ASSERT(valid);
            valid = valid && variance.x >= 0.0f;
            valid = valid && variance.y >= 0.0f;
            valid = valid && variance.z >= 0.0f;
            OPENPGL_ASSERT(valid);
            return valid;
        }

        // (operator() of the C++ struct, the reduction of two statistics)
        public static SampleStatistics merge(in SampleStatistics a, in SampleStatistics b)
        {
            SampleStatistics merged = a;
            merged.merge(b);
            return merged;
        }

        public string toString()
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            string ss = "SampleStatistics:\n";
            ss += "numSamples: " + numSamples.ToString("G5", c) + "\n";
            ss += "numZeroValueSamples: " + numZeroValueSamples.ToString("G5", c) + "\n";
            ss += "mean: " + mean[0].ToString("G5", c) + ",\t" + mean[1].ToString("G5", c) + ",\t" + mean[2].ToString("G5", c) + "\n";
            ss += "variance: " + variance[0].ToString("G5", c) + ",\t" + variance[1].ToString("G5", c) + ",\t" + variance[2].ToString("G5", c) + "\n";
            ss += "sampleBounds: [" + sampleBounds.lower[0].ToString("G5", c) + ",\t" + sampleBounds.lower[1].ToString("G5", c) + ",\t" + sampleBounds.lower[2].ToString("G5", c) + "] \t [" +
                  sampleBounds.upper[0].ToString("G5", c) + ",\t" + sampleBounds.upper[1].ToString("G5", c) + ",\t" + sampleBounds.upper[2].ToString("G5", c) + "] \n";
            return ss;
        }

        public void serialize(BinaryWriter stream)
        {
            write(stream, mean);
            write(stream, variance);
            stream.Write(numSamples);
            stream.Write(numZeroValueSamples);
            write(stream, sampleBounds);
        }

        public void deserialize(BinaryReader stream)
        {
            mean = readVector3(stream);
            variance = readVector3(stream);
            numSamples = stream.ReadSingle();
            numZeroValueSamples = stream.ReadSingle();
            sampleBounds = readBBox(stream);
        }

        public bool Equals(in SampleStatistics b)
        {
            bool equal = true;
            if (mean.x != b.mean.x || mean.y != b.mean.y || mean.z != b.mean.z || variance.x != b.variance.x || variance.y != b.variance.y || variance.z != b.variance.z ||
                numSamples != b.numSamples || sampleBounds.lower.x != b.sampleBounds.lower.x || sampleBounds.lower.y != b.sampleBounds.lower.y ||
                sampleBounds.lower.z != b.sampleBounds.lower.z || sampleBounds.upper.x != b.sampleBounds.upper.x || sampleBounds.upper.y != b.sampleBounds.upper.y ||
                sampleBounds.upper.z != b.sampleBounds.upper.z)
            {
                equal = false;
            }
            return equal;
        }
    }

    public struct IntegerSampleStatistics
    {
        // 2^18 number of bins
        public const float INTEGER_BINS = (float)(1 << 18);
        public const float INTEGER_SAMPLE_STATS_BOUND_SCALE = (1.0f + 2.0f / INTEGER_BINS);

        public Vector3i mean;
        public Vector3i variance;
        public uint numSamples;
        // measured sample bound in the discretized integer domain
        public BBoxi intSampleBounds;
        // actual measured sample bound (float)
        public BBox sampleBounds;

        public Vector3 sampleBoundsMin;
        public Vector3 sampleBoundsMax;

        // sample bound stats to center the collected samples before discretization
        public Vector3 sampleBoundsCenter;
        public Vector3 sampleBoundsHalfExtend;
        public Vector3 invSampleBoundsHalfExtend;

        // (the default constructor of the C++ struct)
        public static IntegerSampleStatistics Create()
        {
            IntegerSampleStatistics s = new IntegerSampleStatistics();
            s.mean = new Vector3i(0);
            s.variance = new Vector3i(0);
            s.numSamples = 0;
            s.intSampleBounds = new BBoxi(new Vector3i(int.MaxValue), new Vector3i(-int.MaxValue));
            s.sampleBounds = new BBox(new Vector3(float.MaxValue), new Vector3(-float.MaxValue));
            s.sampleBoundsMin = new Vector3(0);
            s.sampleBoundsMax = new Vector3(0);
            s.sampleBoundsCenter = new Vector3(0);
            s.sampleBoundsHalfExtend = new Vector3(0);
            s.invSampleBoundsHalfExtend = new Vector3(0);
            return s;
        }

        public IntegerSampleStatistics(BBox bounds)
        {
            mean = new Vector3i(0);
            variance = new Vector3i(0);
            numSamples = 0;
            intSampleBounds = new BBoxi(new Vector3i(int.MaxValue), new Vector3i(-int.MaxValue));
            sampleBounds = new BBox(new Vector3(float.MaxValue), new Vector3(-float.MaxValue));

            // scaling the boundary of the samples to avoid discretization problems at the boundaries
            BBox scaledBounds = bounds;
            Vector3 center = scaledBounds.center();
            scaledBounds.lower = center + INTEGER_SAMPLE_STATS_BOUND_SCALE * (scaledBounds.lower - center);
            scaledBounds.upper = center + INTEGER_SAMPLE_STATS_BOUND_SCALE * (scaledBounds.upper - center);

            sampleBoundsMin = scaledBounds.lower;
            sampleBoundsMax = scaledBounds.upper;
            sampleBoundsHalfExtend = (scaledBounds.upper - scaledBounds.lower) * 0.5f;
            // Checking and compenstaing for sampled bounds with dimensions of zero extend (e.g. plane)
            invSampleBoundsHalfExtend = new Vector3(0);
            invSampleBoundsHalfExtend.x = sampleBoundsHalfExtend.x > 0.0f ? 1.0f / sampleBoundsHalfExtend.x : 0.0f;
            invSampleBoundsHalfExtend.y = sampleBoundsHalfExtend.y > 0.0f ? 1.0f / sampleBoundsHalfExtend.y : 0.0f;
            invSampleBoundsHalfExtend.z = sampleBoundsHalfExtend.z > 0.0f ? 1.0f / sampleBoundsHalfExtend.z : 0.0f;
            sampleBoundsCenter = sampleBoundsMin + sampleBoundsHalfExtend;

            OPENPGL_ASSERT(isvalid(invSampleBoundsHalfExtend.x));
            OPENPGL_ASSERT(isvalid(invSampleBoundsHalfExtend.y));
            OPENPGL_ASSERT(isvalid(invSampleBoundsHalfExtend.z));
        }

        public void addSample(Vector3 sample)
        {
            numSamples++;
            Vector3 tmpSample = ((sample - sampleBoundsCenter) * invSampleBoundsHalfExtend);
            Vector3 tmpVariance = (tmpSample * tmpSample) * INTEGER_BINS;
            tmpSample = tmpSample * INTEGER_BINS;
            OPENPGL_ASSERT(isvalid(tmpSample.x));
            OPENPGL_ASSERT(isvalid(tmpSample.y));
            OPENPGL_ASSERT(isvalid(tmpSample.z));
            Vector3i iSample = new Vector3i((long)tmpSample.x, (long)tmpSample.y, (long)tmpSample.z);
            mean += iSample;
            variance += new Vector3i((long)tmpVariance.x, (long)tmpVariance.y, (long)tmpVariance.z);
            intSampleBounds.extend(iSample);
            sampleBounds.extend(new Vector3(sample.x, sample.y, sample.z));
            OPENPGL_ASSERT(isValid());
        }

        public void merge(in IntegerSampleStatistics b)
        {
            if (numSamples + b.numSamples == 0)
            {
                return;
            }
            mean += b.mean;
            variance += b.variance;
            numSamples += b.numSamples;
            intSampleBounds.extend(b.intSampleBounds);
            sampleBounds.extend(b.sampleBounds);
            OPENPGL_ASSERT(isValid());
        }

        public static IntegerSampleStatistics merge(in IntegerSampleStatistics a, in IntegerSampleStatistics b)
        {
            if (a.numSamples + b.numSamples == 0)
            {
                return a;
            }
            IntegerSampleStatistics stats = a;
            stats.mean += b.mean;
            stats.variance += b.variance;
            stats.numSamples += b.numSamples;
            stats.intSampleBounds.extend(b.intSampleBounds);
            stats.sampleBounds.extend(b.sampleBounds);
            OPENPGL_ASSERT(stats.isValid());
            return stats;
        }

        public bool isValid()
        {
            bool valid = true;
            valid = valid && variance.x >= 0;
            valid = valid && variance.y >= 0;
            valid = valid && variance.z >= 0;
            OPENPGL_ASSERT(valid);
            return valid;
        }

        public SampleStatistics getSampleStatistics()
        {
            SampleStatistics sampleStats = SampleStatistics.Create();
            if (numSamples > 0)
            {
                Vector3 lowerCollectedSampleBound = sampleBounds.lower;
                Vector3 upperCollectedSampleBound = sampleBounds.upper;
                Vector3 collectedSampleBoundExtend = (upperCollectedSampleBound - lowerCollectedSampleBound);
                Vector3 halfCollectedSampleBoundExtend = (upperCollectedSampleBound - lowerCollectedSampleBound) * 0.5f;
                Vector3 halfBinSize = new Vector3(0.5f / INTEGER_BINS) * sampleBoundsHalfExtend;

                float invNumSamples = 1.0f / (float)numSamples;
                Vector3 sampleMean = (new Vector3(mean.x, mean.y, mean.z) * invNumSamples);
                sampleMean = sampleMean / INTEGER_BINS;
                Vector3 sampleMeanBin = sampleMean;
                sampleMean = sampleMean * sampleBoundsHalfExtend;
                sampleMean += sampleBoundsCenter;

                // Ensuring that them sample mean position is inside the collected/measured sample bounds
                sampleMean.x = sampleMean.x <= lowerCollectedSampleBound.x ? lowerCollectedSampleBound.x + MathF.Min(halfCollectedSampleBoundExtend.x, halfBinSize.x) : sampleMean.x;
                sampleMean.y = sampleMean.y <= lowerCollectedSampleBound.y ? lowerCollectedSampleBound.y + MathF.Min(halfCollectedSampleBoundExtend.y, halfBinSize.y) : sampleMean.y;
                sampleMean.z = sampleMean.z <= lowerCollectedSampleBound.z ? lowerCollectedSampleBound.z + MathF.Min(halfCollectedSampleBoundExtend.z, halfBinSize.z) : sampleMean.z;

                sampleMean.x = sampleMean.x >= upperCollectedSampleBound.x ? upperCollectedSampleBound.x - MathF.Min(halfCollectedSampleBoundExtend.x, halfBinSize.x) : sampleMean.x;
                sampleMean.y = sampleMean.y >= upperCollectedSampleBound.y ? upperCollectedSampleBound.y - MathF.Min(halfCollectedSampleBoundExtend.y, halfBinSize.y) : sampleMean.y;
                sampleMean.z = sampleMean.z >= upperCollectedSampleBound.z ? upperCollectedSampleBound.z - MathF.Min(halfCollectedSampleBoundExtend.z, halfBinSize.z) : sampleMean.z;

                Vector3 sampleVariance = (new Vector3(variance.x, variance.y, variance.z) / (INTEGER_BINS)) * invNumSamples;
                sampleVariance = sampleVariance - sampleMeanBin * sampleMeanBin;
                sampleVariance = new Vector3(MathF.Max(0.0f, sampleVariance.x), MathF.Max(0.0f, sampleVariance.y), MathF.Max(0.0f, sampleVariance.z));
                // sampleVariance = Vector3(std::fabs(sampleVariance.x), std::fabs(sampleVariance.y), std::fabs(sampleVariance.z));
                sampleVariance = sampleVariance * (sampleBoundsHalfExtend * sampleBoundsHalfExtend);

                // Ensuring that the estimated variance is in the right bounds.
                sampleVariance.x = MathF.Min(collectedSampleBoundExtend.x * collectedSampleBoundExtend.x, sampleVariance.x);
                sampleVariance.y = MathF.Min(collectedSampleBoundExtend.y * collectedSampleBoundExtend.y, sampleVariance.y);
                sampleVariance.z = MathF.Min(collectedSampleBoundExtend.z * collectedSampleBoundExtend.z, sampleVariance.z);

                sampleStats.mean = sampleMean;
                sampleStats.numSamples = numSamples;
                sampleStats.variance = sampleVariance;
                // setting the variance to zero if the measured integer sample bound is zero
                sampleStats.variance.x = intSampleBounds.upper.x - intSampleBounds.lower.x <= 0 ? 0.0f : sampleStats.variance.x;
                sampleStats.variance.y = intSampleBounds.upper.y - intSampleBounds.lower.y <= 0 ? 0.0f : sampleStats.variance.y;
                sampleStats.variance.z = intSampleBounds.upper.z - intSampleBounds.lower.z <= 0 ? 0.0f : sampleStats.variance.z;
                // using the real (float) measured sample bound and not a transformed version of the integer sample bound for accuracy reasons
                sampleStats.sampleBounds = sampleBounds;
            }
            OPENPGL_ASSERT(sampleStats.isValid());
            return sampleStats;
        }
    }
}
