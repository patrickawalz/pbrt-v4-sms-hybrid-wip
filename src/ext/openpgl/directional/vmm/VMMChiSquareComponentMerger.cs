// Port of Intel Open Path Guiding Library (Open PGL), openpgl/directional/vmm/VMMChiSquareComponentMerger.h, for the weighted EM factory of
// ParallaxAwareVonMisesFisherMixture<8, 32, true>
// Copyright 2020 Intel Corporation
// SPDX-License-Identifier: Apache-2.0

using System;
using static openpgl.Common;

namespace openpgl
{
    public class VonMisesFisherChiSquareComponentMerger
    {
        const int VectorSize = ParallaxAwareVonMisesFisherMixture.VectorSize;

        public ulong PerformMerging(ref ParallaxAwareVonMisesFisherMixture vmm, float mergeThreshold)
        {
            bool stopMerging = false;
            ulong totalMergeCount = 0;
            while (vmm._numComponents > VectorSize && !stopMerging)
            {
                float mergeCost = 0.0f;
                stopMerging = true;
                bool mergedComponents = ThresholdedMergeNext(ref vmm, mergeThreshold, ref mergeCost);
                stopMerging = !mergedComponents;
                if (mergedComponents)
                {
                    totalMergeCount++;
                }
            }
            return totalMergeCount;
        }

        public ulong PerformMerging(ref ParallaxAwareVonMisesFisherMixture vmm, float mergeThreshold, float splitThreshold, bool considerSplitThreshold,
                                    ref ParallaxAwareVonMisesFisherWeightedEMFactory.SufficientStatistics suffStats,
                                    ref VonMisesFisherChiSquareComponentSplitter.ComponentSplitStatistics splitStats)
        {
            bool stopMerging = false;
            ulong totalMergeCount = 0;
            while (vmm._numComponents > VectorSize && !stopMerging)
            {
                float mergeCost = 0.0f;
                stopMerging = true;
                bool mergedComponents = ThresholdedMergeNext(ref vmm, mergeThreshold, splitThreshold, considerSplitThreshold, ref mergeCost, ref suffStats, ref splitStats);
                stopMerging = !mergedComponents;
                if (mergedComponents)
                {
                    totalMergeCount++;
                }
            }
            return totalMergeCount;
        }

        public float CalculateMergeCost(in ParallaxAwareVonMisesFisherMixture vmm, ulong idx0, ulong idx1)
        {
            int quot0 = (int)idx0 / VectorSize, rem0 = (int)idx0 % VectorSize;
            float weight0 = vmm._weights[quot0][rem0];
            float kappa0 = vmm._kappas[quot0][rem0];
            Vector3 meanDirection0 = new Vector3(vmm._meanDirections[quot0].x[rem0], vmm._meanDirections[quot0].y[rem0], vmm._meanDirections[quot0].z[rem0]);
            float meanCosine0 = vmm._meanCosines[quot0][rem0];
            float normalization0 = vmm._normalizations[quot0][rem0];

            int quot1 = (int)idx1 / VectorSize, rem1 = (int)idx1 % VectorSize;
            float weight1 = vmm._weights[quot1][rem1];
            float kappa1 = vmm._kappas[quot1][rem1];
            Vector3 meanDirection1 = new Vector3(vmm._meanDirections[quot1].x[rem1], vmm._meanDirections[quot1].y[rem1], vmm._meanDirections[quot1].z[rem1]);
            float meanCosine1 = vmm._meanCosines[quot1][rem1];
            float normalization1 = vmm._normalizations[quot1][rem1];

            if (idx0 == idx1)
            {
                weight0 /= 2.0f;
                weight1 /= 2.0f;
            }

            // merge component
            float weight = weight0 + weight1;
            float kappa = 0.0f;
            float meanCosine = 0.0f;
            float normalization = ONE_OVER_FOUR_PI;
            float eMinus2Kappa = 1.0f;

            Vector3 meanDirection = weight0 * meanCosine0 * meanDirection0 + weight1 * meanCosine1 * meanDirection1;
            meanDirection = meanDirection / weight;
            meanCosine = meanDirection.x * meanDirection.x + meanDirection.y * meanDirection.y + meanDirection.z * meanDirection.z;

            if (meanCosine > 0.0f)
            {
                meanCosine = MathF.Sqrt(meanCosine);
                kappa = VMM.MeanCosineToKappa(meanCosine);
                kappa = kappa < 1e-3f ? 0.0f : kappa;
                eMinus2Kappa = MathF.Exp(-2.0f * kappa);
                normalization = kappa / (2.0f * M_PI_F * (1.0f - eMinus2Kappa));
                meanDirection = meanDirection / meanCosine;
            }
            else
            {
                meanDirection = meanDirection0;
            }

            float weight00 = weight0 * weight0;
            float scale00 = _Product(meanDirection0, kappa0, normalization0, meanDirection0, kappa0, normalization0, out Vector3 meanDirection00, out float kappa00, out float normalization00);

            float weight11 = weight1 * weight1;
            float scale11 = _Product(meanDirection1, kappa1, normalization1, meanDirection1, kappa1, normalization1, out Vector3 meanDirection11, out float kappa11, out float normalization11);

            float weight01 = weight0 * weight1;
            float scale01 = _Product(meanDirection0, kappa0, normalization0, meanDirection1, kappa1, normalization1, out Vector3 meanDirection01, out float kappa01, out float normalization01);

            float chiSquareIJ = 0.0f;

            chiSquareIJ += (weight00 / weight) * (scale00 * _IntegratedDivision(meanDirection00, kappa00, normalization00, -meanDirection, kappa, normalization, eMinus2Kappa));
            chiSquareIJ += (weight11 / weight) * (scale11 * _IntegratedDivision(meanDirection11, kappa11, normalization11, -meanDirection, kappa, normalization, eMinus2Kappa));
            chiSquareIJ += 2.0f * (weight01 / weight) * (scale01 * _IntegratedDivision(meanDirection01, kappa01, normalization01, -meanDirection, kappa, normalization, eMinus2Kappa));
            chiSquareIJ -= weight;

            return chiSquareIJ;
        }

