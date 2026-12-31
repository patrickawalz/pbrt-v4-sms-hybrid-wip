// Port of Intel Open Path Guiding Library (Open PGL), openpgl/directional/vmm/ParallaxAwareVonMisesFisherWeightedEMFactory.h, for
// ParallaxAwareVonMisesFisherMixture<8, 32, true>
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Globalization;
using System.IO;
using static openpgl.Common;
using static openpgl.Embree;

namespace openpgl
{
    public class ParallaxAwareVonMisesFisherWeightedEMFactory
    {
        public const float OPENPGL_MAX_KAPPA = 32000.0f;
        const float FLT_EPSILON = 1.1920929e-7f;
        const int VectorSize = ParallaxAwareVonMisesFisherMixture.VectorSize;
        const int NumVectors = ParallaxAwareVonMisesFisherMixture.NumVectors;
        const int MaxComponents = ParallaxAwareVonMisesFisherMixture.MaxComponents;

        public class Configuration
        {
            public ulong initK = VectorSize;
            public float initKappa = 5.0f;

            public ulong maxK = MaxComponents;
            public ulong maxEMIterrations = 100;

            public float maxKappa = OPENPGL_MAX_KAPPA;
            public float maxMeanCosine = VMM.KappaToMeanCosine(OPENPGL_MAX_KAPPA);
            public float convergenceThreshold = 0.005f;

            // MAP prior parameters
            // weight prior
            public float weightPrior = 0.01f;

            // concentration/meanCosine prior
            public float meanCosinePriorStrength = 0.2f;
            public float meanCosinePrior = 0.0f;

            public void init()
            {
                maxMeanCosine = VMM.KappaToMeanCosine(maxKappa);
            }

            public virtual void serialize(BinaryWriter stream)
            {
                stream.Write(initK);
                stream.Write(initKappa);

                stream.Write(maxK);
                stream.Write(maxEMIterrations);

                stream.Write(maxKappa);
                stream.Write(maxMeanCosine);
                stream.Write(convergenceThreshold);

                stream.Write(weightPrior);

                stream.Write(meanCosinePriorStrength);
                stream.Write(meanCosinePrior);
            }

            public virtual void deserialize(BinaryReader stream)
            {
                initK = stream.ReadUInt64();
                initKappa = stream.ReadSingle();

                maxK = stream.ReadUInt64();
                maxEMIterrations = stream.ReadUInt64();

                maxKappa = stream.ReadSingle();
                maxMeanCosine = stream.ReadSingle();
                convergenceThreshold = stream.ReadSingle();

                weightPrior = stream.ReadSingle();

                meanCosinePriorStrength = stream.ReadSingle();
                meanCosinePrior = stream.ReadSingle();
            }

            public virtual string toString()
            {
                CultureInfo c = CultureInfo.InvariantCulture;
                string ss = "Configuration:\n";
                ss += "\tinitKappa = " + initKappa.ToString(c) + "\n";
                ss += "\tmaxComponents = " + maxK + "\n";
                ss += "\tinitNumComponents = " + initK + "\n";
                ss += "\tmaxEMIterrations = " + maxEMIterrations + "\n";
                ss += "\tmaxKappa = " + maxKappa.ToString(c) + "\n";
                ss += "\tmaxMeanCosine = " + maxMeanCosine.ToString(c) + "\n";
                ss += "\tconvergenceThreshold = " + convergenceThreshold.ToString(c) + "\n";
                ss += "\tweightPrior = " + weightPrior.ToString(c) + "\n";
                ss += "\tmeanCosinePriorStrength = " + meanCosinePriorStrength.ToString(c) + "\n";
                ss += "\tmeanCosinePrior = " + meanCosinePrior.ToString(c) + "\n";
                ss += "\tparallaxCompensation = " + (ParallaxAwareVonMisesFisherMixture.ParallaxCompensation ? "1" : "0") + "\n";
                return ss;
            }

            public bool Equals(Configuration b)
            {
                bool equal = true;
                if (initK != b.initK || initKappa != b.initKappa || maxK != b.maxK || maxEMIterrations != b.maxEMIterrations || maxKappa != b.maxKappa ||
                    maxMeanCosine != b.maxMeanCosine || convergenceThreshold != b.convergenceThreshold || weightPrior != b.weightPrior ||
                    meanCosinePriorStrength != b.meanCosinePriorStrength || meanCosinePrior != b.meanCosinePrior)
                {
                    equal = false;
                }
                return equal;
            }
        }

        public struct FittingStatistics
        {
            public ulong numSamples;
            public ulong numIterations;
            public float summedWeightedLogLikelihood;
        }

        public struct PartialFittingMask
        {
            public vboolN mask;

            public void resetToFalse()
            {
                vbool vFalse = new vbool(false);
                for (int k = 0; k < ((MaxComponents + (VectorSize - 1)) / VectorSize); k++)
                {
                    mask[k] = vFalse;
                }
            }

            public void resetToTrue()
            {
                vbool vTrue = new vbool(true);
                for (int k = 0; k < ((MaxComponents + (VectorSize - 1)) / VectorSize); k++)
                {
                    mask[k] = vTrue;
                }
            }

            public void resetToTrue(ulong numComponents)
            {
                vbool vTrue = new vbool(true);
                int cnt = ((int)numComponents + VectorSize - 1) / VectorSize;
                for (int k = 0; k < cnt; k++)
                {
                    mask[k] = vTrue;
                }
                int quot = (int)numComponents / VectorSize, rem = (int)numComponents % VectorSize;
                // (with numComponents == MaxComponents the C++ clears mask[NumVectors], past the end of the array)
                if (quot < NumVectors)
                {
                    for (int k = rem; k < VectorSize; k++)
                    {
                        clear(ref mask[quot], k);
                    }
                }
            }

            public void setToTrue(ulong idx)
            {
                set(ref mask[(int)idx / VectorSize], (int)idx % VectorSize);
            }

            public void setToFalse(ulong idx)
            {
                clear(ref mask[(int)idx / VectorSize], (int)idx % VectorSize);
            }

            public bool get(ulong idx)
            {
                return Embree.get(mask[(int)idx / VectorSize], (int)idx % VectorSize);
            }

            public string toString()
            {
                string ss = "PartialFittingMask:\n";
                for (int k = 0; k < MaxComponents; k++)
                {
                    ss += "mask[" + k + "]: " + (mask[k / VectorSize][k % VectorSize] ? "1" : "0") + "\n";
                }
                return ss;
            }
        }

        public struct SufficientStatistics
        {
            public Vec3vN sumOfWeightedDirections;
            public vfloatN sumOfWeightedStats;

            public float sumWeights;
            // number of effective samples for the fit this number can be smaller than overallNumSamples
            // due to decaying the statistics
            public float numSamples;
            // the total number of samples used for fitting without the decay
            public float overallNumSamples;
            // Number of mixture components
            public ulong numComponents;
            // If the statistics are already normalized or not
            public bool normalized;

            public float norm;
            public float inv_norm;

            public vfloatN sumOfDistanceWeightes;
            // (OPENPGL_VSP_GUIDING: the volume scattering probability guiding of Open PGL 0.8, which the port has on)
            public vfloatN volumeContributionWeights;
            public vfloatN surfaceContributionWeights;
            public vfloatN volumeSampleNumberWeights;
            public vfloatN surfaceSampleNumberWeights;

            // (the default member initializers of the C++ struct)
            public static SufficientStatistics Create()
            {
                SufficientStatistics stats = new SufficientStatistics();
                stats.sumWeights = 0.0f;
                stats.numSamples = 0.0f;
                stats.overallNumSamples = 0.0f;
                stats.numComponents = MaxComponents;
                stats.normalized = false;
                stats.norm = 1.0f;
                stats.inv_norm = 1.0f;
                return stats;
            }

            // operator+=
            public void add(in SufficientStatistics stats)
            {
                OPENPGL_ASSERT(this.numComponents == stats.numComponents);
                // TODO: check for normalization
                if ((this.overallNumSamples > 0.0f && !this.normalized) || (stats.overallNumSamples > 0.0f && !stats.normalized))
                {
                    Console.WriteLine("ERROR: normalization");
                }
                int cnt = ((int)numComponents + VectorSize - 1) / VectorSize;

                this.sumWeights += stats.sumWeights;
                this.numSamples += stats.numSamples;
                this.overallNumSamples += stats.overallNumSamples;
                for (int k = 0; k < cnt; k++)
                {
                    this.sumOfWeightedDirections[k] += stats.sumOfWeightedDirections[k];
                    this.sumOfWeightedStats[k] += stats.sumOfWeightedStats[k];

                    this.sumOfDistanceWeightes[k] += stats.sumOfDistanceWeightes[k];
                }
                this.norm = this.numSamples / this.sumWeights;
                this.inv_norm = this.sumWeights / this.numSamples;
            }

