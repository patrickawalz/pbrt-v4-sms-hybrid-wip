// Port of Intel Open Path Guiding Library (Open PGL), openpgl/directional/vmm/VMMChiSquareComponentSplitter.h, for the weighted EM factory of
// ParallaxAwareVonMisesFisherMixture<8, 32, true>
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0
//
// Not here: PerformSplitting (in the C++ it calls partialUpdateMixture with arguments that function does not have; as a member of a class template
// that nothing calls it is never compiled), PerformSplittingIteration (declared, not defined) and SplitComponentIntoThree (for OPENPGL_USE_THREE_SPLIT,
// which is not defined).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using static openpgl.Common;
using static openpgl.Embree;

namespace openpgl
{
    public struct ComponentSplitinfo
    {
        public Vector2 mean;
        public Vector3 covariance;
        public float eigenValue0;
        public float eigenValue1;
        public Vector2 eigenVector0;
        public Vector2 eigenVector1;

        public string toString()
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            string ss = "ComponentSplitinfo:\n";
            ss += "eigenValue0: " + eigenValue0.ToString(c) + "\n";
            ss += "eigenValue1: " + eigenValue1.ToString(c) + "\n";
            return ss;
        }
    }

    public class VonMisesFisherChiSquareComponentSplitter
    {
        const float FLT_EPSILON = 1.1920929e-7f;
        const int VectorSize = ParallaxAwareVonMisesFisherMixture.VectorSize;
        const int NumVectors = ParallaxAwareVonMisesFisherMixture.NumVectors;
        const int MaxComponents = ParallaxAwareVonMisesFisherMixture.MaxComponents;

        // logMapping https://ronnybergmann.net/mvirt/manifolds/Sn/log.html
        public static Vector2 Map3DTo2D(Vector3 vec3D)
        {
            Vector2 vec2D = new Vector2(0.0f);
            float cosTheta = MathF.Max(-1.0f, MathF.Min(1.0f, vec3D.z));
            float alpha = fastapprox_acos(cosTheta);
            OPENPGL_ASSERT(isvalid(alpha));
            float sinAlpha = fastapprox_sin(alpha);
            OPENPGL_ASSERT(isvalid(sinAlpha));
            float inv_sinc = MathF.Abs(sinAlpha) > FLT_EPSILON ? alpha / sinAlpha : 0.0f;
            OPENPGL_ASSERT(isvalid(inv_sinc));
            vec2D.x = alpha > 0.0f ? vec3D.x * inv_sinc : vec2D.x;
            vec2D.y = alpha > 0.0f ? vec3D.y * inv_sinc : vec2D.y;
            OPENPGL_ASSERT(isvalid(vec2D.x));
            OPENPGL_ASSERT(isvalid(vec2D.y));

            return vec2D;
        }

        // expMapping https://ronnybergmann.net/mvirt/manifolds/Sn/exp.html
        public static Vector3 Map2DTo3D(Vector2 vec2D)
        {
            Vector3 vec3D = new Vector3(0.0f);
            float norm2 = vec2D.x * vec2D.x + vec2D.y * vec2D.y;
            float length = norm2 > FLT_EPSILON ? MathF.Sqrt(norm2) : 0.0f;
            OPENPGL_ASSERT(length < M_PI_F);
            float sinc = length > FLT_EPSILON ? fastapprox_sin(length) / length : 0.0f;

            vec3D.x = length > 0.0f ? vec2D.x * sinc : vec3D.x;
            vec3D.y = length > 0.0f ? vec2D.y * sinc : vec3D.y;
            vec3D.z = MathF.Cos(length);
            return vec3D;
        }

        public struct SplitCandidate
        {
            public ulong componentIndex;
            public float chiSquareEst;
        }

        public struct ComponentSplitStatistics
        {
            public vfloatN chiSquareMCEstimates;

            public Vec2vN splitMeans;
            public Vec3vN splitWeightedSampleCovariances;

            public vfloatN numSamples;
            public vfloatN sumWeights;
            public vfloatN sumAssignedSamples;

            public ulong numComponents;

            public void clear(ulong _numComponents)
            {
                vfloat zeros = new vfloat(0.0f);
                this.numComponents = _numComponents;
                int cnt = ((int)this.numComponents + VectorSize - 1) / VectorSize;
                for (int k = 0; k < cnt; k++)
                {
                    chiSquareMCEstimates[k] = zeros;
                    splitWeightedSampleCovariances[k].x = zeros;
                    splitWeightedSampleCovariances[k].y = zeros;
                    splitWeightedSampleCovariances[k].z = zeros;
                    splitMeans[k].x = zeros;
                    splitMeans[k].y = zeros;
                    numSamples[k] = zeros;
                    sumWeights[k] = zeros;
                    sumAssignedSamples[k] = zeros;
                }
            }

            public void clearAll()
            {
                this.clear(MaxComponents);
            }

            public float getChiSquareEst(ulong idx)
            {
                return chiSquareMCEstimates[(int)idx / VectorSize][(int)idx % VectorSize];
            }

            public float getSumChiSquareEst()
            {
                float sumChiSquareEst = 0.0f;
                for (int k = 0; k < (int)numComponents; k++)
                {
                    sumChiSquareEst += chiSquareMCEstimates[k / VectorSize][k % VectorSize];
                }
                return sumChiSquareEst;
            }

            public ulong getHighestChiSquareIdx()
            {
                ulong maxIdx = 0;
                float maxChiSquareValue = chiSquareMCEstimates[0][0];
                for (int k = 1; k < (int)numComponents; k++)
                {
                    if (chiSquareMCEstimates[k / VectorSize][k % VectorSize] > maxChiSquareValue)
                    {
                        maxChiSquareValue = chiSquareMCEstimates[k / VectorSize][k % VectorSize];
                        maxIdx = (ulong)k;
                    }
                }
                return maxIdx;
            }

            public void mergeComponentStats(ulong idxI, ulong idxJ, float weightI, Vector3 meanDirectionI, float weightJ, Vector3 meanDirectionJ, float weightK,
                                            Vector3 meanDirectionK)
            {
                // TODO: check if numSamples or sumWeights are zero for one of the merge components
                // EM algorithms for Gaussian mixtures with split-and-merge operation
                int quotI = (int)idxI / VectorSize, remI = (int)idxI % VectorSize;
                int quotJ = (int)idxJ / VectorSize, remJ = (int)idxJ % VectorSize;
                int quotL = ((int)numComponents - 1) / VectorSize, remL = ((int)numComponents - 1) % VectorSize;

                LinearSpace3 transformK = frame(meanDirectionK);
                LinearSpace3 inv_transformK = inverse(transformK);

                Vector3 meanDirectionI3D = meanDirectionI;
                Vector3 meanDirectionJ3D = meanDirectionJ;

                Vector2 meanDirection2DItoK = Map3DTo2D(mul(inv_transformK, meanDirectionI3D));
                Vector2 meanDirection2DJtoK = Map3DTo2D(mul(inv_transformK, meanDirectionJ3D));

                float inv_weightK = (weightK > FLT_EPSILON) ? rcp(weightK) : 1.0f;

                float sumWeightsI = sumWeights[quotI][remI];
                float sumWeightsJ = sumWeights[quotJ][remJ];
                float sumWeightsK = sumWeightsI + sumWeightsJ;

                Vector3 covarianceI = (sumWeightsI > FLT_EPSILON)
                                          ? new Vector3(splitWeightedSampleCovariances[quotI].x[remI], splitWeightedSampleCovariances[quotI].y[remI],
                                                        splitWeightedSampleCovariances[quotI].z[remI]) *
                                                rcp(sumWeightsI)
                                          : new Vector3(0.0f);
                Vector3 covarianceJ = (sumWeightsJ > FLT_EPSILON)
                                          ? new Vector3(splitWeightedSampleCovariances[quotJ].x[remJ], splitWeightedSampleCovariances[quotJ].y[remJ],
                                                        splitWeightedSampleCovariances[quotJ].z[remJ]) *
                                                rcp(sumWeightsJ)
                                          : new Vector3(0.0f);

                Vector3 meanII = new Vector3(meanDirection2DItoK.x * meanDirection2DItoK.x, meanDirection2DItoK.y * meanDirection2DItoK.y, meanDirection2DItoK.x * meanDirection2DItoK.y);
                Vector3 meanJJ = new Vector3(meanDirection2DJtoK.x * meanDirection2DJtoK.x, meanDirection2DJtoK.y * meanDirection2DJtoK.y, meanDirection2DJtoK.x * meanDirection2DJtoK.y);

                Vector3 covarianceK = (weightI * covarianceI + weightI * meanII + weightJ * covarianceJ + weightJ * meanJJ);
                covarianceK = covarianceK * inv_weightK;

                Vector3 sampleCovarianceK = covarianceK * sumWeightsK;

                OPENPGL_ASSERT(isvalid(sampleCovarianceK.x));
                OPENPGL_ASSERT(isvalid(sampleCovarianceK.y));
                OPENPGL_ASSERT(isvalid(sampleCovarianceK.z));

                // merge additional stats
                float sumAssignedSamplesK = sumAssignedSamples[quotI][remI] + sumAssignedSamples[quotJ][remJ];
                float numSamplesK = inv_weightK * (weightI * numSamples[quotI][remI] + weightJ * numSamples[quotJ][remJ]);
                float chiSquareMCEstimatesK = chiSquareMCEstimates[quotI][remI] + chiSquareMCEstimates[quotJ][remJ];

                // insert stats of the merged components a the ith positions
                splitMeans[quotI].x[remI] = 0.0f;
                splitMeans[quotI].y[remI] = 0.0f;

                splitWeightedSampleCovariances[quotI].x[remI] = sampleCovarianceK.x;
                splitWeightedSampleCovariances[quotI].y[remI] = sampleCovarianceK.y;
                splitWeightedSampleCovariances[quotI].z[remI] = sampleCovarianceK.z;

                sumWeights[quotI][remI] = sumWeightsK;
                numSamples[quotI][remI] = numSamplesK;
                sumAssignedSamples[quotI][remI] = sumAssignedSamplesK;
                chiSquareMCEstimates[quotI][remI] = chiSquareMCEstimatesK;

                // replace stats of the last and jth component
                splitMeans[quotJ].x[remJ] = splitMeans[quotL].x[remL];
                splitMeans[quotJ].y[remJ] = splitMeans[quotL].y[remL];

                splitWeightedSampleCovariances[quotJ].x[remJ] = splitWeightedSampleCovariances[quotL].x[remL];
                splitWeightedSampleCovariances[quotJ].y[remJ] = splitWeightedSampleCovariances[quotL].y[remL];
                splitWeightedSampleCovariances[quotJ].z[remJ] = splitWeightedSampleCovariances[quotL].z[remL];

                sumWeights[quotJ][remJ] = sumWeights[quotL][remL];
                numSamples[quotJ][remJ] = numSamples[quotL][remL];
                sumAssignedSamples[quotJ][remJ] = sumAssignedSamples[quotL][remL];
                chiSquareMCEstimates[quotJ][remJ] = chiSquareMCEstimates[quotL][remL];

                // reset stats of last component
                splitMeans[quotL].x[remL] = 0.0f;
                splitMeans[quotL].y[remL] = 0.0f;

                splitWeightedSampleCovariances[quotL].x[remL] = 0.0f;
                splitWeightedSampleCovariances[quotL].y[remL] = 0.0f;
                splitWeightedSampleCovariances[quotL].z[remL] = 0.0f;

                sumWeights[quotL][remL] = 0.0f;
                numSamples[quotL][remL] = 0.0f;
                sumAssignedSamples[quotL][remL] = 0.0f;
                chiSquareMCEstimates[quotL][remL] = 0.0f;

                numComponents--;
            }

            public Vector2 getSplitMean(ulong idx)
            {
                int quot = (int)idx / VectorSize, rem = (int)idx % VectorSize;
                return new Vector2(splitMeans[quot].x[rem], splitMeans[quot].y[rem]);
            }

            public Vector3 getSplitCovariance(ulong idx)
            {
                int quot = (int)idx / VectorSize, rem = (int)idx % VectorSize;
                Vector3 covariance = new Vector3(splitWeightedSampleCovariances[quot].x[rem], splitWeightedSampleCovariances[quot].y[rem], splitWeightedSampleCovariances[quot].z[rem]);
                covariance = covariance / sumWeights[quot][rem];
                return covariance;
            }

            public List<SplitCandidate> getSplitCandidates()
            {
                List<SplitCandidate> splitCandidates = new List<SplitCandidate>();
                for (int k = 0; k < (int)numComponents; k++)
                {
                    SplitCandidate sc = new SplitCandidate();
                    sc.chiSquareEst = chiSquareMCEstimates[k / VectorSize][k % VectorSize];
                    sc.componentIndex = (ulong)k;
                    splitCandidates.Add(sc);
                }
                // (std::sort with a > b: by the estimate, largest first. std::sort is not stable; this insertion sort keeps candidates with equal estimates
                // in the order of their index.)
                for (int i = 1; i < splitCandidates.Count; i++)
                {
                    SplitCandidate key = splitCandidates[i];
                    int j = i - 1;
                    while (j >= 0 && key.chiSquareEst > splitCandidates[j].chiSquareEst)
                    {
                        splitCandidates[j + 1] = splitCandidates[j];
                        j--;
                    }
                    splitCandidates[j + 1] = key;
                }
                return splitCandidates;
            }

            public void decay(float alpha)
            {
                vfloat a = new vfloat(alpha);
                int cnt = ((int)this.numComponents + VectorSize - 1) / VectorSize;
                for (int k = 0; k < cnt; k++)
                {
                    splitWeightedSampleCovariances[k].x *= a;
                    splitWeightedSampleCovariances[k].y *= a;
                    splitWeightedSampleCovariances[k].z *= a;

                    numSamples[k] *= a;
                    sumWeights[k] *= a;
                    sumAssignedSamples[k] *= a;
                }
            }

            // (embree::isvalid of a vector)
            static vbool isvalidVec(vfloat v)
            {
                return (v > new vfloat(-3.40282347e+38f)) & (v < new vfloat(3.40282347e+38f));
            }

            public bool isValid()
            {
                bool valid = true;
                vbool validVec = new vbool(true);
                vfloat zeros = new vfloat(0.0f);
                int cnt = (MaxComponents + VectorSize - 1) / VectorSize;
                for (int k = 0; k < cnt; k++)
                {
                    validVec &= isvalidVec(splitMeans[k].x);
                    validVec &= isvalidVec(splitMeans[k].y);
                    OPENPGL_ASSERT(any(validVec));

                    validVec &= isvalidVec(splitWeightedSampleCovariances[k].x);
                    validVec &= isvalidVec(splitWeightedSampleCovariances[k].y);
                    validVec &= isvalidVec(splitWeightedSampleCovariances[k].z);
                    OPENPGL_ASSERT(any(validVec));

                    validVec &= isvalidVec(chiSquareMCEstimates[k]);
                    validVec &= chiSquareMCEstimates[k] >= zeros;
                    OPENPGL_ASSERT(any(validVec));

                    validVec &= isvalidVec(sumWeights[k]);
                    validVec &= sumWeights[k] >= zeros;
                    OPENPGL_ASSERT(any(validVec));

                    validVec &= isvalidVec(sumAssignedSamples[k]);
                    validVec &= sumAssignedSamples[k] >= zeros;
                    OPENPGL_ASSERT(any(validVec));

                    validVec &= isvalidVec(numSamples[k]);
                    validVec &= numSamples[k] >= zeros;
                    OPENPGL_ASSERT(any(validVec));
                }
                valid = valid && any(validVec);
                OPENPGL_ASSERT(valid);
                valid = valid && numComponents > 0;
                valid = valid && numComponents <= MaxComponents;
                OPENPGL_ASSERT(valid);
                return valid;
            }

            public void serialize(BinaryWriter stream)
            {
                VMM.serializeFloatVectors(stream, ref chiSquareMCEstimates);
                VMM.serializeVec2Vectors(stream, ref splitMeans);
                VMM.serializeVec3Vectors(stream, ref splitWeightedSampleCovariances);
                VMM.serializeFloatVectors(stream, ref numSamples);
                VMM.serializeFloatVectors(stream, ref sumWeights);
                VMM.serializeFloatVectors(stream, ref sumAssignedSamples);
                stream.Write(numComponents);
            }

            public void deserialize(BinaryReader stream)
            {
                VMM.deserializeFloatVectors(stream, ref chiSquareMCEstimates);
                VMM.deserializeVec2Vectors(stream, ref splitMeans);
                VMM.deserializeVec3Vectors(stream, ref splitWeightedSampleCovariances);
                VMM.deserializeFloatVectors(stream, ref numSamples);
                VMM.deserializeFloatVectors(stream, ref sumWeights);
                VMM.deserializeFloatVectors(stream, ref sumAssignedSamples);
                numComponents = stream.ReadUInt64();
            }

            public ulong getNumComponents()
            {
                return numComponents;
            }

            public void setNumComponents(ulong n)
            {
                numComponents = n;
            }

            public string toString()
            {
                CultureInfo c = CultureInfo.InvariantCulture;
                string ss = "ComponentSplitStatistics:\n";
                ss += "numComponents: " + numComponents + "\n";
                float sumChiSquareEst = 0.0f;
                for (int k = 0; k < MaxComponents; k++)
                {
                    int quot = k / VectorSize, rem = k % VectorSize;
                    ss += "\t stats[" + k + "]: " + "chiSquareEst: " + chiSquareMCEstimates[quot][rem].ToString(c);
                    ss += "\n";
                    ss += "\t" + "mean: [" + splitMeans[quot].x[rem].ToString(c) + ",\t" + splitMeans[quot].y[rem].ToString(c) + "]";
                    ss += "\t samplevar: [" + splitWeightedSampleCovariances[quot].x[rem].ToString(c) + ",\t" + splitWeightedSampleCovariances[quot].y[rem].ToString(c) + ",\t" +
                          splitWeightedSampleCovariances[quot].z[rem].ToString(c) + "]";
                    if (sumWeights[quot][rem] > 0.0f)
                    {
                        ss += "\t covar: [" + (splitWeightedSampleCovariances[quot].x[rem] / sumWeights[quot][rem]).ToString(c) + ",\t" +
                              (splitWeightedSampleCovariances[quot].y[rem] / sumWeights[quot][rem]).ToString(c) + ",\t" +
                              (splitWeightedSampleCovariances[quot].z[rem] / sumWeights[quot][rem]).ToString(c) + "]";
                    }
                    else
                    {
                        ss += "\t covar: [0,\t0,\t0]";
                    }
                    ss += "\n";
                    ss += "\t" + "numSamples: " + numSamples[quot][rem].ToString(c) + "\t sumWeights: " + sumWeights[quot][rem].ToString(c) + "\t sumAssignedSamples: " +
                          sumAssignedSamples[quot][rem].ToString(c);
                    ss += "\n";
                    sumChiSquareEst += chiSquareMCEstimates[quot][rem];
                }
                ss += "sumChiSquareEst: " + sumChiSquareEst.ToString(c) + "\n";
                return ss;
            }

            public bool Equals(in ComponentSplitStatistics b)
            {
                bool equal = true;
                if (numComponents != b.numComponents)
                {
                    equal = false;
                }
                for (int k = 0; k < NumVectors; k++)
                {
                    if (any(vfloat.ne(chiSquareMCEstimates[k], b.chiSquareMCEstimates[k])) || any(vfloat.ne(splitMeans[k].x, b.splitMeans[k].x)) ||
                        any(vfloat.ne(splitMeans[k].y, b.splitMeans[k].y)) || any(vfloat.ne(splitWeightedSampleCovariances[k].x, b.splitWeightedSampleCovariances[k].x)) ||
                        any(vfloat.ne(splitWeightedSampleCovariances[k].y, b.splitWeightedSampleCovariances[k].y)) ||
                        any(vfloat.ne(splitWeightedSampleCovariances[k].z, b.splitWeightedSampleCovariances[k].z)) || any(vfloat.ne(numSamples[k], b.numSamples[k])) ||
                        any(vfloat.ne(sumWeights[k], b.sumWeights[k])) || any(vfloat.ne(sumAssignedSamples[k], b.sumAssignedSamples[k])))
                    {
                        equal = false;
                    }
                }
                return equal;
            }
        }

        static readonly ParallaxAwareVonMisesFisherWeightedEMFactory vmmFactory = new ParallaxAwareVonMisesFisherWeightedEMFactory();

        public void PerformRecursiveSplitting(ref ParallaxAwareVonMisesFisherMixture vmm, ref ParallaxAwareVonMisesFisherWeightedEMFactory.SufficientStatistics suffStatistics,
                                              float splitThreshold, float mcEstimate, ReadOnlySpan<SampleData> data, ParallaxAwareVonMisesFisherWeightedEMFactory.Configuration factoryCfg)
        {
            ParallaxAwareVonMisesFisherWeightedEMFactory.PartialFittingMask mask = new ParallaxAwareVonMisesFisherWeightedEMFactory.PartialFittingMask();
            ParallaxAwareVonMisesFisherWeightedEMFactory.PartialFittingMask previousAsPriorMask = new ParallaxAwareVonMisesFisherWeightedEMFactory.PartialFittingMask();
            previousAsPriorMask.resetToFalse();
            ComponentSplitStatistics splitStatistics = new ComponentSplitStatistics();

            ParallaxAwareVonMisesFisherWeightedEMFactory.FittingStatistics vmmFitStats = new ParallaxAwareVonMisesFisherWeightedEMFactory.FittingStatistics();

            int numSplits = -1;
            while (vmm._numComponents < MaxComponents && numSplits != 0)
            {
                numSplits = 0;
                splitStatistics.clearAll();
                this.CalculateSplitStatistics(vmm, ref splitStatistics, mcEstimate, data);
                List<SplitCandidate> splitComps = splitStatistics.getSplitCandidates();

                mask.resetToFalse();
                ulong numComp = vmm._numComponents;
                for (int k = 0; k < (int)numComp; k++)
                {
                    if (splitComps[k].chiSquareEst > splitThreshold && vmm._numComponents < MaxComponents)
                    {
                        bool splitSuccess = SplitComponent(ref vmm, ref splitStatistics, ref suffStatistics, splitComps[k].componentIndex);
                        if (splitSuccess)
                        {
                            mask.setToTrue(splitComps[k].componentIndex);
                            mask.setToTrue(vmm._numComponents - 1);
                        }
                        if (splitSuccess)
                        {
                            numSplits++;
                        }
                    }
                    else
                    {
                        continue;
                    }
                }

                if (numSplits > 0)
                {
                    vmmFactory.partialUpdateMixture(ref vmm, ref mask, false, ref previousAsPriorMask, ref suffStatistics, data, factoryCfg, ref vmmFitStats);
                }
            }
        }

        public void CalculateSplitStatistics(in ParallaxAwareVonMisesFisherMixture vmm, ref ComponentSplitStatistics splitStats, float mcEstimate, ReadOnlySpan<SampleData> data)
        {
            splitStats.clear(vmm._numComponents);
            this.UpdateSplitStatistics(vmm, ref splitStats, mcEstimate, data);
        }

        public void UpdateSplitStatistics(in ParallaxAwareVonMisesFisherMixture vmm, ref ComponentSplitStatistics splitStats, float mcEstimate, ReadOnlySpan<SampleData> data)
        {
            OPENPGL_ASSERT(vmm._numComponents == splitStats.numComponents);

            ParallaxAwareVonMisesFisherMixture.SoftAssignment softAssign = new ParallaxAwareVonMisesFisherMixture.SoftAssignment();
            vfloat zeros = new vfloat(0.0f);
            vfloat epsilon = new vfloat(FLT_EPSILON);
            vfloat ones = new vfloat(1.0f);
            vfloat twos = new vfloat(2.0f);
            int cnt = ((int)splitStats.numComponents + VectorSize - 1) / VectorSize;

            // (the frames of the mean directions do not change over the samples)
            Span<LinearSpace3v> inverseFrames = stackalloc LinearSpace3v[NumVectors];
            for (int k = 0; k < cnt; k++)
            {
                inverseFrames[k] = inverse(frame(vmm._meanDirections[k]));
            }

            for (int n = 0; n < data.Length; n++)
            {
                SampleData sample = data[n];
                Vector3 sampleDirection = sample.direction;
                if (vmm.softAssignment(sampleDirection, ref softAssign))
                {
                    vfloat weight = new vfloat(sample.weight);
                    vfloat samplePDF = new vfloat(sample.pdf);
                    vfloat value = weight * samplePDF;
                    vfloat pdf = new vfloat(softAssign.pdf);

                    for (int k = 0; k < cnt; k++)
                    {
                        vfloat vmfPDF = softAssign.assignments[k] * pdf;
                        vfloat partialValuePDF = vmfPDF * value;
                        partialValuePDF /= new vfloat(mcEstimate * softAssign.pdf);

                        vfloat chiSquareEst = value * value * vmfPDF;
                        chiSquareEst /= new vfloat(mcEstimate * mcEstimate * softAssign.pdf * softAssign.pdf);
                        chiSquareEst -= twos * partialValuePDF;
                        chiSquareEst += vmfPDF;
                        chiSquareEst /= samplePDF;

                        chiSquareEst = select(softAssign.assignments[k] > epsilon, chiSquareEst, zeros);

                        splitStats.sumAssignedSamples[k] += softAssign.assignments[k];
                        // incremental updated of the MC chiSquare estimate
                        splitStats.numSamples[k] += ones;
                        splitStats.chiSquareMCEstimates[k] += (chiSquareEst - splitStats.chiSquareMCEstimates[k]) / splitStats.numSamples[k];

                        Vec3v localDirection = mul(inverseFrames[k], new Vec3v(sampleDirection));
                        Vec2v localDirection2D = new Vec2v(localDirection.x, localDirection.y);

                        vfloat assignedWeight = softAssign.assignments[k] * weight;
                        splitStats.sumWeights[k] += assignedWeight;
                        splitStats.splitMeans[k] += new Vec2v(zeros);
                        splitStats.splitWeightedSampleCovariances[k].x += assignedWeight * (localDirection2D.x * localDirection2D.x);
                        splitStats.splitWeightedSampleCovariances[k].y += assignedWeight * (localDirection2D.y * localDirection2D.y);
                        splitStats.splitWeightedSampleCovariances[k].z += assignedWeight * (localDirection2D.x * localDirection2D.y);
                    }
                }
            }
        }

        public bool SplitComponent(ref ParallaxAwareVonMisesFisherMixture vmm, ref ComponentSplitStatistics splitStats,
                                   ref ParallaxAwareVonMisesFisherWeightedEMFactory.SufficientStatistics suffStats, ulong idx)
        {
            ComponentSplitinfo splitInfo = new ComponentSplitinfo();

            int quotK = (int)idx / VectorSize, remK = (int)idx % VectorSize;

            float inv_sumWeights = rcp(splitStats.sumWeights[quotK][remK]);
            OPENPGL_ASSERT(isvalid(inv_sumWeights));
            splitInfo.mean = new Vector2(splitStats.splitMeans[quotK].x[remK], splitStats.splitMeans[quotK].y[remK]);
            splitInfo.covariance.x = splitStats.splitWeightedSampleCovariances[quotK].x[remK] * inv_sumWeights;
            splitInfo.covariance.y = splitStats.splitWeightedSampleCovariances[quotK].y[remK] * inv_sumWeights;
            splitInfo.covariance.z = splitStats.splitWeightedSampleCovariances[quotK].z[remK] * inv_sumWeights;

            float D = MathF.Sqrt((splitInfo.covariance.x - splitInfo.covariance.y) * (splitInfo.covariance.x - splitInfo.covariance.y) +
                                 (splitInfo.covariance.z * splitInfo.covariance.z * 4.0f)) *
                      0.5f;

            splitInfo.eigenValue0 = (float)((splitInfo.covariance.x + splitInfo.covariance.y) * 0.5);
            splitInfo.eigenValue0 += D;
            splitInfo.eigenValue1 = (float)((splitInfo.covariance.x + splitInfo.covariance.y) * 0.5);
            splitInfo.eigenValue1 -= D;

            splitInfo.eigenVector0.x = -splitInfo.covariance.z;
            splitInfo.eigenVector0.y = splitInfo.covariance.x - splitInfo.eigenValue0;

            splitInfo.eigenVector1.x = splitInfo.covariance.z;
            splitInfo.eigenVector1.y = splitInfo.covariance.x - splitInfo.eigenValue1;

            float norm0 = splitInfo.eigenVector0.x * splitInfo.eigenVector0.x + splitInfo.eigenVector0.y * splitInfo.eigenVector0.y;
            float norm1 = splitInfo.eigenVector1.x * splitInfo.eigenVector1.x + splitInfo.eigenVector1.y * splitInfo.eigenVector1.y;

            norm0 = norm0 > FLT_EPSILON ? rsqrt(norm0) : 1.0f;
            norm1 = norm1 > FLT_EPSILON ? rsqrt(norm1) : 1.0f;

            splitInfo.eigenVector0 = splitInfo.eigenVector0 * norm0;
            splitInfo.eigenVector1 = splitInfo.eigenVector1 * norm1;

            OPENPGL_ASSERT(isvalid(splitInfo.eigenVector0.x));
            OPENPGL_ASSERT(isvalid(splitInfo.eigenVector0.y));
            OPENPGL_ASSERT(isvalid(splitInfo.eigenVector1.x));
            OPENPGL_ASSERT(isvalid(splitInfo.eigenVector1.y));

            float weight = vmm._weights[quotK][remK];
            float meanCosine = vmm._meanCosines[quotK][remK];
            float kappa = vmm._kappas[quotK][remK];
            if (kappa >= ParallaxAwareVonMisesFisherWeightedEMFactory.OPENPGL_MAX_KAPPA * 0.9)
            {
                return false;
            }
            Vector3 meanDirection = new Vector3(vmm._meanDirections[quotK].x[remK], vmm._meanDirections[quotK].y[remK], vmm._meanDirections[quotK].z[remK]);

            float newWeight0 = weight * 0.5f;
            float newWeight1 = newWeight0;

            Vector3 meanDirection0 = meanDirection;
            Vector3 meanDirection1 = meanDirection;

            float newMeanCosine0 = meanCosine;
            float newMeanCosine1 = meanCosine * meanCosine;

            if (D > 1e-8f)
            {
                Vector2 meanDir2D0 = splitInfo.mean + (splitInfo.eigenVector0 * splitInfo.eigenValue0 * 0.5f);
                meanDirection0 = mul(frame(meanDirection), Map2DTo3D(meanDir2D0));
                newMeanCosine0 = meanCosine / MathF.Abs(dot(meanDirection, meanDirection0));
                // TODO: further investigate:
                // newMeanCosine0 = meanCosine / dot(meanDirection, meanDirection0);
                OPENPGL_ASSERT(meanCosine >= 0.0f);
                OPENPGL_ASSERT(MathF.Abs(dot(meanDirection, meanDirection0)) > 0.0f);
                OPENPGL_ASSERT(newMeanCosine0 >= 0.0f);
                // ensure that the new mean cosine is in a valid range (i.e., < 1.0 and < the mean cosine of max kappa)
                newMeanCosine0 = MathF.Min(newMeanCosine0, VMM.KappaToMeanCosine(ParallaxAwareVonMisesFisherWeightedEMFactory.OPENPGL_MAX_KAPPA));
                newMeanCosine1 = newMeanCosine0;

                Vector2 meanDir2D1 = splitInfo.mean - (splitInfo.eigenVector0 * splitInfo.eigenValue0 * 0.5f);
                meanDirection1 = mul(frame(meanDirection), Map2DTo3D(meanDir2D1));
            }
            else
            {
                return false;
            }

            ulong K = vmm._numComponents;

            int quotI = quotK, remI = remK;
            int quotJ = (int)K / VectorSize, remJ = (int)K % VectorSize;

            vmm.splitComponent(idx, K, newWeight0, newWeight1, meanDirection0, meanDirection1, newMeanCosine0, newMeanCosine1);
            suffStats.splitComponentsStats(idx, K, meanDirection0, meanDirection1, newMeanCosine0, newMeanCosine1);

            // reseting the split statistics for the two new components
            splitStats.chiSquareMCEstimates[quotI][remI] = 0.0f;
            splitStats.sumAssignedSamples[quotI][remI] = 0.0f;
            splitStats.numSamples[quotI][remI] = 0.0f;
            splitStats.sumWeights[quotI][remI] = 0.0f;
            splitStats.splitMeans[quotI].x[remI] = 0.0f;
            splitStats.splitMeans[quotI].y[remI] = 0.0f;
            splitStats.splitWeightedSampleCovariances[quotI].x[remI] = 0.0f;
            splitStats.splitWeightedSampleCovariances[quotI].y[remI] = 0.0f;
            splitStats.splitWeightedSampleCovariances[quotI].z[remI] = 0.0f;

            splitStats.chiSquareMCEstimates[quotJ][remJ] = 0.0f;
            splitStats.sumAssignedSamples[quotJ][remJ] = 0.0f;
            splitStats.numSamples[quotJ][remJ] = 0.0f;
            splitStats.sumWeights[quotJ][remJ] = 0.0f;
            splitStats.splitMeans[quotJ].x[remJ] = 0.0f;
            splitStats.splitMeans[quotJ].y[remJ] = 0.0f;
            splitStats.splitWeightedSampleCovariances[quotJ].x[remJ] = 0.0f;
            splitStats.splitWeightedSampleCovariances[quotJ].y[remJ] = 0.0f;
            splitStats.splitWeightedSampleCovariances[quotJ].z[remJ] = 0.0f;

            splitStats.numComponents = K + 1;

            return true;
        }

        public ComponentSplitinfo GetProjectedLocalDirections(in ParallaxAwareVonMisesFisherMixture vmm, ulong idx, ReadOnlySpan<SampleData> data, Span<Vector3> local2D)
        {
            ParallaxAwareVonMisesFisherMixture.SoftAssignment softAssign = new ParallaxAwareVonMisesFisherMixture.SoftAssignment();

            ComponentSplitinfo splitInfo = new ComponentSplitinfo();

            Vector2 mean = new Vector2(0.0f);
            Vector3 covarianceStats = new Vector3(0.0f);

            float sumWeights = 0.0f;
            int quot = (int)idx / VectorSize, rem = (int)idx % VectorSize;
            for (int n = 0; n < data.Length; n++)
            {
                SampleData sample = data[n];
                Vector3 sampleDirection = sample.direction;
                if (vmm.softAssignment(sampleDirection, ref softAssign))
                {
                    vfloat weight = new vfloat(sample.weight);
                    Vec3v localDirection = mul(inverse(frame(vmm._meanDirections[quot])), new Vec3v(sampleDirection));
                    Vector2 localDirection2D = Map3DTo2D(new Vector3(localDirection.x[rem], localDirection.y[rem], localDirection.z[rem]));
                    vfloat assignedWeight = softAssign.assignments[quot] * weight;

                    local2D[n].x = localDirection2D.x;
                    local2D[n].y = localDirection2D.y;
                    local2D[n].z = assignedWeight[rem];

                    sumWeights += assignedWeight[rem];
                    mean.x += 0.0f;
                    mean.y += 0.0f;

                    covarianceStats.x += assignedWeight[rem] * localDirection2D.x * localDirection2D.x;
                    covarianceStats.y += assignedWeight[rem] * localDirection2D.y * localDirection2D.y;
                    covarianceStats.z += assignedWeight[rem] * localDirection2D.x * localDirection2D.y;
                }
            }

            mean = mean / sumWeights;

            splitInfo.mean = mean;
            splitInfo.covariance.x = covarianceStats.x / sumWeights - mean.x * mean.x;
            splitInfo.covariance.y = covarianceStats.y / sumWeights - mean.y * mean.y;
            splitInfo.covariance.z = covarianceStats.z / sumWeights - mean.x * mean.y;

            float D = MathF.Sqrt((splitInfo.covariance.x - splitInfo.covariance.y) * (splitInfo.covariance.x - splitInfo.covariance.y) +
                                 (splitInfo.covariance.z * splitInfo.covariance.z * 4.0f)) *
                      0.5f;

            splitInfo.eigenValue0 = (float)((splitInfo.covariance.x + splitInfo.covariance.y) * 0.5);
            splitInfo.eigenValue0 += D;
            splitInfo.eigenValue1 = (float)((splitInfo.covariance.x + splitInfo.covariance.y) * 0.5);
            splitInfo.eigenValue1 -= D;

            splitInfo.eigenVector0.x = -splitInfo.covariance.z;
            splitInfo.eigenVector0.y = splitInfo.covariance.x - splitInfo.eigenValue0;

            splitInfo.eigenVector1.x = splitInfo.covariance.z;
            splitInfo.eigenVector1.y = splitInfo.covariance.x - splitInfo.eigenValue1;

            float norm0 = splitInfo.eigenVector0.x * splitInfo.eigenVector0.x + splitInfo.eigenVector0.y * splitInfo.eigenVector0.y;
            float norm1 = splitInfo.eigenVector1.x * splitInfo.eigenVector1.x + splitInfo.eigenVector1.y * splitInfo.eigenVector1.y;

            norm0 = norm0 > FLT_EPSILON ? rsqrt(norm0) : 1.0f;
            norm1 = norm1 > FLT_EPSILON ? rsqrt(norm1) : 1.0f;

            splitInfo.eigenVector0 = splitInfo.eigenVector0 * norm0;
            splitInfo.eigenVector1 = splitInfo.eigenVector1 * norm1;

            return splitInfo;
        }
    }
}