        public bool ThresholdedMergeNext(ref ParallaxAwareVonMisesFisherMixture vmm, float mergeThreshold, ref float mergeCost)
        {
            int K = (int)vmm._numComponents;

            int mergeCandidateI = 0;
            int mergeCandidateJ = 0;
            float minMergeCost = float.MaxValue;
            bool foundMergeCandidates = false;

            for (int i = 0; i < K - 1; i++)
            {
                for (int j = i + 1; j < K; j++)
                {
                    float cost = CalculateMergeCost(vmm, (ulong)i, (ulong)j);
                    if (cost < mergeThreshold && cost < minMergeCost)
                    {
                        mergeCandidateI = i;
                        mergeCandidateJ = j;
                        minMergeCost = cost;
                        foundMergeCandidates = true;
                    }
                }
            }

            if (foundMergeCandidates)
            {
                vmm.mergeComponents((ulong)mergeCandidateI, (ulong)mergeCandidateJ);
                mergeCost = minMergeCost;
            }
            return foundMergeCandidates;
        }

        public bool ThresholdedMergeNext(ref ParallaxAwareVonMisesFisherMixture vmm, float mergeThreshold, float splitThreshold, bool considerSplitThreshold, ref float mergeCost,
                                         ref ParallaxAwareVonMisesFisherWeightedEMFactory.SufficientStatistics suffStats,
                                         ref VonMisesFisherChiSquareComponentSplitter.ComponentSplitStatistics splitStats)
        {
            OPENPGL_ASSERT(splitStats.isValid());
            int K = (int)vmm._numComponents;

            int mergeCandidateI = 0;
            int mergeCandidateJ = 0;
            float minMergeCost = float.MaxValue;
            bool foundMergeCandidates = false;

            for (int i = 0; i < K - 1; i++)
            {
                int quotI = i / VectorSize, remI = i % VectorSize;
                for (int j = i + 1; j < K; j++)
                {
                    int quotJ = j / VectorSize, remJ = j % VectorSize;
                    float cost = CalculateMergeCost(vmm, (ulong)i, (ulong)j);
                    if (cost < mergeThreshold && cost < minMergeCost && splitStats.numSamples[quotI][remI] > 0.0f && splitStats.numSamples[quotJ][remJ] > 0.0f &&
                        (!considerSplitThreshold ||
                         (considerSplitThreshold && (splitStats.chiSquareMCEstimates[quotI][remI] + splitStats.chiSquareMCEstimates[quotJ][remJ] < splitThreshold))))
                    {
                        mergeCandidateI = i;
                        mergeCandidateJ = j;
                        minMergeCost = cost;
                        foundMergeCandidates = true;
                    }
                }
            }

            if (foundMergeCandidates)
            {
                // get old (before merge) mean directions and weights
                Vector3 meanDirectionI = vmm.getComponentMeanDirection((ulong)mergeCandidateI);
                float weightI = vmm.getComponentWeight((ulong)mergeCandidateI);

                Vector3 meanDirectionJ = vmm.getComponentMeanDirection((ulong)mergeCandidateJ);
                float weightJ = vmm.getComponentWeight((ulong)mergeCandidateJ);

                vmm.mergeComponents((ulong)mergeCandidateI, (ulong)mergeCandidateJ);
                // get the merged mean direction and weight
                Vector3 meanDirectionK = vmm.getComponentMeanDirection((ulong)mergeCandidateI);
                float weightK = vmm.getComponentWeight((ulong)mergeCandidateI);

                OPENPGL_ASSERT(splitStats.isValid());
                splitStats.mergeComponentStats((ulong)mergeCandidateI, (ulong)mergeCandidateJ, weightI, meanDirectionI, weightJ, meanDirectionJ, weightK, meanDirectionK);
                OPENPGL_ASSERT(splitStats.isValid());
                OPENPGL_ASSERT(suffStats.isValid());
                suffStats.mergeComponentStats((ulong)mergeCandidateI, (ulong)mergeCandidateJ);
                OPENPGL_ASSERT(suffStats.isValid());
                mergeCost = minMergeCost;

                OPENPGL_ASSERT(vmm._numComponents == splitStats.numComponents);
            }
            return foundMergeCandidates;
        }