            public void serialize(BinaryWriter stream)
            {
                VMM.serializeVec3Vectors(stream, ref sumOfWeightedDirections);
                VMM.serializeFloatVectors(stream, ref sumOfWeightedStats);
                VMM.serializeFloatVectors(stream, ref sumOfDistanceWeightes);
                VMM.serializeFloatVectors(stream, ref volumeContributionWeights);
                VMM.serializeFloatVectors(stream, ref surfaceContributionWeights);
                VMM.serializeFloatVectors(stream, ref volumeSampleNumberWeights);
                VMM.serializeFloatVectors(stream, ref surfaceSampleNumberWeights);

                stream.Write(sumWeights);
                stream.Write(numSamples);
                stream.Write(overallNumSamples);
                stream.Write(numComponents);
                stream.Write(normalized);
                stream.Write(norm);
                stream.Write(inv_norm);
            }

            public void deserialize(BinaryReader stream)
            {
                VMM.deserializeVec3Vectors(stream, ref sumOfWeightedDirections);
                VMM.deserializeFloatVectors(stream, ref sumOfWeightedStats);
                VMM.deserializeFloatVectors(stream, ref sumOfDistanceWeightes);
                VMM.deserializeFloatVectors(stream, ref volumeContributionWeights);
                VMM.deserializeFloatVectors(stream, ref surfaceContributionWeights);
                VMM.deserializeFloatVectors(stream, ref volumeSampleNumberWeights);
                VMM.deserializeFloatVectors(stream, ref surfaceSampleNumberWeights);

                sumWeights = stream.ReadSingle();
                numSamples = stream.ReadSingle();
                overallNumSamples = stream.ReadSingle();
                numComponents = stream.ReadUInt64();
                normalized = stream.ReadBoolean();
                norm = stream.ReadSingle();
                inv_norm = stream.ReadSingle();
            }

            public void clear(ulong _numComponents)
            {
                Vec3v vecZeros = new Vec3v(new vfloat(0.0f));
                vfloat zeros = new vfloat(0.0f);

                numComponents = _numComponents;

                int cnt = ((int)numComponents + VectorSize - 1) / VectorSize;

                for (int k = 0; k < cnt; k++)
                {
                    sumOfWeightedDirections[k] = vecZeros;
                    sumOfWeightedStats[k] = zeros;

                    sumOfDistanceWeightes[k] = zeros;
                    volumeContributionWeights[k] = zeros;
                    surfaceContributionWeights[k] = zeros;
                    volumeSampleNumberWeights[k] = zeros;
                    surfaceSampleNumberWeights[k] = zeros;
                }

                sumWeights = 0.0f;
                numSamples = 0.0f;
                overallNumSamples = 0.0f;
                normalized = false;
                norm = 1.0f;
                inv_norm = 1.0f;
            }

            public void clearComponentStats(ulong idx)
            {
                int quot = (int)idx / VectorSize, rem = (int)idx % VectorSize;

                sumOfWeightedDirections[quot].x[rem] = 0.0f;
                sumOfWeightedDirections[quot].y[rem] = 0.0f;
                sumOfWeightedDirections[quot].z[rem] = 0.0f;
                sumOfWeightedStats[quot][rem] = 0.0f;

                sumOfDistanceWeightes[quot][rem] = 0.0f;
                volumeContributionWeights[quot][rem] = 0.0f;
                surfaceContributionWeights[quot][rem] = 0.0f;
                volumeSampleNumberWeights[quot][rem] = 0.0f;
                surfaceSampleNumberWeights[quot][rem] = 0.0f;
            }

            public void clearAll()
            {
                clear(MaxComponents);
            }

            public void normalize(float _numSamples)
            {
                int cnt = ((int)numComponents + VectorSize - 1) / VectorSize;
                numSamples = _numSamples;

                vfloat sumWeightedStatsVec = new vfloat(0.0f);

                for (int k = 0; k < cnt; k++)
                {
                    sumWeightedStatsVec += sumOfWeightedStats[k];
                }
                sumWeights = reduce_add(sumWeightedStatsVec);
                norm = sumWeights > FLT_EPSILON ? _numSamples / sumWeights : 1.0f;
                inv_norm = _numSamples > FLT_EPSILON ? sumWeights / _numSamples : 1.0f;
                vfloat normVec = new vfloat(_numSamples / sumWeights);

                for (int k = 0; k < cnt; k++)
                {
                    sumOfWeightedDirections[k] *= normVec;
                    sumOfWeightedStats[k] *= normVec;
                }
                normalized = true;
                overallNumSamples = numSamples;
            }

            public bool isNormalized()
            {
                return normalized;
            }

            static void swap(ref vfloat a, int ia, ref vfloat b, int ib)
            {
                float tmp = a[ia];
                a[ia] = b[ib];
                b[ib] = tmp;
            }

            public void mergeComponentStats(ulong idx0, ulong idx1)
            {
                int quot0 = (int)idx0 / VectorSize, rem0 = (int)idx0 % VectorSize;
                int quot1 = (int)idx1 / VectorSize, rem1 = (int)idx1 % VectorSize;

                // merging the statistics of the component 0 and 1
                sumOfWeightedDirections[quot0].x[rem0] += sumOfWeightedDirections[quot1].x[rem1];
                sumOfWeightedDirections[quot0].y[rem0] += sumOfWeightedDirections[quot1].y[rem1];
                sumOfWeightedDirections[quot0].z[rem0] += sumOfWeightedDirections[quot1].z[rem1];
                sumOfWeightedStats[quot0][rem0] += sumOfWeightedStats[quot1][rem1];

                sumOfDistanceWeightes[quot0][rem0] += sumOfDistanceWeightes[quot1][rem1];
                volumeContributionWeights[quot0][rem0] += volumeContributionWeights[quot1][rem1];
                surfaceContributionWeights[quot0][rem0] += surfaceContributionWeights[quot1][rem1];
                volumeSampleNumberWeights[quot0][rem0] += volumeSampleNumberWeights[quot1][rem1];
                surfaceSampleNumberWeights[quot0][rem0] += surfaceSampleNumberWeights[quot1][rem1];

                swapComponentStats(idx1, numComponents - 1);
                clearComponentStats(numComponents - 1);

                numComponents--;
            }

            public void splitComponentsStats(ulong idx0, ulong idx1, Vector3 meanDirection0, Vector3 meanDirection1, float meanCosine0, float meanCosine1)
            {
                int quotI = (int)idx0 / VectorSize, remI = (int)idx0 % VectorSize;
                int quotJ = (int)idx1 / VectorSize, remJ = (int)idx1 % VectorSize;

                float sumStatsWeight = sumOfWeightedStats[quotI][remI];
                sumStatsWeight /= 2.0f;
                OPENPGL_ASSERT(sumStatsWeight > 0.0f);
                sumOfWeightedStats[quotI][remI] = sumStatsWeight;
                sumOfWeightedDirections[quotI].x[remI] = meanDirection0.x * meanCosine0 * sumStatsWeight;
                sumOfWeightedDirections[quotI].y[remI] = meanDirection0.y * meanCosine0 * sumStatsWeight;
                sumOfWeightedDirections[quotI].z[remI] = meanDirection0.z * meanCosine0 * sumStatsWeight;

                sumOfWeightedStats[quotJ][remJ] = sumStatsWeight;
                sumOfWeightedDirections[quotJ].x[remJ] = meanDirection1.x * meanCosine1 * sumStatsWeight;
                sumOfWeightedDirections[quotJ].y[remJ] = meanDirection1.y * meanCosine1 * sumStatsWeight;
                sumOfWeightedDirections[quotJ].z[remJ] = meanDirection1.z * meanCosine1 * sumStatsWeight;

                float tmp = sumOfDistanceWeightes[quotI][remI] * 0.5f;
                sumOfDistanceWeightes[quotI][remI] = tmp;
                sumOfDistanceWeightes[quotJ][remJ] = tmp;
                float weight0 = 0.5f;
                float weight1 = 0.5f;
                volumeContributionWeights[quotJ][remJ] = weight1 * volumeContributionWeights[quotI][remI];
                volumeContributionWeights[quotI][remI] *= weight0;
                surfaceContributionWeights[quotJ][remJ] = weight1 * surfaceContributionWeights[quotI][remI];
                surfaceContributionWeights[quotI][remI] *= weight0;
                volumeSampleNumberWeights[quotJ][remJ] = weight1 * volumeSampleNumberWeights[quotI][remI];
                volumeSampleNumberWeights[quotI][remI] *= weight0;
                surfaceSampleNumberWeights[quotJ][remJ] = weight1 * surfaceSampleNumberWeights[quotI][remI];
                surfaceSampleNumberWeights[quotI][remI] *= weight0;

                numComponents += 1;
            }

            public void swapComponentStats(ulong idx0, ulong idx1)
            {
                int quot0 = (int)idx0 / VectorSize, rem0 = (int)idx0 % VectorSize;
                int quot1 = (int)idx1 / VectorSize, rem1 = (int)idx1 % VectorSize;

                swap(ref sumOfWeightedDirections[quot0].x, rem0, ref sumOfWeightedDirections[quot1].x, rem1);
                swap(ref sumOfWeightedDirections[quot0].y, rem0, ref sumOfWeightedDirections[quot1].y, rem1);
                swap(ref sumOfWeightedDirections[quot0].z, rem0, ref sumOfWeightedDirections[quot1].z, rem1);
                swap(ref sumOfWeightedStats[quot0], rem0, ref sumOfWeightedStats[quot1], rem1);

                swap(ref sumOfDistanceWeightes[quot0], rem0, ref sumOfDistanceWeightes[quot1], rem1);
                swap(ref volumeContributionWeights[quot0], rem0, ref volumeContributionWeights[quot1], rem1);
                swap(ref surfaceContributionWeights[quot0], rem0, ref surfaceContributionWeights[quot1], rem1);
                swap(ref volumeSampleNumberWeights[quot0], rem0, ref volumeSampleNumberWeights[quot1], rem1);
                swap(ref surfaceSampleNumberWeights[quot0], rem0, ref surfaceSampleNumberWeights[quot1], rem1);
            }

            public void maskedReplace(in PartialFittingMask mask, in SufficientStatistics stats)
            {
                vfloat newSumWeights = new vfloat(0.0f);
                for (int k = 0; k < ((MaxComponents + (VectorSize - 1)) / VectorSize); k++)
                {
                    sumOfWeightedDirections[k] = select(mask.mask[k], stats.sumOfWeightedDirections[k], sumOfWeightedDirections[k]);
                    sumOfWeightedStats[k] = select(mask.mask[k], stats.sumOfWeightedStats[k], sumOfWeightedStats[k]);
                    newSumWeights += sumOfWeightedStats[k];

                    sumOfDistanceWeightes[k] = select(mask.mask[k], stats.sumOfDistanceWeightes[k], sumOfDistanceWeightes[k]);
                }

                if (normalized)
                {
                    numSamples = reduce_add(newSumWeights);
                }
                else
                {
                    sumWeights = reduce_add(newSumWeights);
                }
                norm = numSamples / sumWeights;
                inv_norm = sumWeights / numSamples;
            }

            public void decay(float alpha)
            {
                vfloat a = new vfloat(alpha);
                for (int k = 0; k < NumVectors; k++)
                {
                    sumOfWeightedDirections[k].x *= a;
                    sumOfWeightedDirections[k].y *= a;
                    sumOfWeightedDirections[k].z *= a;
                    sumOfWeightedStats[k] *= a;

                    sumOfDistanceWeightes[k] *= a;
                    volumeContributionWeights[k] *= a;
                    surfaceContributionWeights[k] *= a;
                    volumeSampleNumberWeights[k] *= a;
                    surfaceSampleNumberWeights[k] *= a;
                }

                numSamples *= alpha;
                sumWeights *= alpha;
            }

            public void applyParallaxShift(in ParallaxAwareVonMisesFisherMixture vmm, Vector3 shift)
            {
                if (Common.length(shift) < FLT_EPSILON)
                {
                    return;
                }
                int cnt = ((int)vmm._numComponents + VectorSize - 1) / VectorSize;
                vfloat zeros = new vfloat(0.0f);

                for (int k = 0; k < cnt; k++)
                {
                    Vec3v suffDirections = sumOfWeightedDirections[k];
                    vfloat suffMeanCosines = Embree.length(suffDirections);
                    suffDirections /= suffMeanCosines;
                    suffDirections *= vmm._distances[k];
                    suffDirections += new Vec3v(shift);

                    vfloat length = Embree.length(suffDirections);
                    suffDirections /= length;
                    suffDirections *= suffMeanCosines;

                    sumOfWeightedDirections[k] =
                        select((vmm._distances[k] > zeros) & (suffMeanCosines > zeros) & (length > new vfloat(FLT_EPSILON)), suffDirections, sumOfWeightedDirections[k]);
                }
            }

            public float getNumSamples()
            {
                return numSamples;
            }

            public float getSumWeights()
            {
                return sumWeights;
            }

            public float getMeanSamplesWeights()
            {
                return sumWeights / numSamples;
            }

            public void setNumComponents(ulong numComponents)
            {
                this.numComponents = numComponents;
            }

            public ulong getNumComponents()
            {
                return this.numComponents;
            }

            public string toString()
            {
                CultureInfo c = CultureInfo.InvariantCulture;
                string ss = "SufficientStatistics:\n";
                ss += "\tsumWeights = " + sumWeights.ToString("G10", c) + "\n";
                ss += "\tnumSamples = " + numSamples.ToString("G10", c) + "\n";
                ss += "\toverallNumSamples = " + overallNumSamples.ToString("G10", c) + "\n";
                ss += "\tnumComponents = " + numComponents + "\n";
                ss += "\tisNormalized = " + (normalized ? "1" : "0") + "\n";
                ss += "\tnorm = " + norm.ToString("G10", c) + "\n";
                ss += "\tinv_norm = " + inv_norm.ToString("G10", c) + "\n";
                float sumWeightedStats = 0.0f;
                for (int k = 0; k < MaxComponents; k++)
                {
                    int i = k / VectorSize;
                    int j = k % VectorSize;
                    ss += "\tstat[" + k + "]:" + "\tsumWeightedStats = " + sumOfWeightedStats[i][j].ToString("G10", c) + "\tsumWeightedStats = " +
                          (sumOfWeightedStats[i][j] * inv_norm).ToString("G10", c) + "\tsumWeightedDirections = [" + sumOfWeightedDirections[i].x[j].ToString("G10", c) + ",\t" +
                          sumOfWeightedDirections[i].y[j].ToString("G10", c) + ",\t" + sumOfWeightedDirections[i].z[j].ToString("G10", c) + "]" + "\tsumWeightedDistanceWeights = " +
                          sumOfDistanceWeightes[i][j].ToString("G10", c) + "\n";
                    sumWeightedStats += sumOfWeightedStats[i][j];
                }
                ss += "\tsumWeightedStats = " + sumWeightedStats.ToString("G10", c) + "\n";
                return ss;
            }

            public bool isValid()
            {
                bool valid = true;

                for (int k = 0; k < (int)numComponents; k++)
                {
                    int quot = k / VectorSize, rem = k % VectorSize;
                    valid = valid && isvalid(sumOfWeightedDirections[quot].x[rem]);
                    OPENPGL_ASSERT(valid);
                    valid = valid && isvalid(sumOfWeightedDirections[quot].y[rem]);
                    OPENPGL_ASSERT(valid);
                    valid = valid && isvalid(sumOfWeightedDirections[quot].z[rem]);
                    OPENPGL_ASSERT(valid);

                    valid = valid && isvalid(sumOfWeightedStats[quot][rem]);
                    valid = valid && sumOfWeightedStats[quot][rem] >= 0.0f;
                    OPENPGL_ASSERT(valid);

                    valid = valid && isvalid(sumOfDistanceWeightes[quot][rem]);
                    valid = valid && sumOfDistanceWeightes[quot][rem] >= 0.0f;
                    OPENPGL_ASSERT(valid);
                    valid = valid && isvalid(volumeContributionWeights[quot][rem]);
                    valid = valid && volumeContributionWeights[quot][rem] >= 0.0f;
                    OPENPGL_ASSERT(valid);
                    valid = valid && isvalid(surfaceContributionWeights[quot][rem]);
                    valid = valid && surfaceContributionWeights[quot][rem] >= 0.0f;
                    OPENPGL_ASSERT(valid);
                    valid = valid && isvalid(volumeSampleNumberWeights[quot][rem]);
                    valid = valid && volumeSampleNumberWeights[quot][rem] >= 0.0f;
                    OPENPGL_ASSERT(valid);
                    valid = valid && isvalid(surfaceSampleNumberWeights[quot][rem]);
                    valid = valid && surfaceSampleNumberWeights[quot][rem] >= 0.0f;
                    OPENPGL_ASSERT(valid);
                }
                for (int k = (int)numComponents; k < MaxComponents; k++)
                {
                    int quot = k / VectorSize, rem = k % VectorSize;
                    valid = valid && sumOfWeightedDirections[quot].x[rem] == 0.0f;
                    OPENPGL_ASSERT(valid);
                    valid = valid && sumOfWeightedDirections[quot].y[rem] == 0.0f;
                    OPENPGL_ASSERT(valid);
                    valid = valid && sumOfWeightedDirections[quot].z[rem] == 0.0f;
                    OPENPGL_ASSERT(valid);

                    valid = valid && sumOfWeightedStats[quot][rem] == 0.0f;
                    OPENPGL_ASSERT(valid);

                    valid = valid && isvalid(sumOfDistanceWeightes[quot][rem]);
                    valid = valid && sumOfDistanceWeightes[quot][rem] == 0.0f;
                    OPENPGL_ASSERT(valid);
                    valid = valid && isvalid(volumeContributionWeights[quot][rem]);
                    valid = valid && volumeContributionWeights[quot][rem] == 0.0f;
                    OPENPGL_ASSERT(valid);
                    valid = valid && isvalid(surfaceContributionWeights[quot][rem]);
                    valid = valid && surfaceContributionWeights[quot][rem] == 0.0f;
                    OPENPGL_ASSERT(valid);
                    valid = valid && isvalid(volumeSampleNumberWeights[quot][rem]);
                    valid = valid && volumeSampleNumberWeights[quot][rem] == 0.0f;
                    OPENPGL_ASSERT(valid);
                    valid = valid && isvalid(surfaceSampleNumberWeights[quot][rem]);
                    valid = valid && surfaceSampleNumberWeights[quot][rem] == 0.0f;
                    OPENPGL_ASSERT(valid);
                }

                valid = valid && isvalid(numSamples);
                valid = valid && numSamples >= 0.0f;
                OPENPGL_ASSERT(valid);

                valid = valid && isvalid(sumWeights);
                valid = valid && sumWeights >= 0.0f;
                OPENPGL_ASSERT(valid);

                return valid;
            }