        public float MergeNext(ref ParallaxAwareVonMisesFisherMixture vmm)
        {
            int K = (int)vmm._numComponents;

            int mergeCandidateI = 0;
            int mergeCandidateJ = 0;
            float minMergeCost = float.MaxValue;

            for (int i = 0; i < K - 1; i++)
            {
                for (int j = i + 1; j < K; j++)
                {
                    float mergeCost = CalculateMergeCost(vmm, (ulong)i, (ulong)j);
                    if (mergeCost < minMergeCost)
                    {
                        mergeCandidateI = i;
                        mergeCandidateJ = j;
                        minMergeCost = mergeCost;
                    }
                }
            }

            vmm.mergeComponents((ulong)mergeCandidateI, (ulong)mergeCandidateJ);
            return minMergeCost;
        }

        float _IntegratedProduct(Vector3 meanDirection0, float kappa0, float normalization0, Vector3 meanDirection1, float kappa1, float normalization1)
        {
            Vector3 productMeanDirection = kappa0 * meanDirection0 + kappa1 * meanDirection1;

            float productKappa = MathF.Sqrt(dot(productMeanDirection, productMeanDirection));
            float productNormalization = 1.0f / (4.0f * M_PI_F);
            float productEMinus2Kappa = 1.0f;
            if (productKappa > 1e-3f)
            {
                productEMinus2Kappa = MathF.Exp(-2.0f * productKappa);
                productNormalization = productKappa / (2.0f * M_PI_F * (1.0f - productEMinus2Kappa));
                productMeanDirection = productMeanDirection / productKappa;
            }
            else
            {
                productKappa = 0.0f;
                productMeanDirection = meanDirection0;
            }

            float scale = (normalization0 * normalization1) / productNormalization;
            float cosTheta0 = dot(meanDirection0, productMeanDirection);
            float cosTheta1 = dot(meanDirection1, productMeanDirection);

            scale *= MathF.Exp(kappa0 * (cosTheta0 - 1.0f) + kappa1 * (cosTheta1 - 1.0f));

            return scale;
        }

        float _IntegratedDivision(Vector3 meanDirection0, float kappa0, float normalization0, Vector3 meanDirection1, float kappa1, float normalization1, float eMinus2Kappa1)
        {
            Vector3 productMeanDirection = kappa0 * meanDirection0 + kappa1 * meanDirection1;

            float productKappa = MathF.Sqrt(dot(productMeanDirection, productMeanDirection));
            float productNormalization = 1.0f / (4.0f * M_PI_F);
            float productEMinus2Kappa = 1.0f;
            if (productKappa > 1e-3f)
            {
                productEMinus2Kappa = MathF.Exp(-2.0f * productKappa);
                productNormalization = productKappa / (2.0f * M_PI_F * (1.0f - productEMinus2Kappa));
                productMeanDirection = productMeanDirection / productKappa;
            }
            else
            {
                productKappa = 0.0f;
                productMeanDirection = meanDirection0;
            }

            float scale = (normalization0 * normalization1) / productNormalization;
            float cosTheta0 = dot(meanDirection0, productMeanDirection);
            float cosTheta1 = dot(meanDirection1, productMeanDirection);

            scale *= (4.0f * M_PI_F * M_PI_F * (1.0f - eMinus2Kappa1)) / (kappa1 * kappa1);
            scale *= MathF.Exp((kappa0 * (cosTheta0 - 1.0f) + kappa1 * (cosTheta1 - 1.0f)) + (2.0f * kappa1));

            return scale;
        }

        float _Product(Vector3 meanDirection0, float kappa0, float normalization0, Vector3 meanDirection1, float kappa1, float normalization1, out Vector3 productMeanDirection,
                       out float productKappa, out float productNormalization)
        {
            productMeanDirection = kappa0 * meanDirection0 + kappa1 * meanDirection1;

            productKappa = MathF.Sqrt(dot(productMeanDirection, productMeanDirection));
            productNormalization = 1.0f / (4.0f * M_PI_F);
            float productEMinus2Kappa = 1.0f;
            if (productKappa > 1e-3f)
            {
                productEMinus2Kappa = MathF.Exp(-2.0f * productKappa);
                productNormalization = productKappa / (2.0f * M_PI_F * (1.0f - productEMinus2Kappa));
                productMeanDirection = productMeanDirection / productKappa;
            }
            else
            {
                productKappa = 0.0f;
                productMeanDirection = meanDirection0;
            }

            float scale = (normalization0 * normalization1) / productNormalization;
            float cosTheta0 = dot(meanDirection0, productMeanDirection);
            float cosTheta1 = dot(meanDirection1, productMeanDirection);

            scale *= MathF.Exp(kappa0 * (cosTheta0 - 1.0f) + kappa1 * (cosTheta1 - 1.0f));

            return scale;
        }
    }
}