            public bool Equals(in SufficientStatistics b)
            {
                bool equal = true;
                if (sumWeights != b.sumWeights || numSamples != b.numSamples || normalized != b.normalized || overallNumSamples != b.overallNumSamples ||
                    numComponents != b.numComponents)
                {
                    equal = false;
                }

                for (int k = 0; k < NumVectors; k++)
                {
                    if (any(vfloat.ne(sumOfWeightedDirections[k].x, b.sumOfWeightedDirections[k].x)) || any(vfloat.ne(sumOfWeightedDirections[k].y, b.sumOfWeightedDirections[k].y)) ||
                        any(vfloat.ne(sumOfWeightedDirections[k].z, b.sumOfWeightedDirections[k].z)) || any(vfloat.ne(sumOfWeightedStats[k], b.sumOfWeightedStats[k])) ||
                        any(vfloat.ne(sumOfDistanceWeightes[k], b.sumOfDistanceWeightes[k])))
                    {
                        equal = false;
                    }
                }
                return equal;
            }
        }

        public struct UnassignedSamplesStatistics
        {
            public float sumOfUnassignedWeights;
            public Vector3 sumUnassignedWeightedDirections;

            public void clear()
            {
                sumOfUnassignedWeights = 0.0f;
                sumUnassignedWeightedDirections = new Vector3(0.0f);
            }

            public bool isValid()
            {
                bool valid = true;
                valid = valid && isvalid(sumOfUnassignedWeights);
                valid = valid && sumOfUnassignedWeights >= 0.0f;
                OPENPGL_ASSERT(valid);
                valid = valid && isvalid(sumUnassignedWeightedDirections.x);
                valid = valid && isvalid(sumUnassignedWeightedDirections.y);
                valid = valid && isvalid(sumUnassignedWeightedDirections.z);
                OPENPGL_ASSERT(valid);
                return valid;
            }
        }

        public ParallaxAwareVonMisesFisherWeightedEMFactory()
        {
            _initUniformDirections();
        }

        public void InitUniformVMM(ref ParallaxAwareVonMisesFisherMixture vmm, int numComponents, float kappa)
        {
            vmm._numComponents = (ulong)numComponents;

            int nComp = (int)vmm._numComponents;
            float weight = 1.0f / (float)vmm._numComponents;
            int n = 0;
            for (int i = 0; i < NumVectors; i++)
            {
                vmm._meanDirections[i] = _uniformDirections[(nComp - 1) * NumVectors + i];
                for (int j = 0; j < VectorSize; j++)
                {
                    if (n < nComp)
                    {
                        vmm._kappas[i][j] = kappa;
                        vmm._weights[i][j] = weight;
                    }
                    else
                    {
                        vmm._kappas[i][j] = 0.0f;
                        vmm._weights[i][j] = 0.0f;
                        vmm._normalizations[i][j] = ONE_OVER_FOUR_PI;
                        vmm._eMinus2Kappa[i][j] = 1.0f;
                        vmm._meanCosines[i][j] = 0.0f;
                    }
                    n++;
                }
            }
            vmm._calculateNormalization();
            vmm._calculateMeanCosines();
        }

        void _initUniformDirections()
        {
            const float gr = 1.618033988749895f;

            for (int l = 0; l < MaxComponents; l++)
            {
                /// distributes samples l+1 uniform samples over the sphere
                /// based on "Spherical Fibonacci Point Sets for Illumination Integrals"
                int n = 0;
                for (int k = 0; k < NumVectors; k++)
                {
                    for (int i = 0; i < VectorSize; i++)
                    {
                        ref Vec3v directions = ref _uniformDirections[l * NumVectors + k];
                        if (n < l + 1)
                        {
                            float phi = 2.0f * M_PI_F * ((float)n / gr);
                            float z = 1.0f - ((2.0f * n + 1.0f) / (float)(l + 1));
                            float theta = MathF.Acos(z);

                            Vector3 mu = sphericalDirection(theta, phi);
                            directions.x[i] = mu[0];
                            directions.y[i] = mu[1];
                            directions.z[i] = mu[2];
                        }
                        else
                        {
                            directions.x[i] = 0.0f;
                            directions.y[i] = 0.0f;
                            directions.z[i] = 1.0f;
                        }
                        n++;
                    }
                }
            }
        }

        public ParallaxAwareVonMisesFisherMixture VMMfromSufficientStatistics(in SufficientStatistics suffStats, Configuration cfg)
        {
            ParallaxAwareVonMisesFisherMixture vmm = ParallaxAwareVonMisesFisherMixture.Create();
            vmm._numComponents = suffStats.numComponents;
            weightedMaximumAPosteriorStep(ref vmm, suffStats, cfg);
            return vmm;
        }

        public void fitMixture(ref ParallaxAwareVonMisesFisherMixture vmm, ref SufficientStatistics stats, ReadOnlySpan<SampleData> samples, Configuration cfg,
                               ref FittingStatistics fitStats)
        {
            ulong numComponents = cfg.initK;
            this.InitUniformVMM(ref vmm, (int)numComponents, cfg.initKappa);
            stats.clear(numComponents);
            stats.normalized = true;

            updateMixture(ref vmm, ref stats, samples, cfg, ref fitStats);
        }

        void handleUnassignedSampleStats(ref UnassignedSamplesStatistics unassignedStats, ref ParallaxAwareVonMisesFisherMixture vmm, ref SufficientStatistics currentStats,
                                         ref SufficientStatistics previousStats)
        {
            int quot = (int)currentStats.numComponents / VectorSize, rem = (int)currentStats.numComponents % VectorSize;
            currentStats.numComponents++;
            currentStats.sumOfWeightedStats[quot][rem] = unassignedStats.sumOfUnassignedWeights;
            currentStats.sumOfWeightedDirections[quot].x[rem] = unassignedStats.sumUnassignedWeightedDirections.x;
            currentStats.sumOfWeightedDirections[quot].y[rem] = unassignedStats.sumUnassignedWeightedDirections.y;
            currentStats.sumOfWeightedDirections[quot].z[rem] = unassignedStats.sumUnassignedWeightedDirections.z;

            previousStats.numComponents++;
            previousStats.sumOfWeightedStats[quot][rem] = 0.0f;
            previousStats.sumOfWeightedDirections[quot].x[rem] = 0.0f;
            previousStats.sumOfWeightedDirections[quot].y[rem] = 0.0f;
            previousStats.sumOfWeightedDirections[quot].z[rem] = 0.0f;

            vmm._numComponents++;
        }

        public void updateMixture(ref ParallaxAwareVonMisesFisherMixture vmm, ref SufficientStatistics previousStats, ReadOnlySpan<SampleData> samples, Configuration cfg,
                                  ref FittingStatistics fitStats)
        {
            SufficientStatistics currentStats = SufficientStatistics.Create();
            // initially clear all stats
            currentStats.clearAll();

            ulong currentEMIteration = 0;
            bool converged = false;
            float previousLogLikelihood = 0.0f;
            float inv_previousLogLikelihood = 1.0f;

            UnassignedSamplesStatistics unassignedStats = new UnassignedSamplesStatistics();

            // Running multiple EM iterations until the mixture is converged or a number of max iterations is reached
            while (!converged && currentEMIteration < cfg.maxEMIterrations)
            {
                // Running the E-step to calculate the sufficient statistics and estimate the current log likelihood
                float logLikelihood = weightedExpectationStep(ref vmm, ref currentStats, ref unassignedStats, samples);

                // Special handling of samples which are not covered by any mixture component (i.e., adding an additional/special component)
                if (unassignedStats.sumOfUnassignedWeights > 0.0f && currentStats.numComponents < MaxComponents)
                {
                    handleUnassignedSampleStats(ref unassignedStats, ref vmm, ref currentStats, ref previousStats);
                }
                OPENPGL_ASSERT(!currentStats.isNormalized());

                // Normalizing sufficient statistics so that the weighted stats per component can be re-interpreded by number of samples
                currentStats.normalize(currentStats.numSamples);
                OPENPGL_ASSERT(currentStats.isValid());

                // Adding/Merging the sufficient statistics of the previous training/update iteration to act as a prior to implement
                // incremental EM fitting
                currentStats.add(previousStats);

                // Deriving the mixture parameter from the merged suffcient statistics using MAP and addtional global priors.
                weightedMaximumAPosteriorStep(ref vmm, currentStats, cfg);
                currentEMIteration++;

                // Checking of the fitting converged (i.e., the loglikelihood only changed minimally)
                if (currentEMIteration > 1)
                {
                    float relLogLikelihoodDifference = MathF.Abs(logLikelihood - previousLogLikelihood) * inv_previousLogLikelihood;
                    if (relLogLikelihoodDifference < cfg.convergenceThreshold)
                    {
                        converged = true;
                    }
                    previousLogLikelihood = logLikelihood;
                    inv_previousLogLikelihood = 1.0f / MathF.Abs(logLikelihood);
                }
            }
            // The merged sufficient stats from the last iteration are now the new previous/prior stats
            previousStats = currentStats;

            fitStats.numSamples = (ulong)samples.Length;
            fitStats.numIterations = currentEMIteration;
            fitStats.summedWeightedLogLikelihood = previousLogLikelihood;
        }

        public void partialUpdateMixture(ref ParallaxAwareVonMisesFisherMixture vmm, ref PartialFittingMask mask, bool usePreviousStatsAsPrior,
                                         ref PartialFittingMask previousAsPriorMask, ref SufficientStatistics previousStats, ReadOnlySpan<SampleData> samples, Configuration cfg,
                                         ref FittingStatistics fitStats)
        {
            SufficientStatistics currentStats = SufficientStatistics.Create();
            // initially clear all stats
            currentStats.clearAll();

            ulong currentEMIteration = 0;
            bool converged = false;
            float previousLogLikelihood = 0.0f;
            float inv_previousLogLikelihood = 1.0f;

            UnassignedSamplesStatistics unassignedStats = new UnassignedSamplesStatistics();

            // Running multiple EM iterations until the mixture is converged or a number of max iterations is reached.
            // During these iterations only the masked mixture components are updated
            while (!converged && currentEMIteration < cfg.maxEMIterrations)
            {
                // Running the E-step to calculate the sufficient statistics and estimate the current log likelihood
                float logLikelihood = weightedExpectationStep(ref vmm, ref currentStats, ref unassignedStats, samples);

                // Special handling of samples which are not covered by any mixture component (i.e., adding an additional/special component)
                if (unassignedStats.sumOfUnassignedWeights > 0.0f && currentStats.numComponents < MaxComponents)
                {
                    handleUnassignedSampleStats(ref unassignedStats, ref vmm, ref currentStats, ref previousStats);
                    mask.setToTrue(vmm._numComponents - 1);
                }
                OPENPGL_ASSERT(!currentStats.isNormalized());

                // Normalizing sufficient statistics so that the weighted stats per component can be re-interpreded by number of samples
                currentStats.normalize(currentStats.numSamples);
                OPENPGL_ASSERT(currentStats.isValid());

                // Replacing the sufficient stats of the component which should not be updated with the previous suffient stats.
                partialMergeSufficientStatisticsWithPriors(ref mask, ref currentStats, usePreviousStatsAsPrior, previousAsPriorMask, previousStats);

                // Deriving the mixture parameter from the merged suffcient statistics using MAP and addtional global priors.
                weightedMaximumAPosteriorStep(ref vmm, currentStats, cfg);
                currentEMIteration++;

                // Checking of the fitting converged (i.e., the loglikelihood only changed minimally)
                if (currentEMIteration > 1)
                {
                    float relLogLikelihoodDifference = MathF.Abs(logLikelihood - previousLogLikelihood) * inv_previousLogLikelihood;
                    if (relLogLikelihoodDifference < cfg.convergenceThreshold)
                    {
                        converged = true;
                    }
                    previousLogLikelihood = logLikelihood;
                    inv_previousLogLikelihood = 1.0f / MathF.Abs(logLikelihood);
                }
            }

            // The merged sufficient stats from the last iteration are now the new previous/prior stats
            previousStats = currentStats;

            fitStats.numSamples = (ulong)samples.Length;
            fitStats.numIterations = currentEMIteration;
            fitStats.summedWeightedLogLikelihood = previousLogLikelihood;
        }

        public void partialMergeSufficientStatisticsWithPriors(ref PartialFittingMask mask, ref SufficientStatistics currentStats, bool usePreviousStatsAsPrior,
                                                               in PartialFittingMask previousAsPriorMask, in SufficientStatistics previousStats)
        {
            vfloat zeros = new vfloat(0.0f);

            // The old (previous) and new (current) sum of weights for the partial updated components.
            // In the end the weights of the partial updated components must be similar
            vfloat sumPreviousPartialWeightsVec = new vfloat(0.0f);
            vfloat sumCurrentPartialWeightsVec = new vfloat(0.0f);

            vfloat decay = new vfloat(1.0f);

            int cnt = ((int)previousStats.numComponents + VectorSize - 1) / VectorSize;
            for (int k = 0; k < cnt; k++)
            {
                // First, check if the previous stats should be applied as prior to the current stats
                if (usePreviousStatsAsPrior)
                {
                    // Merge the current and the previous stats if allowed by the previousAsPriorMask.
                    currentStats.sumOfWeightedDirections[k].x = select(previousAsPriorMask.mask[k], currentStats.sumOfWeightedDirections[k].x + previousStats.sumOfWeightedDirections[k].x * decay,
                                                                       currentStats.sumOfWeightedDirections[k].x);
                    currentStats.sumOfWeightedDirections[k].y = select(previousAsPriorMask.mask[k], currentStats.sumOfWeightedDirections[k].y + previousStats.sumOfWeightedDirections[k].y * decay,
                                                                       currentStats.sumOfWeightedDirections[k].y);
                    currentStats.sumOfWeightedDirections[k].z = select(previousAsPriorMask.mask[k], currentStats.sumOfWeightedDirections[k].z + previousStats.sumOfWeightedDirections[k].z * decay,
                                                                       currentStats.sumOfWeightedDirections[k].z);
                    currentStats.sumOfWeightedStats[k] =
                        select(previousAsPriorMask.mask[k], currentStats.sumOfWeightedStats[k] + previousStats.sumOfWeightedStats[k] * decay, currentStats.sumOfWeightedStats[k]);
                    currentStats.sumOfDistanceWeightes[k] = select(previousAsPriorMask.mask[k], previousStats.sumOfDistanceWeightes[k] * decay, zeros);
                }
                // Second, reset the stats that should not be updated by the partial fit.
                // These stats are reseted to the ones from the previous stats.
                currentStats.sumOfWeightedDirections[k].x = select(mask.mask[k], currentStats.sumOfWeightedDirections[k].x, previousStats.sumOfWeightedDirections[k].x);
                currentStats.sumOfWeightedDirections[k].y = select(mask.mask[k], currentStats.sumOfWeightedDirections[k].y, previousStats.sumOfWeightedDirections[k].y);
                currentStats.sumOfWeightedDirections[k].z = select(mask.mask[k], currentStats.sumOfWeightedDirections[k].z, previousStats.sumOfWeightedDirections[k].z);

                // Update the sum of weights and wieghted distances for the partial updated components.
                currentStats.sumOfWeightedStats[k] = select(mask.mask[k], currentStats.sumOfWeightedStats[k], previousStats.sumOfWeightedStats[k]);
                currentStats.sumOfDistanceWeightes[k] = select(mask.mask[k], currentStats.sumOfDistanceWeightes[k], previousStats.sumOfDistanceWeightes[k]);

                // Calculate the previous and current sum of weights and distances for the partial updated components.
                sumPreviousPartialWeightsVec += select(mask.mask[k], previousStats.sumOfWeightedStats[k], zeros);
                sumCurrentPartialWeightsVec += select(mask.mask[k], currentStats.sumOfWeightedStats[k], zeros);
            }
            vfloat sumTmpVec = new vfloat(0.0f);
            // Calcualting the normalization factor for the weights of the updated components
            float inv_currentWeights = 1.0f;
            float sumCurrentPartialWeights = reduce_add(sumCurrentPartialWeightsVec);
            if (sumCurrentPartialWeights > 0.0f)
            {
                // Correction factor so that the sum of weights for the updated components stays the same as before.
                inv_currentWeights = reduce_add(sumPreviousPartialWeightsVec) / sumCurrentPartialWeights;
                vfloat inv = new vfloat(inv_currentWeights);

                for (int k = 0; k < cnt; k++)
                {
                    currentStats.sumOfWeightedStats[k] = select(mask.mask[k], currentStats.sumOfWeightedStats[k] * inv, currentStats.sumOfWeightedStats[k]);
                    currentStats.sumOfWeightedDirections[k].x = select(mask.mask[k], currentStats.sumOfWeightedDirections[k].x * inv, currentStats.sumOfWeightedDirections[k].x);
                    currentStats.sumOfWeightedDirections[k].y = select(mask.mask[k], currentStats.sumOfWeightedDirections[k].y * inv, currentStats.sumOfWeightedDirections[k].y);
                    currentStats.sumOfWeightedDirections[k].z = select(mask.mask[k], currentStats.sumOfWeightedDirections[k].z * inv, currentStats.sumOfWeightedDirections[k].z);
                    sumTmpVec += currentStats.sumOfWeightedStats[k];
                }
            }
            float sumWTmp = reduce_add(sumTmpVec);
            // Since only some partial components are updated the overall stats for numSamples, sumWeights, ...,
            // should not change. Nevertheless, due to some numerical differences we recalculate the stats.
            if (currentStats.normalized)
            {
                currentStats.sumWeights = previousStats.sumWeights;
                currentStats.numSamples = sumWTmp;
            }
            else
            {
                currentStats.sumWeights = sumWTmp;
                currentStats.numSamples = previousStats.numSamples;
            }
            // The overall number of samples stays the same.
            currentStats.overallNumSamples = previousStats.overallNumSamples;

            // Updating/Recalculating the weights to num samples normalization factor and its inverse.
            currentStats.norm = 1.0f;
            currentStats.inv_norm = 1.0f;
            if (currentStats.sumWeights > 0.0f && currentStats.numSamples > 0.0f)
            {
                currentStats.norm = currentStats.numSamples / currentStats.sumWeights;
                currentStats.inv_norm = currentStats.sumWeights / currentStats.numSamples;
            }
            OPENPGL_ASSERT(isvalid(currentStats.norm));
            OPENPGL_ASSERT(isvalid(currentStats.inv_norm));
        }

        public string toString()
        {
            return "ParallaxAwareVonMisesFisherWeightedEMFactory";
        }

        float weightedExpectationStep(ref ParallaxAwareVonMisesFisherMixture vmm, ref SufficientStatistics stats, ref UnassignedSamplesStatistics unassignedStats,
                                      ReadOnlySpan<SampleData> samples)
        {
            unassignedStats.clear();
            stats.clear(vmm._numComponents);
            stats.numComponents = vmm._numComponents;
            stats.numSamples = samples.Length;

            int cnt = ((int)stats.numComponents + VectorSize - 1) / VectorSize;

            float summedWeightedLogLikelihood = 0.0f;

            ParallaxAwareVonMisesFisherMixture.SoftAssignment softAssign = new ParallaxAwareVonMisesFisherMixture.SoftAssignment();

            for (int n = 0; n < samples.Length; n++)
            {
                SampleData sampleData = samples[n];
                vfloat sampleWeight = new vfloat(sampleData.weight);
                Vector3 sampleDirection = sampleData.direction;
                Vec3v sampleDirectionSIMD = new Vec3v(sampleDirection);

                // Calculating the soft assignment of the current sample direction for all mixture components.
                // We collect the sufficient statistics for all sample directions not covered by any mixture component.
                if (!vmm.softAssignment(sampleDirection, ref softAssign))
                {
                    unassignedStats.sumOfUnassignedWeights += sampleData.weight;
                    unassignedStats.sumUnassignedWeightedDirections += sampleDirection * sampleData.weight;
                    continue;
                }

                // Updating the sumed loglikelihood
                summedWeightedLogLikelihood += sampleData.weight * MathF.Log(softAssign.pdf);

                for (int k = 0; k < cnt; k++)
                {
                    stats.sumOfWeightedDirections[k] += sampleDirectionSIMD * softAssign.assignments[k] * sampleWeight;
                    stats.sumOfWeightedStats[k] += softAssign.assignments[k] * sampleWeight;
                }
            }
            return summedWeightedLogLikelihood;
        }

        void estimateMAPWeights(ref ParallaxAwareVonMisesFisherMixture vmm, in SufficientStatistics currentStats, float _weightPrior)
        {
            int cnt = ((int)vmm._numComponents + VectorSize - 1) / VectorSize;

            ulong numComponents = vmm._numComponents;

            vfloat weightPrior = new vfloat(_weightPrior);
            vfloat numSamples = new vfloat(currentStats.numSamples);

            for (int k = 0; k < cnt; k++)
            {
                vfloat weight = (currentStats.sumOfWeightedStats[k]);
                weight = (weightPrior + (weight)) / ((weightPrior * new vfloat((float)numComponents)) + numSamples);
                vmm._weights[k] = weight;
            }

            // TODO: find better more efficient way
            // Ensuring that the weights for unused SIMD vector entries are zero
            if ((int)vmm._numComponents % VectorSize > 0)
            {
                for (int i = (int)vmm._numComponents % VectorSize; i < VectorSize; i++)
                {
                    vmm._weights[cnt - 1][i] = 0.0f;
                }
            }
        }

        void estimateMAPMeanDirectionAndConcentration(ref ParallaxAwareVonMisesFisherMixture vmm, in SufficientStatistics currentStats, Configuration cfg)
        {
            vfloat overallNumSamples = new vfloat(currentStats.overallNumSamples);
            vfloat meanCosinePrior = new vfloat(cfg.meanCosinePrior);
            vfloat meanCosinePriorStrength = new vfloat(cfg.meanCosinePriorStrength);
            vfloat maxMeanCosine = new vfloat(cfg.maxMeanCosine);
            vfloat zeros = new vfloat(0.0f);

            int cnt = ((int)vmm._numComponents + VectorSize - 1) / VectorSize;
            int rem = (int)vmm._numComponents % VectorSize;

            for (int k = 0; k < cnt; k++)
            {
                vfloat partialNumSamples = vmm._weights[k] * overallNumSamples;
                Vec3v meanDirection;
                meanDirection.x = select(currentStats.sumOfWeightedStats[k] > zeros, currentStats.sumOfWeightedDirections[k].x / currentStats.sumOfWeightedStats[k], zeros);
                meanDirection.y = select(currentStats.sumOfWeightedStats[k] > zeros, currentStats.sumOfWeightedDirections[k].y / currentStats.sumOfWeightedStats[k], zeros);
                meanDirection.z = select(currentStats.sumOfWeightedStats[k] > zeros, currentStats.sumOfWeightedDirections[k].z / currentStats.sumOfWeightedStats[k], zeros);

                vfloat meanCosine = Embree.length(meanDirection);

                vmm._meanDirections[k].x = select(meanCosine > zeros, meanDirection.x / meanCosine, vmm._meanDirections[k].x);
                vmm._meanDirections[k].y = select(meanCosine > zeros, meanDirection.y / meanCosine, vmm._meanDirections[k].y);
                vmm._meanDirections[k].z = select(meanCosine > zeros, meanDirection.z / meanCosine, vmm._meanDirections[k].z);

                // Applying a global prior to the mean cosines of the mixture components.
                // The strength of the prior depends on the partial number of samples associated with each component.
                meanCosine = (meanCosinePrior * meanCosinePriorStrength + meanCosine * partialNumSamples) / (meanCosinePriorStrength + partialNumSamples);
                meanCosine = min(maxMeanCosine, meanCosine);
                vmm._meanCosines[k] = meanCosine;
                vmm._kappas[k] = VMM.MeanCosineToKappa(meanCosine);
            }

            // TODO: find better more efficient way
            // Ensuring that the component parameters for unused SIMD vector entries are cleared
            if (rem > 0)
            {
                for (int i = rem; i < VectorSize; i++)
                {
                    vmm._meanDirections[cnt - 1].x[i] = 0.0f;
                    vmm._meanDirections[cnt - 1].y[i] = 0.0f;
                    vmm._meanDirections[cnt - 1].z[i] = 1.0f;

                    vmm._meanCosines[cnt - 1][i] = 0.0f;
                    vmm._kappas[cnt - 1][i] = 0.0f;
                    vmm._normalizations[cnt - 1][i] = ONE_OVER_FOUR_PI;
                    vmm._eMinus2Kappa[cnt - 1][i] = 1.0f;
                }
            }

            vmm._calculateNormalization();
        }

        void weightedMaximumAPosteriorStep(ref ParallaxAwareVonMisesFisherMixture vmm, in SufficientStatistics currentStats, Configuration cfg)
        {
            // MAP estimation of the components weights
            estimateMAPWeights(ref vmm, currentStats, cfg.weightPrior);
            // MAP estimation of the mean and concentration
            estimateMAPMeanDirectionAndConcentration(ref vmm, currentStats, cfg);
        }

        void reprojectSample(ref SampleData sample, Vector3 pivotPoint, float minDistance)
        {
            if (float.IsInfinity(sample.distance))
            {
                sample.position = pivotPoint;
                return;
            }
            else if (!(sample.distance > 0.0f))
            {
                return;
            }
            float distance = MathF.Max(minDistance, sample.distance);
            Vector3 samplePosition = sample.position;
            Vector3 sampleDirection = sample.direction;
            Vector3 originPosition = samplePosition + sampleDirection * distance;
            Vector3 newDirection = originPosition - pivotPoint;
            float newDistance = Common.length(newDirection);
            sample.position = pivotPoint;
            newDirection = newDistance > FLT_EPSILON ? newDirection / newDistance : sampleDirection;
            sample.distance = newDistance > FLT_EPSILON ? newDistance : distance;
            sample.direction = newDirection;
        }

        public void prepareSamples(Span<SampleData> samples, in SampleStatistics sampleStatistics, Configuration cfg)
        {
            if (ParallaxAwareVonMisesFisherMixture.ParallaxCompensation)
            {
                Vector3 sampleVariance = sampleStatistics.variance;
                float norm = sampleVariance.x * sampleVariance.x + sampleVariance.y * sampleVariance.y + sampleVariance.z * sampleVariance.z;
                norm = MathF.Max(FLT_EPSILON, norm);
                float minDistance = MathF.Sqrt(norm);
                minDistance = 3.0f * 3.0f * MathF.Sqrt(minDistance);
                OPENPGL_ASSERT(isvalid(sampleVariance));
                OPENPGL_ASSERT(isvalid(minDistance));
                for (int n = 0; n < samples.Length; n++)
                {
                    reprojectSample(ref samples[n], sampleStatistics.mean, minDistance);
                }
            }
        }

        public void initComponentDistances(ref ParallaxAwareVonMisesFisherMixture vmm, ref SufficientStatistics sufficientStats, ReadOnlySpan<SampleData> samples)
        {
            OPENPGL_ASSERT(vmm.getNumComponents() == sufficientStats.getNumComponents());

            vfloatN batchDistances = new vfloatN();
            vfloatN batchSumWeights = new vfloatN();

            vfloat zeros = new vfloat(0.0f);
            vfloat epsilon = new vfloat(FLT_EPSILON);
            int cnt = ((int)vmm._numComponents + VectorSize - 1) / VectorSize;
            int rem = (int)vmm._numComponents % VectorSize;

            for (int k = 0; k < cnt; k++)
            {
                batchDistances[k] = zeros;
                batchSumWeights[k] = zeros;
            }

            ParallaxAwareVonMisesFisherMixture.SoftAssignment softAssign = new ParallaxAwareVonMisesFisherMixture.SoftAssignment();

            float sampleDistance;
            vfloat weights;

            for (int n = 0; n < samples.Length; n++)
            {
                sampleDistance = rcp(samples[n].distance);
                Vector3 sampleDirection = samples[n].direction;
                if (vmm.softAssignment(sampleDirection, ref softAssign))
                {
                    for (int k = 0; k < cnt; k++)
                    {
                        weights = select(vmm._weights[k] > epsilon,
                                         new vfloat(samples[n].weight) * softAssign.assignments[k] * ((softAssign.assignments[k] * new vfloat(softAssign.pdf)) / vmm._weights[k]), zeros);
                        batchDistances[k] += weights * new vfloat(sampleDistance);
                        batchSumWeights[k] += weights;
                    }
                }
            }

            for (int k = 0; k < cnt; k++)
            {
                sufficientStats.sumOfDistanceWeightes[k] = batchSumWeights[k];
                vmm._distances[k] = select(batchDistances[k] > epsilon, sufficientStats.sumOfDistanceWeightes[k] / batchDistances[k], zeros);
            }

            if (rem > 0)
            {
                for (int i = rem; i < VectorSize; i++)
                {
                    vmm._distances[cnt - 1][i] = 0.0f;
                    sufficientStats.sumOfDistanceWeightes[cnt - 1][i] = 0.0f;
                }
            }
        }

        public void updateComponentDistances(ref ParallaxAwareVonMisesFisherMixture vmm, ref SufficientStatistics sufficientStats, ReadOnlySpan<SampleData> samples)
        {
            OPENPGL_ASSERT(vmm.getNumComponents() == sufficientStats.getNumComponents());

            vfloatN batchDistances = new vfloatN();
            vfloatN batchSumWeights = new vfloatN();

            vfloat zeros = new vfloat(0.0f);
            int cnt = ((int)vmm._numComponents + VectorSize - 1) / VectorSize;
            int rem = (int)vmm._numComponents % VectorSize;

            for (int k = 0; k < cnt; k++)
            {
                batchDistances[k] = zeros;
                batchSumWeights[k] = zeros;
            }

            ParallaxAwareVonMisesFisherMixture.SoftAssignment softAssign = new ParallaxAwareVonMisesFisherMixture.SoftAssignment();

            float sampleDistance;
            vfloat weights;

            for (int n = 0; n < samples.Length; n++)
            {
                OPENPGL_ASSERT(samples[n].distance > 0);
                OPENPGL_ASSERT(isvalid(samples[n].distance));
                sampleDistance = rcp(samples[n].distance);
                Vector3 sampleDirection = samples[n].direction;
                if (vmm.softAssignment(sampleDirection, ref softAssign))
                {
                    for (int k = 0; k < cnt; k++)
                    {
                        weights = new vfloat(samples[n].weight) * softAssign.assignments[k] * ((softAssign.assignments[k] * new vfloat(softAssign.pdf)) / vmm._weights[k]);
                        batchDistances[k] += weights * new vfloat(sampleDistance);
                        batchSumWeights[k] += weights;
                    }
                }
            }

            for (int k = 0; k < cnt; k++)
            {
                vfloat sumInverseDistances = batchDistances[k];
                sumInverseDistances += select(vmm._distances[k] > zeros, (sufficientStats.sumOfDistanceWeightes[k] / vmm._distances[k]), zeros);
                sufficientStats.sumOfDistanceWeightes[k] += batchSumWeights[k];
                vmm._distances[k] = sufficientStats.sumOfDistanceWeightes[k] / sumInverseDistances;
            }

            if (rem > 0)
            {
                for (int i = rem; i < VectorSize; i++)
                {
                    vmm._distances[cnt - 1][i] = 0.0f;
                    sufficientStats.sumOfDistanceWeightes[cnt - 1][i] = 0.0f;
                }
            }
        }

        // (OPENPGL_RADIANCE_CACHES, with MC_ESTIMATE_INCOMING_RADIANCE as the C++ defines it: the fluence and the RGB estimates of the lobes
        // from the Monte Carlo samples)
        public void updateFluenceEstimate(ref ParallaxAwareVonMisesFisherMixture vmm, ReadOnlySpan<SampleData> samples, ulong numZeroValueSamples, SampleStatistics sampleStatistics)
        {
            int numSamples = samples.Length;
            if (numSamples == 0)
            {
                return;
            }

            int cnt = ((int)vmm._numComponents + VectorSize - 1) / VectorSize;
            int rem = (int)vmm._numComponents % VectorSize;

            vfloat zeros = new vfloat(0.0f);

            Vector3 sumFluenceRGB = new Vector3(0.0f, 0.0f, 0.0f);
            Vector3 sumFluenceRGBWithMIS = new Vector3(0.0f, 0.0f, 0.0f);

            Vec3vN sumFluenceRGBWeights = new Vec3vN();
            Vec3vN sumFluenceRGBWeightsWithMIS = new Vec3vN();
            ParallaxAwareVonMisesFisherMixture.SoftAssignment softAssign = new ParallaxAwareVonMisesFisherMixture.SoftAssignment();

            for (int k = 0; k < cnt; k++)
            {
                sumFluenceRGBWeights[k].x = zeros;
                sumFluenceRGBWeights[k].y = zeros;
                sumFluenceRGBWeights[k].z = zeros;

                sumFluenceRGBWeightsWithMIS[k].x = zeros;
                sumFluenceRGBWeightsWithMIS[k].y = zeros;
                sumFluenceRGBWeightsWithMIS[k].z = zeros;
            }

            for (int n = 0; n < numSamples; n++)
            {
                Vector3 sampleDirection = samples[n].direction;
                Vector3 radianceIn = samples[n].radianceIn;
                radianceIn = radianceIn / samples[n].pdf;

                Vector3 radianceInNoMIS = SampleDataFunctions.isDirectLight(samples[n]) ? radianceIn / samples[n].radianceInMISWeight : radianceIn;

                sumFluenceRGB += radianceInNoMIS;
                sumFluenceRGBWithMIS += radianceIn;
                if (vmm.softAssignment(sampleDirection, ref softAssign))
                {
                    for (int k = 0; k < cnt; k++)
                    {
                        sumFluenceRGBWeights[k].x += new vfloat(radianceInNoMIS.x) * softAssign.assignments[k];
                        sumFluenceRGBWeights[k].y += new vfloat(radianceInNoMIS.y) * softAssign.assignments[k];
                        sumFluenceRGBWeights[k].z += new vfloat(radianceInNoMIS.z) * softAssign.assignments[k];

                        sumFluenceRGBWeightsWithMIS[k].x += new vfloat(radianceIn.x) * softAssign.assignments[k];
                        sumFluenceRGBWeightsWithMIS[k].y += new vfloat(radianceIn.y) * softAssign.assignments[k];
                        sumFluenceRGBWeightsWithMIS[k].z += new vfloat(radianceIn.z) * softAssign.assignments[k];
                    }
                }
            }

            float oldNumFluenceSamples = vmm._numFluenceSamples;
            float newNumFluenceSamples = (oldNumFluenceSamples + (float)((ulong)numSamples + numZeroValueSamples));

            if (rem > 0)
            {
                for (int i = rem; i < VectorSize; i++)
                {
                    sumFluenceRGBWeights[cnt - 1].x[i] = 0.0f;
                    sumFluenceRGBWeights[cnt - 1].y[i] = 0.0f;
                    sumFluenceRGBWeights[cnt - 1].z[i] = 0.0f;

                    sumFluenceRGBWeightsWithMIS[cnt - 1].x[i] = 0.0f;
                    sumFluenceRGBWeightsWithMIS[cnt - 1].y[i] = 0.0f;
                    sumFluenceRGBWeightsWithMIS[cnt - 1].z[i] = 0.0f;
                }
            }

            // TODO: switch to numerical more stable version
            vfloat oldNum = new vfloat(oldNumFluenceSamples);
            vfloat newNum = new vfloat(newNumFluenceSamples);
            for (int k = 0; k < cnt; k++)
            {
                vmm._fluenceRGBWeights[k].x = ((vmm._fluenceRGBWeights[k].x * oldNum) + sumFluenceRGBWeights[k].x) / newNum;
                vmm._fluenceRGBWeights[k].y = ((vmm._fluenceRGBWeights[k].y * oldNum) + sumFluenceRGBWeights[k].y) / newNum;
                vmm._fluenceRGBWeights[k].z = ((vmm._fluenceRGBWeights[k].z * oldNum) + sumFluenceRGBWeights[k].z) / newNum;

                vmm._fluenceRGBWeightsWithMIS[k].x = ((vmm._fluenceRGBWeightsWithMIS[k].x * oldNum) + sumFluenceRGBWeightsWithMIS[k].x) / newNum;
                vmm._fluenceRGBWeightsWithMIS[k].y = ((vmm._fluenceRGBWeightsWithMIS[k].y * oldNum) + sumFluenceRGBWeightsWithMIS[k].y) / newNum;
                vmm._fluenceRGBWeightsWithMIS[k].z = ((vmm._fluenceRGBWeightsWithMIS[k].z * oldNum) + sumFluenceRGBWeightsWithMIS[k].z) / newNum;
            }

            vmm._fluenceRGB = ((vmm._fluenceRGB * oldNumFluenceSamples) + sumFluenceRGB) / newNumFluenceSamples;
            vmm._fluenceRGBWithMIS = ((vmm._fluenceRGBWithMIS * oldNumFluenceSamples) + sumFluenceRGBWithMIS) / newNumFluenceSamples;
            vmm._numFluenceSamples = newNumFluenceSamples;
        }

        // Updates the estimate of the volume scatter probability used for volume scatter probability guiding (VSP): Xu et al., "Volume Scattering
        // Probability Guiding"
        public void updateVolumeScatterProbability(ref ParallaxAwareVonMisesFisherMixture vmm, ref SufficientStatistics sufficientStats, ReadOnlySpan<SampleData> samples,
                                                   ReadOnlySpan<ZeroValueSampleData> zeroValueSamples, bool varianceBased)
        {
            int numSamples = samples.Length;
            int numZeroValueSamples = zeroValueSamples.Length;
            if (numSamples + numZeroValueSamples == 0)
            {
                return;
            }

            int cnt = ((int)vmm._numComponents + VectorSize - 1) / VectorSize;
            int rem = (int)vmm._numComponents % VectorSize;

            vfloat zeros = new vfloat(0.0f);
            vfloat ones = new vfloat(1.0f);
            vfloat epsilon = new vfloat(1.1920929e-7f);

            ParallaxAwareVonMisesFisherMixture.SoftAssignment softAssign = new ParallaxAwareVonMisesFisherMixture.SoftAssignment();

            for (int n = 0; n < numSamples; n++)
            {
                float weight = samples[n].weight;
                Vector3 sampleDirection = samples[n].direction;

                if (vmm.softAssignment(sampleDirection, ref softAssign))
                {
                    for (int k = 0; k < cnt; k++)
                    {
                        if (SampleDataFunctions.isNextEventVolume(samples[n]))
                        {
                            if (!varianceBased)
                            {
                                sufficientStats.volumeContributionWeights[k] += new vfloat(weight) * softAssign.assignments[k];
                            }
                            else
                            {
                                sufficientStats.volumeContributionWeights[k] += new vfloat(weight * weight) * softAssign.assignments[k];
                            }
                            sufficientStats.volumeSampleNumberWeights[k] += softAssign.assignments[k];
                        }
                        else
                        {
                            if (!varianceBased)
                            {
                                sufficientStats.surfaceContributionWeights[k] += new vfloat(weight) * softAssign.assignments[k];
                            }
                            else
                            {
                                sufficientStats.surfaceContributionWeights[k] += new vfloat(weight * weight) * softAssign.assignments[k];
                            }
                            sufficientStats.surfaceSampleNumberWeights[k] += softAssign.assignments[k];
                        }
                    }
                }
            }

            for (int n = 0; n < numZeroValueSamples; n++)
            {
                Vector3 sampleDirection = zeroValueSamples[n].direction;

                if (vmm.softAssignment(sampleDirection, ref softAssign))
                {
                    for (int k = 0; k < cnt; k++)
                    {
                        if (SampleDataFunctions.isNextEventVolume(zeroValueSamples[n]))
                        {
                            sufficientStats.volumeSampleNumberWeights[k] += softAssign.assignments[k];
                        }
                        else
                        {
                            sufficientStats.surfaceSampleNumberWeights[k] += softAssign.assignments[k];
                        }
                    }
                }
            }

            if (rem > 0)
            {
                for (int i = rem; i < VectorSize; i++)
                {
                    vmm._volumeScatterProbabilityWeights[cnt - 1][i] = 0.0f;
                    sufficientStats.volumeContributionWeights[cnt - 1][i] = 0.0f;
                    sufficientStats.surfaceContributionWeights[cnt - 1][i] = 0.0f;
                    sufficientStats.volumeSampleNumberWeights[cnt - 1][i] = 0.0f;
                    sufficientStats.surfaceSampleNumberWeights[cnt - 1][i] = 0.0f;
                }
            }

            for (int k = 0; k < cnt; k++)
            {
                vfloat numVolSamples = sufficientStats.volumeSampleNumberWeights[k];
                vfloat numSurfSamples = sufficientStats.surfaceSampleNumberWeights[k];
                vfloat numSurfVolSamples = numVolSamples + numSurfSamples;
                vfloat estPVol = select(numSurfVolSamples > epsilon, numVolSamples / numSurfVolSamples, zeros);

                if (!varianceBased)
                {
                    vfloat volumeContributionWeight = select(numVolSamples > epsilon, sufficientStats.volumeContributionWeights[k] / numVolSamples, zeros);
                    vfloat surfaceContributionWeight = select(numSurfSamples > epsilon, sufficientStats.surfaceContributionWeights[k] / numSurfSamples, zeros);
                    vfloat sumContributionWeight = (surfaceContributionWeight * (ones - estPVol)) + (volumeContributionWeight * estPVol);
                    vmm._volumeScatterProbabilityWeights[k] = select(sumContributionWeight > epsilon, (volumeContributionWeight * estPVol) / sumContributionWeight, zeros);
                }
                else
                {
                    vfloat volumeContributionSecondMomentWeight = select(numVolSamples > epsilon, sufficientStats.volumeContributionWeights[k] / numVolSamples, zeros);
                    volumeContributionSecondMomentWeight *= (estPVol * estPVol);
                    volumeContributionSecondMomentWeight = select(volumeContributionSecondMomentWeight > epsilon, sqrt(volumeContributionSecondMomentWeight), zeros);

                    vfloat surfaceContributionSecondMomentWeight = select(numSurfSamples > epsilon, sufficientStats.surfaceContributionWeights[k] / numSurfSamples, zeros);
                    surfaceContributionSecondMomentWeight *= (ones - estPVol) * (ones - estPVol);
                    surfaceContributionSecondMomentWeight = select(surfaceContributionSecondMomentWeight > epsilon, sqrt(surfaceContributionSecondMomentWeight), zeros);

                    vfloat sumContributionSecondMomentWeight = surfaceContributionSecondMomentWeight + volumeContributionSecondMomentWeight;
                    vmm._volumeScatterProbabilityWeights[k] =
                        select(sumContributionSecondMomentWeight > epsilon, volumeContributionSecondMomentWeight / sumContributionSecondMomentWeight, zeros);
                }
            }

            if (rem > 0)
            {
                for (int i = rem; i < VectorSize; i++)
                {
                    vmm._volumeScatterProbabilityWeights[cnt - 1][i] = 0.0f;
                    sufficientStats.volumeContributionWeights[cnt - 1][i] = 0.0f;
                    sufficientStats.surfaceContributionWeights[cnt - 1][i] = 0.0f;
                    sufficientStats.volumeSampleNumberWeights[cnt - 1][i] = 0.0f;
                    sufficientStats.surfaceSampleNumberWeights[cnt - 1][i] = 0.0f;
                }
            }
        }

        // (_uniformDirections[VMM::MaxComponents][VMM::NumVectors])
        readonly Vec3v[] _uniformDirections = new Vec3v[MaxComponents * NumVectors];
    }
}
